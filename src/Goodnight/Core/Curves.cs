namespace Goodnight.Core;

/// <summary>Which curve the fans and pump follow. Hot is used while the CPU has been holding 85 degrees or more.</summary>
public enum CurveMode { Day, Night, Hot }

/// <summary>Speeds from coolant temperature. An untrustworthy reading always means full speed.</summary>
public static class Curves
{
    /// <summary>
    /// Measured on this PC on 2026-12-28, every core at full load with the overnight limits on: 35%, 30% and 25% fans all
    /// settled at 32 degrees coolant and 68 degrees CPU. The fans ran steadily down to 20% (560 rpm).
    /// </summary>
    public const int NightFloor = 20;

    /// <summary>Safer floor for the Kraken Z radiator fan header until its own stall speed is measured.</summary>
    public const int KrakenNightFloor = 25;

    /// <summary>What the fans are left at when nothing is controlling them.</summary>
    public const int HandOver = 70;

    // Day: performance-driven baseline matching CAM's Performance floor, ramping stronger once warm.
    private static readonly (double Temp, int Duty)[] DayPoints = [(30, 50), (35, 60), (40, 75), (44, 90), (48, 100)];

    // Night: barely audible until the coolant is warmer than a full CPU load alone makes it, then firmly up.
    private static readonly (double Temp, int Duty)[] NightPoints = [(34, NightFloor), (38, 35), (42, 55), (46, 80), (49, 100)];

    // Hot: the CPU has held 85 degrees or more for four readings. Stronger than day at every coolant temperature, and
    // not measured the way the other two are; it only ever adds cooling.
    private static readonly (double Temp, int Duty)[] HotPoints = [(30, 70), (34, 85), (38, 95), (42, 100)];

    // These run inside the cooler itself, so they keep working if this app or Windows doesn't.
    private static readonly (double Temp, int Duty)[] DayPump = [(30, 70), (35, 80), (42, 100)];
    private static readonly (double Temp, int Duty)[] NightPump = [(34, 45), (38, 60), (42, 80), (46, 100)];
    private static readonly (double Temp, int Duty)[] HotPump = [(30, 85), (34, 95), (38, 100)];

    private static (double Temp, int Duty)[] FanPoints(CurveMode mode) => mode switch
    {
        CurveMode.Night => NightPoints,
        CurveMode.Hot => HotPoints,
        _ => DayPoints
    };

    private static (double Temp, int Duty)[] PumpPoints(CurveMode mode) => mode switch
    {
        CurveMode.Night => NightPump,
        CurveMode.Hot => HotPump,
        _ => DayPump
    };

    public static int Fan(double? coolant, CurveMode mode) => At(FanPoints(mode), coolant);

    /// <summary>
    /// The next speed on the way there. Changes in speed are what the ear notices, so at night the fans creep up, they
    /// always glide down, and they only slow once the coolant is a full degree cooler. By day, and while the CPU is hot,
    /// they jump straight up. Trouble still means full speed at once.
    /// </summary>
    /// <param name="now">0 to go straight to the right speed.</param>
    public static int Step(int now, double? coolant, CurveMode mode)
    {
        var up = Fan(coolant, mode);
        if (now == 0 || up == 100) return up;
        if (up > now) return mode == CurveMode.Night ? Math.Min(up, now + 2) : up;
        return Fan(coolant + 1, mode) < now ? now - 1 : now;
    }

    /// <summary>One duty for each degree from 20 to 59, the form the cooler stores.</summary>
    public static byte[] Pump(CurveMode mode) => [.. Enumerable.Range(20, 40).Select(t => (byte)At(PumpPoints(mode), t))];

    /// <summary>One duty for each degree from 20 to 59, stored inside the cooler for its own fan header.</summary>
    public static byte[] KrakenFan(CurveMode mode) =>
        [.. Enumerable.Range(20, 40).Select(t => (byte)(mode == CurveMode.Night ? Math.Max(KrakenNightFloor, Fan(t, mode)) : Fan(t, mode)))];

    private static int At((double Temp, int Duty)[] points, double? reading)
    {
        if (reading is not { } t || !(t > 0 && t < 100)) return 100;
        if (t <= points[0].Temp) return points[0].Duty;
        for (var i = 1; i < points.Length; i++)
        {
            var (from, to) = (points[i - 1], points[i]);
            if (t <= to.Temp)
                return (int)Math.Round(from.Duty + (t - from.Temp) / (to.Temp - from.Temp) * (to.Duty - from.Duty));
        }
        return 100;
    }
}