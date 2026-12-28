namespace Goodnight.Core;

/// <summary>Something whose lights are turned down by brightness, so its own colours and effects are left alone.</summary>
public interface IDimmable
{
    string Name { get; }
    /// <summary>Brightness of each part, or null if it isn't plugged in.</summary>
    int[]? Read();
    void Write(int[] levels);
}

public static class Dimmer
{
    public static string Off(IDimmable device, IDictionary<string, int[]> saved, Action save)
    {
        if (device.Read() is not { } now) return "Not connected";
        if (now.Any(level => level > 0))
        {
            saved[device.Name] = now; // written down before anything changes
            save();
        }
        Set(device, new int[now.Length]);
        return "Off";
    }

    public static string On(IDimmable device, IDictionary<string, int[]> saved, Action save)
    {
        if (!saved.TryGetValue(device.Name, out var levels)) return "Unchanged";
        if (device.Read() == null) return "Not connected";
        Set(device, levels);
        saved.Remove(device.Name);
        save();
        return "On";
    }

    private static void Set(IDimmable device, int[] levels)
    {
        device.Write(levels);
        if (device.Read() is not { } now || !now.SequenceEqual(levels)) throw new InvalidOperationException("the brightness didn't change");
    }
}
