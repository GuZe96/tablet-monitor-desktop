using TabletMonitor;

namespace TabletMonitor.Tests;

public class BitrateControlTests
{
    [Fact]
    public void Scende_quando_la_coda_si_riempie_ma_non_due_volte_di_fila()
    {
        var c = new BitrateControl(20_000_000);
        Assert.Equal(14_000_000, c.Congested(10_000));
        Assert.Null(c.Congested(10_500));
        Assert.Equal(9_800_000, c.Congested(11_000));
        for (long t = 12_000; t < 40_000; t += 1000) c.Congested(t);
        Assert.Equal(2_000_000, c.Current);
    }

    [Fact]
    public void Risale_con_calma_fino_al_massimo()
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
