using System.Diagnostics;
using System.IO;
using Goodnight.Core;
using Microsoft.Win32;

namespace Goodnight.Hardware;

/// <summary>NZXT CAM, which locks the cooler while open, and games worth mentioning at bedtime.</summary>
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
