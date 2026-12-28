using System.IO;
using System.Runtime.InteropServices;
using Goodnight.Core;
using HidSharp;
using Microsoft.Win32.SafeHandles;

namespace Goodnight.Hardware;

/// <summary>Small settings messages to a USB device. Works even for a mouse, which Windows won't let apps open fully.</summary>
internal sealed class Features : IDisposable
{
    private readonly SafeFileHandle _file;

    public Features(string path)
    {
        _file = CreateFile(path, 0, 3, 0, 3, 0, 0);
        if (_file.IsInvalid) throw new IOException("it can't be opened");
    }

    public void Send(byte[] message) { if (!HidD_SetFeature(_file, message, message.Length)) throw new IOException("it didn't accept a message"); }
    public void Read(byte[] message) { if (!HidD_GetFeature(_file, message, message.Length)) throw new IOException("it didn't answer"); }
    public void Dispose() => _file.Dispose();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint create, uint flags, nint template);
    [DllImport("hid.dll")] private static extern bool HidD_SetFeature(SafeFileHandle device, byte[] buffer, int length);
    [DllImport("hid.dll")] private static extern bool HidD_GetFeature(SafeFileHandle device, byte[] buffer, int length);
}

/// <summary>Gigabyte motherboard lights and headers. They can be set but not read back.</summary>
public static class Board
{
    private const int Length = 64;

    /// <summary>The same light on every zone. Nothing is stored in the board, so a restart undoes it.</summary>
    public static byte[][] Messages(Light light)
    {
        static byte[] Pad(params byte[] start)
        {
            var message = new byte[Length];
            start.CopyTo(message, 0);
            return message;
        }
        byte[] Zone(byte command, byte zones)
        {
            var m = Pad(0xCC, command, zones, 0, 0, 0, 0, 0, 0, 0, 0, 0x01, 0xFF, 0, light.B, light.G, light.R);
            if (light.Moving) (m[11], m[22], m[23], m[24], m[25], m[30]) = (0x04, 0x20, 0x03, 0x58, 0x02, 7); // seven colours in turn, 800 and 600 ms
            return m;
        }
        // No reacting to sound, and headers follow these messages instead of colours streamed by another app.
        var messages = new List<byte[]> { Pad(0xCC, 0x31), Pad(0xCC, 0x32) };
        // Each zone by itself as well: some, like the CPU light, don't follow the message for all of them.
        messages.Add(Zone(0x20, 0xFF));
        messages.Add(Pad(0xCC, 0x28, 0xFF));
        for (var zone = 0; zone < 8; zone++) messages.Add(Zone((byte)(0x20 + zone), (byte)(1 << zone)));
        messages.Add(Pad(0xCC, 0x28, 0xFF));
        return [.. messages];
    }

    private static HidDevice? Find() => DeviceList.Local.GetHidDevices(0x048D, 0x5702).FirstOrDefault(IsLights);
    public static bool IsHere => Find() != null;

    public static string Set(Light light)
    {
        if (Find() is not { } device) return "Not found";
        using var link = new Features(device.DevicePath);
        foreach (var message in Messages(light)) { link.Send(message); Thread.Sleep(20); }
        return light.ToString();
    }

    private static bool IsLights(HidDevice device)
    {
        try { return device.GetReportDescriptor().DeviceItems.Any(i => i.Usages.GetAllValues().Contains(0xFF8900CCu)); }
        catch (Exception e) when (e is IOException or NotSupportedException) { return false; }
    }
}

/// <summary>Razer Naga Left Handed: wheel, logo and thumb buttons.</summary>
public sealed class Mouse : IDimmable
{
    private static readonly byte[] Parts = [0x01, 0x04, 0x10];
    public string Name => "Mouse";

    /// <summary>A Razer message, ready to send: length, checksum and all.</summary>
    public static byte[] Message(byte command, params byte[] arguments)
    {
        var m = new byte[91];
        (m[2], m[6], m[7], m[8]) = (0x1F, (byte)arguments.Length, 0x0F, command);
        arguments.CopyTo(m, 9);
        for (var i = 3; i < 89; i++) m[89] ^= m[i];
        return m;
    }

    public static bool IsHere => DeviceList.Local.GetHidDevices(0x1532, 0x008D).Any();

    private static Features? Open()
    {
        var device = DeviceList.Local.GetHidDevices(0x1532, 0x008D).FirstOrDefault(d => d.DevicePath.Contains("mi_00", StringComparison.OrdinalIgnoreCase));
        return device == null ? null : new Features(device.DevicePath);
    }

    private static byte[] Ask(Features link, byte[] message)
    {
        link.Send(message);
        for (var attempt = 0; attempt < 10; attempt++)
        {
            Thread.Sleep(15);
            var reply = new byte[91];
            link.Read(reply);
            if (reply[1] is 0 or 1 || reply[8] != message[8]) continue; // still busy
            return reply[1] == 2 ? reply : throw new IOException("the mouse refused a message");
        }
        throw new IOException("the mouse didn't answer");
    }

    public int[]? Read()
    {
        using var link = Open();
        return link == null ? null : [.. Parts.Select(part => (int)Ask(link, Message(0x84, 0, part, 0))[11])]; // 0 is the live value; 1 is the one it saves
    }

    public void Write(int[] levels)
    {
        using var link = Open() ?? throw new IOException("the mouse isn't connected");
        for (var i = 0; i < Parts.Length; i++) Ask(link, Message(0x04, 0, Parts[i], (byte)Math.Clamp(levels[i], 0, 255)));
    }
}

/// <summary>Corsair K70 CORE RGB: overall brightness, 0 to 1000.</summary>
public sealed class Keyboard : IDimmable
{
    public string Name => "Keyboard";

    public static byte[] Message(byte command, params byte[] rest)
    {
        var m = new byte[65];
        (m[1], m[2], m[3]) = (0x08, command, 0x02);
        rest.CopyTo(m, 4);
        return m;
    }

    public static bool IsHere => DeviceList.Local.GetHidDevices(0x1B1C, 0x1BFF).Any();

    private static HidStream? Open()
    {
        var device = DeviceList.Local.GetHidDevices(0x1B1C, 0x1BFF).FirstOrDefault(d => d.DevicePath.Contains("mi_01", StringComparison.OrdinalIgnoreCase));
        if (device == null) return null;
        if (!device.TryOpen(out var stream)) throw new IOException("another app is using the keyboard's lights");
        stream.ReadTimeout = stream.WriteTimeout = 1000;
        return stream;
    }

    private static byte[] Ask(HidStream stream, byte[] message, byte command)
    {
        stream.Write(message);
        for (var i = 0; i < 20; i++)
        {
            var reply = stream.Read();
            if (reply.Length < 6 || reply[2] != command) continue; // something else the keyboard had to say
            return reply[3] == 0 ? reply : throw new IOException("the keyboard refused a message");
        }
        throw new IOException("the keyboard didn't answer");
    }

    public int[]? Read()
    {
        using var stream = Open();
        if (stream == null) return null;
        var reply = Ask(stream, Message(0x02), 0x02);
        return [reply[4] | reply[5] << 8];
    }

    public void Write(int[] levels)
    {
        using var stream = Open() ?? throw new IOException("the keyboard isn't connected");
        var level = Math.Clamp(levels[0], 0, 1000);
        Ask(stream, Message(0x01, 0, (byte)level, (byte)(level >> 8)), 0x01);
    }
}
