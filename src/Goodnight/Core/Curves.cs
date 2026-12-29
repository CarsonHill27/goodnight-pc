namespace Goodnight.Core;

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

    // These run inside the cooler itself, so they keep working if this app or Windows doesn't.
    private static readonly (double Temp, int Duty)[] DayPump = [(30, 70), (35, 80), (42, 100)];
    private static readonly (double Temp, int Duty)[] NightPump = [(34, 45), (38, 60), (42, 80), (46, 100)];

    public static int Fan(double? coolant, bool night) => At(night ? NightPoints : DayPoints, coolant);

    /// <summary>
    /// The next speed on the way there. Changes in speed are what the ear notices, so at night the fans creep up, they
    /// always glide down, and they only slow once the coolant is a full degree cooler. Trouble still means full speed at once.
    /// </summary>
    /// <param name="now">0 to go straight to the right speed.</param>
    public static int Step(int now, double? coolant, bool night)
    {
        var up = Fan(coolant, night);
        if (now == 0 || up == 100) return up;
        if (up > now) return night ? Math.Min(up, now + 2) : up;
        return Fan(coolant + 1, night) < now ? now - 1 : now;
    }

    /// <summary>One duty for each degree from 20 to 59, the form the cooler stores.</summary>
    public static byte[] Pump(bool night) => [.. Enumerable.Range(20, 40).Select(t => (byte)At(night ? NightPump : DayPump, t))];

    /// <summary>One duty for each degree from 20 to 59, stored inside the cooler for its own fan header.</summary>
    public static byte[] KrakenFan(bool night) =>
        [.. Enumerable.Range(20, 40).Select(t => (byte)(night ? Math.Max(KrakenNightFloor, Fan(t, true)) : Fan(t, false)))];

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
