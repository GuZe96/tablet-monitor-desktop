namespace TabletMonitor;

/// <summary>Goes down when the tablet cannot keep up, climbs back slowly when it can again.</summary>
public sealed class BitrateControl(int max)
{
    const int CooldownMs = 1000; // a full queue produces several signals in a row: they count as one
    const int CalmMs = 5000;
    readonly int _max = max;
    readonly int _min = Math.Min(2_000_000, max);
    long _changedMs = long.MinValue / 2;

    public int Current { get; private set; } = max;

    /// <summary>The new bitrate, or null if it stays the same.</summary>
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
