using System.Runtime.InteropServices;
using Goodnight.Core;

namespace Goodnight.Hardware;

/// <summary>What one read of the graphics card gave. Anything the driver won't say is left out. Users are the processes holding graphics memory, with how much each holds.</summary>
public sealed record GpuMetrics(int? Temp, int? Load, int? VramLoad, double? VramUsedGb, double? VramTotalGb,
    IReadOnlyList<(int Pid, ulong UsedBytes)>? Users = null);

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

    /// <summary>Temperature, load, memory and who holds the memory in one go, so a tick only talks to the driver once.</summary>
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
                return new GpuMetrics(temp, Load(), vram, used, total, Processes());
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

    /// <summary>Which processes hold graphics memory, and how much each holds. A driver without it just gets nothing.</summary>
    private static IReadOnlyList<(int Pid, ulong UsedBytes)>? Processes()
    {
        try
        {
            var seen = new Dictionary<int, ulong>();
            Collect(seen, Compute);
            Collect(seen, Graphics);
            return seen.Count == 0 ? null : [.. seen.Select(pair => (pair.Key, pair.Value))];
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    private const int InsufficientSize = 7; // NVML_ERROR_INSUFFICIENT_SIZE: the driver then says how many it needs

    private delegate int ProcessesFn(nint device, ref int count, NvmlGpuProcessInfoV3[] infos);

    private static void Collect(Dictionary<int, ulong> seen, ProcessesFn fn)
    {
        var count = 64;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var infos = new NvmlGpuProcessInfoV3[count];
            var result = fn(_device, ref count, infos);
            if (result == InsufficientSize) continue;
            if (result == 0)
                for (var i = 0; i < Math.Min(count, infos.Length); i++)
                {
                    var pid = (int)infos[i].Pid;
                    seen[pid] = Math.Max(seen.GetValueOrDefault(pid), infos[i].UsedGpuMemory);
                }
            return;
        }
    }

    private static int Clamp(uint value) => (int)Math.Clamp(value, 0, 100);

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlGpuProcessInfoV3
    {
        public uint Pid;
        public ulong UsedGpuMemory;
    }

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
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetComputeRunningProcesses_v3")] private static extern int Compute(nint device, ref int count, [Out] NvmlGpuProcessInfoV3[] infos);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetGraphicsRunningProcesses_v3")] private static extern int Graphics(nint device, ref int count, [Out] NvmlGpuProcessInfoV3[] infos);
}
