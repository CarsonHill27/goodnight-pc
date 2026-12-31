using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Goodnight.Core;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Goodnight;

/// <summary>The sun or moon by the clock. Hover for temperatures, click for the quick panel, right-click for the menu.</summary>
public sealed class ClockIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon = new();
    private string _drawn = "";
    private string? _alert, _heat;
    private nint _handle;

    public ClockIcon(Action click, Forms.ContextMenuStrip menu)
    {
        _icon.ContextMenuStrip = menu;
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) click(); };
    }

    public void Update(Reading now, bool night, bool heatPopups)
    {
        var problem = now.Alert ?? now.Problem;
        var size = Forms.SystemInformation.SmallIconSize.Width;
        var key = $"{night} {problem != null} {now.Heat != null} {size}";
        if (key != _drawn) { _drawn = key; SetImage(Draw(night, problem != null, now.Heat != null, size)); }
        var text = Summary(now, night);
        if (_icon.Text != text) _icon.Text = text;
        _icon.Visible = true;
        if (now.Alert != null && _alert == null) _icon.ShowBalloonTip(30000, "Check the cooler", now.Alert, Forms.ToolTipIcon.Warning);
        _alert = now.Alert;
        if (now.Heat != null && now.Alert == null && _heat == null && heatPopups) _icon.ShowBalloonTip(30000, "Running hot", now.Heat, Forms.ToolTipIcon.Warning);
        _heat = now.Heat;
    }

    /// <summary>Windows allows 127 characters.</summary>
    public static string Summary(Reading now, bool night)
    {
        var text = now.Alert ?? now.Problem;
        if (text == null)
        {
            text = night ? "Goodnight PC: night settings on" : "Goodnight PC";
            if (now.Heat != null) text += "\nRunning hot";
            if (now.Cpu is { } cpu) text += $"\nCPU {cpu:0}\u00B0";
            text += $"{(now.Cpu == null ? "\n" : ", ")}Graphics {(now.Gpu is { } g ? g + "\u00B0" : "\u2013")}";
            if (now.HasCooler) text += $"\nCoolant {now.Coolant:0}\u00B0, fans {now.FanDuty}%";
        }
        return text.Length > 127 ? text[..126] + "\u2026" : text;
    }

    /// <summary>Windows hides new icons behind the arrow. This moves ours out next to the clock, once, so hiding it later sticks.</summary>
    public static bool KeepInView()
    {
        using var icons = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
        foreach (var name in icons?.GetSubKeyNames() ?? [])
        {
            using var icon = icons!.OpenSubKey(name, true);
            if (!string.Equals(icon?.GetValue("ExecutablePath") as string, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) continue;
            icon!.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
            return true;
        }
        return false;
    }

    public static BitmapSource Draw(bool night, bool problem, bool heat, int size)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 16.0, size / 16.0));
            if (night)
            {
                var moon = new CombinedGeometry(GeometryCombineMode.Exclude,
                    new EllipseGeometry(new Point(7.5, 8.2), 6.6, 6.6), new EllipseGeometry(new Point(10.9, 5.8), 5.6, 5.6));
                dc.DrawGeometry(new SolidColorBrush(Look.C("#F3DDA8")), null, moon);
            }
            else
            {
                var sun = new SolidColorBrush(Look.C("#FFB938"));
                dc.DrawEllipse(sun, null, new Point(8, 8), 3.7, 3.7);
                var ray = new Pen(sun, 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                for (var i = 0; i < 8; i++)
                {
                    var (x, y) = (Math.Cos(i * Math.PI / 4), Math.Sin(i * Math.PI / 4));
                    dc.DrawLine(ray, new Point(8 + x * 5.9, 8 + y * 5.9), new Point(8 + x * 6.9, 8 + y * 6.9));
                }
            }
            if (problem) dc.DrawEllipse(new SolidColorBrush(Look.C("#FF4D4D")), null, new Point(12.2, 12.2), 3.6, 3.6);
            else if (heat) // an exclamation for running hot, where a cooler problem gets its dot
            {
                var mark = new SolidColorBrush(Look.C("#FF4D4D"));
                dc.DrawLine(new Pen(mark, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(12.2, 9.2), new Point(12.2, 11.8));
                dc.DrawEllipse(mark, null, new Point(12.2, 14.2), 1.4, 1.4);
            }
        }
        var picture = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        return picture;
    }

    private void SetImage(BitmapSource picture)
    {
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var stream = new System.IO.MemoryStream();
        png.Save(stream);
        using var bitmap = new System.Drawing.Bitmap(stream);
        var handle = bitmap.GetHicon();
        _icon.Icon = System.Drawing.Icon.FromHandle(handle);
        if (_handle != 0) DestroyIcon(_handle);
        _handle = handle;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        if (_handle != 0) DestroyIcon(_handle);
        _handle = 0;
    }

    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
}
