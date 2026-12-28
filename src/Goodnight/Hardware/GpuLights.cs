using System.IO;
using System.Runtime.InteropServices;
using Goodnight.Core;

namespace Goodnight.Hardware;

/// <summary>
/// Lights on the Gigabyte RTX 4070 Ti Gaming OC. They can't be read back. The messages are the ones GIGABYTE's own
/// library sends to this card, recorded on this PC. OpenRGB's differ, and this card accepted those without showing them.
/// </summary>
public static class GpuLights
{
    private const byte Chip = 0x71, Full = 0x63, Speed = 6, Static = 0x01, Dazzle = 0x0B;
    private const int PauseMs = 30; // GIGABYTE's leaves 15 to 30 ms after each message
    private static readonly byte[] Zones = [1, 4, 5];
    // The effect GIGABYTE Control Center had saved for this card: "Dazzle" in eight colours at full brightness.
    private static readonly int[] Rainbow = [0xFF0000, 0xFF8000, 0xFFFF00, 0x00FF00, 0x00FFFF, 0x0000FF, 0xFF00FF, 0xFF8080];

    public static IEnumerable<byte[]> Messages(Light light)
    {
        if (light.Moving) return [.. Modes(Dazzle, Speed, Full), .. Colours(Dazzle, Rainbow), .. Modes(Dazzle, Speed, Full)];
        var colour = light.R << 16 | light.G << 8 | light.B;
        return [.. light.IsDark ? Modes(Static, 0, 0) : Modes(Static, Speed, Full), .. Colours(Static, [.. Enumerable.Repeat(colour, 8)])];
    }

    private static IEnumerable<byte[]> Modes(byte mode, byte speed, byte brightness) =>
        Zones.Select(zone => new byte[] { 0x88, mode, speed, brightness, 0, zone, 0, 0 });

    /// <summary>Eight colours for each zone, two to a message.</summary>
    private static IEnumerable<byte[]> Colours(byte mode, int[] colours) =>
        from zone in Zones
        from pair in Enumerable.Range(0, 4)
        let a = colours[pair * 2]
        let b = colours[pair * 2 + 1]
        select new byte[] { (byte)(0xB0 + (zone - 1) * 4 + pair), mode, (byte)(a >> 16), (byte)(a >> 8), (byte)a, (byte)(b >> 16), (byte)(b >> 8), (byte)b };

    private static bool? _here;
    public static bool IsHere => _here ??= Card() != null;

    public static string Set(Light light)
    {
        if (Card() is not { } card) return "Not found";
        foreach (var message in Messages(light))
        {
            if (Transfer(0x283AC65A, card, message) != 0) throw new IOException("the graphics card didn't take a light message");
            Thread.Sleep(PauseMs);
        }
        return light.ToString();
    }

    /// <summary>The one card this was written for, and only if its light chip answers as expected.</summary>
    private static nint? Card()
    {
        try
        {
            if (Get<Plain>(0x0150E828)() != 0) return null;
            var cards = new nint[64];
            if (Get<List>(0xE5AC921F)(cards, out var count) != 0) return null;
            for (var i = 0; i < count; i++)
            {
                if (Get<Identify>(0x2DDFB66E)(cards[i], out var device, out var maker, out _, out _) != 0 || device != 0x278210DE || maker != 0x40C61458) continue;
                var reply = new byte[4];
                if (Transfer(0x283AC65A, cards[i], [0xAB, 0, 0, 0, 0, 0, 0, 0]) != 0 || Transfer(0x4D7B0709, cards[i], reply) != 0) return null;
                return reply[0] == 0xAB && reply[1] != 0xAB ? cards[i] : null;
            }
            return null;
        }
        catch (DllNotFoundException) { return null; }
    }

    private static int Transfer(uint function, nint card, byte[] data)
    {
        var held = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var message = new Message
            {
                Version = (uint)Marshal.SizeOf<Message>() | 3 << 16, Address = Chip << 1, Data = held.AddrOfPinnedObject(), Size = (uint)data.Length,
                Speed = 0xFFFF, Khz = 5 /* 200 kHz */, Port = 1, PortSet = 1,
            };
            return Get<Send>(function)(card, ref message, out _);
        }
        finally { held.Free(); }
    }

    private static T Get<T>(uint id) where T : Delegate =>
        nvapi_QueryInterface(id) is var f and not 0 ? Marshal.GetDelegateForFunctionPointer<T>(f) : throw new IOException("the NVIDIA driver is missing a function");

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public uint Version, Displays;
        public byte Ddc, Address;
        public nint Register;
        public uint RegisterSize;
        public nint Data;
        public uint Size, Speed, Khz;
        public byte Port;
        public uint PortSet;
    }

    [DllImport("nvapi64.dll")] private static extern nint nvapi_QueryInterface(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Plain();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int List([Out] nint[] cards, out int count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Identify(nint card, out uint device, out uint maker, out uint revision, out uint extra);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Send(nint card, ref Message message, out uint unknown);
}
