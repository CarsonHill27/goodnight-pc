using Goodnight.Core;
using Goodnight.Hardware;
using Goodnight.Helper;

public class LightTests
{
    [Theory]
    [InlineData("#FF5A00", true, true, "FF5A00", false)] [InlineData("rainbow", true, true, "000000", true)]
    [InlineData("rainbow", true, false, "000000", false)] [InlineData("#FF5A00", false, true, "000000", false)]
    [InlineData("nonsense", true, true, "0000FF", false)]
    public void Every_part_gets_the_same_light(string picked, bool lit, bool on, string hex, bool moving)
    {
        var light = Light.From(new Settings { FanLight = picked, FanLightOn = lit }, on);
        Assert.Equal((hex, moving), (light.Hex, light.Moving));
        Assert.Equal(!lit || !on, light.IsDark);
    }

    [Fact]
    public void Rainbow_messages()
    {
        Assert.Equal(new byte[] { 0x28, 3, 2, 0x28, 2, 2, 1, 0 }, Messages.FanRainbow(1)[..8]);
        var board = Board.Messages(new(0, 0, 0, true));
        Assert.All(board.Where(m => m[1] is >= 0x20 and < 0x28), m =>
        {
            Assert.Equal(4, m[11]);
            Assert.Equal((800, 600, 7), (m[22] | m[23] << 8, m[24] | m[25] << 8, m[30]));
        });
    }

    [Theory] [InlineData("ram GG0000")] [InlineData("ram FF00")] [InlineData("ram FF0000 1")] [InlineData("ram colour")]
    public void Helper_only_takes_a_proper_colour(string ask) =>
        Assert.Equal("error unknown request", new Commands(new Limits(new NoMachine(), TimeProvider.System), () => null, () => throw new InvalidOperationException("must not get here")).Answer(ask));

    private sealed class NoMachine : IMachine
    {
        public int GpuWatts { get; set; }
        public int GpuDefaultWatts => 0;
        public int GpuLeastWatts => 0;
        public int BoostMode { get; set; }
        public string? Saved { get; set; }
    }
}
