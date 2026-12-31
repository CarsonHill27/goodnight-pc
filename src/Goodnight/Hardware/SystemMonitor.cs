using System.Diagnostics;
using System.Runtime.InteropServices;
using Goodnight.Core;

namespace Goodnight.Hardware;

/// <summary>How busy the PC is: CPU, memory and the graphics card. Nothing here can throw, so a tick never fails over it.</summary>
public sealed class SystemMonitor
{
    private readonly Lock _gate = new();
    private ulong _prevIdle, _prevKernel, _prevUser;
    private bool _sampled;

    /// <summary>One read of everything. <paramref name="gpu"/> lets a caller that already read the card pass it along.</summary>
    public (int? GpuTemp, SystemUsage Usage) Read(GpuMetrics? gpu = null)
    {
        gpu ??= Gpu.Read();
        var cpu = CpuPercent();
        int? ram = null;
        double? ramUsed = null, ramTotal = null;
        Memory(ref ram, ref ramUsed, ref ramTotal);
        return (gpu.Temp, new SystemUsage(cpu, gpu.Load, ram, gpu.VramLoad, ramUsed, ramTotal, gpu.VramUsedGb, gpu.VramTotalGb, VramUsers(gpu.Users)));
    }

    /// <summary>Which apps hold the graphics card's memory, biggest first. A process that won't open is left out, so a tick never fails over it.</summary>
    private static IReadOnlyList<VramUser>? VramUsers(IReadOnlyList<(int Pid, ulong UsedBytes)>? users)
    {
        if (users is not { Count: > 0 }) return null;
        var totals = new Dictionary<string, double>();
        foreach (var (pid, bytes) in users)
            try
            {
                using var p = Process.GetProcessById(pid);
                if (p.ProcessName is { Length: > 0 } name) totals[name] = totals.GetValueOrDefault(name) + Usage.BytesToGb(bytes);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return [.. totals.OrderByDescending(x => x.Value).Select(x => new VramUser(x.Key, x.Value))];
    }

    /// <summary>Busy per cent since the last call. Windows gives one sample at a time, so the first call has nothing to compare it with.</summary>
    private int? CpuPercent()
    {
        lock (_gate)
        {
            if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
            var first = !_sampled;
            var (prevIdle, prevKernel, prevUser) = (_prevIdle, _prevKernel, _prevUser);
            (_prevIdle, _prevKernel, _prevUser, _sampled) = (idle, kernel, user, true);
            return first ? null : Usage.CalculateCpuPercent(prevIdle, prevKernel, prevUser, idle, kernel, user);
        }
    }

    private static void Memory(ref int? load, ref double? usedGb, ref double? totalGb)
    {
        try
        {
            var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (!GlobalMemoryStatusEx(ref status)) return;
            var used = status.ullTotalPhys > status.ullAvailPhys ? status.ullTotalPhys - status.ullAvailPhys : 0UL;
            load = Usage.CalculatePercent(used, status.ullTotalPhys);
            usedGb = Usage.BytesToGb(used);
            totalGb = Usage.BytesToGb(status.ullTotalPhys);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { /* nothing to report */ }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);
}
