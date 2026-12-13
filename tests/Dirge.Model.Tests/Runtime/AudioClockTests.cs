using System;
using System.Linq;
using Dirge.Driver;
using Dirge.Runtime;
using NUnit.Framework;

namespace Dirge.Tests.Runtime;

[TestFixture]
public sealed class AudioClockTests
{
    private sealed class FakeTime : TimeProvider
    {
        public long Ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Ticks;
        public void Advance(double seconds) => Ticks += (long)(seconds * TimestampFrequency);
    }

    [TestCase(false, 0)]
    [TestCase(true, 30)]
    public void ClockAdvancesInTheAudioDriversTimeDomain(bool movie, int fps)
    {
        var time = new FakeTime();
        var clock = new AudioClock(fps, time);
        Assert.That(clock.Tick(), Is.Zero);
        time.Advance(2);
        Assert.That(clock.Tick(), Is.EqualTo(movie ? 1.0 / 30 : 2).Within(1e-9));
        time.Advance(0.25);
        Assert.That(clock.ElapsedSinceLastUpdate(), Is.EqualTo(0.25).Within(1e-9));
        clock.Reset();
        Assert.That(clock.ElapsedSinceLastUpdate(), Is.Zero);
        Assert.That(clock.Tick(), Is.Zero, "Load and pause/disable never inherit the preceding interval.");
    }

    [Test]
    public void SlowMovieFramesDoNotExpireTokensBeforeTheirAudioHasMixed()
    {
        var time = new FakeTime();
        var clock = new AudioClock(30, time);
        var system = new DirgeSystem(ProjectBuilder.Minimal("Voice/Token", assetLength: 0.2).Build());
        system.Update(clock.Tick());
        var cue = system.GetEvent("Voice/Token").CreateInstance();
        cue.Start();
        for (int frame = 0; frame < 5; frame++)
        {
            time.Advance(0.4); // Rendering is twelve times slower than the encoded movie.
            system.Update(clock.Tick());
            if (frame == 0)
                Assert.That(system.Commands.Commands.OfType<VoicePlay>().Single().StartSeconds, Is.Zero);
            Assert.That(cue.State, Is.EqualTo(PlaybackState.Playing));
            Assert.That(system.Commands.Commands.OfType<VoiceStop>(), Is.Empty);
            system.Commands.Clear();
        }
        Assert.That(system.Time, Is.EqualTo(5.0 / 30).Within(1e-9));
        time.Advance(0.4);
        system.Update(clock.Tick());
        system.Update(clock.Tick());
        Assert.That(cue.State, Is.EqualTo(PlaybackState.Stopped));
    }

    [TestCase(false, 0)]
    [TestCase(true, 60)]
    public void FixedFpsAloneDoesNotChangeNativeAudioTime(bool movie, int expected)
    {
        Assert.That(AudioClock.MovieFps(movie, new[] { "--fixed-fps", "60" }), Is.EqualTo(expected));
    }

    [Test]
    public void MovieRateUsesTheWriterDefaultOrExplicitFinalFixedFps()
    {
        Assert.That(AudioClock.MovieFps(true, Array.Empty<string>()), Is.EqualTo(60));
        Assert.That(AudioClock.MovieFps(true, new[] { "--fixed-fps", "24", "--write-movie", "take.avi", "--fixed-fps", "30" }), Is.EqualTo(30));
    }
}
