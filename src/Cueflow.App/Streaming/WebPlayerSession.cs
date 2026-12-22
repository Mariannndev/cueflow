using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace Cueflow.Streaming;

/// <summary>One service's official web player, loaded in a WebView2 that normally lives off-screen.</summary>
internal sealed class WebPlayerSession
{
    public WebPlayerSession(StreamingService service, CoreWebView2Controller controller)
    {
        Service = service;
        FxLimited = service.UsesDrm; // the page corrects it once it plays
        Controller = controller;
    }

    public StreamingService Service { get; }
    public CoreWebView2Controller Controller { get; }
    public CoreWebView2 Web => Controller.CoreWebView2;
    public string Id => Service.SourceId;

    // Now playing, as the page reports it.
    public string Url = "", Title = "", Artist = "", Album = "", Artwork = "", Canvas = "";
    public double Position, Duration, Volume = -1;
    public DateTimeOffset Stamp = DateTimeOffset.Now;
    public bool Playing;
    public bool Explicit;
    /// <summary>An advert plays (where the site marks it).</summary>
    public bool Advert;
    /// <summary>The page's playback speed (Nightcore, Slowed): the track's time runs this much faster.</summary>
    public double Rate = 1;
    /// <summary>This player's sound may not be read (protected): of the effects only the speed works.</summary>
    public bool FxLimited;
    public bool? Liked;
    public DateTimeOffset StartedAt, LastPlayed;
    public byte[]? Cover;
    public string? CoverUrl;
    public bool HasMedia => Title.Length > 0;

    /// <summary>Key systems the runtime offers in this page (from the page script's probe).</summary>
    public IReadOnlyDictionary<string, bool> KeySystems { get; set; } = new Dictionary<string, bool>();

    /// <summary>Key systems the site asked for and got.</summary>
    public HashSet<string> GrantedKeySystems { get; } = new();

    /// <summary>Set when protected playback cannot work in WebView2 ("needs browser"); null otherwise.</summary>
    public string? DrmProblem { get; set; }

    /// <summary>The sound of the account comes from this page (not from the service's own app on another device).</summary>
    public bool SoundsHere { get; set; }

    /// <summary>The track page that was opened ahead of time, waiting for its turn.</summary>
    public string? PreparedUrl { get; set; }

    /// <summary>Opened ahead of time while another service plays: it must stay silent and unseen.</summary>
    public bool Waiting { get; set; }

    /// <summary>What it plays muted, because that is not the track being started; null when it may be heard.</summary>
    public string? SilencedTitle { get; set; }

    /// <summary>Its page could not be loaded: no internet, or the site does not answer.</summary>
    public bool Unreachable { get; set; }

    /// <summary>The page says this track can't be played here.</summary>
    public bool TrackUnavailable { get; set; }

    /// <summary>Shown in the sign-in window right now (popups allowed, not muted by tests).</summary>
    public bool Visible { get; set; }

    /// <summary>The audio element actually produced sound (WebView2's own signal; true even when muted).</summary>
    public bool EverPlayedAudio { get; set; }
    /// <summary>When Cueflow last moved the track itself (a seek is not a fault).</summary>
    public DateTimeOffset SeekedAt { get; set; }
    /// <summary>Where the owner last sent the track (seconds), while the page has not got there yet; -1 otherwise.</summary>
    public double SeekTarget { get; set; } = -1;

    /// <summary>When the page was last told to do something.</summary>
    public DateTimeOffset LastUsed { get; private set; } = DateTimeOffset.Now;

    /// <summary>Put to sleep: not drawn and asked to keep little memory, while it is not playing.</summary>
    public bool Resting { get; private set; }

    public void Rest()
    {
        if (Resting || Visible || Playing) return;
        try
        {
            Controller.IsVisible = false;
            Web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            Resting = true;
        }
        catch { }
    }

    public void Rouse()
    {
        LastUsed = DateTimeOffset.Now;
        if (!Resting) return;
        try
        {
            Web.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            Controller.IsVisible = true;
        }
        catch { }
        Resting = false;
    }

    public void Send(string cmd, object? value = null)
    {
        Rouse();
        if (cmd is "seek" or "open") SeekedAt = DateTimeOffset.Now;
        try { Web.PostWebMessageAsJson(JsonSerializer.Serialize(new { cmd, value })); }
        catch (Exception ex) { Core.Log.Warn($"Web player {Service.Name}: command {cmd} failed: {ex.Message}"); }
    }

    /// <summary>When it was last sent to load a page as a whole.</summary>
    public DateTimeOffset NavigatedAt { get; private set; } = DateTimeOffset.Now;

    public void Navigate(string url)
    {
        PreparedUrl = null;
        NavigatedAt = DateTimeOffset.Now;
        Unreachable = false;
        Rouse();
        try { Web.Navigate(url); }
        catch (Exception ex) { Core.Log.Warn($"Web player {Service.Name}: navigate failed: {ex.Message}"); }
    }
}
