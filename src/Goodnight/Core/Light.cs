using System.Globalization;

namespace Goodnight.Core;

/// <summary>What every light in the PC should show: one colour, nothing, or moving colours.</summary>
public readonly record struct Light(byte R, byte G, byte B, bool Moving = false)
{
    public const string Rainbow = "rainbow";
    public static readonly Light Dark = default;

    public bool IsDark => this == Dark;
    public string Hex => $"{R:X2}{G:X2}{B:X2}";
    public override string ToString() => IsDark ? "Off" : "On";

    public static Light From(Settings settings, bool on)
    {
        if (!on || !settings.FanLightOn) return Dark;
        if (settings.FanLight == Rainbow) return new(0, 0, 0, true);
        return uint.TryParse(settings.FanLight.AsSpan().TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var c)
            ? new((byte)(c >> 16), (byte)(c >> 8), (byte)c) : new(0, 0, 255);
    }
}
