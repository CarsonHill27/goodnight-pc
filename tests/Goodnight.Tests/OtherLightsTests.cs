using System.IO;
using Goodnight.Core;
using Goodnight.Hardware;
using Xunit.Abstractions;

public class OtherLightsTests(ITestOutputHelper output)
{
    private const uint Lit = 1 << 5, Own = 1 << 6, Dimmable = 1 << 4;
    private static RgbMode Mode(string name, uint flags, uint colourMode, params uint[] colours) =>
        new(name, 7, flags, 0, 0, 0, 100, colourMode == RgbMode.OwnColours ? 1u : 0, 1, 3, 0, 0, colourMode, colours);
    private static readonly RgbMode Direct = Mode("Direct", Lit, RgbMode.PerLight), Wave = Mode("Rainbow Wave", 1, 0), Off = Mode("Off", 0, 0),
        Static = Mode("Static", Own | Dimmable, RgbMode.OwnColours, 0x112233), Breathing = Mode("Breathing", Own, RgbMode.OwnColours, 0x00FF00);

    private static RgbDevice Device(string name, int lights, int active, params RgbMode[] modes) =>
        new(0, 5, name, "s", "usb", active, modes, [.. Enumerable.Repeat(0u, lights)]);

    private sealed class Hub(params RgbDevice[] devices) : IRgbHub
    {
        public List<RgbDevice> All = [.. devices.Select((d, i) => d with { Index = i })];
        public List<string> Sent = [];
        public string? Broken;
        public IReadOnlyList<RgbDevice> Devices() => [.. All];
        public void Show(RgbDevice device, RgbMode mode, uint[]? colours)
        {
            if (device.Name == Broken) throw new IOException("no reply");
            Sent.Add($"{device.Name}: {mode.Name}");
            var index = device.Modes.ToList().FindIndex(m => m.Name == mode.Name);
            All[device.Index] = device with { Active = index, Modes = [.. device.Modes.Select((m, i) => i == index ? mode : m)], Colours = colours ?? device.Colours };
        }
        public void Dispose() { }
        public RgbMode Active(int i) => All[i].Modes[All[i].Active];
    }

    private static (Settings Settings, OtherLights Lights) New(Hub hub, Func<RgbDevice, bool>? elsewhere = null)
    {
        var s = Settings.Load(Path.Combine(Path.GetTempPath(), "goodnight-tests", Guid.NewGuid().ToString("N") + ".json"));
        (s.UseOpenRgb, s.FanLight, s.LightsAreOurs) = (true, "#FF8000", true);
        return (s, new OtherLights(s, () => hub, elsewhere ?? (_ => false)));
    }

    [Fact]
    public void Night_is_dark_and_morning_brings_back_what_was_there()
    {
        var keys = Device("Keys", 2, 0, Direct) with { Colours = [0xAA, 0xBB] };
        var hub = new Hub(keys, Device("Strip", 0, 1, Static, Breathing));
        var (s, lights) = New(hub);
        s.Night = true;
        Assert.Equal("2 devices", lights.Night());
        Assert.Equal([0u, 0], hub.All[0].Colours);
        Assert.Equal(("Static", 0u, 100u), (hub.Active(1).Name, hub.Active(1).Colours[0], hub.Active(1).Brightness));
        lights.Night(); // Goodnight twice must not forget the day
        s.Night = false;
        lights.Morning();
        Assert.Equal([0xAAu, 0xBB], hub.All[0].Colours);
        Assert.Equal(("Breathing", 0x00FF00u), (hub.Active(1).Name, hub.Active(1).Colours[0]));
        Assert.Empty(s.OtherSaved);
    }

    [Fact]
    public void A_device_OpenRGB_could_not_read_gets_the_picked_colour_in_the_morning()
    {
        var hub = new Hub(Device("Mouse", 3, 0, Direct)); // reported as black, whatever it really showed
        var (_, lights) = New(hub);
        lights.Night();
        lights.Morning();
        Assert.All(hub.All[0].Colours, c => Assert.Equal(0x0080FFu, c));
    }

    [Fact]
    public void A_colour_picked_at_night_shows_in_the_morning()
    {
        var hub = new Hub(Device("Keys", 1, 0, Direct) with { Colours = [0xAA] });
        var (s, lights) = New(hub);
        lights.Night();
        (s.FanLight, s.OtherChanged) = ("#0000FF", true);
        lights.Morning();
        Assert.Equal([0xFF0000u], hub.All[0].Colours);
        Assert.False(s.OtherChanged);
    }

    [Fact]
    public void Rainbow_uses_the_devices_own_or_spreads_the_colours_out()
    {
        var hub = new Hub(Device("Fan", 3, 0, Direct, Wave), Device("Strip", 3, 0, Direct));
        var (s, lights) = New(hub);
        s.FanLight = Light.Rainbow;
        lights.Repaint();
        Assert.Equal("Rainbow Wave", hub.Active(0).Name);
        Assert.Equal([0x0000FFu, 0x00FF00, 0xFF0000], hub.All[1].Colours); // red, green, blue
    }

    [Fact]
    public void Off_is_used_when_there_is_no_direct_control()
    {
        var hub = new Hub(Device("Case", 0, 1, Off, Breathing, Static));
        New(hub).Lights.Night();
        Assert.Equal("Off", hub.Active(0).Name);
    }

    [Fact]
    public void One_broken_device_is_named_and_the_rest_still_change()
    {
        var hub = new Hub(Device("Bad", 1, 0, Direct), Device("Good", 1, 0, Direct)) { Broken = "Bad" };
        var problem = Assert.Throws<InvalidOperationException>(() => New(hub).Lights.Night());
        Assert.Equal("Bad: no reply", problem.Message);
        Assert.Equal(["Good: Direct"], hub.Sent);
    }

    [Fact]
    public void Parts_the_app_does_itself_are_left_alone()
    {
        var hub = new Hub(Device("Board", 1, 0, Direct), Device("Board", 1, 0, Direct), Device("Keys", 1, 0, Direct));
        var (_, lights) = New(hub, d => d.Name == "Board");
        Assert.Equal("1 device", lights.Night());
        Assert.Equal(["Keys: Direct"], hub.Sent);
    }

    [Fact]
    public void Late_arrivals_join_once_and_a_restart_starts_over()
    {
        var hub = new Hub(Device("Keys", 1, 0, Direct));
        var (s, lights) = New(hub);
        s.Night = true;
        lights.Night();
        hub.All.Add(Device("Mouse", 1, 0, Direct) with { Index = 1, Colours = [5] });
        lights.KeepUp(false);
        lights.KeepUp(false);
        Assert.Equal(["Keys: Direct", "Mouse: Direct"], hub.Sent);
        lights.KeepUp(true);
        Assert.Equal(4, hub.Sent.Count);
        Assert.Equal([5u], s.OtherSaved["Mouse|s|usb"].Colours);
    }

    [Fact]
    public void A_new_install_paints_nothing_by_itself()
    {
        var hub = new Hub(Device("Keys", 1, 0, Direct));
        var (s, lights) = New(hub);
        s.LightsAreOurs = false;
        lights.KeepUp(true);
        Assert.Empty(hub.Sent);
        Assert.Equal(["Keys"], lights.Names);
    }

    [Fact]
    public void OpenRGB_is_told_to_skip_our_parts_but_keeps_its_own_choices()
    {
        var file = Path.Combine(Path.GetTempPath(), "goodnight-tests", Guid.NewGuid().ToString("N"), "OpenRGB.json");
        OpenRgbApp.LeaveAlone(file, ["Board"]);
        Assert.Contains("\"Board\": false", File.ReadAllText(file));
        File.WriteAllText(file, "{\"Theme\":\"dark\",\"Detectors\":{\"detectors\":{\"Board\":true}}}");
        OpenRgbApp.LeaveAlone(file, ["Board", "Fans"]);
        var now = File.ReadAllText(file);
        Assert.True(now.Contains("\"Board\": true") && now.Contains("\"Fans\": false") && now.Contains("dark"));
    }

    /// <summary>Against the real OpenRGB, set up with pretend devices only. Set GOODNIGHT_OPENRGB to its port.</summary>
    [Fact]
    public void Real_OpenRGB_takes_colour_dark_and_back()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("GOODNIGHT_OPENRGB"), out var port)) return;
        IReadOnlyList<RgbDevice> Look() { using var hub = new OpenRgb(port); return hub.Devices(); }
        Assert.All(Look(), d => Assert.StartsWith("Debug", d.Name)); // never real hardware
        Assert.NotEmpty(Look());
        foreach (var d in Look()) output.WriteLine($"{d.Name}, type {d.Type}, {d.Colours.Length} lights, {string.Join("/", d.Modes.Select(m => m.Name))}");
        var s = Settings.Load(Path.Combine(Path.GetTempPath(), "goodnight-tests", Guid.NewGuid().ToString("N") + ".json"));
        (s.FanLight, s.LightsAreOurs) = ("#FF8000", true);
        var lights = new OtherLights(s, () => new OpenRgb(port), _ => false);
        output.WriteLine(lights.Repaint());
        void Each(uint colour) => Assert.All(Look(), d => Assert.All(d.Colours, c => Assert.Equal(colour, c)));
        Each(0x0080FF);
        s.Night = true;
        output.WriteLine(lights.Night());
        Each(0);
        s.Night = false;
        output.WriteLine(lights.Morning());
        Each(0x0080FF);
        s.FanLight = Light.Rainbow;
        lights.Repaint();
        Assert.True(Look().Max(d => d.Colours.Distinct().Count()) > 5);
    }
}
