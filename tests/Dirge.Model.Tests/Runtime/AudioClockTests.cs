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

    [TestCase(false)]
    [TestCase(true)]
    public void ClockAdvancesInTheAudioDriversTimeDomain(bool movie)
    {
        var time = new FakeTime();
        var clock = new AudioClock(movie, time);
        Assert.That(clock.Tick(), Is.Zero);
        time.Advance(2);
        Assert.That(clock.Tick(1.0 / 30), Is.EqualTo(movie ? 1.0 / 30 : 2).Within(1e-9));
        time.Advance(0.25);
        Assert.That(clock.ElapsedSinceLastUpdate(), Is.EqualTo(0.25).Within(1e-9));
        clock.Reset();
        Assert.That(clock.ElapsedSinceLastUpdate(), Is.Zero);
        Assert.That(clock.Tick(100), Is.Zero, "Load and pause/disable never inherit the preceding interval.");
    }

    [Test]
    public void SlowMovieFramesDoNotExpireTokensBeforeTheirAudioHasMixed()
    {
        var time = new FakeTime();
        var clock = new AudioClock(true, time);
        var system = new DirgeSystem(ProjectBuilder.Minimal("Voice/Token", assetLength: 0.2).Build());
        system.Update(clock.Tick());
        var cue = system.GetEvent("Voice/Token").CreateInstance();
        cue.Start();
        for (int frame = 0; frame < 5; frame++)
        {
            time.Advance(0.4); // Rendering is twelve times slower than the encoded movie.
            system.Update(clock.Tick((frame + 1.0) / 30));
            if (frame == 0)
                Assert.That(system.Commands.Commands.OfType<VoicePlay>().Single().StartSeconds, Is.Zero);
            Assert.That(cue.State, Is.EqualTo(PlaybackState.Playing));
            Assert.That(system.Commands.Commands.OfType<VoiceStop>(), Is.Empty);
            system.Commands.Clear();
        }
        Assert.That(system.Time, Is.EqualTo(5.0 / 30).Within(1e-9));
        time.Advance(0.4);
        system.Update(clock.Tick(6.0 / 30));
        system.Update(clock.Tick(7.0 / 30));
        Assert.That(cue.State, Is.EqualTo(PlaybackState.Stopped));
    }

    [Test]
    public void MovieClockFollowsMixedSamplesEvenWhenTheRingBufferOrMeterDoesNotDrain()
    {
        var time = new FakeTime();
        var clock = new AudioClock(true, time);
        Assert.That(clock.Tick(100), Is.Zero);
        time.Advance(10);
        Assert.That(clock.Tick(100.025), Is.EqualTo(0.025).Within(1e-9));
        Assert.That(clock.Tick(100.025), Is.Zero, "Wall time cannot advance audio that was not mixed.");
        clock.Reset();
        Assert.That(clock.Tick(200), Is.Zero);
        Assert.That(clock.Tick(200.05), Is.EqualTo(0.05).Within(1e-9));
    }
}
