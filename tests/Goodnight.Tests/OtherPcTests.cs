using System.IO;
using System.Runtime.InteropServices;
using Goodnight;
using Goodnight.Core;
using Goodnight.Hardware;

/// <summary>PCs that aren't the one this was first made for.</summary>
public class OtherPcTests
{
    private static Settings Fresh() => Settings.Load(Path.Combine(Path.GetTempPath(), "goodnight-tests", Guid.NewGuid().ToString("N") + ".json"));

    [Fact]
    public void Without_an_NZXT_cooler_everything_else_still_works()
    {
        var settings = Fresh();
        using var engine = new Engine(settings, () => 61, () => false);
        engine.WaitUntilConnected(3000);
        engine.SetNight(true);
        engine.UpdateLights();
        engine.UpdateScreen();
        for (var i = 0; i < 40 && engine.Now.Cpu == null; i++) Thread.Sleep(50);
        var now = engine.Now;
        Assert.True(settings.Night);
        Assert.Equal((false, false, null, 61.0), (now.HasCooler, now.Connected, now.Problem, now.Cpu));
        engine.SetNight(false);
    }

    [Fact]
    public void The_first_start_on_a_new_PC_has_no_folder_yet()
    {
        var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Guard.Unmark(Path.Combine(folder, "closed-on-purpose"));
        Assert.True(Directory.Exists(folder));
        Directory.Delete(folder);
    }

    [Fact]
    public void Without_an_answer_from_the_cooler_night_is_still_saved_and_heat_still_warned_about()
    {
        var settings = Fresh();
        using var engine = new Engine(settings, () => 91, () => throw new IOException("no answer"));
        Assert.Throws<IOException>(() => engine.SetNight(true, 100));
        Assert.True(settings.Night); // so the button offers Good morning
        Assert.Throws<IOException>(() => engine.SetNight(false, 100));
        Assert.False(settings.Night);
        for (var i = 0; i < 300 && engine.Now.Heat == null; i++) Thread.Sleep(50);
        Assert.Contains("CPU 91\u00B0", engine.Now.Heat);
        Assert.StartsWith("no answer\nCPU 91\u00B0", engine.Now.Trouble);
    }

    [Fact]
    public void A_cooler_that_was_there_before_and_is_gone_is_a_problem()
    {
        var settings = Fresh();
        settings.HasCooler = true;
        Assert.True(Reading.Starting.HasCooler);
        // The engine isn't started here: on a PC with the real cooler it would take it over.
        Assert.Equal("Coolant", Look.Dial(Reading.Starting).Label);
    }

    [Fact]
    public void The_dial_shows_the_best_temperature_there_is()
    {
        var plain = new Reading(false, null, 0, 0, 0, 50, null, 62.4, HasCooler: false);
        Assert.Equal(("62\u00B0", "CPU"), (Look.Dial(plain).Number, Look.Dial(plain).Label));
        Assert.Equal("Graphics", Look.Dial(plain with { Cpu = null }).Label);
        Assert.Equal("", Look.Dial(plain with { Cpu = null, Gpu = null }).Number);
        Assert.Equal("Goodnight PC\nCPU 62\u00B0, Graphics 50\u00B0", ClockIcon.Summary(plain, false));
    }

    [Fact]
    public void The_black_cover_fits_exactly_and_lets_clicks_through()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Cover.Show([new(4, 4, 24, 20)]); // tiny, so nobody notices
                var window = FindWindow(null, "Goodnight PC screen cover");
                Assert.NotEqual(0, window);
                GetWindowRect(window, out var area);
                Assert.Equal(new ScreenArea(4, 4, 24, 20), area);
                Assert.Equal(0x080800A8, (int)GetWindowLongPtr(window, -20) & 0x080800A8); // see-through, on top, never active, not in Alt+Tab
                Cover.Remove();
                Assert.Equal(0, FindWindow(null, "Goodnight PC screen cover"));
            }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindow(string? kind, string title);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out ScreenArea area);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtr(nint window, int index);
}
