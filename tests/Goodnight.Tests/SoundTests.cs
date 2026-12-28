using System.IO;
using Goodnight.Core;
using Goodnight.Hardware;
using Xunit.Abstractions;

public class SoundTests(ITestOutputHelper output)
{
    private sealed class Speakers : ISpeakers
    {
        public readonly Dictionary<string, bool> All = [];
        public readonly HashSet<string> Away = [], Broken = [];
        public Action? BeforeChange;
        public IReadOnlyList<string> Connected() => [.. All.Keys.Where(id => !Away.Contains(id))];
        public bool IsMuted(string id) => All[id];
        public void Mute(string id, bool muted)
        {
            BeforeChange?.Invoke();
            if (Broken.Contains(id)) throw new InvalidOperationException("no reply");
            All[id] = muted;
        }
    }

    private static Settings Fresh() => Settings.Load(Path.Combine(Path.GetTempPath(), "goodnight-tests", Guid.NewGuid().ToString("N"), "settings.json"));

    [Fact]
    public void Morning_leaves_what_was_already_muted_alone()
    {
        var (s, settings) = (new Speakers { All = { ["desk"] = false, ["tv"] = true } }, Fresh());
        var sound = new Sound(s, settings);
        Assert.Equal("Muted", sound.Night());
        Assert.All(s.All.Values, Assert.True);
        sound.Night(); // Goodnight twice must not forget
        Assert.Equal("On", sound.Morning());
        Assert.False(s.All["desk"]);
        Assert.True(s.All["tv"]);
        Assert.Empty(settings.Muted);
    }

    [Fact]
    public void Is_written_down_before_anything_changes()
    {
        var path = Path.Combine(Path.GetTempPath(), "goodnight-tests", Guid.NewGuid().ToString("N"), "settings.json");
        var s = new Speakers { All = { ["desk"] = false } };
        s.BeforeChange = () => Assert.False(Settings.Load(path).Muted["desk"]);
        new Sound(s, Settings.Load(path)).Night();
        s.BeforeChange = null;
        new Sound(s, Settings.Load(path)).Morning(); // after a restart
        Assert.False(s.All["desk"]);
    }

    [Fact]
    public void Something_plugged_in_at_night_is_muted_too_but_your_own_unmute_stays()
    {
        var s = new Speakers { All = { ["desk"] = false } };
        var sound = new Sound(s, Fresh());
        sound.Night();
        s.All["desk"] = false; // you wanted to hear something
        s.All["headset"] = false;
        sound.KeepUp();
        Assert.False(s.All["desk"]);
        Assert.True(s.All["headset"]);
    }

    [Fact]
    public void Monitor_speakers_that_wake_up_late_get_their_sound_back()
    {
        var s = new Speakers { All = { ["desk"] = false, ["monitor"] = false } };
        var sound = new Sound(s, Fresh());
        sound.Night();
        s.Away.Add("monitor");
        sound.Morning();
        Assert.True(s.All["monitor"]);
        s.Away.Clear();
        sound.KeepUp();
        Assert.False(s.All["monitor"]);
    }

    [Fact]
    public void One_that_fails_is_reported_and_the_rest_are_still_muted()
    {
        var s = new Speakers { All = { ["bad"] = false, ["desk"] = false }, Broken = { "bad" } };
        var sound = new Sound(s, Fresh());
        Assert.Throws<InvalidOperationException>(sound.Night);
        Assert.True(s.All["desk"]);
        s.Broken.Clear();
        sound.KeepUp(); // tried again
        Assert.True(s.All["bad"]);
    }

    [Fact]
    public void By_day_nothing_is_touched()
    {
        var s = new Speakers { All = { ["desk"] = false } };
        new Sound(s, Fresh()).KeepUp();
        Assert.False(s.All["desk"]);
    }

    /// <summary>Mutes the real sound for a second, so it only runs when asked.</summary>
    [Fact]
    public void Real_sound_goes_off_and_comes_back()
    {
        if (Environment.GetEnvironmentVariable("GOODNIGHT_LIVE_SOUND") == null) return;
        var real = new Goodnight.Hardware.Speakers();
        var before = real.Connected().ToDictionary(id => id, real.IsMuted);
        var sound = new Sound(real, Fresh());
        try
        {
            Assert.Equal("Muted", sound.Night());
            Assert.All(before.Keys, id => Assert.True(real.IsMuted(id)));
            Thread.Sleep(1000);
        }
        finally { sound.Morning(); }
        foreach (var (id, was) in before) Assert.Equal(was, real.IsMuted(id));
        output.WriteLine($"{before.Count} outputs, {before.Values.Count(m => m)} already muted; all muted, then put back");
    }
}
