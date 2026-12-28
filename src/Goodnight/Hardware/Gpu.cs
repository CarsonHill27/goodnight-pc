using System.Runtime.InteropServices;

namespace Goodnight.Hardware;

/// <summary>GPU temperature from NVIDIA's own library.</summary>
public static class Gpu
{
    private static nint _device;
    private static bool _failed;

    public static int? Temperature()
    {
        if (_failed) return null;
        try
        {
            if (_device == 0 && (Init() != 0 || Handle(0, out _device) != 0)) { _failed = true; return null; }
            return Temp(_device, 0, out var value) == 0 ? (int)value : null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { _failed = true; return null; }
    }

    [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")] private static extern int Init();
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")] private static extern int Handle(uint index, out nint device);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")] private static extern int Temp(nint device, int sensor, out uint value);
}
