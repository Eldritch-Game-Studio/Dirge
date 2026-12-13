using System;

namespace Dirge.Driver;

// Movie Maker mixes one unscaled fixed audio block per frame, not one wall-clock interval.
internal sealed class AudioClock(int movieFps, TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly double _movieStep = movieFps > 0 ? 1.0 / movieFps : 0;
    private long? _last;

    public bool IsMovie => _movieStep > 0;

    public void Reset() => _last = null;

    public double ElapsedSinceLastUpdate() => _last is { } last
        ? _time.GetElapsedTime(last).TotalSeconds : 0;

    public double Tick()
    {
        long now = _time.GetTimestamp();
        double elapsed = _last is { } last
            ? IsMovie ? _movieStep : _time.GetElapsedTime(last, now).TotalSeconds
            : 0;
        _last = now;
        return elapsed;
    }

    public static int MovieFps(bool writingMovie, string[] arguments)
    {
        if (!writingMovie) return 0; // --fixed-fps alone does not change the native audio driver's clock.
        int fps = 60; // Godot's --write-movie default; the editor passes its setting as --fixed-fps.
        for (int i = 0; i + 1 < arguments.Length; i++)
            if (arguments[i] == "--fixed-fps" && int.TryParse(arguments[++i], out int value) && value > 0)
                fps = value;
        return fps;
    }
}
