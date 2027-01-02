using System.IO;
using Goodnight.Core;
using Goodnight.Hardware;
using Xunit.Abstractions;

/// <summary>Touches the real mouse and keyboard, so it only runs when GOODNIGHT_LIVE is set.</summary>
public class LiveTests(ITestOutputHelper output)
{
    [Fact]
    public void Desk_lights_go_off_and_come_back()
    {
        if (Environment.GetEnvironmentVariable("GOODNIGHT_LIVE") == null) return;
        foreach (IDimmable device in new IDimmable[] { new Mouse(), new Keyboard() })
        {
            var before = device.Read();
            output.WriteLine($"{device.Name}: {(before == null ? "not connected" : string.Join(",", before))}");
            if (before == null) continue;
            var saved = new Dictionary<string, int[]>();
            try
            {
                Assert.Equal("Off", Dimmer.Off(device, saved, () => { }));
                Assert.All(device.Read()!, level => Assert.Equal(0, level));
                Thread.Sleep(1200);
            }
            finally { device.Write(before); }
            Assert.Equal(before, device.Read());
            output.WriteLine($"{device.Name}: off, then back to {string.Join(",", device.Read()!)}");
        }
    }

    /// <summary>Closes the VR apps named in GOODNIGHT_LIVE_APPS, like "Medal,Strata", and opens them again. "list" only shows what VR mode would close.</summary>
    [Fact]
    public void Named_apps_close_and_open_again()
    {
        if (Environment.GetEnvironmentVariable("GOODNIGHT_LIVE_APPS") is not { } names) return;
        foreach (var p in System.Diagnostics.Process.GetProcesses())
            using (p)
                try { if (p.MainModule?.FileName is { } path && Apps.AppName(AppGroup.Vr, p.ProcessName, path) is { } app) output.WriteLine($"{app}: {path} {Apps.StoreId(p)}"); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        if (names == "list") return;
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");
        try
        {
            var settings = Settings.Load(file);
            output.WriteLine(Apps.CloseApps(settings, AppGroup.Vr, names.Split(',').Contains));
            output.WriteLine(File.ReadAllText(file));
            Thread.Sleep(8000);
            Assert.Equal("Nothing to close", Apps.CloseApps(settings, AppGroup.Vr, names.Split(',').Contains)); // they stay closed
            output.WriteLine(Apps.ReopenApps(settings));
            Assert.Empty(settings.NightAppsSaved);
        }
        finally { Directory.Delete(Path.GetDirectoryName(file)!, true); }
    }

    /// <summary>Someone has to watch this one: the card can't say what its lights are doing.</summary>
    [Fact]
    public void Graphics_card_lights_go_off_and_come_back()
    {
        if (Environment.GetEnvironmentVariable("GOODNIGHT_LIVE_GPU") == null) return;
        try { Assert.Equal("Off", GpuLights.Set(Light.Dark)); Thread.Sleep(10000); }
        finally { output.WriteLine("Graphics card: " + GpuLights.Set(Light.From(Settings.Load(), true))); }
    }

    /// <summary>The board can't be read back, so this only shows that it takes the messages.</summary>
    [Fact]
    public void Motherboard_takes_the_message()
    {
        if (Environment.GetEnvironmentVariable("GOODNIGHT_LIVE_BOARD") == null) return;
        Assert.Equal("Off", Board.Set(Light.Dark));
        output.WriteLine("Board: accepted");
    }

    /// <summary>Memory, graphics card and motherboard dark together for ten seconds, then back to the picked light. Someone has to watch.</summary>
    [Fact]
    public void Inside_lights_go_off_and_come_back()
    {
        if (Environment.GetEnvironmentVariable("GOODNIGHT_LIVE_INSIDE") == null) return;
        var settings = Settings.Load();
        Assert.False(settings.Night);
        using var helper = new HelperLink(() => null);
        void All(Light light)
        {
            var problems = new List<string>();
            var parts = new (string Name, Action Act)[] { ("Memory", () => helper.Ram(light)), ("Graphics card", () => GpuLights.Set(light)), ("Motherboard", () => Board.Set(light)) };
            Parallel.ForEach(parts, part =>
            {
                try { part.Act(); } catch (Exception e) { lock (problems) problems.Add($"{part.Name}: {e.Message}"); }
            });
            output.WriteLine($"{DateTime.Now:HH:mm:ss} {light}{(light.IsDark ? "" : " " + settings.FanLight)}: {(problems.Count == 0 ? "all three accepted it" : string.Join(", ", problems))}");
            Assert.Empty(problems);
        }
        try { All(Light.Dark); Thread.Sleep(10000); }
        finally { All(Light.From(settings, true)); }
    }
}
