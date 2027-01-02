using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Goodnight.Core;

namespace Goodnight;

/// <summary>Lights that go through OpenRGB, for the window to show.</summary>
public sealed record OtherState(bool Here, bool On, string Text, string? Tip = null);

/// <summary>What the window needs from the rest of the app, so it can be drawn with made-up values too.</summary>
public interface IHost
{
    Settings Settings { get; }
    Reading Now { get; }
    bool StartsWithWindows { get; set; }
    IReadOnlyList<StepResult> BeginNight(Func<string, bool> mayDarken, Action<string> tell);
    IReadOnlyList<StepResult> EndNight();
    IReadOnlyList<StepResult> EnterVr(Action<string> tell);
    IReadOnlyList<StepResult> LeaveVr();
    void TakeOverFromCam();
    void LightsChanged();
    void ScreenChanged();
    void ThemeChanged();
    bool CanLimit { get; }
    void LimitsChanged();
    bool HasCam { get; }
    OtherState Other { get; }
    /// <returns>Something worth knowing, or null.</returns>
    string? UseOther(bool on);
    void InstallOther();
}

public partial class MainWindow : Window
{
    private const int CountdownSeconds = 10;
    private const double FullHeight = 1004, RowHeight = 36, VrHeight = 50;

    private readonly IHost _host;
    private readonly DispatcherTimer _countdown = new() { Interval = TimeSpan.FromSeconds(1) };
    private TaskCompletionSource<bool>? _darken;
    private bool _busy, _night, _camHasCooler, _dark;
    private bool? _toVr; // where a VR change is heading, while it runs
    private int _left;
    private double _scale = 1;
    private string? _result;

    public MainWindow(IHost host)
    {
        _host = host;
        InitializeComponent();
        var random = new Random(7);
        for (var i = 0; i < 34; i++)
        {
            var size = random.NextDouble() * 1.8 + 0.8;
            var star = new Ellipse { Width = size, Height = size, Fill = Brushes.White, Opacity = random.NextDouble() * 0.6 + 0.25 };
            Canvas.SetLeft(star, random.NextDouble() * 440);
            Canvas.SetTop(star, random.NextDouble() * 215);
            Stars.Children.Add(star);
        }
        Look.FillSwatches(Swatches, host.Settings, PickLight);
        ScreenSwitch.IsChecked = host.Settings.ScreenBrightness > 0;
        StartSwitch.IsChecked = host.StartsWithWindows;
        LimitSwitch.IsChecked = host.Settings.NightLimits;
        AppSwitch.IsChecked = host.Settings.CloseAppsAtNight;
        HeatSwitch.IsChecked = host.Settings.HeatPopups;
        GaugeTrack.Data = Arc(1);
        _countdown.Tick += (_, _) => { if (--_left <= 0) EndCountdown(true); else Refresh(); };
        _night = host.Settings.Night;
        _dark = Look.IsDark(host.Settings);
        Paint(false);
        Refresh();
        SourceInitialized += (_, _) =>
        {
            var round = 2;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, ref round, 4);
        };
    }

    // ---- What it shows

    public void Refresh()
    {
        var now = _host.Now;
        var dark = Look.IsDark(_host.Settings);
        if (dark != _dark) { _dark = dark; Paint(false); }
        DarkSwitch.IsChecked = _dark;
        FollowButton.Visibility = _host.Settings.DarkMode == null ? Visibility.Collapsed : Visibility.Visible;
        _camHasCooler = !now.Connected && now.Problem?.Contains("CAM") == true;
        var dial = Look.Dial(now);
        (Coolant.Text, CoolantLabel.Text) = (dial.Number, dial.Label);
        Gauge.Data = Arc(dial.Share);
        GaugeTrack.Visibility = dial.Label.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        FanColumn.Visibility = PumpColumn.Visibility = PumpRow.Visibility = now.HasCooler ? Visibility.Visible : Visibility.Collapsed;
        var offersVr = OffersVr(now, _night);
        VrButton.Visibility = offersVr ? Visibility.Visible : Visibility.Collapsed;
        VrButton.Content = _toVr ?? _host.Settings.Vr ? "Leave VR mode" : "VR mode";
        VrButton.IsEnabled = !_busy;
        VrButton.Opacity = _busy ? 0.45 : 1;
        var height = Math.Round((TallestHeight - (offersVr ? 0 : VrHeight)) * _scale);
        if (Height != height) Height = height;
        StartText.Text = now.HasCooler && _host.HasCam ? "Start with Windows instead of CAM" : "Start with Windows";
        var other = _host.Other;
        OtherGet.Visibility = other.Here ? Visibility.Collapsed : Visibility.Visible;
        OtherSwitch.Visibility = other.Here ? Visibility.Visible : Visibility.Collapsed;
        if (!_changingOther) OtherSwitch.IsChecked = other.On;
        OtherSwitch.IsEnabled = OtherGet.IsEnabled = !_changingOther;
        (OtherText.Text, OtherText.ToolTip) = (other.Here ? other.Text : "", other.Tip);
        CpuTemp.Text = now.Cpu is { } cpu ? $"{cpu:0}\u00B0" : "\u2013";
        GpuTemp.Text = now.Gpu is { } g ? $"{g}\u00B0" : "\u2013";
        Fans.Text = now.Connected ? $"{now.FanRpm:N0}" : "\u2013";
        Fans.ToolTip = $"{now.FanDuty}%";
        Pump.Text = now.Connected ? $"{now.PumpRpm:N0}" : "\u2013";
        var u = now.Usage;
        CpuLoad.Text = Usage.FormatPercent(u?.CpuLoad);
        CpuBar.Value = u?.CpuLoad ?? 0;
        CpuBar.Foreground = Look.BarBrush(Resources, u?.CpuLoad);
        GpuLoad.Text = Usage.FormatPercent(u?.GpuLoad);
        GpuBar.Value = u?.GpuLoad ?? 0;
        GpuBar.Foreground = Look.BarBrush(Resources, u?.GpuLoad);
        RamLoad.Text = Usage.FormatPercent(u?.RamLoad);
        RamBar.Value = u?.RamLoad ?? 0;
        RamBar.Foreground = Look.BarBrush(Resources, u?.RamLoad);
        VramLoad.Text = Usage.FormatPercent(u?.VramLoad);
        VramBar.Value = u?.VramLoad ?? 0;
        VramBar.Foreground = Look.BarBrush(Resources, u?.VramLoad);
        RamColumn.ToolTip = Usage.FormatMemoryTooltip("Memory", u?.RamUsedGb, u?.RamTotalGb);
        VramColumn.ToolTip = Usage.FormatMemoryTooltip("Video memory", u?.VramUsedGb, u?.VramTotalGb);
        LimitSwitch.IsEnabled = _host.CanLimit;
        LimitSwitch.ToolTip = _host.CanLimit ? null : "This needs the helper, which setup can add";
        LimitSwitch.Opacity = _host.CanLimit ? 1 : 0.4;
        Look.MarkSwatches(Swatches, _host.Settings);

        if (_darken != null)
        {
            Heading.Text = $"Screens go dark in {_left}";
            Note.Text = _result;
            MainButton.Content = "Keep screens on";
        }
        else if (_busy)
        {
            Heading.Text = _night ? "Getting ready for the night" : _toVr == true ? "Getting ready for VR" : "Bringing everything back";
            Note.Text = _toVr != null ? "This can take up to 20 seconds." : "This takes a few seconds.";
        }
        else if (_camHasCooler)
        {
            Heading.Text = "NZXT CAM has the cooler";
            Note.Text = "Only one app can control it at a time. Taking over closes CAM and keeps your current fan speeds.";
            MainButton.Content = "Take over from CAM";
        }
        else
        {
            Heading.Text = now.Trouble != null ? "Check the cooler" : now.Heat != null ? "Running hot" : _night ? "Night settings are on" : _host.Settings.Vr ? "VR mode is on" : "Ready when you are";
            var quieting = now.HasCooler ? "Goodnight quiets the fans, mutes the sound and turns off the lights and screens." : "Goodnight mutes the sound and turns off the lights and screens.";
            var keeps = _host.Settings.CloseAppsAtNight ? "Discord, Steam, Medal and Wallpaper Engine close, and open again in the morning." : "Everything you have open keeps running.";
            Note.Text = now.Trouble ?? _result ?? now.Heat ?? (_night ? "Press Ctrl+Alt+M to bring everything back." : _host.Settings.Vr ? "Wallpaper Engine, Medal and the AI apps open again when you leave." : quieting + " " + keeps);
            MainButton.Content = _night ? "Good morning" : "Goodnight";
        }
        MainButton.IsEnabled = !_busy || _darken != null;
    }

    /// <summary>Not at night, and not while NZXT CAM has the cooler or that isn't known yet, because VR mode would take it without asking.</summary>
    public static bool OffersVr(Reading now, bool night) => !night && now != Reading.Starting && (now.Connected || now.Problem?.Contains("CAM") != true);

    /// <summary>How tall it gets before any shrinking, with every button that can appear.</summary>
    public double TallestHeight => _host.Now.HasCooler ? FullHeight : FullHeight - RowHeight;

    /// <summary>On a small screen the whole window shrinks, so its last rows stay in reach.</summary>
    public void FitInto(double height)
    {
        _scale = Math.Min(1, height / FullHeight);
        Root.LayoutTransform = new ScaleTransform(_scale, _scale);
        Width = Math.Round(440 * _scale);
        Refresh();
    }

    private void Paint(bool animate)
    {
        var n = _night;
        var palette = Look.Palette(n, _dark);
        Look.Paint(Resources, n, _dark);
        var time = TimeSpan.FromMilliseconds(animate && SystemParameters.ClientAreaAnimation ? 1100 : 0);
        void To(DependencyObject target, DependencyProperty property, object value, AnimationTimeline change)
        {
            var from = target.GetValue(property);
            ((IAnimatable)target).BeginAnimation(property, null);
            target.SetValue(property, value);
            if (time == TimeSpan.Zero) return;
            change.FillBehavior = FillBehavior.Stop; // the real value is already set underneath
            if (change is ColorAnimation colour) colour.From = (Color)from;
            if (change is DoubleAnimation number) number.From = (double)from;
            ((IAnimatable)target).BeginAnimation(property, change);
        }
        void Fade(DependencyObject target, DependencyProperty property, string hex) => To(target, property, Look.C(hex), new ColorAnimation(Look.C(hex), time));
        Fade(SkyTop, GradientStop.ColorProperty, palette.SkyTop);
        Fade(SkyLow, GradientStop.ColorProperty, palette.SkyLow);
        Fade(FarHill, SolidColorBrush.ColorProperty, palette.FarHill);
        Fade(DiscFill, SolidColorBrush.ColorProperty, palette.DiscFill);
        To(Stars, OpacityProperty, palette.StarOpacity, new DoubleAnimation(palette.StarOpacity, time));
        if (time > TimeSpan.Zero)
        {
            // The sun sets behind the hills and comes back as the moon, or the other way round.
            var move = new DoubleAnimationUsingKeyFrames { Duration = time };
            move.KeyFrames.Add(new EasingDoubleKeyFrame(250, KeyTime.FromPercent(0.45), new CubicEase { EasingMode = EasingMode.EaseIn }));
            move.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1), new CubicEase { EasingMode = EasingMode.EaseOut }));
            DiscMove.BeginAnimation(TranslateTransform.YProperty, move);
        }
    }

    private static Geometry Arc(double share)
    {
        if (share <= 0) return Geometry.Empty;
        const double centre = 98, radius = 93, from = 135, sweep = 270;
        Point At(double degrees) => new(centre + radius * Math.Cos(degrees * Math.PI / 180), centre + radius * Math.Sin(degrees * Math.PI / 180));
        var figure = new PathFigure { StartPoint = At(from) };
        figure.Segments.Add(new ArcSegment(At(from + sweep * share), new Size(radius, radius), 0, sweep * share > 180, SweepDirection.Clockwise, true));
        return new PathGeometry([figure]);
    }

    // ---- What it does

    private void PressMain(object sender, RoutedEventArgs e)
    {
        if (_darken != null) EndCountdown(false);
        else if (_busy) return;
        else if (_camHasCooler) Work(() => { _host.TakeOverFromCam(); return null; }, null);
        else if (_night) Morning();
        else Work(() => _host.BeginNight(AskToDarken, text => _result = text), true);
    }

    /// <summary>For the panel by the clock and the taskbar menu. The countdown shows here.</summary>
    public void Goodnight()
    {
        if (!_night && !_busy && !_camHasCooler) PressMain(this, new());
    }

    private void PressVr(object sender, RoutedEventArgs e) => ToggleVr();

    /// <summary>Also called by the panel by the clock.</summary>
    public void ToggleVr()
    {
        if (_busy || _darken != null || !OffersVr(_host.Now, _night)) return;
        _toVr = !_host.Settings.Vr;
        if (_toVr == false) Work(_host.LeaveVr, null);
        else Work(() => _host.EnterVr(text => _result = text), null);
    }

    /// <summary>Also called by Ctrl+Alt+M.</summary>
    public async void Morning()
    {
        EndCountdown(false);
        while (_busy) await Task.Delay(200);
        Work(_host.EndNight, false);
    }

    private async void Work(Func<IReadOnlyList<StepResult>?> job, bool? toNight)
    {
        _busy = true;
        _result = null;
        if (toNight is { } n && n != _night) { _night = n; Paint(true); }
        Refresh();
        try
        {
            var results = await Task.Run(job);
            if (results != null && Night.Summary(results) is var summary && summary != "All good") _result ??= summary;
        }
        catch (Exception e) { _result = e.Message; }
        (_busy, _toVr) = (false, null);
        StartSwitch.IsChecked = _host.StartsWithWindows;
        if (_night != _host.Settings.Night) { _night = _host.Settings.Night; Paint(true); }
        Refresh();
    }

    /// <summary>Called off the window's thread. Waits out the countdown.</summary>
    private bool AskToDarken(string text)
    {
        var answer = new TaskCompletionSource<bool>();
        Dispatcher.Invoke(() =>
        {
            (_darken, _result, _left) = (answer, text, CountdownSeconds);
            _countdown.Start();
            Refresh();
        });
        return answer.Task.GetAwaiter().GetResult();
    }

    private void EndCountdown(bool darken)
    {
        _countdown.Stop();
        var waiting = _darken;
        (_darken, _result) = (null, waiting == null ? _result : null);
        waiting?.TrySetResult(darken);
        Refresh();
    }

    private async void PickLight(string? hex)
    {
        _host.Settings.FanLightOn = hex != null;
        if (hex != null) _host.Settings.FanLight = hex;
        await Change(_host.LightsChanged);
    }

    private async void ToggleScreen(object sender, RoutedEventArgs e)
    {
        _host.Settings.ScreenBrightness = ScreenSwitch.IsChecked == true ? 50 : 0;
        await Change(_host.ScreenChanged);
    }

    private async void TurnScreen(object sender, RoutedEventArgs e)
    {
        _host.Settings.ScreenTurn = (_host.Settings.ScreenTurn + 1) % 4;
        await Change(_host.ScreenChanged);
    }

    private async void ToggleLimits(object sender, RoutedEventArgs e)
    {
        _host.Settings.NightLimits = LimitSwitch.IsChecked == true;
        await Change(_host.LimitsChanged);
    }

    /// <summary>Takes effect at the next Goodnight. The morning still opens whatever the night closed.</summary>
    private void ToggleApps(object sender, RoutedEventArgs e)
    {
        _host.Settings.CloseAppsAtNight = AppSwitch.IsChecked == true;
        ChangeHere(_host.Settings.Save);
    }

    private void ToggleHeat(object sender, RoutedEventArgs e)
    {
        _host.Settings.HeatPopups = HeatSwitch.IsChecked == true;
        ChangeHere(_host.Settings.Save);
    }

    private bool _changingOther;

    private async void ToggleOther(object sender, RoutedEventArgs e)
    {
        var on = OtherSwitch.IsChecked == true;
        await ChangeOther(on ? "Looking for lights. This can take half a minute." : null, () => _host.UseOther(on));
    }

    private async void GetOther(object sender, RoutedEventArgs e) =>
        await ChangeOther("Installing OpenRGB. Windows will ask for permission.", () => { _host.InstallOther(); return _host.UseOther(true); });

    private async Task ChangeOther(string? meanwhile, Func<string?> change)
    {
        (_changingOther, _result) = (true, meanwhile);
        Refresh();
        try { _result = await Task.Run(change); }
        catch (Exception e) { _result = e.Message; }
        _changingOther = false;
        Refresh();
    }

    private void ToggleStart(object sender, RoutedEventArgs e)
    {
        ChangeHere(() => _host.StartsWithWindows = StartSwitch.IsChecked == true);
        StartSwitch.IsChecked = _host.StartsWithWindows;
    }

    private void ToggleDark(object sender, RoutedEventArgs e)
    {
        _host.Settings.DarkMode = DarkSwitch.IsChecked == true;
        ChangeHere(_host.ThemeChanged);
    }

    private void FollowWindows(object sender, RoutedEventArgs e)
    {
        _host.Settings.DarkMode = null;
        ChangeHere(_host.ThemeChanged);
    }

    /// <summary>For quick changes that stay on the window's thread. A file that can't be written is named, not a crash.</summary>
    private void ChangeHere(Action change)
    {
        try { change(); _result = null; }
        catch (Exception e) { _result = e.Message; }
        Refresh();
    }

    private async Task Change(Action change)
    {
        try { await Task.Run(change); _result = null; }
        catch (Exception e) { _result = e.Message; }
        Refresh();
    }

    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Hide(object sender, RoutedEventArgs e) => Hide();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (Application.Current is App { Quitting: false }) { e.Cancel = true; Hide(); }
        base.OnClosing(e);
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
