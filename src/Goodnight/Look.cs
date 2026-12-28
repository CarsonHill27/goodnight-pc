using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Goodnight.Core;

namespace Goodnight;

/// <summary>Colours and light swatches shared by the window and the panel by the clock.</summary>
public static class Look
{
    private static readonly (string Name, string? Hex)[] Lights =
        [("Blue", "#0000FF"), ("Violet", "#6B00DE"), ("Pink", "#D600BF"), ("Orange", "#FF5A00"), ("White", "#FFFFFF"), ("Rainbow", Light.Rainbow), ("Off", null)];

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

    public static void Paint(ResourceDictionary resources, bool night)
    {
        void Set(string key, string day, string dark) => resources[key] = new SolidColorBrush(C(night ? dark : day));
        Set("Ground", "#F4F1F6", "#171A3A");
        Set("Ink", "#2A2547", "#F0D6AE");
        Set("Soft", "#6A6483", "#A79CB4");
        Set("Line", "#CFC9DA", "#3A3D66");
        Set("Action", "#3B2F78", "#F0C987");
        Set("OnAction", "#FFFFFF", "#1D1B40");
        Set("OnSky", "#2A2547", "#D9D3EE");
        Set("OnDisc", "#4A3410", "#2B2857");
        Set("GaugeInk", "#F08A3C", "#D58BE8");
    }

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
