namespace Goodnight.Core;

/// <summary>Watches for a cooler that has stopped doing its job. A problem has to last a few readings to count.</summary>
public sealed class Health
{
    public const int Patience = 4, SlowestPump = 800, SlowestFan = 200;
    public const double TooHot = 55, CooledDown = 51;

    private int _pump, _fan, _cpu;
    private bool _hot, _cpuHot;

    /// <summary>With the overnight limits on the CPU stays near 70. Much hotter means they aren't working, so quiet has to wait.</summary>
    public bool TooHotForQuiet(double? cpu)
    {
        if (cpu is not { } t) return _cpuHot;
        _cpu = t >= 85 ? _cpu + 1 : 0;
        return _cpuHot = _cpu >= Patience || _cpuHot && t > 75;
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
}
