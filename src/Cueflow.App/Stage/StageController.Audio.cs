using System.Text.Json;
using System.Windows.Threading;
using Cueflow.Audio;

namespace Cueflow.Stage;

/// <summary>
/// The sound, as numbers, for the page's visualizer and moving backgrounds: about 30 frames a second, only while
/// one of them asks for it, the stage is in sight and something is heard. Nothing is recorded.
/// </summary>
internal sealed partial class StageController
{
    private Func<AudioFrame>? _audioFrame;
    private readonly HashSet<string> _audioWanted = new();
    private DispatcherTimer? _audioTimer;
    private bool _audioIdleSent;
    private double[] _bands = Array.Empty<double>();

    public void UseAudio(Func<AudioFrame> frame) => _audioFrame = frame;

    private void OnAudioWanted(string? who, bool on)
    {
        if (string.IsNullOrEmpty(who)) return;
        if (on) _audioWanted.Add(who); else _audioWanted.Remove(who);
        AudioTimer();
    }

    private void AudioTimer()
    {
        bool run = !_covered && !_config.Current.GameMode && _audioFrame is not null && _audioWanted.Count > 0 && _window is not null;
        if (run && _audioTimer is null)
        {
            _audioTimer = new DispatcherTimer(DispatcherPriority.Render, _ui) { Interval = TimeSpan.FromMilliseconds(33) };
            _audioTimer.Tick += (_, _) => Core.Safe.Run("Stage audio", SendAudio);
        }
        if (_audioTimer is null) return;
        _audioTimer.Interval = TimeSpan.FromMilliseconds(Core.PowerSaver.ShouldOptimize(_config.Current) ? 66 : 33);
        if (run) _audioTimer.Start(); else _audioTimer.Stop();
    }

    private void SendAudio()
    {
        if (_window is null || !_pageReady || _covered || _audioFrame is null) return;
        var f = _audioFrame();
        if (f.IsIdle)
        {
            if (_audioIdleSent) return; // one quiet frame, then nothing until the sound is back
            _audioIdleSent = true;
        }
        else _audioIdleSent = false;
        // Serialize the frame directly. The sampled bands never escape this synchronous call.
        static double R(float v) => float.IsFinite(v) ? Math.Round(Math.Clamp(v, 0f, 1f), 3) : 0;
        if (_bands.Length != f.Bands.Length) _bands = new double[f.Bands.Length];
        for (int i = 0; i < _bands.Length; i++) _bands[i] = R(f.Bands[i]);
        _window.SendJson(JsonSerializer.Serialize(new
        {
            type = "audio", level = R(f.Level), bass = R(f.Bass), mid = R(f.Mid),
            high = R(f.High), pulse = R(f.Pulse), bands = _bands,
        }));
    }
}
