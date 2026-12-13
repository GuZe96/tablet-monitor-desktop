using TabletMonitor;

namespace TabletMonitor.Tests;

public class BitrateControlTests
{
    [Fact]
    public void Goes_down_when_the_queue_fills_but_not_twice_in_a_row()
    {
        var c = new BitrateControl(20_000_000);
        Assert.Equal(14_000_000, c.Congested(10_000));
        Assert.Null(c.Congested(10_500));
        Assert.Equal(9_800_000, c.Congested(11_000));
        for (long t = 12_000; t < 40_000; t += 1000) c.Congested(t);
        Assert.Equal(2_000_000, c.Current);
    }

    [Fact]
    public void Climbs_back_slowly_to_the_maximum()
    {
        var c = new BitrateControl(20_000_000);
        c.Congested(10_000);
        Assert.Null(c.Tick(14_999));
        Assert.Equal(16_000_000, c.Tick(15_000));
        Assert.Null(c.Tick(16_000));
        for (long t = 20_000; t < 60_000; t += 1000) c.Tick(t);
        Assert.Equal(20_000_000, c.Current);
        Assert.Null(c.Tick(90_000));
    }
}
