using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Goodnight.Hardware;

namespace Goodnight;

/// <summary>The dial on the pump: CPU on the left, graphics card on the right, coolant below. Colours are the ones CAM used.</summary>
public static class PumpPicture
{
    private static readonly Color Left = Color.FromRgb(0x8A, 0x2B, 0xFF), Right = Color.FromRgb(0xF0, 0x1F, 0xC4);

    /// <param name="quarters">Quarter turns clockwise, to suit how the pump is mounted.</param>
    public static BitmapSource Draw(int? cpu, int? gpu, int? coolant, int quarters)
    {
        const double size = PumpScreen.Size, centre = size / 2;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new RotateTransform(90 * quarters, centre, centre));
            dc.DrawRectangle(Brushes.Black, null, new Rect(-size, -size, size * 3, size * 3));
            Arc(dc, 118, 1, 1, Fade(Left, 0.25));
            Arc(dc, 62, -1, 1, Fade(Right, 0.25));
            Arc(dc, 118, 1, Share(cpu), Left);
            Arc(dc, 62, -1, Share(gpu), Right);
            Text(dc, cpu is { } c ? $"{c}\u00B0" : "\u2013", 62, 103, 128, Brushes.White);
            Text(dc, gpu is { } g ? $"{g}\u00B0" : "\u2013", 62, 217, 128, Brushes.White);
            Text(dc, "CPU", 20, 97, 176, new SolidColorBrush(Color.FromRgb(0xB9, 0x8C, 0xFF)));
            Text(dc, "GPU", 20, 211, 176, new SolidColorBrush(Color.FromRgb(0xFF, 0x8C, 0xE4)));
            Text(dc, coolant is { } w ? $"{w}\u00B0" : "\u2013", 30, 163, 236, Brushes.White);
            Text(dc, "Coolant", 16, 160, 262, new SolidColorBrush(Color.FromRgb(0xA8, 0xA8, 0xB8)));
            dc.Pop();
        }
        var picture = new RenderTargetBitmap(PumpScreen.Size, PumpScreen.Size, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        return picture;
    }

    /// <summary>The way the pump wants it: red, green, blue, blank.</summary>
    public static byte[] ToBytes(BitmapSource picture)
    {
        var data = new byte[PumpScreen.Bytes];
        picture.CopyPixels(data, PumpScreen.Size * 4, 0);
        for (var i = 0; i < data.Length; i += 4) (data[i], data[i + 2], data[i + 3]) = (data[i + 2], data[i], 0);
        return data;
    }

    private static double Share(int? degrees) => degrees is { } d ? Math.Clamp((d - 20) / 80.0, 0.02, 1) : 0;
    private static Color Fade(Color c, double by) => Color.FromRgb((byte)(c.R * by), (byte)(c.G * by), (byte)(c.B * by));

    /// <summary>Starts near the bottom and climbs one side.</summary>
    private static void Arc(DrawingContext dc, double from, int direction, double share, Color colour)
    {
        if (share <= 0) return;
        const double centre = PumpScreen.Size / 2.0, radius = 146;
        Point At(double degrees) => new(centre + radius * Math.Cos(degrees * Math.PI / 180), centre + radius * Math.Sin(degrees * Math.PI / 180));
        var figure = new PathFigure { StartPoint = At(from) };
        figure.Segments.Add(new ArcSegment(At(from + direction * 136 * share), new Size(radius, radius), 0, false,
            direction > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true));
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(colour), 16) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new PathGeometry([figure]));
    }

    private static void Text(DrawingContext dc, string text, double size, double x, double y, Brush brush)
    {
        var t = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Bahnschrift"), size, brush, 1);
        dc.DrawText(t, new Point(x - t.Width / 2, y - t.Height / 2));
    }
}
