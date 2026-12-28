using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace Goodnight;

/// <summary>Opens from the icon by the clock and closes when you click anywhere else.</summary>
public partial class QuickPanel : Window
{
    private readonly IHost _host;
    private readonly Action _open, _goodnight, _morning;
    private long _closedAt;

    public QuickPanel(IHost host, Action open, Action goodnight, Action morning)
    {
        (_host, _open, _goodnight, _morning) = (host, open, goodnight, morning);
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
        Look.Paint(Resources, night);
        SkyTop.Color = Look.C(night ? "#14163C" : "#9DB9E8");
        SkyLow.Color = Look.C(night ? "#4A3A7E" : "#F9D3C4");
        Disc.Color = Look.C(night ? "#F1E6CF" : "#FFD98A");
        var dial = Look.Dial(now);
        Coolant.Text = dial.Number;
        FanColumn.Visibility = now.HasCooler ? Visibility.Visible : Visibility.Collapsed;
        CpuTemp.Text = now.Cpu is { } cpu ? $"{cpu:0}\u00B0" : "\u2013";
        GpuTemp.Text = now.Gpu is { } g ? $"{g}\u00B0" : "\u2013";
        Fans.Text = now.Connected ? $"{now.FanDuty}%" : "\u2013";
        var problem = now.Alert ?? now.Problem;
        Heading.Text = problem != null ? "Check the cooler" : night ? "Night settings on" : "All good";
        Note.Text = problem == null ? dial.Label.Length > 0 ? dial.Label + " temperature" : "" : problem.Length > 46 ? "Open the app for details." : problem;
        MainButton.Content = night ? "Good morning" : "Goodnight";
        Look.MarkSwatches(Swatches, _host.Settings);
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

    private void PressOpen(object sender, RoutedEventArgs e) { Dismiss(); _open(); }

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
