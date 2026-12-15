using Cueflow.Core;
using Cueflow.Media.Local;

namespace Cueflow.Media.Queue;

/// <summary>
/// Auto refills itself, Mine loops user selections, and Mix loops liked tracks across services.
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
        Mix = new MixedQueue(media, AppFolders.In("queue.mix.json")) { Loops = true };
        var last = Auto;
        try { if (File.Exists(LastPath)) last = Get(File.ReadAllText(LastPath).Trim()); } catch { }
        Playing = last.Current is not null ? last : Auto;
        foreach (var q in new[] { Auto, Mine, Mix })
        {
            q.Changed += (_, _) => Changed?.Invoke();
            q.Notice += text => Notice?.Invoke(text);
            q.Starting += () => Take(q);
        }
        ApplyRepeat();
        if (Shuffle) { Auto.SetShuffled(true); Mine.SetShuffled(true); Mix.SetShuffled(true); }
        media.Upcoming.Resume = () => Playing.ResumeAsync();
        media.Upcoming.Next = () => Playing.NextAsync();
        media.Upcoming.Previous = () => Playing.PreviousAsync();
        // Keep the next service warm. MixedQueue adjusts the lead time to recent starts.
        if (media.Web is { } web)
            web.NeededSoon = s => Playing.IsActive && Playing.Upcoming is { } next && Catalog.SourcedTrack.ServiceOf(next.Source) == s;
    }

    public MixedQueue Auto { get; }
    public MixedQueue Mine { get; }
    public MixedQueue Mix { get; }

    /// <summary>The queue that plays, or played last.</summary>
    public MixedQueue Playing { get; private set; }

    public event Action? Changed;
    public event Action<string>? Notice;

    public MixedQueue Get(string? id) => id switch { "mine" => Mine, "mix" => Mix, _ => Auto };
    public string IdOf(MixedQueue q) => q == Mine ? "mine" : q == Mix ? "mix" : "auto";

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

    private void ApplyRepeat() => Auto.Repeat = Mine.Repeat = Mix.Repeat = Repeat;

    public bool Shuffle
    {
        get => _config.Current.Player.Shuffle;
        set
        {
            _config.Current.Player.Shuffle = value;
            _config.Save();
            foreach (var q in new[] { Auto, Mine, Mix }) q.SetShuffled(value);
            Changed?.Invoke();
        }
    }

    public void Dispose()
    {
        Auto.Dispose();
        Mine.Dispose();
        Mix.Dispose();
    }
}
