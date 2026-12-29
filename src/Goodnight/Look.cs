using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Goodnight.Core;
using Microsoft.Win32;

namespace Goodnight;

/// <summary>Turns a load bar's per cent and its width into the width of its fill, because WPF will not do that on its own.</summary>
public sealed class BarWidthConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Length >= 2 && values[0] is double value && values[1] is double width && double.IsFinite(value) && double.IsFinite(width) && width > 0
            ? Math.Clamp(value / 100.0 * width, 0.0, width) : 0.0;

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Every colour one mode needs, so the window, the panel and the tests all read the same list.</summary>
public sealed record ThemePalette(string Ground, string Surface, string Ink, string Soft, string Line, string Action, string OnAction, string OnSky, string OnDisc, string GaugeInk, string GaugeTrack, string SkyTop, string SkyLow, string FarHill, string DiscFill, string WindowEdge, double StarOpacity, string BarLow, string BarWarn, string BarHigh);

/// <summary>Colours and light swatches shared by the window and the panel by the clock.</summary>
public static class Look
{
    private static readonly (string Name, string? Hex)[] Lights =
        [("Blue", "#0000FF"), ("Violet", "#6B00DE"), ("Pink", "#D600BF"), ("Orange", "#FF5A00"), ("White", "#FFFFFF"), ("Rainbow", Light.Rainbow), ("Off", null)];

    /// <summary>The three modes: Goodnight is always pure black for OLED screens, the day is dark or light.</summary>
    public static ThemePalette Palette(bool night, bool dark)
    {
        if (night) return new("#000000", "#0D0D11", "#C4AE88", "#6E6A73", "#1E1E26",
            "#1D1A24", "#DEC8A2", "#A8A2B4", "#DEC8A2", "#8A6FB0", "#1E1E26",
            "#000000", "#000000", "#08080B", "#14141A", "#1E1E26", 0.22, "#786299", "#A87B46", "#9E4B52");
        if (dark) return new("#11131C", "#1B1E2D", "#ECEAF5", "#9691AC", "#2A2E44",
            "#8E80F5", "#11131C", "#ECEAF5", "#221F30", "#A394FA", "#2EFFFFFF",
            "#161B33", "#2C3254", "#1D223A", "#ECC67E", "#2A2E44", 0.45, "#8E80F5", "#E6A24C", "#E2666E");
        return new("#F4F1F6", "#E8E3EE", "#2A2547", "#6A6483", "#CFC9DA",
            "#3B2F78", "#FFFFFF", "#2A2547", "#4A3410", "#F08A3C", "#38FFFFFF",
            "#9DB9E8", "#F9D3C4", "#C9BBDD", "#FFD98A", "#CFC9DA", 0.0, "#3B2F78", "#D9822B", "#C9424B");
    }

    /// <summary>The big number: the coolant if there is any, or else the best temperature this PC gives.</summary>
    public static (string Number, string Label, double Share) Dial(Reading now)
    {
        (string, string, double) Show(double t, string label, double cold, double hot) => ($"{t:0}\u00B0", label, Math.Clamp((t - cold) / (hot - cold), 0.02, 1));
        return now.HasCooler ? now.Coolant is { } c ? Show(c, "Coolant", 20, 60) : ("\u2013\u00B0", "Coolant", 0)
            : now.Cpu is { } cpu ? Show(cpu, "CPU", 30, 95)
            : now.Gpu is { } gpu ? Show(gpu, "Graphics", 30, 90)
            : ("", "", 0);
    }

    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static void Paint(ResourceDictionary resources, bool night) => Paint(resources, night, false);

    public static void Paint(ResourceDictionary resources, bool night, bool dark)
    {
        var p = Palette(night, dark);
        void Set(string key, string hex) => resources[key] = new SolidColorBrush(C(hex));
        Set("Ground", p.Ground);
        Set("Surface", p.Surface);
        Set("Ink", p.Ink);
        Set("Soft", p.Soft);
        Set("Line", p.Line);
        Set("Action", p.Action);
        Set("OnAction", p.OnAction);
        Set("OnSky", p.OnSky);
        Set("OnDisc", p.OnDisc);
        Set("GaugeInk", p.GaugeInk);
        Set("GaugeTrack", p.GaugeTrack);
        Set("WindowEdge", p.WindowEdge);
        Set("BarLow", p.BarLow);
        Set("BarWarn", p.BarWarn);
        Set("BarHigh", p.BarHigh);
    }

    /// <summary>The colour a load bar takes, so a nearly full bar warns before it is a problem.</summary>
    public static Brush BarBrush(ResourceDictionary resources, int? load) =>
        load >= 95 ? (Brush)resources["BarHigh"] : load >= 80 ? (Brush)resources["BarWarn"] : (Brush)resources["BarLow"];

    /// <summary>Windows' own choice of light or dark apps. A PC that won't answer keeps the light theme.</summary>
    public static bool SystemPrefersDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is 0;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or ObjectDisposedException) { return false; }
    }

    /// <summary>What the person sees right now: their own pick if there is one, and otherwise Windows' theme.</summary>
    public static bool IsDark(Settings settings) => Usage.ResolveDarkMode(settings.DarkMode, SystemPrefersDark());

    private static LinearGradientBrush Moving()
    {
        string[] colours = ["#FF3B3B", "#FFB02E", "#3FCB5C", "#2E9BFF", "#B04DFF"];
        return new(new GradientStopCollection(colours.Select((c, i) => new GradientStop(C(c), i / 4.0))), 45);
    }

    public static void FillSwatches(Panel place, Settings settings, Action<string?> pick)
    {
        foreach (var (name, hex) in Lights)
        {
            var swatch = new RadioButton
            {
                Style = (Style)place.FindResource("Swatch"), ToolTip = name, Tag = hex,
                Background = hex == null ? Brushes.Transparent : hex == Light.Rainbow ? Moving() : new SolidColorBrush(C(hex)),
            };
            AutomationProperties.SetName(swatch, name + " lights");
            swatch.Click += (_, _) => pick((string?)swatch.Tag);
            place.Children.Add(swatch);
        }
        MarkSwatches(place, settings);
    }

    public static void MarkSwatches(Panel place, Settings settings)
    {
        foreach (RadioButton swatch in place.Children) swatch.IsChecked = settings.LightsAreOurs && (string?)swatch.Tag == (settings.FanLightOn ? settings.FanLight : null);
    }
}
