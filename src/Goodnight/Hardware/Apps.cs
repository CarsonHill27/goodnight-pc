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
        ("Steam", ["Steam"], []),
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

    private static IReadOnlyList<(string Name, string Path, int Pid)> FindNightApps()
    {
        var found = new List<(string, string, int)>();
        foreach (var p in Process.GetProcesses())
            using (p) try { if (p.MainModule?.FileName is { } path && NightAppName(p.ProcessName, path) is { } name) found.Add((name, path, p.Id)); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return found;
    }

    private static bool Running(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch (ArgumentException) { return false; }
    }

    /// <summary>Closes them and remembers where each one lives, so the morning can open it again. Goodnight twice must not forget.</summary>
    public static string CloseNightApps(Settings settings)
    {
        var found = FindNightApps();
        if (found.Count == 0) return "Nothing to close";
        var names = found.Select(f => f.Name).Distinct().Order();
        var saved = new Dictionary<string, string[]>();
        foreach (var group in found.GroupBy(f => f.Name)) saved[group.Key] = [.. group.Select(f => f.Path).Distinct()];
        settings.NightAppsSaved = saved; // saved before anything changes
        settings.Save();
        for (var i = 0; i < 20; i++)
        {
            foreach (var app in found)
                try { using var p = Process.GetProcessById(app.Pid); p.Kill(); }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            Thread.Sleep(250);
            if (!found.Any(f => Running(f.Pid))) break;
        }
        if (found.Any(f => Running(f.Pid))) throw new InvalidOperationException($"{string.Join(", ", names)} wouldn't close");
        return "Closed " + string.Join(", ", names);
    }

    /// <summary>Opens again what the night closed. Anything that won't start is named, and the list is cleared either way.</summary>
    public static string RelaunchNightApps(Settings settings)
    {
        var saved = settings.NightAppsSaved;
        if (saved.Count == 0) return "Nothing to open";
        var opened = new List<string>();
        var missed = new List<string>();
        var first = true;
        foreach (var (name, paths) in saved)
        {
            if (!first) Thread.Sleep(1500); // don't start several heavy apps at the same moment
            first = false;
            var started = false;
            foreach (var path in paths.Distinct().Where(File.Exists))
                try
                {
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path) });
                    started = true;
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            if (started) opened.Add(name); else missed.Add(name);
        }
        settings.NightAppsSaved = [];
        settings.Save();
        if (opened.Count == 0) return $"{string.Join(", ", missed)} wouldn't open";
        return missed.Count == 0 ? "Opened " + string.Join(", ", opened) : $"Opened {string.Join(", ", opened)}; {string.Join(", ", missed)} wouldn't open";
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
