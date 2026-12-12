using Cueflow.Core;
using NAudio.Vorbis;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Cueflow.Media.Local;

internal enum RepeatMode { Off, All, One }

/// <summary>
/// Plays local files (WASAPI shared output, Media Foundation decoders + Vorbis) with a queue,
/// listening history for "Back", repeat modes and the optional start at 0:15.
/// </summary>
internal sealed class LocalFileProvider : IMediaProvider
{
    public const string SourceId = "local";
    private static readonly TimeSpan IntroSkip = TimeSpan.FromSeconds(15);

    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private readonly LocalLibrary _library;
    private readonly List<LocalTrack> _queue = new();
    private readonly Stack<LocalTrack> _history = new();

    private WasapiOut? _out;
    private WaveStream? _reader;
    private VolumeSampleProvider? _volumeProvider;
    private int _index = -1;
    private bool _userStopped;
    private float _volume = 0.8f;
    private TrackInfo? _track;

    public LocalFileProvider(LocalLibrary library) => _library = library;

    public string Name => "Local files";
    public LocalLibrary Library => _library;

    /// <summary>Real-time effects for this playback (Module 7).</summary>
    public Audio.Dsp.EffectsEngine? Effects { get; set; }

    public bool StartAt15 { get; set; }
    public RepeatMode Repeat { get; set; }

    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            if (_volumeProvider is not null) _volumeProvider.Volume = _volume;
        }
    }

    public IReadOnlyList<LocalTrack> Queue => _queue;
    public int QueueIndex => _index;
    public LocalTrack? Current => _index >= 0 && _index < _queue.Count ? _queue[_index] : null;

    public TrackInfo? Track => _track;
    public PlayState State => _out?.PlaybackState switch
    {
        PlaybackState.Playing => PlayState.Playing,
        PlaybackState.Paused => PlayState.Paused,
        _ => Current is null ? PlayState.Stopped : PlayState.Paused,
    };
    public TimeSpan Position => _reader?.CurrentTime ?? TimeSpan.Zero;
    public TimeSpan Duration => _reader?.TotalTime ?? Current?.Duration ?? TimeSpan.Zero;

    public IReadOnlyList<MediaSourceInfo> Sources => new[] { new MediaSourceInfo(SourceId, Name, State, true) };
    public string? ActiveSourceId => SourceId;
    public string? PinnedSourceId { get; set; }

    public event EventHandler? Changed;
#pragma warning disable CS0067 // a single local source never conflicts with itself
    public event EventHandler<(MediaSourceInfo A, MediaSourceInfo B)>? SourceConflict;
#pragma warning restore CS0067

    public Task InitializeAsync() => Task.CompletedTask;

    // ---------- queue ----------

    public void PlayList(IReadOnlyList<LocalTrack> tracks, int startIndex)
    {
        if (tracks.Count == 0) return;
        _queue.Clear();
        _queue.AddRange(tracks);
        PlayIndex(Math.Clamp(startIndex, 0, tracks.Count - 1));
    }

    public void PlayNext(LocalTrack t)
    {
        if (Current is null) { PlayList(new[] { t }, 0); return; }
        _queue.Insert(_index + 1, t);
        RaiseChanged();
    }

    public void AddToQueue(LocalTrack t)
    {
        _queue.Add(t);
        if (Current is null) PlayIndex(_queue.Count - 1);
        else RaiseChanged();
    }

    public void RemoveFromQueue(int i)
    {
        if (i < 0 || i >= _queue.Count) return;
        if (i == _index)
        {
            _queue.RemoveAt(i);
            if (_queue.Count == 0) { Stop(); _index = -1; RaiseChanged(); return; }
            PlayIndex(Math.Min(i, _queue.Count - 1));
            return;
        }
        _queue.RemoveAt(i);
        if (i < _index) _index--;
        RaiseChanged();
    }

    public void MoveInQueue(int from, int to)
    {
        if (from < 0 || from >= _queue.Count || to < 0 || to >= _queue.Count || from == to) return;
        var t = _queue[from];
        _queue.RemoveAt(from);
        _queue.Insert(to, t);
        if (_index == from) _index = to;
        else if (from < _index && to >= _index) _index--;
        else if (from > _index && to <= _index) _index++;
        RaiseChanged();
    }

    public void PlayQueueIndex(int i)
    {
        if (i >= 0 && i < _queue.Count) PlayIndex(i);
    }

    private void PlayIndex(int i, bool recordHistory = true)
    {
        if (recordHistory && Current is { } prev && i != _index)
        {
            _history.Push(prev);
            if (_history.Count > 200) TrimHistory();
        }

        _index = i;
        var t = _queue[i];
        Stop();
        try
        {
            _reader = Open(t.Path);
            if (StartAt15 && _reader.TotalTime > IntroSkip + TimeSpan.FromSeconds(10))
                _reader.CurrentTime = IntroSkip;

            ISampleProvider samples = _reader.ToSampleProvider();
            if (Effects is { } fx) samples = fx.Wrap(samples);
            _volumeProvider = new VolumeSampleProvider(samples) { Volume = _volume };

            _out = Output();
            _out.PlaybackStopped += OnPlaybackStopped;
            _out.Init(_volumeProvider);
            _userStopped = false;
            _out.Play();
            Log.Info($"Local: playing {t.Path}");
        }
        catch (Exception ex)
        {
            Log.Warn($"Cannot play {t.Path}: {ex.Message}");
            Stop();
        }

        _track = new TrackInfo(t.Title, t.Artist, t.Album, _library.GetCover(t.Path), SourceId);
        RaiseChanged();
    }

    private string? _deviceId;

    /// <summary>The Windows output device for own files (MMDevice id); null = the Windows default. A track that
    /// plays moves over at once, where it is.</summary>
    public string? DeviceId
    {
        get => _deviceId;
        set
        {
            if (value == _deviceId) return;
            _deviceId = value;
            if (_out is not { } old || _volumeProvider is null) return;
            var state = old.PlaybackState;
            old.PlaybackStopped -= OnPlaybackStopped;
            try { old.Stop(); } catch { }
            old.Dispose();
            try
            {
                _out = Output();
                _out.PlaybackStopped += OnPlaybackStopped;
                _out.Init(_volumeProvider);
                if (state == PlaybackState.Playing) _out.Play();
            }
            catch (Exception ex) { Log.Warn($"Local: output device: {ex.Message}"); _out = null; }
            RaiseChanged();
        }
    }

    private WasapiOut Output()
    {
        if (_deviceId is { Length: > 0 } id)
        {
            try
            {
                using var en = new NAudio.CoreAudioApi.MMDeviceEnumerator();
                var d = en.GetDevice(id);
                if (d.State == NAudio.CoreAudioApi.DeviceState.Active)
                    return new WasapiOut(d, NAudio.CoreAudioApi.AudioClientShareMode.Shared, useEventSync: true, latency: 120);
            }
            catch (Exception ex) { Log.Info($"Local: chosen device unavailable, playing to the default ({ex.GetType().Name})"); }
        }
        return new WasapiOut(NAudio.CoreAudioApi.AudioClientShareMode.Shared, useEventSync: true, latency: 120);
    }

    private static WaveStream Open(string path)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".ogg")
            return new VorbisWaveReader(path);
        // Media Foundation: mp3, flac (Win10 1709+), wav, m4a/aac, wma; opus with the Web Media Extensions.
        return new MediaFoundationReader(path);
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (!ReferenceEquals(sender, _out)) return;
        if (e.Exception is not null) Log.Warn($"Local playback error: {e.Exception.Message}");
        if (_userStopped) return;
        Post(() => Advance(auto: true));
    }

    private void Advance(bool auto)
    {
        if (_queue.Count == 0) return;
        if (auto && Repeat == RepeatMode.One) { PlayIndex(_index, recordHistory: false); return; }
        int next = _index + 1;
        if (next >= _queue.Count)
        {
            if (Repeat == RepeatMode.All || !auto) next = 0;
            else { Stop(); RaiseChanged(); return; }
        }
        PlayIndex(next);
    }

    // ---------- IMediaProvider controls ----------

    public Task PlayPauseAsync()
    {
        if (_out is null)
        {
            if (Current is not null) PlayIndex(_index, recordHistory: false);
            return Task.CompletedTask;
        }
        if (_out.PlaybackState == PlaybackState.Playing) _out.Pause();
        else _out.Play();
        RaiseChanged();
        return Task.CompletedTask;
    }

    public Task PauseAsync()
    {
        Pause();
        return Task.CompletedTask;
    }

    public void Pause()
    {
        if (_out?.PlaybackState == PlaybackState.Playing)
        {
            _out.Pause();
            RaiseChanged();
        }
    }

    public Task NextAsync()
    {
        Advance(auto: false);
        return Task.CompletedTask;
    }

    /// <summary>Back: restart the track if past 3 s, else go to the previously heard track (history).</summary>
    public Task PreviousAsync()
    {
        if (Position > TimeSpan.FromSeconds(3) || _history.Count == 0)
        {
            if (_reader is not null) _reader.CurrentTime = TimeSpan.Zero;
            RaiseChanged();
            return Task.CompletedTask;
        }

        var prev = _history.Pop();
        int i = _queue.IndexOf(prev);
        if (i < 0) { _queue.Insert(Math.Max(0, _index), prev); i = Math.Max(0, _index); }
        PlayIndex(i, recordHistory: false);
        return Task.CompletedTask;
    }

    public Task SeekAsync(TimeSpan position)
    {
        if (_reader is not null)
        {
            var max = _reader.TotalTime - TimeSpan.FromMilliseconds(200);
            _reader.CurrentTime = position < TimeSpan.Zero ? TimeSpan.Zero : position > max ? max : position;
            RaiseChanged();
        }
        return Task.CompletedTask;
    }

    private void Stop()
    {
        _userStopped = true;
        var o = _out;
        _out = null;
        if (o is not null)
        {
            o.PlaybackStopped -= OnPlaybackStopped;
            try { o.Stop(); } catch { }
            o.Dispose();
        }
        _reader?.Dispose();
        _reader = null;
        _volumeProvider = null;
    }

    private void TrimHistory()
    {
        var keep = _history.Take(100).Reverse().ToList();
        _history.Clear();
        foreach (var t in keep) _history.Push(t);
    }

    private void RaiseChanged() => Post(() => Changed?.Invoke(this, EventArgs.Empty));

    private void Post(Action a)
    {
        if (_ui is null) a();
        else _ui.Post(_ => a(), null);
    }

    public void Dispose() => Stop();
}
