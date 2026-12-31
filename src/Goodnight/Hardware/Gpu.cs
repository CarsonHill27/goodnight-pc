using System.Runtime.InteropServices;
using Goodnight.Core;

namespace Goodnight.Hardware;

/// <summary>What one read of the graphics card gave. Anything the driver won't say is left out.</summary>
public sealed record GpuMetrics(int? Temp, int? Load, int? VramLoad, double? VramUsedGb, double? VramTotalGb);

/// <summary>GPU temperature, load and memory from NVIDIA's own library.</summary>
public static class Gpu
{
    private const int TemperatureSensor = 0;
    private static readonly Lock Gate = new();
    private static nint _device;
    private static bool _failed;

    /// <summary>Kept working as before, so a PC without an NVIDIA card just gets nothing.</summary>
    public static int? Temperature()
    {
        lock (Gate)
        {
            if (_failed) return null;
            try
            {
                if (Ready()) return Temp(_device, TemperatureSensor, out var value) == 0 ? (int)value : null;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { _failed = true; }
            return null;
        }
    }

    /// <summary>Temperature, load and memory in one go, so a tick only talks to the driver once.</summary>
    public static GpuMetrics Read()
    {
        double? used = null, total = null;
        lock (Gate)
        {
            if (!_failed && Ready())
            {
                int? temp = null;
                try { temp = Temp(_device, TemperatureSensor, out var value) == 0 ? (int)value : null; }
                catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
                var vram = MemoryInGb(ref used, ref total);
                return new GpuMetrics(temp, Load(), vram, used, total);
            }
        }
        return new GpuMetrics(null, null, null, null, null);
    }

    /// <summary>True once the card answered. Holds the gate, and never throws.</summary>
    private static bool Ready()
    {
        try
        {
            if (_device == 0 && (Init() != 0 || Handle(0, out _device) != 0)) { _failed = true; return false; }
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { _failed = true; return false; }
    }

    // Each of these is tried on its own, so a driver without one of them never costs us the others.
    private static int? Load()
    {
        try { return Utilization(_device, out var rates) == 0 ? Clamp(rates.Gpu) : null; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    private static int? MemoryInGb(ref double? usedGb, ref double? totalGb)
    {
        try
        {
            if (Memory(_device, out var memory) != 0) return null;
            usedGb = Usage.BytesToGb(memory.Used);
            totalGb = Usage.BytesToGb(memory.Total);
            return Usage.CalculatePercent(memory.Used, memory.Total);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    private static int Clamp(uint value) => (int)Math.Clamp(value, 0, 100);

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlMemory
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }

    [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")] private static extern int Init();
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")] private static extern int Handle(uint index, out nint device);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")] private static extern int Temp(nint device, int sensor, out uint value);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetUtilizationRates")] private static extern int Utilization(nint device, out NvmlUtilization rates);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetMemoryInfo")] private static extern int Memory(nint device, out NvmlMemory memory);
}
