namespace Goodnight.Core;

/// <summary>One effect a device can run, as OpenRGB describes it. Everything is kept so it can be sent back unchanged.</summary>
public sealed record RgbMode(string Name, int Value, uint Flags, uint SpeedMin, uint SpeedMax, uint BrightnessMin, uint BrightnessMax,
    uint ColoursMin, uint ColoursMax, uint Speed, uint Brightness, uint Direction, uint ColourMode, uint[] Colours)
{
    public const uint PerLight = 1, OwnColours = 2;
    public bool CanPerLight => (Flags & 1 << 5) != 0;
    public bool CanOwnColours => (Flags & 1 << 6) != 0;
    public bool HasBrightness => (Flags & 1 << 4) != 0;
}

/// <summary>Colours are 0x00BBGGRR, the way OpenRGB sends them.</summary>
public sealed record RgbDevice(int Index, int Type, string Name, string Serial, string Location, int Active, IReadOnlyList<RgbMode> Modes, uint[] Colours);

/// <summary>What a device was doing before Goodnight.</summary>
public sealed record RgbState(RgbMode Mode, uint[] Colours);

/// <summary>A connection to OpenRGB. Faked in tests.</summary>
public interface IRgbHub : IDisposable
{
    IReadOnlyList<RgbDevice> Devices();
    /// <param name="colours">One for each light, or null when the effect doesn't use them.</param>
    void Show(RgbDevice device, RgbMode mode, uint[]? colours);
}

/// <summary>
/// Lights this app doesn't know itself, through OpenRGB. They follow the colour that was picked, go dark at night and in
/// the morning get back what they had.
/// </summary>
public sealed class OtherLights(Settings settings, Func<IRgbHub> connect, Func<RgbDevice, bool> handledElsewhere)
{
    private static readonly string[] SteadyModes = ["Direct", "Custom", "Static"];
    private static readonly string[] MovingModes = ["Rainbow Wave", "Rainbow", "Spectrum Cycle", "Spectrum", "Color Cycle", "Colour Cycle", "Cycle", "Color Shift"];

    private readonly Lock _gate = new();
    private readonly HashSet<string> _done = [];

    /// <summary>The names of the devices that follow this app.</summary>
    public IReadOnlyList<string> Names { get; private set; } = [];

    public string Night() => ForEach(true, Darken);

    public string Morning()
    {
        var picked = settings.OtherChanged;
        var result = ForEach(true, (hub, key, device) =>
        {
            // OpenRGB can't read most devices, and reports those as black. That isn't something to go back to.
            if (!picked && settings.OtherSaved.TryGetValue(key, out var was) && !IsBlack(was) && device.Modes.Any(m => m.Name == was.Mode.Name))
                hub.Show(device, was.Mode, was.Mode.ColourMode == RgbMode.PerLight && was.Colours.Length == device.Colours.Length ? was.Colours : null);
            else Paint(hub, device, Light.From(settings, true));
            if (settings.OtherSaved.Remove(key)) settings.Save();
        });
        settings.OtherChanged = false;
        settings.Save();
        return result;
    }

    public string Repaint() => ForEach(true, (hub, _, device) => Paint(hub, device, Light.From(settings, true)));

    /// <summary>Now and then: devices that were plugged in, or found again, since the last change.</summary>
    /// <param name="restarted">OpenRGB is a new copy, which has forgotten everything.</param>
    public void KeepUp(bool restarted)
    {
        if (restarted) lock (_gate) _done.Clear();
        ForEach(false, (hub, key, device) =>
        {
            if (settings.Night) Darken(hub, key, device);
            else if (settings.LightsAreOurs) Paint(hub, device, Light.From(settings, true));
        });
    }

    /// <summary>Stops following. Devices keep what they show now.</summary>
    public void Forget() { lock (_gate) { _done.Clear(); Names = []; } }

    private void Darken(IRgbHub hub, string key, RgbDevice device)
    {
        if (!settings.OtherSaved.ContainsKey(key) && device.Active >= 0 && device.Active < device.Modes.Count)
        {
            settings.OtherSaved[key] = new(device.Modes[device.Active], device.Colours); // written down before anything changes
            settings.Save();
        }
        Paint(hub, device, Light.Dark);
    }

    private string ForEach(bool all, Action<IRgbHub, string, RgbDevice> act)
    {
        lock (_gate)
        {
            if (all) _done.Clear();
            using var hub = connect();
            var (names, problems, seen) = (new List<string>(), new List<string>(), new Dictionary<string, int>());
            foreach (var device in hub.Devices())
            {
                var key = $"{device.Name}|{device.Serial}|{device.Location}";
                seen[key] = seen.GetValueOrDefault(key) + 1;
                if (seen[key] > 1) key += "#" + seen[key]; // two of the same thing
                if (handledElsewhere(device) || device.Modes.Count == 0) continue;
                names.Add(device.Name);
                if (_done.Contains(key)) continue;
                try { act(hub, key, device); _done.Add(key); }
                catch (Exception e) { problems.Add($"{device.Name}: {e.Message}"); }
            }
            Names = names;
            if (problems.Count > 0) throw new InvalidOperationException(string.Join("; ", problems));
            return names.Count switch { 0 => "Nothing found", 1 => "1 device", var n => n + " devices" };
        }
    }

    private static bool IsBlack(RgbState state) => state.Mode.ColourMode switch
    {
        RgbMode.PerLight => state.Colours.All(c => c == 0),
        RgbMode.OwnColours => state.Mode.Colours.All(c => c == 0),
        _ => false,
    };

    private static void Paint(IRgbHub hub, RgbDevice device, Light light)
    {
        RgbMode? Named(IEnumerable<string> names) =>
            names.Select(n => device.Modes.FirstOrDefault(m => m.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(m => m != null);
        RgbMode? Steady(string name) => Named([name]) is { } m && (m.CanPerLight || m.CanOwnColours) ? m : null;

        if (light.Moving && Named(MovingModes) is { } moving) { hub.Show(device, Bright(moving), null); return; }
        // "Direct" first: it doesn't wear out the device's own memory. Then a real "Off" when it should be dark.
        var mode = Steady("Direct") ?? (light.IsDark ? Named(["Off"]) : null) ?? SteadyModes.Select(Steady).FirstOrDefault(m => m != null)
            ?? throw new InvalidOperationException("it has no plain colour setting");
        if (mode.Name.Equals("Off", StringComparison.OrdinalIgnoreCase)) { hub.Show(device, mode, null); return; }
        var colour = (uint)(light.R | light.G << 8 | light.B << 16);
        if (mode.CanPerLight)
        {
            var count = device.Colours.Length;
            uint[] lights = light.Moving ? [.. Enumerable.Range(0, count).Select(i => Hue(i / (double)count))] : [.. Enumerable.Repeat(colour, count)];
            hub.Show(device, Bright(mode) with { ColourMode = RgbMode.PerLight }, lights);
        }
        else
        {
            var count = (int)Math.Max(1, Math.Max(mode.ColoursMin, (uint)mode.Colours.Length));
            uint[] own = light.Moving ? [.. Enumerable.Range(0, count).Select(i => Hue(i / (double)count))] : [.. Enumerable.Repeat(colour, count)];
            hub.Show(device, Bright(mode) with { ColourMode = RgbMode.OwnColours, Colours = own }, null);
        }
    }

    /// <summary>A colour at brightness 0 would stay invisible.</summary>
    private static RgbMode Bright(RgbMode mode) =>
        mode.HasBrightness && mode.Brightness == mode.BrightnessMin && mode.BrightnessMax != mode.BrightnessMin ? mode with { Brightness = mode.BrightnessMax } : mode;

    private static uint Hue(double turn)
    {
        byte Part(double offset) => (byte)Math.Round(255 * Math.Clamp(Math.Abs((turn + offset) % 1 * 6 - 3) - 1, 0, 1));
        return (uint)(Part(0) | Part(2 / 3.0) << 8 | Part(1 / 3.0) << 16);
    }
}
