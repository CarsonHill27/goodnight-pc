namespace Goodnight.Helper;

/// <summary>The memory's side bus. Faked in tests.</summary>
public interface ISmbus
{
    /// <summary>False on a PC whose memory bus this can't use.</summary>
    bool Usable => true;
    /// <summary>Null when nothing answers.</summary>
    byte? Read(byte address, byte register);
    void Write(byte address, byte register, byte value);
    void WriteBlock(byte address, byte register, byte[] data);
}

/// <summary>
/// Lights on Corsair Dominator Platinum RGB DDR5. The same bus carries the memory's own settings (0x50-0x57) and power
/// chips (0x48-0x4F), so this only ever uses 0x18-0x1F, and writes nothing until the stick there has shown it is a
/// Corsair light controller. Message formats checked against OpenRGB 1.1.
/// </summary>
public sealed class Ram(ISmbus bus, Func<byte, string?> load, Action<byte, string?> save)
{
    public const byte First = 0x18, Last = 0x1F;
    private const int Leds = 12, EffectLength = 20;
    private const byte Reset = 0x0B, SetData = 0x20, Start = 0x21, Status = 0x30, Block1 = 0x31, Block2 = 0x32, GetData = 0x40,
        Checksum = 0x42, GetInfo = 0x61, GetConfig = 0x63, Apply = 0x82, Effect = 1;

    private readonly Lock _gate = new();
    private List<byte>? _sticks;
    private (byte R, byte G, byte B)? _paint;

    public static byte Crc(ReadOnlySpan<byte> data)
    {
        byte crc = 0;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++) crc = (byte)((crc & 0x80) != 0 ? crc << 1 ^ 0x07 : crc << 1);
        }
        return crc;
    }

    /// <summary>False when this PC has none of the memory this knows. A stick that was painted before counts as there.</summary>
    public bool Present
    {
        get
        {
            lock (_gate)
            {
                if (_sticks != null || Enumerable.Range(First, Last - First + 1).Any(a => load((byte)a) != null)) return true;
                return bus.Usable && Find().Count > 0;
            }
        }
    }

    private List<byte> Sticks()
    {
        if (_sticks != null) return _sticks;
        return Find() is { Count: > 0 } found ? _sticks = found : throw new InvalidOperationException("the memory lights weren't found");
    }

    private List<byte> Find()
    {
        var found = new List<byte>();
        for (var a = First; a <= Last; a++) if (IsCorsair(a)) found.Add(a);
        return found;
    }

    private bool IsCorsair(byte a)
    {
        if (bus.Read(a, 0x43) is not (0x1A or 0x1B or 0x1C) || bus.Read(a, 0x44) is not (0x01 or 0x03 or 0x04)) return false;
        bus.Write(a, GetInfo, 0);
        bus.Write(a, Start, 0);
        return Collect(a, 32) is { } info && (info[0] | info[1] << 8) == 0x1B1C && (info[2] | info[3] << 8) is 0x0600 or 0x0601;
    }

    /// <summary>Reads the prepared data, or null if its checksum is wrong.</summary>
    private byte[]? Collect(byte a, int length)
    {
        var data = new byte[length];
        for (var i = 0; i < length; i++)
        {
            if (bus.Read(a, GetData) is not { } b) return null;
            data[i] = b;
        }
        return bus.Read(a, Checksum) == Crc(data) ? data : null;
    }

    private byte[] ReadEffect(byte a)
    {
        bus.Write(a, GetConfig, Effect);
        bus.Write(a, Start, 0);
        return Collect(a, EffectLength) ?? throw new InvalidOperationException("the memory's light effect couldn't be read");
    }

    /// <summary>For setup checks: where the sticks are and which effect they run. Changes nothing.</summary>
    public string Describe()
    {
        lock (_gate) return string.Join(" ", Sticks().Select(a => $"{a:X2}:{Convert.ToHexString(ReadEffect(a))}"));
    }

    /// <summary>One colour on every light, or black for off. The stick's own effect stays stored and is written down first.</summary>
    public void Paint(byte r, byte g, byte b)
    {
        lock (_gate)
        {
            foreach (var a in Sticks()) if (load(a) == null) save(a, Convert.ToHexString(ReadEffect(a)));
            _paint = (r, g, b);
            Send(r, g, b);
        }
    }

    /// <summary>Repeated now and then, in case a stick falls back to its effect.</summary>
    public void KeepPainted()
    {
        lock (_gate) if (_paint is var (r, g, b)) Send(r, g, b);
    }

    private void Send(byte r, byte g, byte b)
    {
        var packet = new byte[Leds * 3 + 2];
        packet[0] = Leds;
        for (var led = 0; led < Leds; led++) (packet[1 + led * 3], packet[2 + led * 3], packet[3 + led * 3]) = (r, g, b);
        packet[^1] = Crc(packet.AsSpan(0, packet.Length - 1));
        foreach (var a in Sticks())
        {
            bus.WriteBlock(a, Block1, packet[..32]);
            bus.WriteBlock(a, Block2, packet[32..]);
        }
    }

    public void On()
    {
        lock (_gate)
        {
            _paint = null;
            var saved = Enumerable.Range(First, Last - First + 1).Select(a => (Address: (byte)a, Effect: load((byte)a))).Where(x => x.Effect != null).ToList();
            if (saved.Count == 0) return;
            foreach (var (a, hex) in saved)
            {
                if (Sticks().Contains(a))
                {
                    var effect = Convert.FromHexString(hex!);
                    if (effect.Length != EffectLength) throw new InvalidOperationException("the saved memory effect is damaged");
                    bus.Write(a, Reset, 0);
                    bus.Write(a, Start, 0);
                    foreach (var b in effect) bus.Write(a, SetData, b);
                    if (bus.Read(a, Checksum) != Crc(effect)) throw new InvalidOperationException("the memory didn't take its effect back");
                    bus.Write(a, Apply, Effect);
                    for (var i = 0; i < 10 && ((bus.Read(a, Status) ?? 0x08) & 0x08) != 0; i++) Thread.Sleep(10);
                }
                save(a, null);
            }
        }
    }
}
