using Cueflow.Browser;
using Cueflow.Core;
using Cueflow.Media;

namespace Cueflow.Lyrics;

/// <summary>
/// Follows the playing track, fetches its lyrics and exposes the lyrics clock
/// (player position minus the per-song and global timing offsets). UI thread only.
/// </summary>
internal sealed class LyricsController : IDisposable
{
    private readonly MediaHub _media;
    private readonly LyricsService _service;
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 350 };
    private readonly System.Windows.Forms.Timer _listen = new() { Interval = 50 };
    private readonly LiveEnvelope _live = new();
    private CancellationTokenSource? _cts;
    private string? _trackKey;
    private int _songOffset;

    public LyricsController(MediaHub media, LyricsService service)
    {
        _media = media;
        _service = service;
        GlobalOffset = service.GlobalOffset;
        _media.Changed += (_, _) => OnMediaChanged();
        _media.Browser.LyricsCaptured += OnCaptured;
        _debounce.Tick += (_, _) => { _debounce.Stop(); _ = LoadAsync(); };
        _listen.Tick += (_, _) => Core.Safe.Run("Lyrics tick", () => Listen());
        OnMediaChanged();
    }

    public LyricsService Service => _service;
    public LyricsQuery? Query { get; private set; }
    public LyricsDoc Doc { get; private set; } = LyricsDoc.Empty;
    public bool Loading { get; private set; }

    /// <summary>Raised when the lyrics, loading state or timing change.</summary>
    public event EventHandler? Changed;

    /// <summary>Milliseconds; positive = lyrics appear later. Saved per song in the database.</summary>
    public int SongOffset
    {
        get => _songOffset;
        set
        {
            _songOffset = value;
            if (Query is { } q) _service.SetSongOffset(q.Key, value);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Milliseconds applied to every song (e.g. Bluetooth latency).</summary>
    public int GlobalOffset { get; private set; }

    public void SetGlobalOffset(int ms)
    {
        GlobalOffset = ms;
        _service.GlobalOffset = ms;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Lyrics clock.</summary>
    public TimeSpan Now => _media.Position - TimeSpan.FromMilliseconds(_songOffset + GlobalOffset);

    public bool IsPlaying => _media.State == PlayState.Playing;

    /// <summary>The loopback analyzer's frames (set by the lyrics window); feeds auto-sync for streamed songs.</summary>
    public Func<Cueflow.Audio.AudioFrame>? AudioSource
    {
        get => _audio;
        set { _audio = value; _listen.Enabled = value is not null; }
    }
    private Func<Cueflow.Audio.AudioFrame>? _audio;

    /// <summary>True while "Sync automatically" is working.</summary>
    public bool Syncing { get; private set; }

    /// <summary>Plain lyrics (or an earlier estimate) that "Sync automatically" can time.</summary>
    public bool CanAutoSync => Query is not null && Doc.Lines.Count > 0 && (!Doc.Synced || AutoSync.IsApproximate(Doc));

    /// <summary>
    /// Estimates line times for plain lyrics from the song's voice-band energy (decoded for local files,
    /// listened to while playing for streams) and keeps the result for this song, marked "Auto-sync".
    /// Returns a short note for the UI (how the estimate was made), or null when nothing could be done.
    /// </summary>
    public async Task<string?> AutoSyncAsync()
    {
        if (!CanAutoSync || Syncing || Query is not { } q) return null;
        Syncing = true;
        Changed?.Invoke(this, EventArgs.Empty);
        try
        {
            var doc = Doc;
            var duration = _media.Duration > TimeSpan.Zero ? _media.Duration : q.Duration;
            float[]? env = null;
            string how;
            if (q.LocalPath is { } path && File.Exists(path))
            {
                env = await Task.Run(() => AutoSync.EnvelopeFromFile(path, CancellationToken.None));
                how = env is null ? "text" : "file";
            }
            else
            {
                double heard = _live.Key == q.Key ? _live.Coverage : 0;
                env = heard > 0.15 ? _live.Snapshot() : null;
                how = env is null ? "text" : $"heard:{(int)(heard * 100)}";
            }
            if (!ReferenceEquals(doc, Doc) || Query != q) return null; // song changed meanwhile
            var timed = await Task.Run(() => AutoSync.Estimate(doc, duration, env));
            if (!timed.Synced) return null;
            _songOffset = 0;
            _service.SetSongOffset(q.Key, 0);
            Use(timed);
            return how;
        }
        catch (Exception ex)
        {
            Log.Warn($"Auto-sync failed: {ex.Message}");
            return null;
        }
        finally
        {
            Syncing = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Listen()
    {
        if (_audio is null || Query is not { } q || _media.State != PlayState.Playing) return;
        if (Doc.Synced && !AutoSync.IsApproximate(Doc)) return; // real timings: nothing to learn
        if (_live.Key != q.Key)
        {
            var d = _media.Duration > TimeSpan.Zero ? _media.Duration : q.Duration;
            if (d <= TimeSpan.Zero) return;
            _live.Reset(q.Key, d);
        }
        _live.Add(_media.Position, AutoSync.VoiceEnergy(_audio()));
    }

    /// <summary>The owner's own text for the playing song (plain, or with [mm:ss] times); empty: look it up again.</summary>
    public void SetText(string text)
    {
        if (Query is null) return;
        if (string.IsNullOrWhiteSpace(text)) { Reload(); return; }
        Use(Lrc.Parse(text, "own"));
    }

    /// <summary>Looks up the next song's words while this one plays, so they are there from its first second.</summary>
    public async Task PrefetchAsync(Media.Catalog.CatalogTrack t)
    {
        if (string.IsNullOrWhiteSpace(t.Title)) return;
        try { await Task.Run(() => _service.GetAsync(new LyricsQuery(t.Title, t.Artist, t.Album, t.Duration), CancellationToken.None)); }
        catch (Exception ex) { Log.Warn($"Lyrics ahead: {ex.Message}"); }
    }

    public void Use(LyricsDoc doc)
    {
        if (Query is null) return;
        _cts?.Cancel();
        Loading = false;
        _service.Choose(Query, doc);
        Doc = doc;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Reload()
    {
        if (Query is { } q) _service.Forget(q);
        _trackKey = null;
        OnMediaChanged();
    }

    private void OnMediaChanged()
    {
        var t = _media.Track;
        var key = t is null ? null : LyricsService.MakeKey(t.Artist, t.Title);
        if (key == _trackKey) return;
        _trackKey = key;
        _cts?.Cancel();
        Query = null;
        Doc = LyricsDoc.Empty;
        Loading = t is not null;
        Changed?.Invoke(this, EventArgs.Empty);
        // Give the source a moment to report the duration (LRCLIB matches on it).
        _debounce.Stop();
        if (t is not null) _debounce.Start();
    }

    private async Task LoadAsync()
    {
        var t = _media.Track;
        if (t is null) return;
        var q = new LyricsQuery(t.Title, t.Artist, t.Album, _media.Duration,
            _media.IsLocalActive ? _media.Local.Current?.Path : null,
            _media.ActiveProvider is BrowserMediaProvider b ? b.ActiveTab?.Site : null);
        Query = q;
        _songOffset = _service.GetSongOffset(q.Key);
        var cts = _cts = new CancellationTokenSource();
        try
        {
            var doc = await Task.Run(() => _service.GetAsync(q, cts.Token), cts.Token);
            if (cts.IsCancellationRequested) return;
            Doc = doc;
            Log.Info($"Lyrics for '{t.Artist} — {t.Title}': {doc.Source}, {doc.Lines.Count} lines, synced={doc.Synced}");
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { Log.Warn($"Lyrics lookup failed: {ex.Message}"); }
        Loading = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnCaptured(BrowserTab tab, System.Text.Json.Nodes.JsonNode payload)
    {
        var doc = _service.AddCaptured(tab.Site, payload);
        if (doc is null || Query is not { } q || q.Site != tab.Site || Doc.Synced) return;
        Doc = doc;
        _service.Remember(q, doc);
        Loading = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _debounce.Dispose();
        _listen.Dispose();
    }
}
