using System.Windows.Threading;
using Cueflow.Core;
using Cueflow.Integrations;
using Cueflow.Media.Catalog;
using Cueflow.Media.Queue;
using Cueflow.Streaming;

namespace Cueflow.Media;

/// <summary>A music platform as the windows list it (each one once, however it plays).</summary>
internal sealed record Platform(string Id, string Name, bool SignedIn, bool HasLibrary);

/// <summary>What the stage's and the mini player's buttons do, the same in both: transport, volume, like, platforms.</summary>
internal sealed class Playback
{
    private readonly ConfigStore _config;
    private readonly MediaHub _media;
    private readonly Queues _queues;
    private readonly WebPlayerHost _web;
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromSeconds(1) };

    private float? _volumeWanted;
    private bool _volumeBusy;

    public Playback(ConfigStore config, MediaHub media, Queues queues, WebPlayerHost web)
    {
        _config = config;
        _media = media;
        _queues = queues;
        _web = web;
        _save.Tick += (_, _) => { _save.Stop(); _config.Save(); };
        _ = _media.Web?.SetVolumeAsync(config.Current.Player.Volume);
        _media.Changed += (_, _) => Core.Safe.Run("Pending like", ApplyPendingLike);
    }

    /// <summary>A command failed; the text is for the owner.</summary>
    public event Action<string>? Failed;

    public async void Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex)
        {
            Log.Warn($"Playback: {ex.Message}");
            Failed?.Invoke(ex.Message);
        }
    }

    private MixedQueue Queue => _queues.Playing;

    /// <summary>The covers of the tracks before and after the current one in Cueflow's queue, for the mini player's carousel.</summary>
    public (string? Previous, string? Next) NeighbourImages()
    {
        var q = Queue;
        int i = q.CurrentIndex;
        var items = q.Items;
        if (i < 0 || i >= items.Count) return (null, null);
        return (i > 0 ? items[i - 1].Original.Image : null, i + 1 < items.Count ? items[i + 1].Original.Image : null);
    }

    public void PlayPause() => Run(() => _media.Track is null && Queue.Count > 0 ? Queue.ResumeAsync() : _media.PlayPauseAsync());
    public void Next() => Run(() => Queue.IsActive ? Queue.NextAsync() : _media.NextAsync());
    public void Previous() => Run(() => Queue.IsActive ? Queue.PreviousAsync() : _media.PreviousAsync());
    public void Seek(TimeSpan t) => Run(() => _media.SeekAsync(t));

    // ---------- like ----------

    private bool IsWeb => _media.Web is not null && ReferenceEquals(_media.ActiveProvider, _media.Web);

    /// <summary>
    /// Is the playing track liked; null only when nothing plays. While a track opens its service can't tell yet:
    /// then what was seen of it before counts, or its place in the cached "Liked" lists, so the heart never blinks away.
    /// </summary>
    public bool? Liked
    {
        get
        {
            if (_media.Track is not { } t) return null;
            var key = LikeKey(t.Title, t.Artist);
            bool? told = IsWeb ? _media.Web!.ActiveSession?.Liked
                : _media.IsLocalActive && _media.Local.Current is { } lt ? _config.Current.Player.Liked.Contains(lt.Path) : null;
            if (_pendingLike is { } p && p.Key == key) return p.On; // asked for, not applied yet
            if (told is bool b) { _seenLiked[key] = b; return b; }
            if (_seenLiked.TryGetValue(key, out var seen)) return seen;
            return InLikedLists?.Invoke(t.Title, t.Artist) ?? false;
        }
    }

    /// <summary>Is a track in the services' cached "Liked" lists (set by the host).</summary>
    public Func<string, string, bool>? InLikedLists { get; set; }

    private readonly Dictionary<string, bool> _seenLiked = new();
    private (string Key, bool On)? _pendingLike;

    internal static string LikeKey(string title, string artist) =>
        System.Text.RegularExpressions.Regex.Split(artist ?? "", @",|&| feat\.? | ft\.? | x ")[0].Trim().ToLowerInvariant() + "|" + (title ?? "").Trim().ToLowerInvariant();

    public void SetLiked(bool on)
    {
        if (_media.Track is { } now) _seenLiked[LikeKey(now.Title, now.Artist)] = on;
        if (_media.IsLocalActive && _media.Local.Current is { } t)
        {
            var liked = _config.Current.Player.Liked;
            liked.Remove(t.Path);
            if (on) liked.Add(t.Path);
            _config.Save();
            return;
        }
        if (IsWeb && _media.Web!.ActiveSession?.Liked is not null) { Run(() => _media.Web!.SetLikedAsync(on)); return; }
        // The track is still opening at its service: the press is kept and made there once the page shows it.
        if (_media.Track is { } track) _pendingLike = (LikeKey(track.Title, track.Artist), on);
        ApplyPendingLike();
    }

    private void ApplyPendingLike()
    {
        if (_pendingLike is not { } p || !IsWeb || _media.Track is not { } t || _media.Web!.ActiveSession?.Liked is not bool liked) return;
        if (LikeKey(t.Title, t.Artist) != p.Key) return;
        _pendingLike = null;
        if (liked != p.On) Run(() => _media.Web!.SetLikedAsync(p.On));
    }

    // ---------- platforms ----------

    /// <summary>The platform of what plays now ("spotify", "local"…); null when nothing does.</summary>
    public string? Current => SourcedTrack.FromSession(_media.ActiveSourceId) is not { } s ? null
        : s.StartsWith("other:webplayer:", StringComparison.Ordinal) ? s["other:webplayer:".Length..] : s;

    public string CurrentName => Platforms().FirstOrDefault(p => p.Id == Current)?.Name
        ?? _media.Sources.FirstOrDefault(s => s.Id == _media.ActiveSourceId)?.DisplayName ?? "";

    public IReadOnlyList<Platform> Platforms()
    {
        var list = StreamingService.All
            .Select(s => new Platform(s.Id == "spotifyweb" ? SourcedTrack.Spotify : s.Id, s.Name, _web.IsConnected(s), WebLibrary.Sources.Contains(s.Id == "spotifyweb" ? SourcedTrack.Spotify : s.Id)))
            .ToList();
        if (_config.Current.Player.LibraryPaths.Count > 0)
            list.Add(new Platform(SourcedTrack.Local, SourcedTrack.Label(SourcedTrack.Local), true, true));
        return list;
    }

    // ---------- volume ----------

    /// <summary>
    /// Cueflow's own volume. It is the one that counts and the one shown, whatever plays: the services' own sliders
    /// (Spotify's in its app, for one) are not taken over, since Cueflow can't read them.
    /// </summary>
    public double? Volume => _config.Current.Player.Volume;

    public void SetVolume(double volume)
    {
        var v = (float)Math.Clamp(volume, 0, 1);
        _media.Local.Volume = v;
        _ = _media.Web?.SetVolumeAsync(v);
        _config.Current.Player.Volume = v;
        _save.Stop();
        _save.Start();
        // Another app that plays (the Spotify app, a browser) gets the same level in Windows' mixer.
        if (_media.Track is not null && !_media.IsUpcomingActive && !IsWeb && !_media.IsLocalActive)
        {
            _volumeWanted = v;
            if (!_volumeBusy) _ = ApplyAppVolume();
        }
    }

    // Dragging sends many values; only the latest one matters.
    private async Task ApplyAppVolume()
    {
        _volumeBusy = true;
        try
        {
            while (_volumeWanted is { } v)
            {
                _volumeWanted = null;
                var names = AppVolume.ProcessNamesFor(_media.ActiveSourceId);
                await Task.Run(() => AppVolume.Set(names, v));
            }
        }
        catch (Exception ex) { Log.Warn($"App volume: {ex.Message}"); }
        finally { _volumeBusy = false; }
    }
}
