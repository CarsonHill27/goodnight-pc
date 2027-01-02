using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Goodnight;
using Goodnight.Core;

/// <summary>Draws the window off-screen. Set GOODNIGHT_PREVIEW to a folder to keep the pictures.</summary>
public class PreviewTests
{
    private static readonly Reading Calm = new(true, 38.9, 1232, 58, 2540, 58, null, 63.5);

    private sealed class Host : IHost
    {
        public Settings Settings { get; } = new() { FanLight = "#0000FF", LightsAreOurs = true };
        public Reading Now { get; set; } = Calm;
        public bool StartsWithWindows { get; set; } = true;
        public IReadOnlyList<StepResult> BeginNight(Func<string, bool> a, Action<string> b) => [];
        public IReadOnlyList<StepResult> EndNight() => [];
        public IReadOnlyList<StepResult> EnterVr(Action<string> a) => [];
        public IReadOnlyList<StepResult> LeaveVr() => [];
        public void TakeOverFromCam() { }
        public void LightsChanged() { }
        public void ScreenChanged() { }
        public void ThemeChanged() { }
        public bool CanLimit { get; init; } = true;
        public void LimitsChanged() { }
        public bool HasCam { get; init; } = true;
        public OtherState Other { get; init; } = new(false, false, "");
        public string? UseOther(bool on) => null;
        public void InstallOther() { }
    }

    [Fact]
    public void VR_mode_never_takes_the_cooler_from_CAM_unasked()
    {
        Assert.True(MainWindow.OffersVr(Calm, false));
        Assert.False(MainWindow.OffersVr(Calm, true));
        Assert.False(MainWindow.OffersVr(Reading.Starting, false)); // CAM may still turn out to have it
        Assert.False(MainWindow.OffersVr(Reading.Starting with { Problem = "NZXT CAM is open and has the cooler" }, false));
        Assert.True(MainWindow.OffersVr(Reading.Starting with { Problem = "the cooler stopped answering" }, false));
        Assert.True(MainWindow.OffersVr(Reading.Starting with { HasCooler = false, Problem = null }, false)); // no cooler to take
    }

    [Fact]
    public void Window_draws_in_every_state()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var day = new Host { Now = Calm with { Usage = new(24, 18, 44, 12, 14.1, 32.0, 1.4, 12.0) } };
                day.Settings.DarkMode = false;
                Draw("day", day);
                var dark = new Host { Now = Calm with { Usage = new(48, 96, 72, 88, 23.0, 32.0, 10.6, 12.0) } };
                dark.Settings.DarkMode = true;
                Draw("dark", dark);
                var night = new Host { Now = Calm with { Coolant = 36.4, FanRpm = 1129, FanDuty = 50, Gpu = 51, Cpu = 55.2, Usage = new(16, 62, 68, 84, 21.8, 32.0, 10.1, 12.0) } };
                night.Settings.Night = true;
                Draw("night", night, 954); // no VR button at night
                var alert = new Host { Now = Calm with { Coolant = 41, FanDuty = 100, PumpRpm = 200, Gpu = 51, Cpu = 88, Alert = "The pump has almost stopped. Save your work and shut the PC down.", Usage = new(82, 35, 61, 28, 19.5, 32.0, 3.4, 12.0) } };
                alert.Settings.DarkMode = false;
                Draw("alert", alert);
                var heat = new Host { Now = Calm with { Cpu = 91, Heat = "CPU 91°", Usage = new(88, 74, 61, 92, 19.5, 32.0, 11.2, 12.0) } };
                heat.Settings.DarkMode = false;
                Draw("heat", heat);
                var vr = new Host { Now = Calm with { Usage = new(12, 8, 30, 10, 9.6, 32.0, 1.2, 12.0) } };
                vr.Settings.DarkMode = vr.Settings.Vr = true;
                Draw("vr", vr);
                DrawPanel("panel-vr", vr);
                DrawPanel("panel-day", day);
                DrawPanel("panel-dark", dark);
                DrawPanel("panel-night", night);
                for (var turn = 0; turn < 2; turn++) Save($"pump-{turn}", PumpPicture.Draw(64, 58, 41, turn));
                Assert.Equal(320 * 320 * 4, PumpPicture.ToBytes(PumpPicture.Draw(null, null, null, 3)).Length);
                foreach (var size in new[] { 16, 24, 64 })
                {
                    Save($"icon-day-{size}", ClockIcon.Draw(false, false, false, size));
                    Save($"icon-night-{size}", ClockIcon.Draw(true, false, false, size));
                    Save($"icon-heat-{size}", ClockIcon.Draw(false, false, true, size));
                    Save($"icon-alert-{size}", ClockIcon.Draw(false, true, false, size));
                }
                var plain = new Reading(false, null, 0, 0, 0, 52, null, 61, HasCooler: false) with { Usage = new(37, 84, 58, 76, 18.6, 32.0, 9.1, 12.0) };
                var others = new OtherState(true, true, "6 found", "Keyboard");
                var noCooler = new Host { Now = plain, HasCam = false, Other = others };
                noCooler.Settings.DarkMode = true;
                Draw("no-cooler", noCooler, 968);
                var nothing = new Host { Now = plain with { Gpu = null, Cpu = null, Usage = SystemUsage.Empty }, HasCam = false, CanLimit = false };
                nothing.Settings.DarkMode = false;
                Draw("nothing-known", nothing, 968);
                DrawPanel("panel-no-cooler", noCooler);
                var cam = new Host { Now = Reading.Starting with { Gpu = 57, Problem = "NZXT CAM is open and has the cooler", Usage = new(12, 5, 34, 8, 10.9, 32.0, 1.0, 12.0) }, StartsWithWindows = false };
                cam.Settings.DarkMode = false;
                Draw("cam", cam, 954);
            }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    private static void Draw(string name, Host host, double height = 1004)
    {
        var window = new MainWindow(host);
        Assert.Equal(height, window.Height);
        Draw(name, window, new Size(440, height));
    }

    /// <summary>The panel sizes itself to its content, so measure it the same way instead of guessing a height.</summary>
    private static void DrawPanel(string name, Host host)
    {
        var panel = new QuickPanel(host, () => { }, () => { }, () => { }, () => { });
        var content = (FrameworkElement)panel.Content;
        content.Measure(new Size(344, double.PositiveInfinity));
        Draw(name, panel, new Size(344, content.DesiredSize.Height));
    }

    private static void Draw(string name, Window window, Size size)
    {
        var content = (FrameworkElement)window.Content;
        content.Measure(size);
        content.Arrange(new Rect(size));
        content.UpdateLayout();
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var picture = new RenderTargetBitmap((int)size.Width * 2, (int)size.Height * 2, 192, 192, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var d = back.RenderOpen()) d.DrawRectangle(window.Background, null, new Rect(size));
        picture.Render(back);
        picture.Render(content);
        Save(name, picture);
    }

    private static void Save(string name, BitmapSource picture)
    {
        if (Environment.GetEnvironmentVariable("GOODNIGHT_PREVIEW") is not { } folder) return;
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
