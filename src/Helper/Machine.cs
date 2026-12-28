using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Goodnight.Helper;

public sealed class Machine : IMachine
{
    private const string Key = @"SOFTWARE\GoodnightPC"; // under HKLM, so only admins can write it
    private static Guid _processor = new("54533251-82be-4824-96c1-47b60b740d00"), _boost = new("be337238-0d82-4146-a960-4f3749d470c7");
    private nint _gpu;

    /// <summary>0 without an NVIDIA card, or when its limit is fixed, as on most laptops.</summary>
    private nint Card
    {
        get
        {
            if (_gpu != 0) return _gpu;
            try
            {
                if (nvmlInit_v2() != 0 || nvmlDeviceGetHandleByIndex_v2(0, out var card) != 0) return 0;
                return nvmlDeviceGetPowerManagementDefaultLimit(card, out _) == 0 && nvmlDeviceGetPowerManagementLimit(card, out _) == 0 ? _gpu = card : 0;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return 0; }
        }
    }

    public int GpuDefaultWatts { get { if (Card == 0) return 0; Check(nvmlDeviceGetPowerManagementDefaultLimit(Card, out var mw), "read the default limit"); return (int)(mw / 1000); } }
    public int GpuLeastWatts { get { if (Card == 0) return 0; Check(nvmlDeviceGetPowerManagementLimitConstraints(Card, out var mw, out _), "read the lowest limit"); return (int)((mw + 999) / 1000); } }

    public int GpuWatts
    {
        get { if (Card == 0) return 0; Check(nvmlDeviceGetPowerManagementLimit(Card, out var mw), "read the limit"); return (int)(mw / 1000); }
        set
        {
            Check(nvmlDeviceSetPowerManagementLimit(Card, (uint)value * 1000), "set the limit");
            if (GpuWatts != value) throw new InvalidOperationException("the graphics card didn't keep the limit");
        }
    }

    public int BoostMode
    {
        get { using var plan = new Plan(); Win(PowerReadACValueIndex(0, plan.Id, ref _processor, ref _boost, out var value)); return (int)value; }
        set
        {
            using var plan = new Plan();
            Win(PowerWriteACValueIndex(0, plan.Id, ref _processor, ref _boost, (uint)value));
            Win(PowerSetActiveScheme(0, plan.Id));
        }
    }

    public string? Saved
    {
        get { using var key = Registry.LocalMachine.OpenSubKey(Key); return key?.GetValue("Daytime") as string; }
        set
        {
            using var key = Registry.LocalMachine.CreateSubKey(Key);
            if (value == null) key.DeleteValue("Daytime", false); else key.SetValue("Daytime", value);
        }
    }

    /// <summary>The memory's own light effect while its lights are off.</summary>
    public static string? LoadRam(byte address) { using var key = Registry.LocalMachine.OpenSubKey(Key); return key?.GetValue($"Ram{address:X2}") as string; }
    public static void SaveRam(byte address, string? effect)
    {
        using var key = Registry.LocalMachine.CreateSubKey(Key);
        if (effect == null) key.DeleteValue($"Ram{address:X2}", false); else key.SetValue($"Ram{address:X2}", effect);
    }

    private static void Check(int result, string what) { if (result != 0) throw new InvalidOperationException($"NVIDIA couldn't {what} (error {result})"); }
    private static void Win(uint result) { if (result != 0) throw new Win32Exception((int)result); }

    private sealed class Plan : IDisposable
    {
        public readonly nint Id;
        public Plan() => Win(PowerGetActiveScheme(0, out Id));
        public void Dispose() => LocalFree(Id);
    }

    [DllImport("nvml.dll")] private static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetPowerManagementLimit(nint device, out uint mw);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetPowerManagementDefaultLimit(nint device, out uint mw);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceGetPowerManagementLimitConstraints(nint device, out uint least, out uint most);
    [DllImport("nvml.dll")] private static extern int nvmlDeviceSetPowerManagementLimit(nint device, uint mw);
    [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(nint root, out nint scheme);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(nint root, nint scheme);
    [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(nint root, nint scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(nint root, nint scheme, ref Guid group, ref Guid setting, uint value);
    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint memory);
}
