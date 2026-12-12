namespace TabletMonitor;

/// <summary>Scende quando il tablet non sta al passo, risale con calma quando torna a farcela.</summary>
public sealed class BitrateControl(int max)
{
    const int CooldownMs = 1000; // una coda piena produce più segnali di fila: contano uno
    const int CalmMs = 5000;
    readonly int _max = max;
    readonly int _min = Math.Min(2_000_000, max);
    long _changedMs = long.MinValue / 2;

    public int Current { get; private set; } = max;

    /// <summary>Il nuovo bitrate, o null se resta quello di prima.</summary>
    public int? Congested(long ms) => ms - _changedMs < CooldownMs ? null : Change((int)(Current * 7L / 10), ms);

    public int? Tick(long ms) => ms - _changedMs < CalmMs ? null : Change(Current + _max / 10, ms);

    int? Change(int wanted, long ms)
    {
        wanted = Math.Clamp(wanted, _min, _max);
        if (wanted == Current) return null;
        _changedMs = ms;
        return Current = wanted;
    }
}
