namespace Goodnight.Core;

/// <summary>Watches for a cooler that has stopped doing its job. A problem has to last a few readings to count.</summary>
public sealed class Health
{
    public const int Patience = 4, SlowestPump = 800, SlowestFan = 200;
    public const double TooHot = 55, CooledDown = 51;
    public const int TooHotCpu = 85, TooHotGpu = 83;
    public const double CooledDownChips = 75;

    private int _pump, _fan, _cpu, _chipCpu, _chipGpu;
    private bool _hot, _cpuHot, _chipsHot;

    /// <summary>With the overnight limits on the CPU stays near 70. Much hotter means they aren't working, so quiet has to wait.</summary>
    public bool TooHotForQuiet(double? cpu)
    {
        if (cpu is not { } t) return _cpuHot;
        _cpu = t >= TooHotCpu ? _cpu + 1 : 0;
        return _cpuHot = _cpu >= Patience || _cpuHot && t > CooledDownChips;
    }

    /// <param name="pumpRpm">Null when the cooler didn't answer, which is handled elsewhere.</param>
    /// <returns>What is wrong, or null.</returns>
    public string? Check(double? coolant, int? pumpRpm, int? fanRpm, int fanDuty)
    {
        if (pumpRpm is { } p) _pump = p < SlowestPump ? _pump + 1 : 0;
        if (fanRpm is { } f) _fan = f < SlowestFan && fanDuty >= 15 ? _fan + 1 : 0;
        if (coolant is { } c) _hot = c >= TooHot || _hot && c > CooledDown;
        return _pump >= Patience ? "The pump has almost stopped. Save your work and shut the PC down."
            : _hot ? $"The coolant is very hot ({coolant:0}\u00B0). Fans and pump are at full speed."
            : _fan >= Patience ? "The case fans have stopped. Check that nothing is blocking them."
            : null;
    }

    /// <param name="gpuTemp">Null when there is no graphics card to read.</param>
    /// <returns>What is hot once it has stayed hot for a few readings, then "Cooling down" until it cools, then null.</returns>
    public string? CheckHeat(double? cpu, int? gpu)
    {
        _chipCpu = cpu is { } c && c >= TooHotCpu ? _chipCpu + 1 : 0;
        _chipGpu = gpu is { } g && g >= TooHotGpu ? _chipGpu + 1 : 0;
        if (_chipCpu >= Patience || _chipGpu >= Patience) _chipsHot = true;
        else if (_chipsHot && (cpu == null || cpu <= CooledDownChips) && (gpu == null || gpu <= CooledDownChips)) _chipsHot = false;
        if (!_chipsHot) return null;
        var parts = new List<string>();
        if (cpu is { } t && t >= TooHotCpu) parts.Add($"CPU {t:0}\u00B0");
        if (gpu is { } gt && gt >= TooHotGpu) parts.Add($"graphics {gt:0}\u00B0");
        return parts.Count > 0 ? string.Join(", ", parts) : "Cooling down";
    }
}
