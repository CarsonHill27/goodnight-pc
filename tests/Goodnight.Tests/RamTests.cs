using Goodnight.Core;
using Goodnight.Hardware;
using Goodnight.Helper;

/// <summary>A pretend memory bus with the same rules as the real light controller.</summary>
public class RamTests
{
    private sealed class Stick
    {
        public byte[] Info = new byte[32], Effect = [.. Enumerable.Range(1, 20).Select(x => (byte)x)], Buffer = [];
        public List<byte> Incoming = [];
        public byte[]? Painted;
        public int At;
        public Stick(int vendor = 0x1B1C, int product = 0x0600)
        {
            (Info[0], Info[1], Info[2], Info[3]) = ((byte)vendor, (byte)(vendor >> 8), (byte)product, (byte)(product >> 8));
        }
    }

    private sealed class Bus : ISmbus
    {
        public readonly Dictionary<byte, Stick> Sticks = [];
        public readonly List<(byte Address, byte Register)> Writes = [];
        public byte? Read(byte a, byte r)
        {
            Assert.InRange(a, Ram.First, Ram.Last);
            if (!Sticks.TryGetValue(a, out var s)) return null;
            return r switch
            {
                0x43 => 0x1A, 0x44 => 0x04, 0x30 => 0,
                0x40 => s.Buffer[s.At++],
                0x42 => Ram.Crc(s.Incoming.Count > 0 ? [.. s.Incoming] : s.Buffer),
                _ => 0,
            };
        }
        public void Write(byte a, byte r, byte v)
        {
            Writes.Add((a, r));
            var s = Sticks[a];
            if (r == 0x61) { s.Buffer = s.Info; s.Incoming.Clear(); }
            if (r == 0x63) { s.Buffer = s.Effect; s.Incoming.Clear(); }
            if (r == 0x21) s.At = 0;
            if (r == 0x0B) s.Incoming.Clear();
            if (r == 0x20) s.Incoming.Add(v);
            if (r == 0x82) { s.Effect = [.. s.Incoming]; s.Painted = null; }
        }
        public void WriteBlock(byte a, byte r, byte[] d)
        {
            Writes.Add((a, r));
            Sticks[a].Painted = r == 0x31 ? d : [.. Sticks[a].Painted!, .. d];
        }
    }

    private readonly Bus _bus = new();
    private readonly Dictionary<byte, string> _saved = [];
    private Ram Make() => new(_bus, a => _saved.GetValueOrDefault(a), (a, e) => { if (e == null) _saved.Remove(a); else _saved[a] = e; });

    [Fact]
    public void Checksum_is_the_standard_one() => Assert.Equal(0xF4, Ram.Crc("123456789"u8));

    [Fact]
    public void Off_paints_black_and_on_brings_back_the_exact_effect()
    {
        _bus.Sticks[0x19] = new Stick();
        _bus.Sticks[0x1B] = new Stick(product: 0x0601) { Effect = [.. Enumerable.Repeat((byte)8, 20)] };
        var before = _bus.Sticks.ToDictionary(s => s.Key, s => s.Value.Effect.ToArray());
        Make().Paint(0, 0, 0);
        Assert.All(_bus.Sticks.Values, s =>
        {
            Assert.Equal(38, s.Painted!.Length);
            Assert.Equal(12, s.Painted[0]);
            Assert.All(s.Painted[1..37], b => Assert.Equal(0, b));
            Assert.Equal(Ram.Crc(s.Painted.AsSpan(0, 37)), s.Painted[37]);
        });
        Make().Paint(0, 0, 0); // twice, and after a restart of the helper
        Make().On();
        Assert.All(_bus.Sticks, s => { Assert.Null(s.Value.Painted); Assert.Equal(before[s.Key], s.Value.Effect); });
        Assert.Empty(_saved);
    }

    [Fact]
    public void A_colour_stays_until_the_effect_is_asked_for()
    {
        _bus.Sticks[0x19] = new Stick();
        var (ram, before) = (Make(), _bus.Sticks[0x19].Effect.ToArray());
        ram.Paint(1, 2, 3);
        ram.Paint(255, 90, 0); // a second colour must not forget the effect
        void IsOrange() { for (var led = 0; led < 12; led++) Assert.Equal(new byte[] { 255, 90, 0 }, _bus.Sticks[0x19].Painted![(1 + led * 3)..(4 + led * 3)]); }
        IsOrange();
        _bus.Sticks[0x19].Painted = null;
        ram.KeepPainted();
        IsOrange();
        ram.On();
        ram.KeepPainted();
        Assert.Null(_bus.Sticks[0x19].Painted);
        Assert.Equal(before, _bus.Sticks[0x19].Effect);
    }

    [Theory] [InlineData(0x1B1C, 0x0700)] [InlineData(0x1234, 0x0600)]
    public void Leaves_anything_else_alone(int vendor, int product)
    {
        _bus.Sticks[0x18] = new Stick(vendor, product);
        Assert.Throws<InvalidOperationException>(() => Make().Paint(0, 0, 0));
        Assert.All(_bus.Writes, w => Assert.Contains(w.Register, new byte[] { 0x61, 0x21 })); // only the question "who are you"
    }

    [Fact]
    public void On_and_keep_painted_do_nothing_when_nothing_was_painted()
    {
        _bus.Sticks[0x19] = new Stick();
        Make().On();
        Make().KeepPainted();
        Assert.Empty(_bus.Writes);
    }

    /// <summary>Recorded from GIGABYTE's own library while it handled this card.</summary>
    [Fact]
    public void Graphics_card_messages_are_the_ones_GIGABYTE_sends()
    {
        static string Text(IEnumerable<byte[]> messages) => string.Join("\n", messages.Select(m => Convert.ToHexString(m)));
        string[] banks = ["B0", "B1", "B2", "B3", "BC", "BD", "BE", "BF", "C0", "C1", "C2", "C3"];
        Assert.Equal(string.Join("\n", ["8801000000010000", "8801000000040000", "8801000000050000", .. banks.Select(b => b + "01000000000000")]), Text(GpuLights.Messages(Light.Dark)));

        Assert.Equal(string.Join("\n", ["8801066300010000", "8801066300040000", "8801066300050000", .. banks.Select(b => b + "01FF0000FF0000")]), Text(GpuLights.Messages(new(255, 0, 0))));

        string[] modes = ["880B066300010000", "880B066300040000", "880B066300050000"];
        string[] colours = ["0BFF0000FF8000", "0BFFFF0000FF00", "0B00FFFF0000FF", "0BFF00FFFF8080"];
        Assert.Equal(string.Join("\n", [.. modes, .. banks.Select((b, i) => b + colours[i % 4]), .. modes]), Text(GpuLights.Messages(new(0, 0, 0, Moving: true))));
    }
}
