using System.IO;
using System.Net.Sockets;
using System.Text;
using Goodnight.Core;

namespace Goodnight.Hardware;

/// <summary>Talks to OpenRGB on this PC, in version 3 of its network format, which every release since 0.7 understands.</summary>
public sealed class OpenRgb : IRgbHub
{
    public const int DefaultPort = 6742;
    private const uint Version = 3, Count = 0, Data = 1, AskVersion = 40, Name = 50, SetColours = 1050, SetMode = 1101;
    private const int Largest = 16 << 20;

    private readonly TcpClient _client = new() { NoDelay = true, ReceiveTimeout = 5000, SendTimeout = 5000 };
    private readonly NetworkStream _stream;

    public OpenRgb(int port = DefaultPort)
    {
        try
        {
            if (!_client.ConnectAsync("127.0.0.1", port).Wait(2000)) throw new IOException("OpenRGB didn't answer");
            _stream = _client.GetStream();
            Send(0, AskVersion, BitConverter.GetBytes(Version));
            if (BitConverter.ToUInt32(Receive(AskVersion)) < Version) throw new IOException("this OpenRGB is too old, version 0.7 or newer is needed");
            Send(0, Name, Encoding.ASCII.GetBytes("Goodnight PC\0"));
        }
        catch (Exception e)
        {
            _client.Dispose();
            if (e is AggregateException) throw new IOException("OpenRGB isn't answering");
            throw;
        }
    }

    public IReadOnlyList<RgbDevice> Devices()
    {
        Send(0, Count, []);
        var count = BitConverter.ToInt32(Receive(Count));
        return [.. Enumerable.Range(0, Math.Clamp(count, 0, 500)).Select(Read)];
    }

    private RgbDevice Read(int index)
    {
        Send((uint)index, Data, BitConverter.GetBytes(Version));
        return Parse(index, Receive(Data));
    }

    public void Show(RgbDevice device, RgbMode mode, uint[]? colours)
    {
        var index = device.Modes.ToList().FindIndex(m => m.Name == mode.Name);
        if (index < 0) throw new InvalidOperationException($"it no longer has \"{mode.Name}\"");
        Send((uint)device.Index, SetMode, ModeMessage(index, mode));
        if (colours is { Length: > 0 }) Send((uint)device.Index, SetColours, ColoursMessage(colours));
        // Asking again waits until both have been handled, and shows whether they were.
        var now = Read(device.Index);
        if (now.Name != device.Name) throw new IOException("OpenRGB's list of devices changed, trying again shortly");
        if (now.Active != index || colours is { Length: > 0 } && !now.Colours.SequenceEqual(colours)) throw new IOException("OpenRGB didn't take the change");
    }

    public void Dispose() => _client.Dispose();

    // ---- The messages

    public static byte[] ModeMessage(int index, RgbMode m) => Sized(w =>
    {
        w.Write(index);
        var name = Encoding.UTF8.GetBytes(m.Name + "\0");
        w.Write((ushort)name.Length);
        w.Write(name);
        w.Write(m.Value);
        foreach (var n in new[] { m.Flags, m.SpeedMin, m.SpeedMax, m.BrightnessMin, m.BrightnessMax, m.ColoursMin, m.ColoursMax, m.Speed, m.Brightness, m.Direction, m.ColourMode })
            w.Write(n);
        WriteColours(w, m.Colours);
    });

    public static byte[] ColoursMessage(uint[] colours) => Sized(w => WriteColours(w, colours));

    private static void WriteColours(BinaryWriter w, uint[] colours)
    {
        w.Write((ushort)colours.Length);
        foreach (var c in colours) w.Write(c);
    }

    /// <summary>These start with their own length, that number included.</summary>
    private static byte[] Sized(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(0);
        write(w);
        w.Flush();
        var message = stream.ToArray();
        BitConverter.GetBytes(message.Length).CopyTo(message, 0);
        return message;
    }

    public static RgbDevice Parse(int index, byte[] data)
    {
        using var r = new BinaryReader(new MemoryStream(data));
        string Text() => Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16())).TrimEnd('\0');
        uint[] Colours() { var all = new uint[r.ReadUInt16()]; for (var i = 0; i < all.Length; i++) all[i] = r.ReadUInt32(); return all; }
        try
        {
            r.ReadInt32(); // its length
            var type = r.ReadInt32();
            var name = Text();
            Text(); Text(); Text(); // maker, description, version
            var (serial, location) = (Text(), Text());
            var modes = new RgbMode[r.ReadUInt16()];
            var active = r.ReadInt32();
            for (var i = 0; i < modes.Length; i++)
                modes[i] = new(Text(), r.ReadInt32(), r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32(),
                    r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32(), Colours());
            for (var zones = r.ReadUInt16(); zones > 0; zones--) { Text(); r.ReadBytes(16); r.ReadBytes(r.ReadUInt16()); }
            for (var lights = r.ReadUInt16(); lights > 0; lights--) { Text(); r.ReadUInt32(); }
            return new(index, type, name, serial, location, active, modes, Colours());
        }
        catch (EndOfStreamException) { throw new IOException("OpenRGB described a device in a way this app doesn't understand"); }
    }

    private void Send(uint device, uint kind, byte[] data)
    {
        var message = new byte[16 + data.Length];
        "ORGB"u8.CopyTo(message);
        BitConverter.GetBytes(device).CopyTo(message, 4);
        BitConverter.GetBytes(kind).CopyTo(message, 8);
        BitConverter.GetBytes(data.Length).CopyTo(message, 12);
        data.CopyTo(message, 16);
        _stream.Write(message);
    }

    /// <summary>The next message of this kind. OpenRGB also sends news nobody asked for, which is skipped.</summary>
    private byte[] Receive(uint kind)
    {
        for (var i = 0; i < 1000; i++)
        {
            var header = new byte[16];
            _stream.ReadExactly(header);
            var length = BitConverter.ToInt32(header, 12);
            if (!header.AsSpan(0, 4).SequenceEqual("ORGB"u8) || length is < 0 or > Largest) throw new IOException("something else is using OpenRGB's port");
            var data = new byte[length];
            _stream.ReadExactly(data);
            if (BitConverter.ToUInt32(header, 8) == kind) return data.Length >= 4 ? data : throw new IOException("OpenRGB sent an empty answer");
        }
        throw new IOException("OpenRGB didn't answer the question");
    }
}
