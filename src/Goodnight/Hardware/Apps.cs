using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Goodnight.Core;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Goodnight.Hardware;

/// <summary>When an app is in the way.</summary>
[Flags] public enum AppGroup { Night = 1, Vr = 2 }

/// <summary>NZXT CAM, which locks the cooler while open, games worth mentioning at bedtime, and the apps Goodnight and VR mode can close.</summary>
public static class Apps
{
    private const string Cam = "NZXT CAM", RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string CamRunName = "NZXT.CAM", OurRunName = "GoodnightPC";
    private const string Steam = "Steam", StorePrefix = @"shell:AppsFolder\";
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

    /// <param name="Main">The app's own program, which is what gets opened again.</param>
    /// <param name="Folders">Everything running from here is part of it.</param>
    /// <param name="Parts">Other programs that belong to it by name, and are never opened again.</param>
    /// <param name="MainIn">When a command-line tool has the same name as the app, where the app itself lives.</param>
    private sealed record KnownApp(string Name, AppGroup Groups, string[] Main, string[] Folders, string[]? Parts = null, string[]? MainIn = null);

    /// <summary>The only apps this ever closes, by exact name or install folder. Never by who started them: a game or Unity opened from one of these must live on.</summary>
    private static readonly KnownApp[] KnownApps =
    [
        new("Wallpaper Engine", AppGroup.Night | AppGroup.Vr, ["wallpaper32", "wallpaper64"], [@"\wallpaper_engine\"]),
        new("Medal", AppGroup.Night | AppGroup.Vr, ["Medal"], [@"\AppData\Local\Medal\"], ["MedalEncoder"]),
        new("Discord", AppGroup.Night, ["Discord"], []),
        new(Steam, AppGroup.Night, ["Steam"], []),
        new("Strata", AppGroup.Vr, ["strata-desktop"], [@"\AppData\Local\Programs\Strata\", @"\AppData\Local\Strata\"]),
        new("ChatGPT", AppGroup.Vr, ["ChatGPT"], [@"\WindowsApps\OpenAI.", @"\AppData\Local\Programs\OpenAI\Codex\", @"\.codex\packages\"], ["codex"]),
        new("Claude", AppGroup.Vr, ["claude"], [@"\WindowsApps\Claude_", @"\AppData\Local\AnthropicClaude\"], MainIn: [@"\WindowsApps\Claude_", @"\AppData\Local\AnthropicClaude\"]),
        new("T3 Code", AppGroup.Vr, ["T3 Code", "T3 Code (Alpha)", "T3 Code (Beta)", "T3 Code (Nightly)"], [@"\AppData\Local\Programs\t3code\"]),
    ];

    /// <summary>Comes back beside the clock, the way it starts with Windows, instead of in front of everything.</summary>
    private static readonly Dictionary<string, string> QuietStart = new(StringComparer.OrdinalIgnoreCase) { ["Medal"] = "--hidden" };

    private static bool In(string path, string[] folders) => folders.Any(f => path.Contains(f, StringComparison.OrdinalIgnoreCase));

    /// <summary>Which app of this group a running process belongs to, or null for everything else.</summary>
    public static string? AppName(AppGroup group, string processName, string? path) =>
        KnownApps.FirstOrDefault(a => (a.Groups & group) != 0
            && (a.Main.Concat(a.Parts ?? []).Contains(processName, StringComparer.OrdinalIgnoreCase) || path != null && In(path, a.Folders)))?.Name;

    private static List<(string Name, string Path, Process Process)> FindApps(AppGroup group, Func<string, bool>? only)
    {
        var found = new List<(string, string, Process)>();
        foreach (var p in Process.GetProcesses())
        {
            var keep = false;
            try
            {
                if (p.MainModule?.FileName is { } path && AppName(group, p.ProcessName, path) is { } name && only?.Invoke(name) != false)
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

    /// <summary>What to open again: only each app's own program, because the parts it starts itself don't work alone.
    /// A Store app is saved by its ID, because its folder changes with every update. Anything saved earlier and not opened since is kept.</summary>
    public static Dictionary<string, string[]> ToReopen(IReadOnlyDictionary<string, string[]> saved, IEnumerable<(string Name, string Path, string? StoreId)> found)
    {
        var all = new Dictionary<string, string[]>(saved);
        foreach (var group in found.Where(f => IsMain(f.Name, f.Path)).GroupBy(f => f.Name))
            all[group.Key] = [.. group.Select(f => f.StoreId is { } id ? StorePrefix + id : f.Path).Distinct(StringComparer.OrdinalIgnoreCase)];
        return all;
    }

    private static bool IsMain(string name, string path) => KnownApps.Any(a => a.Name == name
        && a.Main.Contains(Path.GetFileNameWithoutExtension(path), StringComparer.OrdinalIgnoreCase) && (a.MainIn == null || In(path, a.MainIn)));

    /// <summary>Closes them and remembers where each one lives, so they can be opened again. Doing it twice must not forget.</summary>
    /// <param name="only">For tests, to leave the others open.</param>
    public static string CloseApps(Settings settings, AppGroup group, Func<string, bool>? only = null)
    {
        var closed = new SortedSet<string>();
        for (var round = 0; ; round++) // some parts start each other again while they are being closed
        {
            var found = FindApps(group, only);
            try
            {
                if (found.Count == 0) return closed.Count == 0 ? "Nothing to close" : "Closed " + string.Join(", ", closed);
                if (round == 3) throw new InvalidOperationException($"{string.Join(", ", found.Select(f => f.Name).Distinct().Order())} wouldn't close");
                settings.NightAppsSaved = ToReopen(settings.NightAppsSaved, found.Select(f => (f.Name, f.Path, StoreId(f.Process))));
                settings.Save(); // saved before anything changes
                var steam = found.Where(f => f.Name == Steam).ToList();
                if (steam.Count > 0) AskSteamToClose(steam[0].Path, [.. steam.Select(f => f.Process)]);
                foreach (var app in found.OrderByDescending(f => IsMain(f.Name, f.Path))) // the app first, so it can't replace its parts
                    try { if (!app.Process.HasExited) app.Process.Kill(); }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                var end = Environment.TickCount64 + 3000;
                foreach (var app in found) app.Process.WaitForExit((int)Math.Max(0, end - Environment.TickCount64));
                closed.UnionWith(found.Select(f => f.Name));
            }
            finally { foreach (var app in found) app.Process.Dispose(); }
            Thread.Sleep(300);
        }
    }

    /// <summary>The name Windows itself uses to open a Store app, or null for a normal program.</summary>
    public static string? StoreId(Process process)
    {
        var length = 512;
        var id = new char[length];
        return GetApplicationUserModelId(process.SafeHandle, ref length, id) == 0 && length > 1 ? new string(id, 0, length - 1) : null;
    }

    /// <summary>A Store app counts as installed while Windows keeps its data folder.</summary>
    private static bool StillInstalled(string target) => target.StartsWith(StorePrefix, StringComparison.Ordinal)
        ? Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", target[StorePrefix.Length..].Split('!')[0]))
        : File.Exists(target);

    /// <summary>Whether Unity has a window open. It is never closed, because it may hold unsaved work.</summary>
    public static bool UnityOpen
    {
        get
        {
            var open = false;
            foreach (var p in Process.GetProcessesByName("Unity"))
                using (p) try { open |= p.MainWindowHandle != 0; } catch (InvalidOperationException) { }
            return open;
        }
    }

    /// <summary>Steam's own way to close, which lets it stop downloads and finish its saves properly. It gets 15 seconds.</summary>
    private static void AskSteamToClose(string path, IReadOnlyList<Process> running)
    {
        try { Process.Start(new ProcessStartInfo(path, "-shutdown") { UseShellExecute = false })?.Dispose(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return; }
        var end = Environment.TickCount64 + 15000;
        foreach (var p in running) p.WaitForExit((int)Math.Max(0, end - Environment.TickCount64));
    }

    /// <summary>Opens again what Goodnight or VR mode closed. Anything that won't start is named, and kept for the next try if it is still installed.</summary>
    public static string ReopenApps(Settings settings) => ReopenApps(settings, StillInstalled, target =>
    {
        if (IsRunning(target)) return; // someone already opened it
        Thread.Sleep(1500); // don't start several heavy apps at the same moment
        var start = target.StartsWith(StorePrefix, StringComparison.Ordinal) ? new ProcessStartInfo("explorer.exe", target) { UseShellExecute = false }
            : new ProcessStartInfo(target, QuietStart.GetValueOrDefault(Path.GetFileNameWithoutExtension(target), "")) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(target) };
        Process.Start(start)?.Dispose();
    });

    private static bool IsRunning(string path)
    {
        var running = false;
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
            using (p) try { running |= path.Equals(p.MainModule?.FileName, StringComparison.OrdinalIgnoreCase); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return running;
    }

    public static string ReopenApps(Settings settings, Func<string, bool> exists, Action<string> start)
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

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(SafeProcessHandle process, ref int length, [Out] char[] id);
}
