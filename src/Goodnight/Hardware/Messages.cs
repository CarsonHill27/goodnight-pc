namespace Goodnight.Hardware;

/// <summary>The bytes the cooler and fan controller understand. Checked against liquidctl 1.16 and OpenRGB 1.1.</summary>
public static class Messages
{
    public const int Length = 64;

    public static byte[] Pad(params byte[] start)
    {
        var message = new byte[Length];
        start.CopyTo(message, 0);
        return message;
    }

    // Cooler
    public static readonly byte[][] KrakenStart = [Pad(0x70, 0x02, 0x01, 0xB8, 1), Pad(0x70, 0x01)];
    public static readonly byte[] KrakenStatus = Pad(0x74, 0x01), ScreenInfo = Pad(0x30, 0x01), ScreenShowsCoolant = Pad(0x38, 0x01, 0x02);
    public static byte[] PumpFlatOut => PumpCurve([.. Enumerable.Repeat((byte)100, 40)]);
    public static byte[] PumpCurve(byte[] duties) => Pad([0x72, 0x01, 0, 0, .. duties]);
    public static byte[] KrakenFanFlatOut => KrakenFanCurve([.. Enumerable.Repeat((byte)100, 40)]);
    public static byte[] KrakenFanCurve(byte[] duties) => Pad([0x72, 0x02, 0, 0, .. duties]);
    public static byte[] ScreenBrightness(int percent, byte orientation) =>
        Pad(0x30, 0x02, 0x01, (byte)Math.Clamp(percent, 0, 100), 0, 0, 1, orientation);

    // Fan controller
    public static readonly byte[][] FansStart = [Pad(0x60, 0x02, 0x01, 0xE8, 1, 0x01, 0xE8, 1), Pad(0x60, 0x03)];
    /// <summary>All three channels in one message, so none of them can be missed.</summary>
    public static byte[] FanDuty(int percent)
    {
        var duty = (byte)Math.Clamp(percent, 0, 100);
        return Pad(0x62, 0x01, 0b111, duty, duty, duty);
    }

    /// <summary>Paint one channel's lights a single colour, then switch to it.</summary>
    public static byte[][] FanLight(int channel, byte r, byte g, byte b)
    {
        var paint = Pad(0x22, 0x10, (byte)(1 << channel));
        for (var led = 0; led < 20; led++) (paint[4 + led * 3], paint[5 + led * 3], paint[6 + led * 3]) = (g, r, b);
        var show = Pad(0x22, 0xA0, (byte)(1 << channel), 0, 0x01, 0, 0, 0x28, 0, 0, 0x80, 0, 0x32, 0, 0, 0x01);
        return [paint, show];
    }

    /// <summary>The controller's own moving rainbow, at normal speed.</summary>
    public static byte[] FanRainbow(int channel) => Pad(0x28, 0x03, (byte)(1 << channel), 0x28, 0x02, 0x02, 0x01);

    public static (double Coolant, int PumpRpm, int PumpDuty) ReadKraken(byte[] m) =>
        (m[15] + m[16] / 10.0, m[18] << 8 | m[17], m[19]);

    public static (int Rpm, int Duty) ReadKrakenFan(byte[] m) => (m[24] << 8 | m[23], m[25]);

    public static (int Rpm, int Duty) ReadFan(byte[] m) => (m[25] << 8 | m[24], m[40]);

    public static (int Fan1, int Fan2, int Fan3) ReadFanDuties(byte[] m) => (m[40], m[41], m[42]);
}
