namespace Goodnight.Core;

public sealed record StepResult(string Name, bool Ok, string Detail);

/// <summary>Everything the two buttons can do. Each action returns a short status or throws.</summary>
public interface IWorld
{
    string CloseCam();
    string Sound(bool on);
    string PumpScreen(bool on);
    string FanLights(bool on);
    string BoardLights(bool on);
    string RamLights(bool on);
    string GraphicsLights(bool on);
    string MouseLights(bool on);
    string KeyboardLights(bool on);
    string OtherLights(bool on);
    string Limits(bool on);
    string Fans(bool night);
    string Shortcut(bool on);
    string Monitors(bool on);
    string NightApps(bool on);
    string VrApps(bool on);
    IReadOnlyList<string> OpenGames();
    bool UnityOpen { get; }
}

public static class Night
{
    public const string FansStep = "Fans", ShortcutStep = "Morning shortcut", AppsStep = "Apps";

    /// <param name="mayDarken">Shows the result, and returns whether the screens should go dark.</param>
    public static IReadOnlyList<StepResult> Begin(IWorld world, Func<string, bool> mayDarken, Action<string> tell)
    {
        var results = Run(
            ("NZXT CAM", world.CloseCam),
            (AppsStep, () => world.NightApps(false)),
            ("Sound", () => world.Sound(false)),
            (FansStep, () => world.Fans(true)),
            ("Pump screen", () => world.PumpScreen(false)),
            ("Fan lights", () => world.FanLights(false)),
            ("Motherboard lights", () => world.BoardLights(false)),
            ("Memory lights", () => world.RamLights(false)),
            ("Graphics card lights", () => world.GraphicsLights(false)),
            ("Mouse lights", () => world.MouseLights(false)),
            ("Keyboard lights", () => world.KeyboardLights(false)),
            ("Other lights", () => world.OtherLights(false)),
            ("CPU and graphics limits", () => world.Limits(true)),
            (ShortcutStep, () => world.Shortcut(true)));
        var text = Summary(results);
        try
        {
            var games = world.OpenGames();
            if (games.Count > 0) text += "\nStill open: " + string.Join(", ", games);
        }
        catch { /* only a reminder */ }

        bool Failed(string name) => results.Any(r => r.Name == name && !r.Ok);
        if (Failed(FansStep)) tell(text + "\nScreens left on because the fans aren't being controlled.");
        else if (Failed(ShortcutStep)) tell(text + "\nScreens left on because the morning shortcut isn't working.");
        else if (mayDarken(text)) results.AddRange(Run(("Monitors", () => world.Monitors(false))));
        return results;
    }

    public static IReadOnlyList<StepResult> End(IWorld world) => Run(
        ("Monitors", () => world.Monitors(true)),
        (AppsStep, () => world.NightApps(true)),
        ("Sound", () => world.Sound(true)),
        (FansStep, () => world.Fans(false)),
        ("Pump screen", () => world.PumpScreen(true)),
        ("Fan lights", () => world.FanLights(true)),
        ("Motherboard lights", () => world.BoardLights(true)),
        ("Memory lights", () => world.RamLights(true)),
        ("Graphics card lights", () => world.GraphicsLights(true)),
        ("Mouse lights", () => world.MouseLights(true)),
        ("Keyboard lights", () => world.KeyboardLights(true)),
        ("Other lights", () => world.OtherLights(true)),
        ("CPU and graphics limits", () => world.Limits(false)),
        (ShortcutStep, () => world.Shortcut(false)));

    /// <summary>Makes room for VR. Sound, screens, lights and fans stay as they are.</summary>
    /// <param name="tell">Gets what was closed, which is worth seeing even when all went well.</param>
    public static IReadOnlyList<StepResult> EnterVr(IWorld world, Action<string> tell)
    {
        var results = Run(("NZXT CAM", world.CloseCam), (AppsStep, () => world.VrApps(false)));
        var text = results.All(r => r.Ok) ? results[^1].Detail + "." : Summary(results);
        try { if (world.UnityOpen) text += "\nUnity is still open. Save and close it for more speed."; }
        catch { /* only a reminder */ }
        tell(text);
        return results;
    }

    /// <summary>NZXT CAM stays closed, because it would take the cooler back.</summary>
    public static IReadOnlyList<StepResult> LeaveVr(IWorld world) => Run((AppsStep, () => world.VrApps(true)));

    public static string Summary(IEnumerable<StepResult> results)
    {
        var failed = results.Where(r => !r.Ok).Select(r => $"{r.Name}: {r.Detail}").ToList();
        return failed.Count == 0 ? "All good" : string.Join("\n", failed);
    }

    private static List<StepResult> Run(params (string Name, Func<string> Act)[] steps)
    {
        var results = new List<StepResult>();
        foreach (var (name, act) in steps)
        {
            try { results.Add(new(name, true, act())); }
            catch (Exception e) { results.Add(new(name, false, e.Message)); }
        }
        return results;
    }
}
