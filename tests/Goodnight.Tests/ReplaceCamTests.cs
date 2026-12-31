using Goodnight;
using Goodnight.Core;
using Goodnight.Hardware;

public class DimmerTests
{
    private sealed class Device(params int[] levels) : IDimmable
    {
        public int[] Levels = levels;
        public bool Plugged = true, Stuck;
        public string Name => "Mouse";
        public int[]? Read() => Plugged ? [.. Levels] : null;
        public void Write(int[] l) { if (!Stuck) Levels = [.. l]; }
    }

    [Fact]
    public void Morning_brings_back_exactly_what_was_there()
    {
        var (d, saved, saves) = (new Device(127, 127, 40), new Dictionary<string, int[]>(), 0);
        Assert.Equal("Off", Dimmer.Off(d, saved, () => saves++));
        Assert.Equal([0, 0, 0], d.Levels);
        Dimmer.Off(d, saved, () => saves++); // Goodnight twice must not forget the daytime values
        Assert.Equal("On", Dimmer.On(d, saved, () => saves++));
        Assert.Equal([127, 127, 40], d.Levels);
        Assert.Empty(saved);
        Assert.Equal(2, saves);
    }

    [Fact]
    public void Daytime_values_are_saved_before_anything_changes()
    {
        var d = new Device(500);
        Dimmer.Off(d, new Dictionary<string, int[]>(), () => Assert.Equal([500], d.Levels));
    }

    [Fact]
    public void Unplugged_is_not_a_failure_and_keeps_the_saved_value()
    {
        var saved = new Dictionary<string, int[]> { ["Mouse"] = [9] };
        var d = new Device(0) { Plugged = false };
        Assert.Equal("Not connected", Dimmer.Off(d, saved, () => { }));
        Assert.Equal("Not connected", Dimmer.On(d, saved, () => { }));
        Assert.Single(saved);
    }

    [Fact]
    public void Says_so_when_the_device_ignores_it() =>
        Assert.Throws<InvalidOperationException>(() => Dimmer.Off(new Device(5) { Stuck = true }, new Dictionary<string, int[]>(), () => { }));

    [Fact]
    public void Leaves_a_device_alone_if_nothing_was_saved()
    {
        var d = new Device(5);
        Assert.Equal("Unchanged", Dimmer.On(d, new Dictionary<string, int[]>(), () => { }));
        Assert.Equal([5], d.Levels);
    }
}

public class HealthTests
{
    private static string? After(int times, double? coolant, int? pump, int? fan, int duty)
    {
        var h = new Health();
        string? said = null;
        for (var i = 0; i < times; i++) said = h.Check(coolant, pump, fan, duty);
        return said;
    }

    [Fact] public void Quiet_when_all_is_well() => Assert.Null(After(20, 41, 2400, 1300, 62));
    [Fact] public void One_odd_reading_is_ignored() => Assert.Null(After(Health.Patience - 1, 41, 0, 0, 62));
    [Fact] public void Stalled_pump() => Assert.Contains("pump", After(Health.Patience, 41, 300, 1300, 62));
    [Fact] public void Stalled_fans() => Assert.Contains("fans have stopped", After(Health.Patience, 41, 2400, 0, 62));
    [Fact] public void No_report_is_not_a_stall() => Assert.Null(After(20, 41, null, null, 62));
    [Fact] public void Hot_coolant_counts_at_once() => Assert.Contains("very hot", After(1, 55, 2400, 1300, 100));

    [Fact]
    public void A_hot_CPU_at_night_ends_the_quiet_until_it_cools()
    {
        var h = new Health();
        for (var i = 1; i < Health.Patience; i++) Assert.False(h.TooHotForQuiet(90));
        Assert.True(h.TooHotForQuiet(90));
        Assert.True(h.TooHotForQuiet(80));
        Assert.True(h.TooHotForQuiet(null));
        Assert.False(h.TooHotForQuiet(74));
        Assert.False(h.TooHotForQuiet(90)); // a short spike is fine
    }

    [Fact]
    public void Hot_coolant_has_to_really_cool_down()
    {
        var h = new Health();
        h.Check(56, 2400, 1300, 100);
        Assert.NotNull(h.Check(53, 2400, 1300, 100));
        Assert.Null(h.Check(50, 2400, 1300, 100));
    }

    [Fact]
    public void Chips_have_to_really_run_hot_for_a_while()
    {
        var h = new Health();
        for (var i = 1; i < Health.Patience; i++) Assert.Null(h.CheckHeat(90, 90));
        Assert.Equal("CPU 90°", h.CheckHeat(90, 80)); // the graphics card is fine, so only the CPU is named
        Assert.Equal("CPU 90°, graphics 90°", h.CheckHeat(90, 90));
        Assert.Equal("CPU 90°, graphics 90°", h.CheckHeat(90, 90)); // stays named until both cool
        Assert.Null(h.CheckHeat(70, 70));
    }

    [Fact]
    public void One_hot_chip_alone_alerts_and_cooling_down_is_said()
    {
        var h = new Health();
        for (var i = 1; i < Health.Patience; i++) Assert.Null(h.CheckHeat(null, 86));
        Assert.Equal("graphics 86°", h.CheckHeat(null, 86));
        Assert.Equal("Cooling down", h.CheckHeat(null, 80)); // warm but not hot: no number to name
        Assert.Null(h.CheckHeat(null, 70));                  // cooled past the line

        var c = new Health();
        for (var i = 1; i < Health.Patience; i++) Assert.Null(c.CheckHeat(88, 60));
        Assert.Equal("CPU 88°", c.CheckHeat(88, 60));
    }
}

public class LightMessageTests
{
    [Fact]
    public void Motherboard()
    {
        var m = Board.Messages(new(1, 2, 3));
        Assert.Equal(new byte[] { 0xCC, 0x20, 0xFF, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0xFF, 0, 3, 2, 1, 0 }, m[2][..18]);
        Assert.Equal(new byte[] { 0xCC, 0x23, 0x08, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0xFF, 0, 3, 2, 1, 0 }, m[7][..18]);
        Assert.Equal(new byte[] { 0xCC, 0x28, 0xFF, 0 }, m[^1][..4]);
        Assert.All(m, x => Assert.Equal(64, x.Length));
    }

    [Fact]
    public void Mouse_message_has_the_right_checksum()
    {
        var m = Mouse.Message(0x04, 0, 1, 255);
        Assert.Equal(91, m.Length);
        Assert.Equal(new byte[] { 0, 0, 0x1F, 0, 0, 0, 3, 0x0F, 4, 0, 1, 255 }, m[..12]);
        Assert.Equal(3 ^ 0x0F ^ 4 ^ 1 ^ 255, m[89]);
    }

    [Fact]
    public void Keyboard_brightness() =>
        Assert.Equal(new byte[] { 0, 8, 1, 2, 0, 0xE8, 3, 0 }, Keyboard.Message(0x01, 0, 0xE8, 3)[..8]);
}

public class PumpScreenTests
{
    [Fact]
    public void Announces_the_picture_like_liquidctl()
    {
        Assert.Equal(20, PumpScreen.Header().Length);
        Assert.Equal(new byte[] { 2, 0, 0, 0, 0, 0x40, 6, 0 }, PumpScreen.Header()[12..]);
        Assert.Equal(new byte[] { 0x32, 1, 0, 1, 0, 0, 0x91, 1, 1 }, PumpScreen.Reserve(0)[..9]);
        Assert.Equal(new byte[] { 0x32, 1, 1, 2, 0x91, 1, 0x91, 1, 1 }, PumpScreen.Reserve(1)[..9]);
    }
}

public class HelperLinkTests
{
    [Theory]
    [InlineData("ok 61.4 normal", 61.4, false)] [InlineData("ok 70.0 limited", 70.0, true)] [InlineData("ok - normal", null, false)]
    public void Reads_the_helper(string reply, double? cpu, bool limited) => Assert.Equal((cpu, limited), HelperLink.ReadStatus(reply));

    [Theory] [InlineData("ok")] [InlineData("ok 5")] [InlineData("ok 5 maybe")]
    public void Refuses_nonsense(string reply) => Assert.Throws<System.IO.IOException>(() => HelperLink.ReadStatus(reply));
}

public class ClockIconTests
{
    [Fact]
    public void Hover_text_fits_and_problems_come_first()
    {
        var fine = new Reading(true, 41.2, 1307, 62, 2400, 58, null, 63.6);
        Assert.Equal("Goodnight PC\nCPU 64\u00B0, Graphics 58\u00B0\nCoolant 41\u00B0, fans 62%", ClockIcon.Summary(fine, false));
        Assert.StartsWith("The pump", ClockIcon.Summary(fine with { Alert = "The pump has almost stopped." }, false));
        Assert.True(ClockIcon.Summary(fine with { Problem = new string('x', 400) }, true).Length <= 127);
    }

    [Fact]
    public void Running_hot_is_said_in_the_hover_text()
    {
        var hot = new Reading(true, 41.2, 1307, 62, 2400, 58, null, 91) with { Heat = "CPU 91°" };
        Assert.Equal("Goodnight PC\nRunning hot\nCPU 91°, Graphics 58°\nCoolant 41°, fans 62%", ClockIcon.Summary(hot, false));
    }
}
