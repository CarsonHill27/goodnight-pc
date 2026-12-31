using System.Diagnostics;
using System.IO;
using Goodnight.Core;
using Microsoft.Win32;

namespace Goodnight.Hardware;

/// <summary>NZXT CAM, which locks the cooler while open, games worth mentioning at bedtime, and the apps the night can close.</summary>
public static class Apps
{
    private const string Cam = "NZXT CAM", RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string CamRunName = "NZXT.CAM", OurRunName = "GoodnightPC";
    private const string Steam = "Steam";
    private const string CamPath = @"C:\Program Files\NZXT CAM\NZXT CAM.exe";
    private static readonly string[] GameFolders = [@"\steamapps\common\", @"\world of warcraft\", @"\epic games\", @"\xboxgames\"];
    private static readonly string[] NotGames = ["wallpaper_engine", "steamworks shared", @"epic games\launcher", "voiceproxy"];

    public static bool CamInstalled => File.Exists(CamPath);

    public static bool CamRunning
    {
        get
        {
            var all = Process.GetProcessesByName(Cam);
            foreach (var p in all) p.Dispose();
            return all.Length > 0;
        }
    }

    public static string CloseCam()
    {
        if (!CamRunning) return "Closed";
        for (var i = 0; i < 20; i++)
        {
            foreach (var p in Process.GetProcessesByName(Cam))
                using (p) try { p.Kill(); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            Thread.Sleep(250);
            if (!CamRunning) return "Closed";
        }
        throw new InvalidOperationException("NZXT CAM wouldn't close");
    }

    public static void OpenCam()
    {
        if (File.Exists(CamPath)) Process.Start("explorer.exe", $"\"{CamPath}\"");
    }

    /// <summary>The apps Goodnight can close at night and open again in the morning, when the switch is on. Wallpaper Engine also counts when only a part of it is found by name.</summary>
    private static readonly (string Name, string[] Exes, string[] Folders)[] NightApps =
    [
        ("Wallpaper Engine", ["wallpaper32", "wallpaper64"], ["wallpaper_engine"]),
        ("Discord", ["Discord"], []),
        (Steam, ["Steam"], []),
    ];

    /// <summary>Which of the night apps a running process belongs to, or null for everything else.</summary>
    public static string? NightAppName(string processName, string? path)
    {
        foreach (var (name, exes, folders) in NightApps)
        {
            if (exes.Any(e => processName.Equals(e, StringComparison.OrdinalIgnoreCase))) return name;
            if (path is { } p && folders.Any(f => p.Contains(f, StringComparison.OrdinalIgnoreCase))) return name;
        }
        return null;
    }

    private static List<(string Name, string Path, Process Process)> FindNightApps()
    {
        var found = new List<(string, string, Process)>();
        foreach (var p in Process.GetProcesses())
        {
            var keep = false;
            try
            {
                if (p.MainModule?.FileName is { } path && NightAppName(p.ProcessName, path) is { } name)
                {
                    _ = p.SafeHandle; // held open, so its number can't pass to another program while we wait
                    found.Add((name, path, p));
                    keep = true;
                }
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            finally { if (!keep) p.Dispose(); }
        }
        return found;
    }

    /// <summary>What to open in the morning: only each app's own program, because the parts it starts itself don't work alone.
    /// Anything saved earlier and not opened since is kept.</summary>
    public static Dictionary<string, string[]> ToReopen(IReadOnlyDictionary<string, string[]> saved, IEnumerable<(string Name, string Path)> found)
    {
        var all = new Dictionary<string, string[]>(saved);
        var main = found.Where(f => NightApps.Any(a => a.Name == f.Name && a.Exes.Contains(Path.GetFileNameWithoutExtension(f.Path), StringComparer.OrdinalIgnoreCase)));
        foreach (var group in main.GroupBy(f => f.Name)) all[group.Key] = [.. group.Select(f => f.Path).Distinct(StringComparer.OrdinalIgnoreCase)];
        return all;
    }

    /// <summary>Closes them and remembers where each one lives, so the morning can open it again. Goodnight twice must not forget.</summary>
    public static string CloseNightApps(Settings settings)
    {
        var found = FindNightApps();
        try
        {
            if (found.Count == 0) return "Nothing to close";
            settings.NightAppsSaved = ToReopen(settings.NightAppsSaved, found.Select(f => (f.Name, f.Path)));
            settings.Save(); // saved before anything changes
            var steam = found.Where(f => f.Name == Steam).ToList();
            if (steam.Count > 0) AskSteamToClose(steam[0].Path, [.. steam.Select(f => f.Process)]);
            foreach (var app in found)
                try { if (!app.Process.HasExited) app.Process.Kill(); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            var stuck = found.Where(f => !f.Process.WaitForExit(3000)).Select(f => f.Name).Distinct().Order().ToList();
            if (stuck.Count > 0) throw new InvalidOperationException($"{string.Join(", ", stuck)} wouldn't close");
            return "Closed " + string.Join(", ", found.Select(f => f.Name).Distinct().Order());
        }
        finally { foreach (var app in found) app.Process.Dispose(); }
    }

    /// <summary>Steam's own way to close, which lets it stop downloads and finish its saves properly. It gets 15 seconds.</summary>
    private static void AskSteamToClose(string path, IReadOnlyList<Process> running)
    {
        try { Process.Start(new ProcessStartInfo(path, "-shutdown") { UseShellExecute = false })?.Dispose(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return; }
        var end = Environment.TickCount64 + 15000;
        foreach (var p in running) p.WaitForExit((int)Math.Max(0, end - Environment.TickCount64));
    }

    /// <summary>Opens again what the night closed. Anything that won't start is named, and kept for the next try if it is still installed.</summary>
    public static string RelaunchNightApps(Settings settings) => RelaunchNightApps(settings, File.Exists, path =>
    {
        Thread.Sleep(1500); // don't start several heavy apps at the same moment
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path) })?.Dispose();
    });

    public static string RelaunchNightApps(Settings settings, Func<string, bool> exists, Action<string> start)
    {
        if (settings.NightAppsSaved.Count == 0) return "Nothing to open";
        var (opened, missed, again) = (new List<string>(), new List<string>(), new Dictionary<string, string[]>());
        foreach (var (name, paths) in settings.NightAppsSaved)
        {
            var (here, started) = (paths.Where(exists).ToArray(), false);
            foreach (var path in here)
                try { start(path); started = true; }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            (started ? opened : missed).Add(name);
            if (!started && here.Length > 0) again[name] = here;
        }
        settings.NightAppsSaved = again;
        settings.Save();
        if (missed.Count > 0) throw new InvalidOperationException($"{string.Join(", ", missed)} wouldn't open, so open it yourself");
        return "Opened " + string.Join(", ", opened);
    }

    public static bool StartsWithWindows
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue(OurRunName) != null; }
    }

    /// <summary>Swap which app starts with Windows. CAM's own entry is kept in settings so it can be put back.</summary>
    public static void TakeOverStartup(Settings settings, bool ours)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (ours)
        {
            if (settings.HasCooler && key.GetValue(CamRunName) is string cam) // with other NZXT parts, CAM is still needed
            {
                settings.CamStartup = cam;
                settings.Save();
                key.DeleteValue(CamRunName, false);
            }
            key.SetValue(OurRunName, $"\"{Environment.ProcessPath}\" --background");
        }
        else
        {
            if (settings.CamStartup is { } cam) key.SetValue(CamRunName, cam);
            key.DeleteValue(OurRunName, false);
        }
    }

    public static IReadOnlyList<string> OpenGames()
    {
        var paths = new List<string?>();
        foreach (var p in Process.GetProcesses())
            using (p) try { paths.Add(p.MainModule?.FileName); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return GamesIn(paths);
    }

    public static IReadOnlyList<string> GamesIn(IEnumerable<string?> paths) =>
        [.. paths.OfType<string>()
            .Where(p => GameFolders.Any(f => p.Contains(f, StringComparison.OrdinalIgnoreCase))
                && !NotGames.Any(n => p.Contains(n, StringComparison.OrdinalIgnoreCase)))
            .Select(p => Path.GetFileNameWithoutExtension(p)).Distinct().Order()];
}
