namespace Goodnight.Core;

/// <summary>Every sound output that's connected right now.</summary>
public interface ISpeakers
{
    IReadOnlyList<string> Connected();
    bool IsMuted(string id);
    void Mute(string id, bool muted);
}

/// <summary>
/// Mutes all outputs for the night, not just the one in use: Windows moves the sound elsewhere when the monitors go dark.
/// The volume itself is never changed.
/// </summary>
public sealed class Sound(ISpeakers speakers, Settings settings)
{
    private readonly Lock _gate = new();

    public string Night()
    {
        lock (_gate)
        {
            settings.SoundOff = true;
            settings.Save();
            Each(speakers.Connected(), Silence);
            return "Muted";
        }
    }

    public string Morning()
    {
        lock (_gate)
        {
            settings.SoundOff = false;
            settings.Save();
            Restore();
            return "On";
        }
    }

    /// <summary>Called every few seconds, for outputs that appear in the night or wake up late in the morning.</summary>
    public void KeepUp()
    {
        lock (_gate)
        {
            if (settings.SoundOff) Each(speakers.Connected().Where(id => !settings.Muted.ContainsKey(id)), Silence); // one you unmuted yourself stays on
            else if (settings.Muted.Count > 0) Restore();
        }
    }

    private void Silence(string id)
    {
        if (!settings.Muted.ContainsKey(id)) Remember(new(settings.Muted) { [id] = speakers.IsMuted(id) }); // written down before anything changes
        try { Set(id, true); }
        catch { Forget(id); throw; } // so it's tried again
    }

    private void Restore() => Each(speakers.Connected().Where(settings.Muted.ContainsKey), id =>
    {
        if (!settings.Muted[id]) Set(id, false);
        Forget(id);
    });

    private void Set(string id, bool muted)
    {
        speakers.Mute(id, muted);
        if (speakers.IsMuted(id) != muted) throw new InvalidOperationException("the sound didn't change");
    }

    private void Forget(string id) => Remember(new(settings.Muted.Where(m => m.Key != id)));

    /// <summary>Always a new list, because another step may be saving the settings at this moment.</summary>
    private void Remember(Dictionary<string, bool> muted)
    {
        settings.Muted = muted;
        settings.Save();
    }

    private static void Each(IEnumerable<string> ids, Action<string> act)
    {
        Exception? failed = null;
        foreach (var id in ids.ToList())
        {
            try { act(id); }
            catch (Exception e) { failed ??= e; }
        }
        if (failed != null) throw new InvalidOperationException(failed.Message, failed);
    }
}
