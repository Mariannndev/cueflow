using System.Diagnostics;
using Cueflow.Core;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace Cueflow.Audio;

/// <summary>
/// Captures what Windows plays (WASAPI loopback, shared mode) and turns it into
/// bass / mid / high energies, a kick pulse and a log spectrum. Audio is analysed in RAM only:
/// nothing is recorded or written anywhere, and the microphone is never opened.
///
/// Threading: the capture thread runs the FFT and stores raw results under a lock;
/// a single render consumer calls <see cref="GetFrame"/> to get a smoothed, faded frame.
/// When nothing is audible the FFT is skipped, and <see cref="AudioResumed"/> wakes renderers
/// that stopped at idle, so the app costs ~0 CPU in silence.
/// </summary>
internal sealed class LoopbackAnalyzer : IDisposable
{
    public const int FftSize = 2048;
    public const int Hop = 512;
    public const int BandCount = 32;

    private const float SilenceRms = 1e-4f;        // ≈ -80 dBFS
    private const double SilenceHoldSeconds = 0.25;
    private const double FadeOutSeconds = 1.2;
    private const double FadeInSeconds = 0.15;

    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly DeviceWatcher _watcher;
    private readonly Fft _fft = new(FftSize);

    // Capture-thread state.
    private readonly float[] _ring = new float[FftSize];
    private int _ringPos;
    private int _sinceHop;
    private double _hopSumSq;
    private readonly float[] _re = new float[FftSize];
    private readonly float[] _im = new float[FftSize];
    private int _sampleRate = 48000;

    // Shared raw results (guarded by _gate).
    private readonly object _gate = new();
    private float _rawBass, _rawMid, _rawHigh, _rawLevel;
    private readonly float[] _rawBands = new float[BandCount];
    private long _lastAudible;     // Stopwatch timestamp
    private bool _consumerIdle = true;

    // Render-consumer state.
    private long _lastFrameTs;
    private float _fade, _pulse, _bassAvg;
    private float _sBass, _sMid, _sHigh, _sLevel;
    private float _peakBass = 1f, _peakMid = 1f, _peakHigh = 1f, _peakLevel = 0.05f;
    private readonly float[] _sBands = new float[BandCount];
    private readonly float[] _peakBands = Enumerable.Repeat(1f, BandCount).ToArray();
    private AudioFrame _lastFrame = AudioFrame.Silent;

    private WasapiLoopbackCapture? _capture;
    private System.Threading.Timer? _retry;
    private bool _disposed;

    public LoopbackAnalyzer()
    {
        _watcher = new DeviceWatcher(this);
        _enumerator.RegisterEndpointNotificationCallback(_watcher);
    }

    /// <summary>MMDevice id to analyse; null follows the Windows default output (incl. Sonar / Voicemeeter virtual outputs).</summary>
    public string? PreferredDeviceId { get; set; }

    public float Sensitivity { get; set; } = 1f;

    public string? CurrentDeviceName { get; private set; }

    /// <summary>Raised on the UI thread when sound appears after the consumer reported idle.</summary>
    public event EventHandler? AudioResumed;

    /// <summary>Raised on the UI thread when the captured output device changes.</summary>
    public event EventHandler? DeviceChanged;

    public static IReadOnlyList<(string Id, string Name)> ListOutputDevices()
    {
        using var e = new MMDeviceEnumerator();
        return e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
            .Select(d => (d.ID, d.FriendlyName))
            .ToList();
    }

    public void Start() => Restart("start");

    private readonly object _energyGate = new();
    private double _energySum;
    private long _energyHops;

    /// <summary>Mean square of what Windows played since the last call (-1: nothing was captured).</summary>
    public double TakeEnergy()
    {
        lock (_energyGate)
        {
            double r = _energyHops == 0 ? -1 : _energySum / _energyHops;
            _energySum = 0;
            _energyHops = 0;
            return r;
        }
    }

    private void Restart(string reason)
    {
        if (_disposed) return;
        StopCapture();

        try
        {
            MMDevice? device = null;
            if (!string.IsNullOrEmpty(PreferredDeviceId))
            {
                try
                {
                    var d = _enumerator.GetDevice(PreferredDeviceId);
                    if (d.State == DeviceState.Active) device = d;
                }
                catch { /* unplugged headset etc.: fall back to default */ }
            }
            device ??= _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

            var capture = new WasapiLoopbackCapture(device);
            _sampleRate = capture.WaveFormat.SampleRate;
            capture.DataAvailable += OnData;
            capture.RecordingStopped += OnStopped;
            capture.StartRecording();
            _capture = capture;
            CurrentDeviceName = device.FriendlyName;
            Log.Info($"Loopback capture on '{device.FriendlyName}' ({capture.WaveFormat}) [{reason}]");
            Post(() => DeviceChanged?.Invoke(this, EventArgs.Empty));
        }
        catch (Exception ex)
        {
            CurrentDeviceName = null;
            Log.Warn($"Loopback capture unavailable ({ex.Message}); retrying in 3 s");
            ScheduleRestart("retry", 3000);
        }
    }

    private void ScheduleRestart(string reason, int delayMs)
    {
        _retry?.Dispose();
        _retry = new System.Threading.Timer(_ => Post(() => Restart(reason)), null, delayMs, Timeout.Infinite);
    }

    private void OnStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null && !_disposed)
        {
            // Typical: USB / wireless headset (e.g. a 2.4 GHz dongle) unplugged, or exclusive mode taken.
            Log.Warn($"Loopback stopped: {e.Exception.Message}");
            ScheduleRestart("device lost", 1500);
        }
    }

    private void StopCapture()
    {
        var c = _capture;
        _capture = null;
        if (c is null) return;
        c.DataAvailable -= OnData;
        c.RecordingStopped -= OnStopped;
        try { c.StopRecording(); } catch { }
        try { c.Dispose(); } catch { }
    }

    // ---------- capture thread ----------

    private void OnData(object? sender, WaveInEventArgs e)
    {
        if (sender is not WasapiLoopbackCapture cap || e.BytesRecorded == 0) return;
        var fmt = cap.WaveFormat;
        int channels = Math.Max(1, fmt.Channels);
        int bytesPerSample = fmt.BitsPerSample / 8;
        int frameBytes = bytesPerSample * channels;
        int frames = e.BytesRecorded / frameBytes;
        // Shared-mode loopback is float32 in practice; 16-bit PCM handled for odd drivers.
        bool isFloat = fmt.BitsPerSample == 32 &&
                       (fmt.Encoding == WaveFormatEncoding.IeeeFloat || fmt.Encoding == WaveFormatEncoding.Extensible);
        var span = e.Buffer.AsSpan(0, frames * frameBytes);

        for (int f = 0; f < frames; f++)
        {
            float sum = 0;
            int baseOff = f * frameBytes;
            for (int c = 0; c < channels; c++)
            {
                int off = baseOff + c * bytesPerSample;
                sum += isFloat
                    ? BitConverter.ToSingle(span.Slice(off, 4))
                    : bytesPerSample == 2 ? BitConverter.ToInt16(span.Slice(off, 2)) / 32768f : 0f;
            }
            float s = sum / channels;
            _ring[_ringPos] = s;
            _ringPos = (_ringPos + 1) & (FftSize - 1);
            _hopSumSq += s * s;

            if (++_sinceHop >= Hop)
            {
                float rms = (float)Math.Sqrt(_hopSumSq / Hop);
                lock (_energyGate) { _energySum += _hopSumSq / Hop; _energyHops++; }
                _sinceHop = 0;
                _hopSumSq = 0;
                AnalyzeHop(rms);
            }
        }
    }

    private void AnalyzeHop(float rms)
    {
        if (rms < SilenceRms)
            return; // silence: no FFT, GetFrame will fade out by itself

        for (int i = 0; i < FftSize; i++)
        {
            _re[i] = _ring[(_ringPos + i) & (FftSize - 1)] * _fft.Window[i];
            _im[i] = 0;
        }
        _fft.Forward(_re, _im);

        float binHz = (float)_sampleRate / FftSize;
        float bass = BandEnergy(20, 120, binHz);
        float mid = BandEnergy(250, 2000, binHz);
        float high = BandEnergy(2000, 12000, binHz);

        bool wake;
        lock (_gate)
        {
            _rawBass = bass;
            _rawMid = mid;
            _rawHigh = high;
            _rawLevel = rms;
            const float fMin = 30f, fMax = 16000f;
            for (int b = 0; b < BandCount; b++)
            {
                float lo = fMin * MathF.Pow(fMax / fMin, (float)b / BandCount);
                float hi = fMin * MathF.Pow(fMax / fMin, (float)(b + 1) / BandCount);
                _rawBands[b] = BandEnergy(lo, hi, binHz);
            }
            _lastAudible = Stopwatch.GetTimestamp();
            wake = _consumerIdle;
            _consumerIdle = false;
        }

        if (wake)
            Post(() => AudioResumed?.Invoke(this, EventArgs.Empty));
    }

    private float BandEnergy(float loHz, float hiHz, float binHz)
    {
        int lo = Math.Max(1, (int)(loHz / binHz));
        int hi = Math.Min(FftSize / 2 - 1, Math.Max(lo, (int)Math.Ceiling(hiHz / binHz)));
        double acc = 0;
        for (int k = lo; k <= hi; k++)
            acc += Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]);
        return (float)(acc / (hi - lo + 1));
    }

    // ---------- render consumer ----------

    /// <summary>Smoothed, normalised, silence-faded frame. Call once per rendered frame from one thread.</summary>
    public AudioFrame GetFrame()
    {
        // Several consumers (tray on the UI thread, Edge Light on its render thread) share one smoother.
        lock (_consumerGate) return GetFrameCore();
    }

    private readonly object _consumerGate = new();

    private AudioFrame GetFrameCore()
    {
        long now = Stopwatch.GetTimestamp();
        double dt = _lastFrameTs == 0 ? 1.0 / 60 : (now - _lastFrameTs) / (double)Stopwatch.Frequency;
        if (dt < 0.004) return _lastFrame; // several consumers in the same frame share one result
        dt = Math.Min(dt, 0.3); // low-FPS consumers (Optimized mode) still fade out in real time
        _lastFrameTs = now;

        float bass, mid, high, level;
        Span<float> bands = stackalloc float[BandCount];
        long lastAudible;
        lock (_gate)
        {
            bass = _rawBass; mid = _rawMid; high = _rawHigh; level = _rawLevel;
            _rawBands.CopyTo(bands);
            lastAudible = _lastAudible;
        }

        bool silent = lastAudible == 0 || (now - lastAudible) / (double)Stopwatch.Frequency > SilenceHoldSeconds;
        if (silent)
        {
            bass = mid = high = level = 0;
            bands.Clear();
            _fade = (float)Math.Max(0, _fade - dt / FadeOutSeconds);
        }
        else
        {
            _fade = (float)Math.Min(1, _fade + dt / FadeInSeconds);
        }

        // Automatic gain: divide by a slowly decaying peak so quiet and loud masters both fill 0..1.
        float decay = (float)Math.Pow(0.5, dt / 4.0); // peak half-life 4 s
        float nb = Normalize(bass, ref _peakBass, decay, 0.5f);
        float nm = Normalize(mid, ref _peakMid, decay, 0.2f);
        float nh = Normalize(high, ref _peakHigh, decay, 0.05f);
        float nl = Normalize(level, ref _peakLevel, decay, 0.01f);

        // Kick detection: bass jumps above its short-term average.
        float avgK = (float)(1 - Math.Exp(-dt / 0.45));
        float threshold = 0.16f / Math.Clamp(Sensitivity, 0.25f, 3f);
        if (!silent && nb > 0.45f && nb - _bassAvg > threshold)
            _pulse = 1f;
        _bassAvg += (nb - _bassAvg) * avgK;
        _pulse *= (float)Math.Exp(-dt / 0.18);

        _sBass = Smooth(_sBass, nb, dt, 0.02, 0.12);
        _sMid = Smooth(_sMid, nm, dt, 0.05, 0.35);   // mids/highs drift slowly in quiet verses
        _sHigh = Smooth(_sHigh, nh, dt, 0.05, 0.35);
        _sLevel = Smooth(_sLevel, nl, dt, 0.03, 0.25);

        var outBands = new float[BandCount];
        for (int b = 0; b < BandCount; b++)
        {
            float v = Normalize(bands[b], ref _peakBands[b], decay, 0.05f);
            _sBands[b] = Smooth(_sBands[b], v, dt, 0.02, 0.2);
            outBands[b] = _sBands[b] * _fade;
        }

        bool idle = silent && _fade <= 0f && _pulse < 0.01f;
        if (idle)
        {
            lock (_gate) _consumerIdle = true;
            _lastFrameTs = 0;
        }

        _lastFrame = new AudioFrame(
            _sLevel * _fade, _sBass * _fade, _sMid * _fade, _sHigh * _fade,
            _pulse * _fade, _fade, idle, outBands);
        return _lastFrame;
    }

    private static float Normalize(float value, ref float peak, float decay, float minPeak)
    {
        peak = Math.Max(Math.Max(value, peak * decay), minPeak);
        return Math.Clamp(value / peak, 0f, 1f);
    }

    private static float Smooth(float current, float target, double dt, double attack, double release)
    {
        double tau = target > current ? attack : release;
        return current + (target - current) * (float)(1 - Math.Exp(-dt / tau));
    }

    private void Post(Action a)
    {
        if (_ui is null) a();
        else _ui.Post(_ => { if (!_disposed) a(); }, null);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _retry?.Dispose();
        try { _enumerator.UnregisterEndpointNotificationCallback(_watcher); } catch { }
        StopCapture();
        _enumerator.Dispose();
    }

    /// <summary>
    /// Follows default-output switches (headset ↔ speakers, Sonar / Voicemeeter virtual devices).
    /// COM calls this on its own thread, so we only post a debounced restart.
    /// </summary>
    private sealed class DeviceWatcher : IMMNotificationClient
    {
        private readonly LoopbackAnalyzer _owner;
        public DeviceWatcher(LoopbackAnalyzer owner) => _owner = owner;

        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
        {
            if (flow == DataFlow.Render && role == Role.Multimedia && string.IsNullOrEmpty(_owner.PreferredDeviceId))
                _owner.ScheduleRestart("default output changed", 300);
        }

        public void OnDeviceStateChanged(string deviceId, DeviceState newState)
        {
            if (newState == DeviceState.Active && deviceId == _owner.PreferredDeviceId)
                _owner.ScheduleRestart("preferred output is back", 300);
        }

        public void OnDeviceAdded(string pwstrDeviceId) { }
        public void OnDeviceRemoved(string deviceId) { }
        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }
    }
}
