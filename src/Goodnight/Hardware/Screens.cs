using System.Runtime.InteropServices;

namespace Goodnight.Hardware;

[StructLayout(LayoutKind.Sequential)]
public readonly record struct ScreenArea(int Left, int Top, int Right, int Bottom);

/// <summary>Monitor power through DDC/CI. Windows keeps treating the monitors as on, so apps carry on as normal.</summary>
public static class Screens
{
    private const byte PowerCode = 0xD6;
    private const uint On = 1, Off = 4;

    /// <returns>The screens that didn't do it. Laptop screens and many TVs can't.</returns>
    public static IReadOnlyList<ScreenArea> Power(bool on)
    {
        var (count, unable) = (0, new List<ScreenArea>());
        EnumDisplayMonitors(0, 0, (nint monitor, nint _, ref ScreenArea area, nint _) =>
        {
            count++;
            if (!Switch(monitor, on)) unable.Add(area);
            return true;
        }, 0);
        return count > 0 ? unable : throw new InvalidOperationException("no monitors found");
    }

    private static bool Switch(nint monitor, bool on)
    {
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out var count) || count == 0) return false;
        var items = new PhysicalMonitor[count];
        if (!GetPhysicalMonitorsFromHMONITOR(monitor, count, items)) return false;
        var all = true;
        foreach (var m in items)
        {
            var ok = false;
            for (var i = 0; i < 4 && !ok; i++)
            {
                ok = SetVCPFeature(m.Handle, PowerCode, on ? On : Off);
                if (!ok) Thread.Sleep(250);
            }
            all &= ok;
            DestroyPhysicalMonitor(m.Handle);
        }
        return all;
    }

    /// <summary>Holds off Windows' own screen timeout and sleep for as long as the calling thread lives.</summary>
    public static void KeepAwake(bool on) => SetThreadExecutionState(0x80000000 | (on ? 0x3u : 0));

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PhysicalMonitor
    {
        public nint Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
    }

    private delegate bool MonitorCallback(nint monitor, nint dc, ref ScreenArea area, nint data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);
    [DllImport("dxva2.dll")] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor, out uint count);
    [DllImport("dxva2.dll", CharSet = CharSet.Unicode)] private static extern bool GetPhysicalMonitorsFromHMONITOR(nint monitor, uint count, [Out] PhysicalMonitor[] items);
    [DllImport("dxva2.dll")] private static extern bool SetVCPFeature(nint handle, byte code, uint value);
    [DllImport("dxva2.dll")] private static extern bool DestroyPhysicalMonitor(nint handle);
    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint state);
}
