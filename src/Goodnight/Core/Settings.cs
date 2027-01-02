using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Goodnight.Core;

public sealed class Settings
{
    public bool Night { get; set; }
    /// <summary>A colour like #0000FF, or "rainbow", which is what most parts show when they are new.</summary>
    public string FanLight { get; set; } = Light.Rainbow;
    public bool FanLightOn { get; set; } = true;
    public int ScreenBrightness { get; set; } = 50;
    /// <summary>Extra quarter turns for the pump screen, on top of what the cooler itself says.</summary>
    public int ScreenTurn { get; set; }
    public bool NightLimits { get; set; } = true;
    /// <summary>0 for 70% of what the graphics card normally may use.</summary>
    public int NightGpuWatts { get; set; }
    /// <summary>Daytime brightness of the mouse and keyboard while their lights are off.</summary>
    public Dictionary<string, int[]> Dimmed { get; set; } = [];
    /// <summary>How many screens can't be switched off and get a black cover at night.</summary>
    public int ScreensCovered { get; set; }
    public bool SoundOff { get; set; }
    /// <summary>Sound outputs we muted, and whether each was already muted before that.</summary>
    public Dictionary<string, bool> Muted { get; set; } = [];
    /// <summary>False until a light was picked or the first Goodnight, so a new install doesn't repaint anything by itself.</summary>
    [JsonPropertyName("BoardIsOurs")] public bool LightsAreOurs { get; set; }
    /// <summary>True once an NZXT cooler was found. From then on a missing one is a problem, not just a PC without one.</summary>
    public bool HasCooler { get; set; }
    /// <summary>Whether lights this app doesn't know follow it through OpenRGB.</summary>
    public bool UseOpenRgb { get; set; }
    public int OpenRgbPort { get; set; } = 6742;
    /// <summary>What those lights showed before Goodnight.</summary>
    public Dictionary<string, RgbState> OtherSaved { get; set; } = [];
    /// <summary>A new colour was picked during the night, for the morning.</summary>
    public bool OtherChanged { get; set; }
    public bool ShownByClock { get; set; }            // so hiding the icon later is respected
    public string? CamStartup { get; set; }           // CAM's own startup command, so it can be put back
    /// <summary>Dark or light window. Nothing here means it follows the Windows theme.</summary>
    public bool? DarkMode { get; set; }
    /// <summary>Close Discord, Steam, Medal and Wallpaper Engine at Goodnight, and open them again at Good morning. Off until someone switches it on.</summary>
    public bool CloseAppsAtNight { get; set; }
    /// <summary>What Goodnight or VR mode closed, by where each app lives, so it can be opened again.</summary>
    public Dictionary<string, string[]> NightAppsSaved { get; set; } = [];
    /// <summary>VR mode is on. It stays on after a restart, until someone leaves it or presses Good morning.</summary>
    public bool Vr { get; set; }
    /// <summary>Pop up a warning when the CPU or graphics card runs hot. Off until someone switches it on; the clock icon and the fans react either way.</summary>
    public bool HeatPopups { get; set; }

    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GoodnightPC");

    private readonly Lock _gate = new();
    private string _path = "";

    public static Settings Load(string? path = null)
    {
        path ??= Path.Combine(Folder, "settings.json");
        Settings settings;
        try { settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { settings = new(); }
        settings._path = path;
        settings.ScreenBrightness = Math.Clamp(settings.ScreenBrightness, 0, 100);
        settings.Dimmed ??= [];
        settings.Muted ??= [];
        settings.OtherSaved ??= [];
        settings.NightAppsSaved ??= [];
        settings.ScreenTurn = Math.Clamp(settings.ScreenTurn, 0, 3);
        return settings;
    }

    public void Save()
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(_path + ".tmp", _path, true);
        }
    }
}
