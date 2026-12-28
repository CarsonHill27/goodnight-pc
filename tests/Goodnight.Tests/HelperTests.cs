using Goodnight.Helper;

public class HelperTests
{
    private sealed class Pc : IMachine
    {
        public int GpuWatts { get; set; } = 285;
        public int GpuDefaultWatts { get; init; } = 285;
        public int GpuLeastWatts { get; init; } = 100;
        public int BoostMode { get; set; } = 2;
        public string? Saved { get; set; }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly Pc _pc = new();
    private readonly Clock _clock = new();
    private Limits L => _limits ??= new(_pc, _clock);
    private Limits? _limits;

    [Fact]
    public void Lowers_then_restores()
    {
        L.Lower(200, true);
        Assert.Equal((200, 0), (_pc.GpuWatts, _pc.BoostMode));
        L.Restore();
        Assert.Equal((285, 2), (_pc.GpuWatts, _pc.BoostMode));
        Assert.False(L.Active);
    }

    [Fact]
    public void Lowering_twice_still_restores_the_daytime_values()
    {
        L.Lower(200, true);
        L.Lower(180, false);
        Assert.Equal((180, 2), (_pc.GpuWatts, _pc.BoostMode));
        L.Restore();
        Assert.Equal((285, 2), (_pc.GpuWatts, _pc.BoostMode));
    }

    [Fact]
    public void Limits_end_by_themselves_when_the_app_goes_quiet()
    {
        L.Lower(200, true);
        _clock.Now += TimeSpan.FromSeconds(80);
        L.ExpireIfQuiet();
        Assert.Equal(200, _pc.GpuWatts);
        L.Heard();
        _clock.Now += TimeSpan.FromSeconds(80);
        L.ExpireIfQuiet();
        Assert.Equal(200, _pc.GpuWatts);
        _clock.Now += TimeSpan.FromSeconds(11);
        L.ExpireIfQuiet();
        Assert.Equal((285, 2), (_pc.GpuWatts, _pc.BoostMode));
    }

    [Fact]
    public void A_restart_with_limits_left_in_place_undoes_them()
    {
        (_pc.GpuWatts, _pc.BoostMode, _pc.Saved) = (200, 0, "285 2");
        L.Recover();
        Assert.Equal((285, 2), (_pc.GpuWatts, _pc.BoostMode));
    }

    [Theory]
    [InlineData(100)] [InlineData(340)] [InlineData(-1)]
    public void Refuses_unsafe_values_and_changes_nothing(int watts)
    {
        Assert.Throws<ArgumentException>(() => L.Lower(watts, true));
        Assert.Equal((285, 2), (_pc.GpuWatts, _pc.BoostMode));
        Assert.Null(_pc.Saved);
    }

    [Theory]
    [InlineData(285, 100, 199)] [InlineData(450, 150, 315)] [InlineData(170, 150, 150)]
    public void Picks_a_limit_that_suits_the_card(int normal, int least, int expected)
    {
        var pc = new Pc { GpuDefaultWatts = normal, GpuLeastWatts = least, GpuWatts = normal };
        new Limits(pc, _clock).Lower(null, true);
        Assert.Equal((expected, 0), (pc.GpuWatts, pc.BoostMode));
    }

    [Theory] [InlineData(null)] [InlineData(200)]
    public void Without_a_card_it_can_limit_only_the_CPU_is_held_back(int? asked)
    {
        var pc = new Pc { GpuDefaultWatts = 0, GpuLeastWatts = 0, GpuWatts = 0 };
        var limits = new Limits(pc, _clock);
        limits.Lower(asked, true);
        Assert.Equal((0, 0), (pc.GpuWatts, pc.BoostMode));
        limits.Restore();
        Assert.Equal((0, 2), (pc.GpuWatts, pc.BoostMode));
    }

    [Fact]
    public void Reads_the_whole_CPU_and_never_the_distance_to_too_hot()
    {
        static string Best(params string[] names) => names.OrderBy(Sensors.Rank).First();
        Assert.Equal("CPU Package", Best("P-Core #1 Distance to TjMax", "P-Core #1", "Core Max", "CPU Package"));
        Assert.Equal("Core (Tctl/Tdie)", Best("CCD1 (Tdie)", "Core (Tctl/Tdie)", "CCDs Max (Tdie)"));
        Assert.Equal(Sensors.Unusable, Sensors.Rank("CPU Core #1 Distance to TjMax"));
    }

    [Theory] [InlineData("ram")] [InlineData("ram off")] [InlineData("ram on")] [InlineData("ram FF0000")]
    public void Other_memory_is_no_fault(string ask) => Assert.Equal("ok none",
        new Commands(L, () => null, () => new Ram(new NoBus("an Intel board"), _ => null, (_, _) => throw new InvalidOperationException("nothing to save"))).Answer(ask));

    [Fact]
    public void Never_raises_a_limit_that_is_already_lower()
    {
        _pc.GpuWatts = 160;
        L.Lower(200, false);
        Assert.Equal(160, _pc.GpuWatts);
    }

    [Theory]
    [InlineData("status", "ok 61.5 normal")] [InlineData("limit 200 noboost", "ok")] [InlineData("limit auto noboost", "ok")] [InlineData("restore", "ok")]
    [InlineData("limit 999 boost", "error the graphics card")] [InlineData("limit x boost", "error unknown")]
    [InlineData("run cmd.exe", "error unknown")] [InlineData("", "error unknown")] [InlineData(null, "error unknown")]
    public void Only_answers_its_short_list(string? ask, string answer) =>
        Assert.StartsWith(answer, new Commands(L, () => 61.54, () => throw new InvalidOperationException("no memory")).Answer(ask));
}
