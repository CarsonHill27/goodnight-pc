using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Goodnight.Hardware;

/// <summary>Sends pictures to the round screen on the pump. Steps follow liquidctl 1.16; CAM does the same thing.</summary>
public sealed class PumpScreen : IDisposable
{
    public const int Size = 320, Bytes = Size * Size * 4;
    private const int Kilobytes = (20 + Bytes + 1023) / 1024;
    private static readonly byte[] Magic = [0x12, 0xFA, 0x01, 0xE8, 0xAB, 0xCD, 0xEF, 0x98, 0x76, 0x54, 0x32, 0x10];
    private static Guid _kind = new("30082008-7EE7-1125-0724-101503010819");

    private readonly NzxtDevice _cooler;
    private readonly SafeFileHandle _file;
    private readonly nint _usb;
    private int _slot;

    public PumpScreen(NzxtDevice cooler)
    {
        _cooler = cooler;
        _file = CreateFile(Find(), 0xC0000000, 3, 0, 3, 0x40000080, 0);
        if (_file.IsInvalid) throw new IOException("the pump screen can't be opened");
        if (!WinUsb_Initialize(_file, out _usb)) { _file.Dispose(); throw new IOException("the pump screen didn't start"); }
        var limit = 2000u;
        WinUsb_SetPipePolicy(_usb, 0x02, 3, 4, ref limit); // give up on a transfer after two seconds
        _cooler.Send(Messages.ScreenShowsCoolant); // nothing may be on show while the old pictures are cleared
        for (byte slot = 0; slot < 16; slot++) _cooler.Next(0x33, 0x02, 300, Messages.Pad(0x32, 0x02, slot));
    }

    /// <summary>The 20 bytes that announce a picture.</summary>
    public static byte[] Header() => [.. Magic, 0x02, 0, 0, 0, .. BitConverter.GetBytes(Bytes)];

    /// <summary>Two slots take turns, so the picture on show is never the one being replaced.</summary>
    public static byte[] Reserve(int slot)
    {
        var start = slot * Kilobytes;
        return Messages.Pad(0x32, 0x01, (byte)slot, (byte)(slot + 1), (byte)start, (byte)(start >> 8), Kilobytes & 0xFF, Kilobytes >> 8, 0x01);
    }

    public void Show(byte[] picture)
    {
        if (picture.Length != Bytes) throw new ArgumentException("wrong picture size");
        var slot = _slot;
        _cooler.Send(Messages.Pad(0x36, 0x03));
        _cooler.Next(0x33, 0x02, 500, Messages.Pad(0x32, 0x02, (byte)slot));
        Ask(0x33, 0x01, Reserve(slot), "make room");
        if (_cooler.Next(0x37, 0x01, 500, Messages.Pad(0x36, 0x01, (byte)slot)) == null) throw new IOException("the pump screen didn't get ready");
        Write(Header());
        for (var at = 0; at < picture.Length; at += 16384) Write(picture.AsSpan(at, Math.Min(16384, picture.Length - at)).ToArray());
        _cooler.Next(0x37, 0x02, 500, Messages.Pad(0x36, 0x02));
        Ask(0x39, 0x01, Messages.Pad(0x38, 0x01, 0x04, (byte)slot), "show the picture");
        _slot = 1 - slot;
    }

    private void Ask(byte first, byte second, byte[] message, string what)
    {
        if (_cooler.Next(first, second, 500, message) is not { } reply || reply[14] != 1) throw new IOException("the pump screen couldn't " + what);
    }

    private void Write(byte[] data)
    {
        if (!WinUsb_WritePipe(_usb, 0x02, data, data.Length, out var sent, 0) || sent != data.Length) throw new IOException("the picture didn't reach the pump screen");
    }

    private static string Find()
    {
        var set = SetupDiGetClassDevs(ref _kind, null, 0, 0x12);
        try
        {
            for (var i = 0; ; i++)
            {
                var item = new Interface { Size = Marshal.SizeOf<Interface>() };
                if (!SetupDiEnumDeviceInterfaces(set, 0, ref _kind, i, ref item)) throw new IOException("the pump screen wasn't found");
                SetupDiGetDeviceInterfaceDetail(set, ref item, 0, 0, out var size, 0);
                var detail = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.WriteInt32(detail, 8);
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref item, detail, size, out _, 0)) continue;
                    var path = Marshal.PtrToStringUni(detail + 4)!;
                    if (path.Contains("vid_1e71&pid_3008", StringComparison.OrdinalIgnoreCase)) return path;
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    public void Dispose()
    {
        WinUsb_Free(_usb);
        _file.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)] private struct Interface { public int Size; public Guid Class; public int Flags; public nint Reserved; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint create, uint flags, nint template);
    [DllImport("winusb.dll")] private static extern bool WinUsb_Initialize(SafeFileHandle file, out nint usb);
    [DllImport("winusb.dll")] private static extern bool WinUsb_Free(nint usb);
    [DllImport("winusb.dll")] private static extern bool WinUsb_SetPipePolicy(nint usb, byte pipe, uint policy, uint length, ref uint value);
    [DllImport("winusb.dll")] private static extern bool WinUsb_WritePipe(nint usb, byte pipe, byte[] data, int length, out int sent, nint overlapped);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetClassDevsW")] private static extern nint SetupDiGetClassDevs(ref Guid kind, string? name, nint window, int flags);
    [DllImport("setupapi.dll")] private static extern bool SetupDiEnumDeviceInterfaces(nint set, nint device, ref Guid kind, int index, ref Interface item);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDeviceInterfaceDetailW")]
    private static extern bool SetupDiGetDeviceInterfaceDetail(nint set, ref Interface item, nint detail, int size, out int needed, nint device);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(nint set);
}
