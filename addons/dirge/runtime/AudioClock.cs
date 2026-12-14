using System;

namespace Dirge.Driver;

// Native streams use wall time; Movie Maker audio advances only when its next block is mixed.
internal sealed class AudioClock(bool movie, TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private long? _last;
    private double? _lastMixedSeconds;

    public bool IsMovie { get; } = movie;

    public void Reset()
    {
        _last = null;
        _lastMixedSeconds = null;
    }

    public double ElapsedSinceLastUpdate() => _last is { } last
        ? _time.GetElapsedTime(last).TotalSeconds : 0;

    public double Tick(double mixedSeconds = 0)
    {
        long now = _time.GetTimestamp();
        double elapsed = IsMovie
            ? _lastMixedSeconds is { } mixed ? Math.Max(0, mixedSeconds - mixed) : 0
            : _last is { } last ? _time.GetElapsedTime(last, now).TotalSeconds : 0;
        _last = now;
        _lastMixedSeconds = mixedSeconds;
        return elapsed;
    }
}
