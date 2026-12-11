using Cueflow.Core;
using Cueflow.Media.Local;

namespace Cueflow.Media.Queue;

/// <summary>
/// Cueflow's two queues: "Auto" refills itself with what fits, "Mine" holds only what the owner put there and goes
/// round. One of them plays at a time; repeat and shuffle belong to both.
/// </summary>
internal sealed class Queues : IDisposable
{
    private static readonly string LastPath = AppFolders.In("queue.last");

    private readonly ConfigStore _config;
    private readonly MediaHub _media;

    public Queues(ConfigStore config, MediaHub media)
    {
        _config = config;
        _media = media;
        Auto = new MixedQueue(media);
        Mine = new MixedQueue(media, AppFolders.In("queue.mine.json")) { Loops = true };
        bool mine = false;
        try { mine = File.Exists(LastPath) && File.ReadAllText(LastPath).Trim() == "mine"; } catch { }
        Playing = mine && Mine.Current is not null ? Mine : Auto;
        foreach (var q in new[] { Auto, Mine })
        {
            q.Changed += (_, _) => Changed?.Invoke();
            q.Notice += text => Notice?.Invoke(text);
            q.Starting += () => Take(q);
        }
        ApplyRepeat();
        if (Shuffle) { Auto.SetShuffled(true); Mine.SetShuffled(true); }
        media.Upcoming.Resume = () => Playing.ResumeAsync();
        media.Upcoming.Next = () => Playing.NextAsync();
        media.Upcoming.Previous = () => Playing.PreviousAsync();
        // A page stays open only for the very next track: later ones get theirs loaded 45 s before their turn.
        if (media.Web is { } web)
            web.NeededSoon = s => Playing.IsActive && Playing.Items.Skip(Playing.CurrentIndex + 1)
                .Concat(Playing.StartsOver ? Playing.Items : Array.Empty<Catalog.SourcedTrack>()).Take(1).Any(t => Catalog.SourcedTrack.ServiceOf(t.Source) == s);
    }

    public MixedQueue Auto { get; }
    public MixedQueue Mine { get; }

    /// <summary>The queue that plays, or played last.</summary>
    public MixedQueue Playing { get; private set; }

    public event Action? Changed;
    public event Action<string>? Notice;

    public MixedQueue Get(string? id) => id == "mine" ? Mine : Auto;
    public string IdOf(MixedQueue q) => ReferenceEquals(q, Mine) ? "mine" : "auto";

    private void Take(MixedQueue q)
    {
        if (ReferenceEquals(Playing, q)) return;
        Playing.Deactivate();
        Playing = q;
        q.SetShuffled(Shuffle);
        try { File.WriteAllText(LastPath, IdOf(q)); } catch (Exception ex) { Log.Warn($"Queues: {ex.Message}"); }
    }

    public RepeatMode Repeat
    {
        get => Enum.TryParse<RepeatMode>(_config.Current.Player.Repeat, true, out var r) ? r : RepeatMode.Off;
        set
        {
            _config.Current.Player.Repeat = value.ToString().ToLowerInvariant();
            _config.Save();
            ApplyRepeat();
            Changed?.Invoke();
        }
    }

    private void ApplyRepeat() => Auto.Repeat = Mine.Repeat = Repeat;

    public bool Shuffle
    {
        get => _config.Current.Player.Shuffle;
        set
        {
            _config.Current.Player.Shuffle = value;
            _config.Save();
            Playing.SetShuffled(value);
            (ReferenceEquals(Playing, Auto) ? Mine : Auto).SetShuffled(value);
            Changed?.Invoke();
        }
    }

    public void Dispose()
    {
        Auto.Dispose();
        Mine.Dispose();
    }
}
