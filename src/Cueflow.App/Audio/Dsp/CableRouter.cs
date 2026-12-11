using Cueflow.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Cueflow.Audio.Dsp;

/// <summary>
/// Effects for other apps (Spotify, Apple Music, Chrome…). Windows lets nobody process another app's audio
/// in place, and capturing a muted app yields silence, so the chosen apps are sent to a virtual cable
/// (VB-CABLE, Voicemeeter…), Cueflow listens to the cable, runs the effects and plays the result on the
/// real output. Routes are recorded in <see cref="VolumeGuard"/> and undone on every exit path.
/// </summary>
internal sealed class CableRouter : IDisposable
{
    private static readonly string[] CableNames = { "CABLE Input", "VB-Audio", "Voicemeeter Input", "Voicemeeter VAIO", "Virtual Audio Cable", "Line 1" };

    private readonly EffectsEngine _fx;
    private WasapiCapture? _capture;
    private WasapiOut? _out;
    private BufferedWaveProvider? _buffer;
    private EffectsProcessor? _processor;
    private float[] _work = Array.Empty<float>();
    private Timer? _watch;
    private string? _cableId;
    private string[] _apps = Array.Empty<string>();
    private readonly object _gate = new();

    public CableRouter(EffectsEngine fx) => _fx = fx;

    public bool Running => _capture is not null;
    public string? Status { get; private set; }

    public event EventHandler? StatusChanged;

    public record CableDevice(string Id, string Name);

    /// <summary>Render devices that look like a virtual cable (first = best guess).</summary>
    public static List<CableDevice> FindCables()
    {
        var list = new List<CableDevice>();
        try
        {
            using var en = new MMDeviceEnumerator();
            foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                var name = d.FriendlyName;
                if (CableNames.Any(c => name.Contains(c, StringComparison.OrdinalIgnoreCase)))
                    list.Add(new CableDevice(d.ID, name));
                d.Dispose();
            }
        }
        catch (Exception ex) { Log.Warn($"Cable scan: {ex.Message}"); }
        return list;
    }

    /// <summary>Every active render device (the user may pick any as the "cable").</summary>
    public static List<CableDevice> RenderDevices()
    {
        var list = new List<CableDevice>();
        try
        {
            using var en = new MMDeviceEnumerator();
            foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                list.Add(new CableDevice(d.ID, d.FriendlyName));
                d.Dispose();
            }
        }
        catch { }
        return list;
    }

    /// <summary>Starts, restarts or stops the route to match the settings.</summary>
    public void Apply()
    {
        var s = _fx.Current;
        var apps = s.Enabled ? s.RoutedApps.Where(a => !string.IsNullOrWhiteSpace(a)).Select(a => a.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() : Array.Empty<string>();
        // Enumerating audio devices talks to Windows' audio service: skip it when nothing is routed.
        var cableId = apps.Length == 0 ? null : s.CableDeviceId ?? FindCables().FirstOrDefault()?.Id;
        lock (_gate)
        {
            if (apps.Length == 0 || cableId is null)
            {
                Stop();
                SetStatus(apps.Length > 0 ? "nocable" : null);
                return;
            }
            if (Running && cableId == _cableId && apps.SequenceEqual(_apps)) return;
            Stop();
            Start(cableId, apps);
        }
    }

    private void Start(string cableId, string[] apps)
    {
        try
        {
            using var en = new MMDeviceEnumerator();
            var cable = en.GetDevice(cableId);
            var output = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (output.ID == cable.ID)
            {
                SetStatus("cableIsDefault");
                Log.Warn("Effects routing: the cable is the default output; pick another default device");
                return;
            }

            _capture = new WasapiLoopbackCapture(cable);
            var fmt = _capture.WaveFormat;
            if (fmt.BitsPerSample != 32 || fmt.Channels != 2 || fmt.Encoding is not (WaveFormatEncoding.IeeeFloat or WaveFormatEncoding.Extensible))
            {
                // Shared-mode loopback is float on every modern driver; anything else is not worth guessing.
                Log.Warn($"Effects routing: unexpected cable format {fmt}");
                _capture.Dispose(); _capture = null;
                SetStatus("format");
                return;
            }
            var floatFmt = WaveFormat.CreateIeeeFloatWaveFormat(fmt.SampleRate, 2);
            _buffer = new BufferedWaveProvider(floatFmt) { BufferDuration = TimeSpan.FromMilliseconds(500), DiscardOnBufferOverflow = true, ReadFully = true };
            _processor = new EffectsProcessor(_fx, fmt.SampleRate, live: true);
            _capture.DataAvailable += OnData;
            _capture.RecordingStopped += (_, e) => { if (e.Exception is not null) Log.Warn($"Cable capture stopped: {e.Exception.Message}"); };

            _out = new WasapiOut(output, AudioClientShareMode.Shared, true, 40);
            _out.Init(_buffer);

            _cableId = cableId;
            _apps = apps;
            foreach (var app in apps)
            {
                VolumeGuard.RememberRoute(app);   // on disk before the change
                AudioRouting.RouteApp(app, cable.ID);
            }
            _capture.StartRecording();
            _out.Play();
            // New processes of the same app (a browser spawns its audio process on demand).
            _watch = new Timer(_ => { lock (_gate) if (Running) foreach (var a in _apps) Reroute(a); }, null, 3000, 3000);
            Log.Info($"Effects routing: {string.Join(", ", apps)} → {cable.FriendlyName} → effects → {output.FriendlyName} ({fmt.SampleRate} Hz)");
            SetStatus("on");
        }
        catch (Exception ex)
        {
            Log.Warn($"Effects routing failed: {ex.Message}");
            Stop();
            SetStatus("error");
        }
    }

    private void Reroute(string app)
    {
        foreach (var pid in AudioRouting.Pids(app))
        {
            try
            {
                if (AudioRouting.GetProcess(pid) is null) AudioRouting.SetProcess(pid, _cableId);
            }
            catch { }
        }
    }

    private void OnData(object? sender, WaveInEventArgs e)
    {
        var buf = _buffer;
        var proc = _processor;
        if (buf is null || proc is null) return;
        int count = e.BytesRecorded / 4;
        if (_work.Length < count) _work = new float[count];
        Buffer.BlockCopy(e.Buffer, 0, _work, 0, count * 4);
        try { proc.Process(_work, 0, count - count % 2); }
        catch (Exception ex) { Log.Warn($"Effects: {ex.Message}"); }
        // Never let latency pile up: drop what is older than ~120 ms.
        if (buf.BufferedDuration > TimeSpan.FromMilliseconds(120)) buf.ClearBuffer();
        Buffer.BlockCopy(_work, 0, e.Buffer, 0, count * 4);
        buf.AddSamples(e.Buffer, 0, count * 4);
    }

    private void Stop()
    {
        _watch?.Dispose();
        _watch = null;
        if (_capture is not null)
        {
            _capture.DataAvailable -= OnData;
            try { _capture.StopRecording(); } catch { }
            _capture.Dispose();
            _capture = null;
        }
        if (_out is not null)
        {
            try { _out.Stop(); } catch { }
            _out.Dispose();
            _out = null;
        }
        _buffer = null;
        _processor = null;
        foreach (var app in _apps)
            if (AudioRouting.ResetApp(app)) VolumeGuard.ForgetRoute(app);
        if (_apps.Length > 0) VolumeGuard.EnsureRetry();
        _apps = Array.Empty<string>();
        _cableId = null;
    }

    private void SetStatus(string? status)
    {
        if (Status == status) return;
        Status = status;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        lock (_gate) Stop();
    }
}
