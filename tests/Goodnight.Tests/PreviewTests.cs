using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Goodnight;
using Goodnight.Core;

/// <summary>Draws the window off-screen. Set GOODNIGHT_PREVIEW to a folder to keep the pictures.</summary>
public class PreviewTests
{
    private sealed class Host : IHost
    {
        public Settings Settings { get; } = new() { FanLight = "#0000FF", LightsAreOurs = true };
        public Reading Now { get; set; } = new(true, 38.9, 1232, 58, 2540, 58, null, 63.5);
        public bool StartsWithWindows { get; set; } = true;
        public IReadOnlyList<StepResult> BeginNight(Func<string, bool> a, Action<string> b) => [];
        public IReadOnlyList<StepResult> EndNight() => [];
        public void TakeOverFromCam() { }
        public void LightsChanged() { }
        public void ScreenChanged() { }
        public bool CanLimit { get; init; } = true;
        public void LimitsChanged() { }
        public bool HasCam { get; init; } = true;
        public OtherState Other { get; init; } = new(false, false, "");
        public string? UseOther(bool on) => null;
        public void InstallOther() { }
    }

    [Fact]
    public void Window_draws_in_every_state()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Draw("day", new Host());
                var night = new Host { Now = new(true, 36.4, 1129, 50, 2540, 51, null, 55.2) };
                night.Settings.Night = true;
                Draw("night", night);
                Draw("alert", new Host { Now = new(true, 41, 1232, 100, 200, 51, null, 88, "The pump has almost stopped. Save your work and shut the PC down.") });
                DrawPanel("panel-day", new Host());
                DrawPanel("panel-night", night);
                for (var turn = 0; turn < 2; turn++) Save($"pump-{turn}", PumpPicture.Draw(64, 58, 41, turn));
                Assert.Equal(320 * 320 * 4, PumpPicture.ToBytes(PumpPicture.Draw(null, null, null, 3)).Length);
                foreach (var size in new[] { 16, 24, 64 })
                {
                    Save($"icon-day-{size}", ClockIcon.Draw(false, false, size));
                    Save($"icon-night-{size}", ClockIcon.Draw(true, false, size));
                    Save($"icon-alert-{size}", ClockIcon.Draw(false, true, size));
                }
                var plain = new Reading(false, null, 0, 0, 0, 52, null, 61, HasCooler: false);
                var others = new OtherState(true, true, "6 found", "Keyboard");
                Draw("no-cooler", new Host { Now = plain, HasCam = false, Other = others }, 752);
                Draw("nothing-known", new Host { Now = plain with { Gpu = null, Cpu = null }, HasCam = false, CanLimit = false }, 752);
                DrawPanel("panel-no-cooler", new Host { Now = plain, HasCam = false });
                Draw("cam", new Host { Now = Reading.Starting with { Gpu = 57, Problem = "NZXT CAM is open and has the cooler" }, StartsWithWindows = false });
            }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    private static void Draw(string name, Host host, double height = 788)
    {
        var window = new MainWindow(host);
        Assert.Equal(height, window.Height);
        Draw(name, window, new Size(440, height));
    }

    private static void DrawPanel(string name, Host host) => Draw(name, new QuickPanel(host, () => { }, () => { }, () => { }), new Size(328, 352));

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
