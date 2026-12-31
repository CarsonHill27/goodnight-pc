namespace Goodnight.Core;

/// <summary>One app's share of the graphics card's memory.</summary>
public sealed record VramUser(string Name, double UsedGb);

/// <summary>How busy the PC is right now. A number that can't be read is left out, never shown as zero.</summary>
public sealed record SystemUsage(int? CpuLoad, int? GpuLoad, int? RamLoad, int? VramLoad,
    double? RamUsedGb = null, double? RamTotalGb = null, double? VramUsedGb = null, double? VramTotalGb = null,
    IReadOnlyList<VramUser>? VramUsers = null)
{
    public static readonly SystemUsage Empty = new(null, null, null, null);
}

/// <summary>The numbers behind the readings and the dark or light window, kept apart from the hardware so they can be tested.</summary>
public static class Usage
{
    /// <summary>Busy per cent between two samples. Windows counts idle time inside the kernel time and keeps user time apart, so the two busy parts are added and idle comes off the total.</summary>
    public static int? CalculateCpuPercent(ulong prevIdle, ulong prevKernel, ulong prevUser, ulong idle, ulong kernel, ulong user)
    {
        if (idle < prevIdle || kernel < prevKernel || user < prevUser) return null; // counters went back, so nothing can be trusted
        var idleDelta = idle - prevIdle;
        var total = (kernel - prevKernel) + (user - prevUser); // kernel already holds the idle time, user time is separate
        if (total == 0) return null; // no time passed between the samples
        return Percent(idleDelta >= total ? 0UL : total - idleDelta, total);
    }

    public static int? CalculatePercent(ulong used, ulong total)
    {
        if (total == 0) return null;
        return Percent(used > total ? total : used, total);
    }

    public static double BytesToGb(ulong bytes) => bytes / (1024.0 * 1024.0 * 1024.0);

    public static string FormatPercent(int? value) => value is { } v ? $"{v}%" : "\u2013";

    public static string? FormatMemoryTooltip(string label, double? usedGb, double? totalGb) =>
        usedGb is { } used && totalGb is > 0 ? $"{label}: {used:0.0} / {totalGb.Value:0.0} GB" : null;

    /// <summary>The video memory tooltip. When it is nearly full, it also names the apps filling it up.</summary>
    public static string? FormatVramTooltip(SystemUsage? u)
    {
        if (FormatMemoryTooltip("Video memory", u?.VramUsedGb, u?.VramTotalGb) is not { } tip) return null;
        if (u!.VramLoad >= 80 && u.VramUsers is { Count: > 0 })
            tip += " \u2014 " + string.Join(", ", u.VramUsers.Where(v => v.UsedGb >= 0.05).OrderByDescending(v => v.UsedGb).Take(3).Select(v => $"{v.Name} ({v.UsedGb:0.0})"));
        return tip;
    }

    /// <summary>What the window looks like: the person's own pick if there is one, and otherwise Windows' theme.</summary>
    public static bool ResolveDarkMode(bool? saved, bool systemPrefersDark) => saved ?? systemPrefersDark;

    private static int Percent(ulong part, ulong whole) => (int)Math.Clamp(Math.Round((double)part / whole * 100), 0, 100);
}
