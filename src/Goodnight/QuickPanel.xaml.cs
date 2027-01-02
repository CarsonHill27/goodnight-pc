using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Goodnight.Core;
using Forms = System.Windows.Forms;

namespace Goodnight;

/// <summary>Opens from the icon by the clock and closes when you click anywhere else.</summary>
public partial class QuickPanel : Window
{
    private readonly IHost _host;
    private readonly Action _open, _goodnight, _morning, _vr;
    private long _closedAt;

    public QuickPanel(IHost host, Action open, Action goodnight, Action morning, Action vr)
    {
        (_host, _open, _goodnight, _morning, _vr) = (host, open, goodnight, morning, vr);
        InitializeComponent();
        Look.FillSwatches(Swatches, host.Settings, async hex =>
        {
            _host.Settings.FanLightOn = hex != null;
            if (hex != null) _host.Settings.FanLight = hex;
            try { await Task.Run(_host.LightsChanged); } catch (Exception e) { Note.Text = e.Message; }
        });
        Refresh();
        SourceInitialized += (_, _) =>
        {
            var round = 2;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, ref round, 4);
        };
        Deactivated += (_, _) => Dismiss();
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Dismiss(); };
    }

    public void Refresh()
    {
        var (now, night) = (_host.Now, _host.Settings.Night);
        var dark = Look.IsDark(_host.Settings);
        var palette = Look.Palette(night, dark);
        Look.Paint(Resources, night, dark);
        SkyTop.Color = Look.C(palette.SkyTop);
        SkyLow.Color = Look.C(palette.SkyLow);
        Disc.Color = Look.C(palette.DiscFill);
        ThemeButton.Content = dark ? "\uE706" : "\uE708";
        ThemeButton.ToolTip = dark
            ? "Switch to the light daytime theme. Goodnight is always OLED black."
            : "Switch to the dark daytime theme. Goodnight is always OLED black.";
        var dial = Look.Dial(now);
        Coolant.Text = dial.Number;
        FanColumn.Visibility = now.HasCooler ? Visibility.Visible : Visibility.Collapsed;
        CpuTemp.Text = now.Cpu is { } cpu ? $"{cpu:0}\u00B0" : "\u2013";
        GpuTemp.Text = now.Gpu is { } g ? $"{g}\u00B0" : "\u2013";
        Fans.Text = now.Connected ? $"{now.FanDuty}%" : "\u2013";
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
        var problem = now.Trouble;
        Heading.Text = problem != null ? "Check the cooler" : now.Heat != null ? "Running hot" : night ? "Night settings on" : _host.Settings.Vr ? "VR mode is on" : "All good";
        Note.Text = problem != null ? problem.Length > 46 ? "Open the app for details." : problem
            : now.Heat ?? (dial.Label.Length > 0 ? dial.Label + " temperature" : "");
        MainButton.Content = night ? "Good morning" : "Goodnight";
        VrButton.Content = _host.Settings.Vr ? "Leave VR mode" : "VR mode";
        VrButton.Visibility = MainWindow.OffersVr(now, night) ? Visibility.Visible : Visibility.Collapsed;
        Look.MarkSwatches(Swatches, _host.Settings);
    }

    private void ToggleDark(object sender, RoutedEventArgs e)
    {
        _host.Settings.DarkMode = !Look.IsDark(_host.Settings);
        try { _host.ThemeChanged(); } catch (Exception problem) { Refresh(); Note.Text = problem.Message; }
    }

    /// <summary>Clicking the icon again closes it. That click has already taken focus away, so check how long ago that was.</summary>
    public void Toggle()
    {
        if (IsVisible) { Dismiss(); return; }
        if (Environment.TickCount64 - _closedAt < 300) return;
        Refresh();
        var handle = new WindowInteropHelper(this).EnsureHandle();
        Show();
        UpdateLayout();
        var scale = GetDpiForWindow(handle) / 96.0;
        var (w, h) = ((int)(ActualWidth * scale), (int)(ActualHeight * scale));
        var mouse = Forms.Cursor.Position;
        var area = Forms.Screen.FromPoint(mouse).WorkingArea;
        var gap = (int)(12 * scale);
        var x = Math.Clamp(mouse.X - w / 2, area.Left + gap, Math.Max(area.Left + gap, area.Right - w - gap));
        SetWindowPos(handle, 0, x, area.Bottom - h - gap, 0, 0, 0x0001 | 0x0004);
        Activate();
    }

    private void Dismiss()
    {
        if (!IsVisible) return;
        _closedAt = Environment.TickCount64;
        Hide();
    }

    private void PressMain(object sender, RoutedEventArgs e)
    {
        Dismiss();
        if (_host.Settings.Night) _morning(); else _goodnight();
    }

    private void PressVr(object sender, RoutedEventArgs e) { Dismiss(); _vr(); }
    private void PressOpen(object sender, RoutedEventArgs e) { Dismiss(); _open(); }

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
