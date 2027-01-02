using System.IO;
using Goodnight.Core;
using Goodnight.Hardware;

public class CurveTests
{
    [Theory]
    [InlineData(25, 20)] [InlineData(34, 20)] [InlineData(38, 35)] [InlineData(42, 55)] [InlineData(49, 100)] [InlineData(65, 100)]
    public void Night(double t, int duty) => Assert.Equal(duty, Curves.Fan(t, CurveMode.Night));

    [Theory]
    [InlineData(25, 50)] [InlineData(35, 60)] [InlineData(40, 75)] [InlineData(44, 90)] [InlineData(48, 100)] [InlineData(60, 100)]
    public void Day(double t, int duty) => Assert.Equal(duty, Curves.Fan(t, CurveMode.Day));

    [Theory]
    [InlineData(25, 70)] [InlineData(34, 85)] [InlineData(38, 95)] [InlineData(42, 100)] [InlineData(60, 100)]
    public void Hot(double t, int duty) => Assert.Equal(duty, Curves.Fan(t, CurveMode.Hot));

    [Fact]
    public void Night_is_never_louder_than_day()
    {
        for (var t = 20.0; t < 60; t += 0.5) Assert.True(Curves.Fan(t, CurveMode.Night) <= Curves.Fan(t, CurveMode.Day), $"{t}");
        Assert.All(Curves.Pump(CurveMode.Night).Zip(Curves.Pump(CurveMode.Day)), p => Assert.True(p.First <= p.Second));
    }

    [Fact]
    public void Hot_is_never_quieter_than_day()
    {
        for (var t = 20.0; t < 48; t += 0.5) Assert.True(Curves.Fan(t, CurveMode.Hot) >= Curves.Fan(t, CurveMode.Day), $"{t}");
        Assert.True(Curves.Fan(38, CurveMode.Hot) > Curves.Fan(38, CurveMode.Day));
        Assert.All(Curves.Pump(CurveMode.Hot).Zip(Curves.Pump(CurveMode.Day)), p => Assert.True(p.First >= p.Second));
    }

    [Fact]
    public void Fans_creep_up_at_night_and_glide_down()
    {
        Assert.Equal(22, Curves.Step(20, 38, CurveMode.Night));
        Assert.Equal(60, Curves.Step(50, 35, CurveMode.Day)); // by day it just speeds up
        Assert.Equal(69, Curves.Step(70, 30, CurveMode.Day));
        Assert.Equal(95, Curves.Step(50, 38, CurveMode.Hot)); // a hot CPU jumps straight up too
        Assert.Equal(20, Curves.Step(0, 30, CurveMode.Night));   // Goodnight goes straight there
        Assert.Equal(100, Curves.Step(20, null, CurveMode.Night));
        Assert.Equal(100, Curves.Step(20, 50, CurveMode.Night));
        var duty = 70;
        for (var i = 0; i < 60; i++) duty = Curves.Step(duty, 30, CurveMode.Night);
        Assert.Equal(20, duty);
    }

    [Fact]
    public void Wobbling_by_half_a_degree_changes_nothing()
    {
        var duty = Curves.Fan(38, CurveMode.Night);
        for (var i = 0; i < 20; i++) Assert.Equal(duty, duty = Curves.Step(duty, i % 2 == 0 ? 37.5 : 38, CurveMode.Night));
    }

    [Theory]
    [InlineData(null)] [InlineData(double.NaN)] [InlineData(0.0)] [InlineData(-4.0)] [InlineData(255.5)]
    public void Bad_reading_means_full_speed(double? t)
    {
        Assert.Equal(100, Curves.Fan(t, CurveMode.Night));
        Assert.Equal(100, Curves.Fan(t, CurveMode.Day));
        Assert.Equal(100, Curves.Fan(t, CurveMode.Hot));
    }

    [Fact]
    public void Never_slows_as_it_warms()
    {
        var all = new[] { CurveMode.Night, CurveMode.Day, CurveMode.Hot };
        foreach (var mode in all)
        {
            var duties = Enumerable.Range(2, 190).Select(t => Curves.Fan(t / 2.0, mode)).ToList();
            Assert.Equal(duties.Order(), duties);
            Assert.True(duties[0] >= Curves.NightFloor);
        }
        foreach (var mode in all)
        {
            var pump = Curves.Pump(mode);
            Assert.Equal(40, pump.Length);
            Assert.True(pump[0] >= 45);
            Assert.Equal(100, pump[46 - 20]);
            Assert.Equal(100, pump[^1]);
            Assert.Equal(pump.Order(), pump);
            var fan = Curves.KrakenFan(mode);
            Assert.Equal(40, fan.Length);
            Assert.True(fan[0] >= (mode == CurveMode.Night ? Curves.KrakenNightFloor : Curves.NightFloor));
            Assert.Equal(100, fan[^1]);
            Assert.Equal(fan.Order(), fan);
        }
        Assert.All(Curves.KrakenFan(CurveMode.Night).Zip(Curves.KrakenFan(CurveMode.Day)), p => Assert.True(p.First <= p.Second));
        Assert.All(Curves.KrakenFan(CurveMode.Hot).Zip(Curves.KrakenFan(CurveMode.Day)), p => Assert.True(p.First >= p.Second));
    }
}

public class MessageTests
{
    [Fact]
    public void Fan_duty_goes_to_every_channel_and_stays_in_range()
    {
        Assert.Equal(new byte[] { 0x62, 0x01, 0x07, 40, 40, 40, 0 }, Messages.FanDuty(40)[..7]);
        Assert.Equal(new byte[] { 0x62, 0x01, 0x07, 100, 100, 100 }, Messages.FanDuty(250)[..6]);
    }

    [Fact]
    public void Pump_curve_and_screen()
    {
        var curve = Messages.PumpCurve(Curves.Pump(CurveMode.Day));
        Assert.Equal(new byte[] { 0x72, 0x01, 0, 0, 70 }, curve[..5]);
        Assert.Equal(100, curve[43]);
        Assert.Equal(0, curve[44]);
        Assert.Equal(new byte[] { 0x30, 0x02, 0x01, 0, 0, 0, 1, 3 }, Messages.ScreenBrightness(-5, 3)[..8]);
        var fanCurve = Messages.KrakenFanCurve(Curves.KrakenFan(CurveMode.Night));
        Assert.Equal(new byte[] { 0x72, 0x02, 0, 0, Curves.KrakenNightFloor }, fanCurve[..5]);
        Assert.Equal(100, fanCurve[43]);
        Assert.Equal(0, fanCurve[44]);
        Assert.Equal(new byte[] { 0x72, 0x02, 0, 0, 100 }, Messages.KrakenFanFlatOut[..5]);
        Assert.Equal(100, Messages.KrakenFanFlatOut[43]);
    }

    [Fact]
    public void Lights_are_sent_green_red_blue()
    {
        var m = Messages.FanLight(1, 10, 20, 30);
        Assert.Equal(new byte[] { 0x22, 0x10, 0x02, 0, 20, 10, 30, 20, 10, 30 }, m[0][..10]);
        Assert.Equal(new byte[] { 0x22, 0xA0, 0x02, 0, 1, 0, 0, 0x28, 0, 0, 0x80, 0, 0x32, 0, 0, 1 }, m[1][..16]);
        Assert.All(m, x => Assert.Equal(64, x.Length));
    }

    [Fact]
    public void Reads_what_the_devices_report()
    {
        var k = new byte[64];
        (k[15], k[16], k[17], k[18], k[19]) = (38, 8, 0x0E, 0x0B, 100);
        (k[23], k[24], k[25]) = (0x5E, 0x03, 50);
        Assert.Equal((38.8, 2830, 100), Messages.ReadKraken(k));
        Assert.Equal((862, 50), Messages.ReadKrakenFan(k));
        var f = new byte[64];
        (f[24], f[25], f[40], f[41], f[42]) = (0xD0, 0x04, 57, 56, 55);
        Assert.Equal((1232, 57), Messages.ReadFan(f));
        Assert.Equal((57, 56, 55), Messages.ReadFanDuties(f));
    }
}

public class NightTests
{
    private sealed class World(params string[] broken) : IWorld
    {
        public readonly List<string> Log = [];
        private string Do(string what)
        {
            Log.Add(what);
            return broken.Contains(what) ? throw new InvalidOperationException("no reply") : "ok";
        }
        public string CloseCam() => Do("cam");
        public string Sound(bool on) => Do("sound " + on);
        public string PumpScreen(bool on) => Do("screen " + on);
        public string FanLights(bool on) => Do("lights " + on);
        public string BoardLights(bool on) => Do("board " + on);
        public string RamLights(bool on) => Do("ram " + on);
        public string GraphicsLights(bool on) => Do("graphics " + on);
        public string MouseLights(bool on) => Do("mouse " + on);
        public string KeyboardLights(bool on) => Do("keyboard " + on);
        public string OtherLights(bool on) => Do("others " + on);
        public string Limits(bool on) => Do("limits " + on);
        public string Fans(bool night) => Do("fans " + night);
        public string Shortcut(bool on) => Do("shortcut " + on);
        public string Monitors(bool on) => Do("monitors " + on);
        public string NightApps(bool on) => Do("apps " + on);
        public string VrApps(bool on) => Do("vr apps " + on);
        public IReadOnlyList<string> OpenGames() => ["Wow"];
        public bool UnityOpen { get; init; }
    }

    private static readonly Action<string> Quiet = _ => { };

    [Fact]
    public void CAM_closes_first_and_screens_go_last()
    {
        var w = new World();
        var shown = "";
        Night.Begin(w, t => { shown = t; return true; }, Quiet);
        Assert.Equal("cam", w.Log[0]);
        Assert.Equal("apps False", w.Log[1]);
        Assert.Equal("monitors False", w.Log[^1]);
        Assert.Contains("All good", shown);
        Assert.Contains("Wow", shown);
    }

    [Fact]
    public void One_failure_is_named_and_the_rest_still_run()
    {
        var w = new World("lights False");
        var r = Night.Begin(w, _ => true, Quiet);
        Assert.Equal("Fan lights: no reply", Night.Summary(r));
        Assert.Equal("monitors False", w.Log[^1]);
    }

    [Theory]
    [InlineData("fans True", "fans aren't")] [InlineData("shortcut True", "shortcut isn't")]
    public void Screens_stay_on_when_it_would_not_be_safe(string broken, string why)
    {
        var w = new World(broken);
        var told = "";
        Night.Begin(w, _ => throw new Exception("must not ask"), t => told = t);
        Assert.DoesNotContain("monitors False", w.Log);
        Assert.Contains(why, told);
    }

    [Fact]
    public void Keep_screens_on_is_respected()
    {
        var w = new World();
        Night.Begin(w, _ => false, Quiet);
        Assert.DoesNotContain("monitors False", w.Log);
    }

    [Fact]
    public void Morning_wakes_screens_first_and_carries_on_after_a_failure()
    {
        var w = new World("monitors True");
        var r = Night.End(w);
        Assert.Equal(["monitors True", "apps True", "sound True", "fans False", "screen True", "lights True", "board True", "ram True", "graphics True", "mouse True", "keyboard True", "others True", "limits False", "shortcut False"], w.Log);
        Assert.Single(r, x => !x.Ok);
    }

    [Fact]
    public void VR_mode_only_touches_apps_and_mentions_Unity()
    {
        var (w, told) = (new World { UnityOpen = true }, "");
        Night.EnterVr(w, t => told = t);
        Assert.Equal(["cam", "vr apps False"], w.Log); // no sound, screens, lights, fans or limits
        Assert.StartsWith("ok.", told);
        Assert.Contains("Unity is still open", told);
        w.Log.Clear();
        Night.LeaveVr(w);
        Assert.Equal(["vr apps True"], w.Log);
    }

    [Fact]
    public void VR_mode_names_what_would_not_close()
    {
        var told = "";
        Night.EnterVr(new World("vr apps False"), t => told = t);
        Assert.Equal("Apps: no reply", told);
    }
}

public class SettingsTests
{
    [Fact]
    public void Survive_a_restart_and_a_damaged_file()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");
        var s = Settings.Load(path);
        Assert.False(s.Night);
        Assert.False(s.CloseAppsAtNight); // the night apps stay open until someone switches it on
        Assert.False(s.HeatPopups); // nothing pops up about heat until someone switches it on
        Assert.False(s.Vr);
        Assert.Empty(s.NightAppsSaved);
        s.Vr = true;
        (s.Night, s.FanLight, s.CloseAppsAtNight, s.HeatPopups) = (true, "#FF0000", true, true);
        s.Save();
        var back = Settings.Load(path);
        Assert.True(back.Night);
        Assert.True(back.Vr);
        Assert.True(back.CloseAppsAtNight);
        Assert.True(back.HeatPopups);
        File.WriteAllText(path, "{broken");
        Assert.Equal(Light.Rainbow, Settings.Load(path).FanLight);
        Assert.False(Settings.Load(path).CloseAppsAtNight); // a damaged file falls back to the safe default
        Assert.False(Settings.Load(path).HeatPopups);
        File.WriteAllText(path, "{\"ScreenBrightness\": 900}");
        Assert.Equal(100, Settings.Load(path).ScreenBrightness);
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }

    [Fact]
    public void Older_settings_and_saved_device_lights_are_kept()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{\"BoardIsOurs\": true, \"NightGpuWatts\": 200, \"FanLight\": \"#0000FF\"}");
        var s = Settings.Load(path);
        Assert.Equal((true, 200, "#0000FF"), (s.LightsAreOurs, s.NightGpuWatts, s.FanLight));
        var mode = new RgbMode("Breathing", 4, 0x41, 1, 9, 0, 0, 1, 1, 5, 0, 0, RgbMode.OwnColours, [0x0000FF]);
        s.OtherSaved["Keyboard|1|usb"] = new(mode, [1, 2, 3]);
        s.Save();
        var back = Settings.Load(path).OtherSaved["Keyboard|1|usb"];
        Assert.Equal([1u, 2, 3], back.Colours);
        Assert.Equal(mode.Colours, back.Mode.Colours);
        Assert.Equal(mode, back.Mode with { Colours = mode.Colours });
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }
}

public class AppsTests
{
    [Theory]
    [InlineData("wallpaper64", @"C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\wallpaper64.exe", "Wallpaper Engine")]
    [InlineData("Wallpaper32", null, "Wallpaper Engine")]
    [InlineData("helper", @"D:\Games\wallpaper_engine\helper.exe", "Wallpaper Engine")] // counted by folder even when the name differs
    [InlineData("Discord", null, "Discord")]
    [InlineData("steam", @"C:\Program Files (x86)\Steam\steam.exe", "Steam")]
    [InlineData("steamwebhelper", @"C:\Program Files (x86)\Steam\steamwebhelper.exe", null)]
    [InlineData("chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", null)]
    [InlineData("Wow", @"C:\Program Files (x86)\World of Warcraft\_forever_\Wow.exe", null)]
    public void Night_apps_are_recognised(string process, string? path, string? wanted) =>
        Assert.Equal(wanted, Apps.AppName(AppGroup.Night, process, path));

    [Theory]
    [InlineData("wallpaper32", @"C:\Steam\steamapps\common\wallpaper_engine\wallpaper32.exe", "Wallpaper Engine")]
    [InlineData("MedalEncoder", @"C:\Users\me\AppData\Local\Medal\recorder-2651\MedalEncoder.exe", "Medal")]
    [InlineData("Spotify", @"C:\Users\me\AppData\Roaming\Spotify\Spotify.exe", null)] // music while in VR
    [InlineData("strata-desktop", @"C:\Users\me\AppData\Local\Programs\Strata\strata-desktop.exe", "Strata")]
    [InlineData("python", @"C:\Users\me\AppData\Local\Programs\Strata\control\python\python.exe", "Strata")]
    [InlineData("strata", @"C:\Users\me\AppData\Local\Strata\components\engine\strata.exe", "Strata")]
    [InlineData("ChatGPT", @"C:\Program Files\WindowsApps\OpenAI.Codex_26.1_x64__abc\app\ChatGPT.exe", "ChatGPT")]
    [InlineData("codex", @"C:\Users\me\AppData\Local\Programs\OpenAI\Codex\bin\codex.exe", "ChatGPT")]
    [InlineData("claude", @"C:\Program Files\WindowsApps\Claude_20.1_x64__abc\app\Claude.exe", "Claude")]
    [InlineData("claude", @"C:\Users\me\.local\bin\claude.exe", "Claude")]
    [InlineData("T3 Code (Beta)", @"C:\Users\me\AppData\Local\Programs\t3code\T3 Code (Beta).exe", "T3 Code")]
    // VR needs these, or someone may have unsaved work in them
    [InlineData("steam", @"C:\Program Files (x86)\Steam\steam.exe", null)]
    [InlineData("vrserver", @"C:\Steam\steamapps\common\SteamVR\bin\win64\vrserver.exe", null)]
    [InlineData("VRChat", @"C:\Steam\steamapps\common\VRChat\VRChat.exe", null)]
    [InlineData("VirtualDesktop.Streamer", @"C:\Program Files\Virtual Desktop Streamer\VirtualDesktop.Streamer.exe", null)]
    [InlineData("Discord", @"C:\Users\me\AppData\Local\Discord\Discord.exe", null)]
    [InlineData("VRCX", @"C:\Program Files\VRCX\VRCX.exe", null)]
    [InlineData("Unity", @"C:\Program Files\Unity\Hub\Editor\2022.3.22f1\Editor\Unity.exe", null)]
    [InlineData("python", @"C:\Python313\python.exe", null)]
    [InlineData("node", @"C:\Program Files\nodejs\node.exe", null)]
    [InlineData("GoodnightPC", @"C:\Users\me\AppData\Local\Programs\GoodnightPC\GoodnightPC.exe", null)]
    [InlineData("Widget", @"C:\Users\me\Desktop\Claude\Widget\Widget.exe", null)] // a folder that only shares a name
    public void VR_apps_are_recognised(string process, string path, string? wanted) =>
        Assert.Equal(wanted, Apps.AppName(AppGroup.Vr, process, path));

    [Fact]
    public void Medal_closes_at_night_but_the_AI_apps_keep_working()
    {
        Assert.Equal("Medal", Apps.AppName(AppGroup.Night, "Medal", null));
        foreach (var ai in new[] { "claude", "codex", "ChatGPT", "T3 Code", "strata-desktop" }) Assert.Null(Apps.AppName(AppGroup.Night, ai, null));
    }

    [Fact]
    public void Store_apps_are_saved_by_ID_and_command_line_copies_are_not_saved()
    {
        var all = Apps.ToReopen(new Dictionary<string, string[]>(),
        [
            ("Claude", @"C:\Program Files\WindowsApps\Claude_20.1_x64__abc\app\Claude.exe", "Claude_abc!Claude"),
            ("Claude", @"C:\Users\me\.local\bin\claude.exe", null),
            ("ChatGPT", @"C:\Users\me\AppData\Local\Programs\OpenAI\Codex\bin\codex.exe", null),
            ("Strata", @"C:\Users\me\AppData\Local\Strata\components\engine\strata.exe", null),
        ]);
        Assert.Equal(["Claude"], all.Keys);
        Assert.Equal([@"shell:AppsFolder\Claude_abc!Claude"], all["Claude"]);
    }

    [Fact]
    public void Only_the_apps_themselves_are_saved_and_earlier_ones_are_kept()
    {
        var saved = new Dictionary<string, string[]> { ["Steam"] = [@"C:\Steam\steam.exe"] };
        var all = Apps.ToReopen(saved,
        [
            ("Wallpaper Engine", @"C:\wallpaper_engine\wallpaper64.exe", null), ("Wallpaper Engine", @"C:\wallpaper_engine\bin\webwallpaper32.exe", null),
            ("Discord", @"C:\Discord\Discord.exe", null), ("Discord", @"C:\Discord\Discord.exe", null),
        ]);
        Assert.Equal([@"C:\wallpaper_engine\wallpaper64.exe"], all["Wallpaper Engine"]);
        Assert.Equal([@"C:\Discord\Discord.exe"], all["Discord"]);
        Assert.Equal([@"C:\Steam\steam.exe"], all["Steam"]); // Goodnight twice must not forget
    }

    [Fact]
    public void An_app_that_will_not_open_is_a_named_failure_and_is_tried_again()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "settings.json");
        try
        {
            var s = Settings.Load(path);
            s.NightAppsSaved = new() { ["Discord"] = ["d"], ["Steam"] = ["s"], ["Wallpaper Engine"] = ["gone"] };
            var opened = new List<string>();
            var e = Assert.Throws<InvalidOperationException>(() => Apps.ReopenApps(s, p => p != "gone",
                p => { if (p == "s") throw new System.ComponentModel.Win32Exception(5); opened.Add(p); }));
            Assert.Contains("Steam, Wallpaper Engine", e.Message);
            Assert.Equal(["d"], opened);
            Assert.Equal(["Steam"], Settings.Load(path).NightAppsSaved.Keys); // one that was removed isn't asked for every morning
            Assert.Equal("Opened Steam", Apps.ReopenApps(s, _ => true, _ => { }));
            Assert.Equal("Nothing to open", Apps.ReopenApps(s, _ => true, _ => { }));
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public void Finds_games_but_not_tools_or_helpers() => Assert.Equal(["Wow", "portal2"], Apps.GamesIn(
    [
        @"C:\Program Files (x86)\World of Warcraft\_forever_\Wow.exe",
        @"C:\Program Files (x86)\World of Warcraft\_forever_\Utils\WowVoiceProxy.exe",
        @"C:\Program Files (x86)\Steam\steamapps\common\Portal 2\portal2.exe",
        @"C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\wallpaper32.exe",
        @"C:\Program Files\Unity\Hub\Editor\2022.3.22f1\Editor\Unity.exe", null,
    ]).OrderBy(x => x == "portal2"));
}
