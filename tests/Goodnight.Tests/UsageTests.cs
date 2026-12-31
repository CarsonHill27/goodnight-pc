using System.IO;
using Goodnight.Core;
using Goodnight.Hardware;
using Goodnight;

public class UsageTests
{
    private const ulong GiB = 1024UL * 1024UL * 1024UL;

    /// <summary>
    /// Windows counts the idle time inside the kernel time and keeps user time apart, so a sample is written as
    /// how many ticks were idle, how many were kernel-busy and how many were user-busy, from where the counters started.
    /// </summary>
    private static int? Cpu(ulong start, ulong idleTicks, ulong kernelBusyTicks, ulong userBusyTicks) => Usage.CalculateCpuPercent(
        start, start, start, start + idleTicks, start + idleTicks + kernelBusyTicks, start + userBusyTicks);

    [Fact]
    public void Cpu_busy_percent_is_the_part_of_the_time_that_was_not_idle()
    {
        Assert.Equal(50, Cpu(0, 500, 200, 300));   // half the ticks idle, the rest split between kernel and user
        Assert.Equal(100, Cpu(0, 0, 0, 1000));     // all of it user time, like a local language model
        Assert.Equal(25, Cpu(0, 750, 250, 0));     // three quarters idle
    }

    [Fact]
    public void Cpu_nothing_to_compare_with_or_counters_that_went_back()
    {
        Assert.Null(Cpu(500, 0, 0, 0));                              // no time passed
        Assert.Null(Usage.CalculateCpuPercent(500, 1500, 500, 400, 1500, 600)); // the idle counter went back
        Assert.Null(Usage.CalculateCpuPercent(500, 1500, 500, 600, 1300, 600)); // so did the kernel counter
        Assert.Null(Usage.CalculateCpuPercent(500, 1500, 500, 600, 1500, 400)); // and the user counter
    }

    [Fact]
    public void Idle_ticks_never_make_the_number_go_negative()
    {
        Assert.Equal(5, Cpu(0, 950, 25, 25));   // mostly idle is a small number, not a broken one
        Assert.Equal(0, Cpu(0, 1000, 0, 0));    // even all idle stays at zero
    }

    [Fact]
    public void Memory_percent_is_clamped_and_rounded()
    {
        Assert.Equal(0, Usage.CalculatePercent(0, 100));
        Assert.Equal(50, Usage.CalculatePercent(50, 100));
        Assert.Equal(100, Usage.CalculatePercent(100, 100));
        Assert.Equal(33, Usage.CalculatePercent(1, 3));          // 33.33
        Assert.Equal(67, Usage.CalculatePercent(2, 3));          // 66.67
        Assert.Equal(100, Usage.CalculatePercent(150, 100));     // more in use than there is
        Assert.Null(Usage.CalculatePercent(50, 0));
    }

    [Fact]
    public void Bytes_are_read_as_gibibytes()
    {
        Assert.Equal(0.0, Usage.BytesToGb(0));
        Assert.Equal(1.0, Usage.BytesToGb(GiB));
        Assert.Equal(32.0, Usage.BytesToGb(32 * GiB));
    }

    [Fact]
    public void A_number_that_could_not_be_read_is_a_dash()
    {
        Assert.Equal("–", Usage.FormatPercent(null));
        Assert.Equal("0%", Usage.FormatPercent(0));
        Assert.Equal("96%", Usage.FormatPercent(96));
    }

    [Fact]
    public void The_memory_tooltip_shows_used_and_total()
    {
        Assert.Equal("Memory: 12.0 / 32.0 GB", Usage.FormatMemoryTooltip("Memory", 12.0, 32.0));
        Assert.Null(Usage.FormatMemoryTooltip("Memory", null, 32.0));
        Assert.Null(Usage.FormatMemoryTooltip("Memory", 12.0, null));
        Assert.Null(Usage.FormatMemoryTooltip("Memory", 12.0, 0));
    }

    [Fact]
    public void The_video_memory_tooltip_names_who_is_filling_it_when_nearly_full()
    {
        Assert.Null(Usage.FormatVramTooltip(null));
        Assert.Null(Usage.FormatVramTooltip(new SystemUsage(10, 20, 30, 40)));
        var calm = new SystemUsage(10, 20, 30, 60, 8.0, 16.0, 9.6, 16.0, [new VramUser("Chrome", 6.0)]);
        Assert.Equal("Video memory: 9.6 / 16.0 GB", Usage.FormatVramTooltip(calm)); // under 80 per cent: no names
        var full = new SystemUsage(10, 20, 30, 92, 15.0, 16.0, 14.7, 16.0,
            [new VramUser("Chrome", 6.4), new VramUser("Game", 4.2), new VramUser("Discord", 2.1), new VramUser("Helper", 1.0), new VramUser("Tiny", 0.01)]);
        Assert.Equal("Video memory: 14.7 / 16.0 GB — Chrome (6.4), Game (4.2), Discord (2.1)", Usage.FormatVramTooltip(full));
    }

    [Fact]
    public void The_window_follows_Windows_until_someone_picks_a_side()
    {
        Assert.True(Usage.ResolveDarkMode(null, true));
        Assert.False(Usage.ResolveDarkMode(null, false));
        Assert.True(Usage.ResolveDarkMode(true, false));
        Assert.False(Usage.ResolveDarkMode(false, true));
    }

    [Fact]
    public void The_night_window_is_pure_black_whether_or_not_dark_mode_is_on()
    {
        foreach (var dark in new[] { false, true })
        {
            var night = Look.Palette(night: true, dark);
            Assert.Equal("#000000", night.Ground);
            Assert.Equal("#000000", night.SkyTop);
            Assert.Equal("#000000", night.SkyLow);
        }
    }

    [Fact]
    public void Dark_day_is_dark_but_never_black()
    {
        var dark = Look.Palette(night: false, dark: true);
        var light = Look.Palette(night: false, dark: false);
        Assert.NotEqual(light.Ground, dark.Ground);
        Assert.NotEqual("#000000", dark.Ground); // the OLED black belongs to Goodnight, not to the day
    }

    [Fact]
    public void The_fill_of_a_usage_bar_is_its_load_part_of_its_width()
    {
        var bar = new BarWidthConverter();
        // The converter ignores the parameter and the culture, and WPF passes null for an unset parameter.
        double Fill(double load, double width) => (double)bar.Convert([load, width], typeof(double), null!, null!);
        Assert.Equal(96.0, Fill(48, 200));
        Assert.Equal(0.0, Fill(0, 200));
        Assert.Equal(200.0, Fill(100, 200));
        Assert.Equal(200.0, Fill(150, 200)); // a load that slipped past 100 still fits
        Assert.Equal(0.0, Fill(50, 0));
    }

    [Fact]
    public void Settings_keep_the_picked_side_and_leave_nothing_when_nobody_picked_one()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");
        try
        {
            Assert.Null(Settings.Load(path).DarkMode);
            foreach (var mode in new bool?[] { null, true, false })
            {
                var s = Settings.Load(path);
                s.DarkMode = mode;
                s.Save();
                Assert.Equal(mode, Settings.Load(path).DarkMode);
            }
        }
        finally { if (Directory.Exists(Path.GetDirectoryName(path))) Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public void Readings_made_without_usage_still_have_none()
    {
        var r = new Reading(true, 38.9, 1232, 58, 2540, 58, null, 63.5);
        Assert.Null(r.Usage);
        Assert.Null(SystemUsage.Empty.CpuLoad);
        var shown = r with { Usage = new SystemUsage(10, 5, 20, 30) };
        Assert.Equal(5, shown.Usage!.GpuLoad);
        Assert.Null(shown.Usage.RamUsedGb);
    }

    [Fact]
    public void Reading_the_PC_never_throws_whether_or_not_the_parts_are_there()
    {
        var (gpu, usage) = new SystemMonitor().Read();
        Assert.NotNull(usage);
        Assert.True(usage.RamLoad is null or (>= 0 and <= 100));
        Assert.True(usage.CpuLoad is null or (>= 0 and <= 100));
        Assert.True(usage.VramLoad is null or (>= 0 and <= 100));
        Assert.True(gpu is null or >= 0);
    }
}
