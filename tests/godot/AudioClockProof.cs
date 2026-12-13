using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Dirge.Driver;
using Dirge.Project;
using Dirge.Runtime;
using Godot;

namespace DirgeDemo;

// Run both normally and with --fixed-fps 30 --write-movie PATH; deliberately render slowly.
public partial class AudioClockProof : Node
{
    private DirgeServer _server = null!;
    private readonly Stopwatch _wall = new();
    private readonly List<double> _starts = new();
    private int _frame;
    private double _initialTime;
    private bool _movie;
    private double _oldTimeScale;
    private long _firstTick, _lastTick;

    public override void _Ready()
    {
        _movie = Engine.GetWriteMoviePath().Length > 0;
        _oldTimeScale = Engine.TimeScale;
        Engine.TimeScale = 0.5; // Native audio, including Movie Maker, is not scaled with gameplay.
        _server = new DirgeServer { MeterLoudness = false };
        AddChild(_server);
        var project = new AudioProject();
        var master = new Bus { Name = "Master" };
        project.Mixer.Buses.Add(master);
        var ev = new AudioEvent { Path = "Test/Token", Bus = master.Id };
        var track = new Track();
        track.Instruments.Add(new ProgrammerInstrument { Key = "token" });
        ev.Tracks.Add(track);
        project.Events.Add(ev);
        _server.Load(project);
        var pcm = new byte[48000 / 5 * 2];
        for (int i = 0; i < pcm.Length / 2; i++)
        {
            short sample = (short)(8000 * Math.Sin(2 * Math.PI * 440 * i / 48000));
            pcm[2 * i] = (byte)sample;
            pcm[2 * i + 1] = (byte)(sample >> 8);
        }
        _server.Assets.Register("clock-token", new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = 48000, Data = pcm,
        });
        _server.CommandsEmitted += commands =>
        {
            _lastTick = Stopwatch.GetTimestamp();
            if (_firstTick == 0) _firstTick = _lastTick;
            foreach (var command in commands)
                if (command is VoicePlay play) _starts.Add(play.StartSeconds);
        };
    }

    public override void _Process(double delta)
    {
        if (++_frame == 1) return; // Let the server establish its initial tick.
        if (_frame == 2)
        {
            _initialTime = _server.System.Time;
            _wall.Start();
        }
        if (_frame == 3)
        {
            // A mutation between slow frames must not inherit a wall-clock offset in a movie.
            var cue = _server.System.GetEvent("Test/Token").CreateInstance();
            cue.CallbackMask |= CallbackMask.ProgrammerSound;
            cue.Callback += (_, callback) =>
            {
                if (callback is ProgrammerSoundCallback request) request.Asset = new AssetRef("clock-token");
            };
            cue.Start();
            cue.Release();
        }
        if (_frame <= 13)
        {
            Thread.Sleep(100);
            return;
        }
        double elapsed = _server.System.Time - _initialTime;
        double expected = _movie ? 12 * delta / Engine.TimeScale : Stopwatch.GetElapsedTime(_firstTick, _lastTick).TotalSeconds;
        bool passed = Math.Abs(elapsed - expected) < 0.06 && _starts.Count == 1
            && (!_movie || Math.Abs(_starts[0]) < 0.000001);
        GD.Print($"DIRGE_AUDIO_CLOCK {(_movie ? "movie" : "native")} {(passed ? "PASS" : "FAIL")} model={elapsed:F6} expected={expected:F6} wall={_wall.Elapsed.TotalSeconds:F6} starts={string.Join(",", _starts)}");
        Engine.TimeScale = _oldTimeScale;
        GetTree().Quit(passed ? 0 : 1);
    }
}
