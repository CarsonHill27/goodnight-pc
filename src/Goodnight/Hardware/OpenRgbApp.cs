using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Goodnight.Hardware;

/// <summary>The OpenRGB program itself: whether it is here, and getting it going.</summary>
public static class OpenRgbApp
{
    private const string Program = "OpenRGB";
    private static readonly string Installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OpenRGB", "OpenRGB.exe");
    private static readonly string Config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenRGB", "OpenRGB.json");

    /// <summary>Programs that paint the same lights and may turn them back on.</summary>
    private static readonly (string Process, string Name)[] Rivals =
    [
        ("iCUE", "iCUE"), ("SignalRgb", "SignalRGB"), ("RazerAppEngine", "Razer Synapse"), ("Razer Synapse 3", "Razer Synapse"), ("lghub", "Logitech G HUB"),
        ("ArmouryCrate", "Armoury Crate"), ("LightingService", "ASUS Aura"), ("MSI.CentralServer", "MSI Center"), ("Mystic_Light_Service", "MSI Mystic Light"),
        ("GCC", "GIGABYTE Control Center"), ("SteelSeriesGG", "SteelSeries GG"), ("NZXT CAM", "NZXT CAM"), ("L-Connect 3", "L-Connect"),
    ];

    /// <summary>0 when it isn't open.</summary>
    public static int ProcessId
    {
        get
        {
            var all = Process.GetProcessesByName(Program);
            try { return all.Length > 0 ? all[0].Id : 0; } finally { foreach (var p in all) p.Dispose(); }
        }
    }

    public static bool IsHere => File.Exists(Installed) || ProcessId != 0;

    public static IReadOnlyList<string> OpenRivals()
    {
        var open = new List<string>();
        foreach (var (process, name) in Rivals)
        {
            var all = Process.GetProcessesByName(process);
            if (all.Length > 0) open.Add(name);
            foreach (var p in all) p.Dispose();
        }
        return [.. open.Distinct()];
    }

    /// <summary>Asks Windows' own app installer for it. Its window stays visible, and Windows asks for permission.</summary>
    public static void Install()
    {
        try
        {
            using var install = Process.Start(new ProcessStartInfo("winget", "install --id OpenRGB.OpenRGB --exact --source winget --accept-package-agreements --accept-source-agreements") { UseShellExecute = true })!;
            install.WaitForExit();
        }
        catch (System.ComponentModel.Win32Exception) { throw new IOException("Windows' app installer isn't on this PC. Get OpenRGB from openrgb.org instead."); }
        if (!File.Exists(Installed)) throw new IOException("OpenRGB wasn't installed.");
    }

    /// <summary>Starts it beside the clock if it isn't open. It then takes a while to find everything.</summary>
    /// <param name="leaveAlone">OpenRGB's names for parts this app controls itself.</param>
    public static bool Start(IEnumerable<string> leaveAlone)
    {
        if (ProcessId != 0 || !File.Exists(Installed)) return false;
        try { LeaveAlone(Config, leaveAlone); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { Log.Write("OpenRGB settings: " + e.Message); }
        Process.Start(new ProcessStartInfo(Installed, "--server --server-host 127.0.0.1 --startminimized") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Installed) })?.Dispose();
        return true;
    }

    /// <summary>Two programs driving one light get in each other's way. Anything already chosen in OpenRGB is kept.</summary>
    public static void LeaveAlone(string file, IEnumerable<string> names)
    {
        var all = File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file))!.AsObject() : [];
        var section = all["Detectors"] as JsonObject;
        if (section == null) all["Detectors"] = section = [];
        var detectors = section["detectors"] as JsonObject;
        if (detectors == null) section["detectors"] = detectors = [];
        var added = names.Where(n => detectors.TryAdd(n, JsonValue.Create(false))).Count();
        if (added == 0) return;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, all.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }
}
