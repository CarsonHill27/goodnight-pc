using Goodnight.Core;
using Goodnight.Hardware;

namespace Goodnight;

/// <summary>The real actions behind the two buttons.</summary>
/// <param name="cover">Puts black over these screens. None takes it away again.</param>
public sealed class World(Engine engine, HelperLink helper, Settings settings, Sound sound, OtherLights others, Func<bool, bool> shortcut,
    Action<IReadOnlyList<ScreenArea>> cover) : IWorld
{
    /// <summary>Only when this app takes its place. On a PC with other NZXT parts, CAM is what cools it.</summary>
    public string CloseCam() => engine.HasCooler ? Apps.CloseCam() : "Left alone";
    /// <summary>The closing follows the switch. The morning opens whatever the night closed, even if the switch was turned off since.</summary>
    public string NightApps(bool on) => !on
        ? settings.CloseAppsAtNight ? Apps.CloseApps(settings, AppGroup.Night) : "Left alone"
        : VrApps(true); // both share one list, so the morning also ends VR mode

    /// <summary>The choice is saved before anything can fail, so the button always offers the way back.</summary>
    public string VrApps(bool on)
    {
        settings.Vr = !on;
        settings.Save();
        return on ? Apps.ReopenApps(settings) : Apps.CloseApps(settings, AppGroup.Vr);
    }

    public bool UnityOpen => Apps.UnityOpen;
    public string Sound(bool on) => on ? sound.Morning() : sound.Night();

    public string Fans(bool night)
    {
        engine.SetNight(night);
        return !engine.HasCooler ? "Left to the PC" : night ? "Quiet" : "Normal";
    }

    public string PumpScreen(bool on) { engine.UpdateScreen(); return !engine.HasCooler ? "Not found" : on && settings.ScreenBrightness > 0 ? "On" : "Off"; }
    public string FanLights(bool on)
    {
        settings.LightsAreOurs = true; // the first of the light steps
        settings.Save();
        engine.UpdateLights();
        return engine.HasCooler ? Wanted(on).ToString() : "Not found";
    }

    public string BoardLights(bool on) => Board.Set(Wanted(on));

    public string RamLights(bool on)
    {
        if (!HelperLink.Installed) return "Not set up";
        return helper.Ram(Wanted(on)) ? Wanted(on).ToString() : "Not found";
    }

    public string GraphicsLights(bool on) => GpuLights.Set(Wanted(on));
    private Light Wanted(bool on) => Light.From(settings, on);

    public string MouseLights(bool on) => Dim(new Mouse(), on);
    public string KeyboardLights(bool on) => Dim(new Keyboard(), on);
    public string OtherLights(bool on) => !settings.UseOpenRgb ? "Not used" : on ? others.Morning() : others.Night();

    /// <summary>Things OpenRGB may also know, but that this app already does itself.</summary>
    public static bool DoneHere(RgbDevice device, Settings settings) => device.Type switch
    {
        0 => Board.IsHere,
        2 => GpuLights.IsHere,
        _ when device.Name.Contains("NZXT RGB & Fan", StringComparison.OrdinalIgnoreCase) => settings.HasCooler,
        _ when device.Name.Contains("Naga Left Handed", StringComparison.OrdinalIgnoreCase) => Mouse.IsHere,
        _ when device.Name.Contains("K70 CORE", StringComparison.OrdinalIgnoreCase) => Keyboard.IsHere,
        _ when device.Name.Contains("Dominator", StringComparison.OrdinalIgnoreCase) => HelperLink.Installed,
        _ => false,
    };

    /// <summary>The same list in OpenRGB's names for looking for them.</summary>
    public static IEnumerable<string> DoneHere(Settings settings)
    {
        if (Board.IsHere) yield return "Gigabyte RGB Fusion 2 USB";
        if (GpuLights.IsHere) yield return "Gigabyte GeForce RTX 4070 Ti GAMING OC";
        if (settings.HasCooler) yield return "NZXT RGB & Fan Controller";
        if (Mouse.IsHere) yield return "Razer Naga Left Handed";
    }

    private string Dim(IDimmable device, bool on) => on ? Dimmer.On(device, settings.Dimmed, settings.Save) : Dimmer.Off(device, settings.Dimmed, settings.Save);

    /// <summary>A new colour was picked. One part that fails doesn't keep the others from changing.</summary>
    public void Repaint()
    {
        var problems = new List<string>();
        foreach (var (name, act) in new (string, Func<bool, string>)[] { ("Fan", FanLights), ("Motherboard", BoardLights), ("Graphics card", GraphicsLights), ("Memory", RamLights), ("Other", _ => settings.UseOpenRgb ? others.Repaint() : "") })
            try { act(true); } catch (Exception e) { problems.Add($"{name} lights: {e.Message}"); }
        if (problems.Count > 0) throw new InvalidOperationException(string.Join("\n", problems));
    }

    /// <summary>After a restart: lights don't all remember what they were told.</summary>
    public void LightsAfterStart()
    {
        void Try(Func<string> act) { try { act(); } catch (Exception e) { Log.Write("lights: " + e.Message); } }
        if (!settings.Night && !settings.LightsAreOurs) return; // a new install leaves everything as it is
        Try(() => BoardLights(!settings.Night));
        Try(() => RamLights(!settings.Night));
        Try(() => GraphicsLights(!settings.Night));
        Try(() => MouseLights(!settings.Night));
        Try(() => KeyboardLights(!settings.Night));
    }

    public string Limits(bool on)
    {
        if (!HelperLink.Installed) return "Not set up";
        helper.Apply(); // it follows the night setting, which the fan step has already changed
        return on && settings.NightLimits ? "On" : "Off";
    }

    public string Monitors(bool on)
    {
        var unable = Screens.Power(on);
        cover(on ? [] : unable);
        var covered = settings.ScreensCovered;
        settings.ScreensCovered = on ? 0 : unable.Count;
        settings.Save();
        if (on && unable.Count > covered) throw new InvalidOperationException("a screen didn't answer, press its power button");
        return on ? "On" : unable.Count == 0 ? "Off" : $"Off, {unable.Count} covered in black";
    }

    public IReadOnlyList<string> OpenGames() => Apps.OpenGames();

    public string Shortcut(bool on)
    {
        if (!shortcut(on) && on) throw new InvalidOperationException("another app is using Ctrl+Alt+M");
        return on ? "Ctrl+Alt+M" : "Off";
    }
}
