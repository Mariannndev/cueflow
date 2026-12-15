using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cueflow.Core;

/// <summary>User settings. Stored as hand-editable JSON (comments and trailing commas allowed).</summary>
internal sealed class AppConfig
{
    /// <summary>UI language code (en, uk, ...). Null = follow Windows.</summary>
    public string? Language { get; set; }

    /// <summary>Audio output to analyse (MMDevice id). Null = follow the Windows default output.</summary>
    public string? OutputDeviceId { get; set; }

    /// <summary>Pinned media source (SMTC app id). Null = pick automatically.</summary>
    public string? PreferredSourceId { get; set; }

    /// <summary>When a new source starts playing, pause the one that was playing before.</summary>
    public bool AutoPausePreviousSource { get; set; } = true;

    /// <summary>"auto" (battery / energy saver), "on" or "off".</summary>
    public string OptimizedMode { get; set; } = "auto";

    /// <summary>Settings tab opened last (0…6).</summary>
    public bool GameMode { get; set; }
    public int SettingsTab { get; set; }

    /// <summary>Kick/bass reaction strength, 0.25 – 3.</summary>
    public float BassSensitivity { get; set; } = 1.0f;

    /// <summary>Pulse the tray icon to the beat.</summary>
    public bool TrayAnimation { get; set; } = true;

    // Modules arriving in later stages; kept here so the tray menu and the config file are stable now.
    public bool PlayerEnabled { get; set; } = true;
    public bool WallpaperEnabled { get; set; } = true;

    public PlayerSettings Player { get; set; } = new();
    public SpotifySettings Spotify { get; set; } = new();
    public bool LyricsEnabled { get; set; } = true;
    public LyricsSettings Lyrics { get; set; } = new();

    /// <summary>Stage mode (live wallpaper with clock, queue, lyrics, player and the song's music video).</summary>
    public StageSettings Stage { get; set; } = new();
    public SoundSettings Sound { get; set; } = new();

    /// <summary>Keys that work everywhere in Windows (like, next, lyrics, stage).</summary>
    public bool GlobalHotkeys { get; set; } = true;
    /// <summary>The owner's own combinations by action name ("" = none); an action not listed keeps its default.</summary>
    public Dictionary<string, string> HotkeyMap { get; set; } = new();
    /// <summary>Show what Cueflow plays, with its buttons, on the lock screen and in Windows' media controls.</summary>
    public bool LockScreenPlayer { get; set; } = true;
    /// <summary>The lock screen's picture is the cover of what plays, in Cueflow's style.</summary>
    public bool LockScreenArt { get; set; } = true;
    /// <summary>The colour palette of the mascot and the whole interface (Themes ids), or "cover": colours follow the cover.</summary>
    public string Theme { get; set; } = Core.Themes.Cover;
    public MiniSettings Mini { get; set; } = new();

    /// <summary>The island at the top of the screen while the stage is out of sight.</summary>
    public IslandSettings Island { get; set; } = new();
    public WallpaperSettings Wallpaper { get; set; } = new();
    public EffectsSettings Effects { get; set; } = new();
    public StickerSettings Stickers { get; set; } = new();
    public LicenseSettings License { get; set; } = new();
    public UpdateSettings Update { get; set; } = new();
    public Cueflow.Liquid.GlassSettings Glass { get; set; } = new();

    /// <summary>The desktop and Start menu shortcuts were made on the first run (deleting them later is respected).</summary>
    public bool ShortcutCreated { get; set; }

    /// <summary>IDs of extra Cueflow extension builds allowed to talk to the app (e.g. a self-packed one).</summary>
    public List<string> ExtraExtensionIds { get; set; } = new();

    public AppConfig Normalized()
    {
        Spotify ??= new SpotifySettings();
        Lyrics ??= new LyricsSettings();
        Sound ??= new SoundSettings();
        Mini ??= new MiniSettings();
        Sound.FadeSeconds = double.IsFinite(Sound.FadeSeconds) ? Math.Clamp(Sound.FadeSeconds, 1, 12) : 5;
        Stage ??= new StageSettings();
        Island ??= new IslandSettings();
        if (Island.Place is not ("left" or "center" or "right")) Island.Place = "center";
        Wallpaper ??= new WallpaperSettings();
        Effects ??= new EffectsSettings();
        Stickers ??= new StickerSettings();
        HotkeyMap ??= new Dictionary<string, string>();
        License ??= new LicenseSettings();
        Update ??= new UpdateSettings();
        Glass ??= new Cueflow.Liquid.GlassSettings();
        Glass.Normalize();
        Effects.Normalize();
        Stickers.Normalize();
        Lyrics.Normalize();
        Wallpaper.Normalize();
        ExtraExtensionIds ??= new List<string>();
        Player ??= new PlayerSettings();
        Player.Normalize();
        BassSensitivity = Math.Clamp(float.IsFinite(BassSensitivity) ? BassSensitivity : 1f, 0.25f, 3f);
        OptimizedMode = OptimizedMode?.ToLowerInvariant() switch
        {
            "on" => "on",
            "off" => "off",
            _ => "auto",
        };
        return this;
    }
}

/// <summary>Loads, saves and watches %USERPROFILE%\Cueflow\config.json.</summary>
internal sealed class ConfigStore : IDisposable
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        NumberHandling = JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private FileSystemWatcher? _watcher;
    private System.Threading.Timer? _debounce;
    private readonly object _watchGate = new();

    public static string DirectoryPath { get; } =
        Core.AppFolders.Data;

    public static string FilePath { get; } = Path.Combine(DirectoryPath, "config.json");

    public AppConfig Current { get; private set; } = new();

    /// <summary>Raised on the UI thread after the user edits the file by hand.</summary>
    public event EventHandler? Changed;

    private readonly object _writeGate = new();
    private readonly int _ownerThread = Environment.CurrentManagedThreadId;
    private volatile bool _disposed;
    private bool _readBlocked;
    private string? _lastWritten;
    public bool ReadBlocked => _readBlocked;

    public void Load()
    {
        _readBlocked = false;
        Directory.CreateDirectory(DirectoryPath);
        if (!File.Exists(FilePath))
        {
            Current = Backup() ?? new AppConfig();
            Save();
            return;
        }

        // Another program (an editor, a backup tool) may hold the file for a moment.
        string? text = null;
        for (int attempt = 0; text is null; attempt++)
        {
            try { text = File.ReadAllText(FilePath); }
            catch (Exception ex) when (attempt < 2 && ex is IOException or UnauthorizedAccessException) { Thread.Sleep(40); }
            catch (Exception ex)
            {
                Log.Warn($"Settings locked ({ex.Message}), saving disabled until recovered");
                _readBlocked = true;
                Current = Backup() ?? new AppConfig();
                return;
            }
        }

        if (Parse(text) is { } loaded)
        {
            Current = loaded;
            return;
        }
        // Preserve a broken edit and restore the most recent valid configuration if available.
        KeepBroken(text);
        Current = Backup() ?? new AppConfig();
    }

    /// <summary>The settings in <paramref name="text"/>, or null when it is not a valid config.</summary>
    private static AppConfig? Parse(string text)
    {
        try
        {
            // A file holding just "null" is no config either; an empty or half-written one fails to parse.
            return JsonSerializer.Deserialize<AppConfig>(text, Json)?.Normalized()
                ?? throw new JsonException("the file holds no settings");
        }
        catch (Exception ex)
        {
            Log.Warn($"config.json is invalid ({ex.Message})");
            return null;
        }
    }

    private static void KeepBroken(string text)
    {
        Log.Warn("config.json: a copy of the invalid file is kept as config.json.broken");
        try { File.WriteAllText(FilePath + ".broken", text); } catch { }
    }

    private static AppConfig? Backup()
    {
        try { if (File.Exists(FilePath + ".bak")) return Parse(File.ReadAllText(FilePath + ".bak")); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    public void Save()
    {
        if (_ui is not null && Environment.CurrentManagedThreadId != _ownerThread)
        {
            _ui.Post(_ => SaveCore(), null);
            return;
        }
        SaveCore();
    }

    private void SaveCore()
    {
        lock (_writeGate)
        {
            if (_disposed || _readBlocked) return;
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                var json = JsonSerializer.Serialize(Current.Normalized(), Json);
                var tmp = FilePath + ".tmp";
                bool exists = File.Exists(FilePath);
                string? old = exists ? File.ReadAllText(FilePath) : null;
                if (old == json) return;
                File.WriteAllText(tmp, json);
                if (exists && old is not null && Parse(old) is not null)
                    File.Replace(tmp, FilePath, FilePath + ".bak");
                else File.Move(tmp, FilePath, overwrite: true);
                _lastWritten = json;
            }
            catch (Exception ex) { Log.Error("Could not save config", ex); }
        }
    }

    /// <summary>Tell listeners that settings changed in-app (same path as a hand edit).</summary>
    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    public void Watch()
    {
        _watcher = new FileSystemWatcher(DirectoryPath, "config.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        _watcher.Changed += OnFileEvent;
        _watcher.Created += OnFileEvent;
        _watcher.Renamed += OnFileEvent;
        if (_readBlocked) ScheduleReload(500, 0);
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        // Editors fire several events per save; react once things settle.
        ScheduleReload(300, attempt: 0);
    }

    private void ScheduleReload(int delayMs, int attempt)
    {
        lock (_watchGate)
        {
            if (_disposed) return;
            _debounce?.Dispose();
            _debounce = new System.Threading.Timer(_ =>
            {
                if (_ui is null) Reload(attempt);
                else _ui.Post(_ => Reload(attempt), null);
            }, null, delayMs, Timeout.Infinite);
        }
    }

    /// <summary>
    /// Takes in a hand edit. Whatever goes wrong, the settings in use stay: falling back to the defaults here would
    /// write them over the owner's file with the next save (library folders, likes, hotkeys, everything).
    /// </summary>
    private void Reload(int attempt)
    {
        if (_disposed) return;
        if (!File.Exists(FilePath)) return; // moved away for a moment by an editor; the next save puts it back
        string text;
        try { text = File.ReadAllText(FilePath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still held by the program that writes it: look again shortly.
            if (_readBlocked || attempt < 5) ScheduleReload(attempt < 5 ? 500 : 5000, attempt + 1);
            else Log.Warn($"config.json could not be read ({ex.Message}); keeping the settings in use");
            return;
        }
        if (!_readBlocked && text == _lastWritten) return;
        if (Parse(text) is not { } loaded)
        {
            KeepBroken(text);
            Log.Warn("config.json: keeping the settings in use until the file is fixed");
            return;
        }
        _readBlocked = false;
        _lastWritten = null;
        Current = loaded;
        Log.Info("config.json reloaded");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _disposed = true;
        _watcher?.Dispose();
        lock (_watchGate) _debounce?.Dispose();
    }
}


/// <summary>Glass player settings.</summary>
internal sealed class PlayerSettings
{
    /// <summary>"desktop" (sits on the desktop, under other windows), "normal" or "top" (always on top).</summary>
    public string Layer { get; set; } = "desktop";
    public string Skin { get; set; } = "albums";
    public bool Compact { get; set; }
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public double Width { get; set; } = 760;
    public double Height { get; set; } = 460;
    public float Volume { get; set; } = 0.8f;
    public string Repeat { get; set; } = "off";      // off | all | one
    public bool Shuffle { get; set; }

    /// <summary>Start every local track at 0:15 (skip intros).</summary>
    public bool StartAt15 { get; set; }

    /// <summary>Folders and files added to the local library.</summary>
    public List<string> LibraryPaths { get; set; } = new();

    /// <summary>Liked local tracks (file paths). Streaming likes sync with the service in Stage 3.</summary>
    public List<string> Liked { get; set; } = new();

    public void Normalize()
    {
        Liked ??= new();
        Layer = Layer is "normal" or "top" ? Layer : "desktop";
        Repeat = Repeat is "all" or "one" ? Repeat : "off";
        Volume = Math.Clamp(float.IsFinite(Volume) ? Volume : 0.8f, 0, 1);
        Width = double.IsFinite(Width) ? Math.Clamp(Width, 320, 4000) : 760;
        Height = double.IsFinite(Height) ? Math.Clamp(Height, 90, 3000) : 460;
        LibraryPaths ??= new();
        Skin ??= "albums";
    }
}

/// <summary>Spotify Web API app (each user registers their own at developer.spotify.com; no secret needed, PKCE).</summary>
internal sealed class SpotifySettings
{
    public string? ClientId { get; set; }
}

internal sealed class LyricsSettings
{
    /// <summary>waterfall (default for new configs), fisheye, spread, karaoke, typewriter, neon, echo, glitch, cinema.</summary>
    public string Style { get; set; } = "waterfall";

    /// <summary>Show the album cover beside the words (off = words only).</summary>
    public bool ShowCover { get; set; } = true;

    public double FontScale { get; set; } = 1.0;
    public string Layer { get; set; } = "desktop";
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public double Width { get; set; } = 560;
    public double Height { get; set; } = 280;

    public void Normalize()
    {
        Style ??= "waterfall";
        Layer = Layer is "normal" or "top" ? Layer : "desktop";
        FontScale = double.IsFinite(FontScale) ? Math.Clamp(FontScale, 0.6, 2) : 1;
        Width = double.IsFinite(Width) ? Math.Clamp(Width, 280, 4000) : 560;
        Height = double.IsFinite(Height) ? Math.Clamp(Height, 120, 3000) : 280;
    }
}

internal sealed class WallpaperSettings
{
    /// <summary>"primary" or "all" monitors.</summary>
    public string Monitors { get; set; } = "primary";

    /// <summary>Pause the video while a maximized / full-screen window hides the desktop.</summary>
    public bool PauseWhenCovered { get; set; } = true;

    /// <summary>Artist typed by hand when the source does not report one.</summary>
    public string? ManualArtist { get; set; }

    public void Normalize()
    {
        Monitors = Monitors == "all" ? "all" : "primary";
    }
}

/// <summary>Real-time effects (Module 7). Applied to Cueflow's own playback and, through a virtual cable, to other apps.</summary>
internal sealed class EffectsSettings
{
    public bool Enabled { get; set; }

    /// <summary>off, nightcore, slowed, 8d, bass, echo, custom.</summary>
    public string Preset { get; set; } = "off";

    /// <summary>Gain in dB (−12…+12) for 31, 62, 125, 250, 500, 1k, 2k, 4k, 8k, 16k Hz.</summary>
    public float[] Eq { get; set; } = new float[10];

    /// <summary>Wet level 0…1 and room size 0…1.</summary>
    public float Reverb { get; set; }
    public float Room { get; set; } = 0.7f;

    /// <summary>Pitch in semitones (−12…+12), tempo unchanged.</summary>
    public float Pitch { get; set; }

    /// <summary>Speed 0.5…1.5: pitch and tempo together (vinyl style). Only for Cueflow's own playback.</summary>
    public float Speed { get; set; } = 1;

    public bool EightD { get; set; }

    /// <summary>Turns per second of the 8D circle.</summary>
    public float EightDRate { get; set; } = 0.125f;

    /// <summary>Echo mix 0…1 and delay in ms.</summary>
    public float Echo { get; set; }
    public float EchoMs { get; set; } = 320;

    // Muffled (low-pass), thin radio sound (high-pass), warmth (soft drive), stereo width (1 = as is),
    // the centred voice taken out, and speed that keeps the pitch.
    public float Muffle { get; set; }
    public float Thin { get; set; }
    public float Warmth { get; set; }
    public float Width { get; set; } = 1;
    public bool Karaoke { get; set; }
    public bool KeepPitch { get; set; }

    /// <summary>Route other apps through Cueflow: the virtual cable render device id (e.g. "CABLE Input").</summary>
    public string? CableDeviceId { get; set; }

    /// <summary>Process names whose audio is routed through the cable while effects are on ("spotify", "chrome").</summary>
    public List<string> RoutedApps { get; set; } = new();

    public bool ShowPanel { get; set; }

    public EffectsSettings Clone()
    {
        var c = (EffectsSettings)MemberwiseClone();
        c.Eq = (float[])Eq.Clone();
        c.RoutedApps = RoutedApps.ToList();
        return c;
    }

    public void Normalize()
    {
        Preset ??= "off";
        if (Eq is not { Length: 10 }) Eq = (Eq ?? Array.Empty<float>()).Concat(new float[10]).Take(10).ToArray();
        for (int i = 0; i < 10; i++) Eq[i] = Clamp(Eq[i], -12, 12, 0);
        Reverb = Clamp(Reverb, 0, 1, 0);
        Room = Clamp(Room, 0, 1, 0.7f);
        Pitch = Clamp(Pitch, -12, 12, 0);
        Speed = Clamp(Speed, 0.5f, 1.5f, 1);
        EightDRate = Clamp(EightDRate, 0.02f, 1, 0.125f);
        Echo = Clamp(Echo, 0, 1, 0);
        EchoMs = Clamp(EchoMs, 40, 1500, 320);
        Muffle = Clamp(Muffle, 0, 1, 0);
        Thin = Clamp(Thin, 0, 1, 0);
        Warmth = Clamp(Warmth, 0, 1, 0);
        Width = Clamp(Width, 0, 2, 1);
        RoutedApps ??= new List<string>();
    }

    private static float Clamp(float v, float lo, float hi, float fallback) => float.IsFinite(v) ? Math.Clamp(v, lo, hi) : fallback;
}

internal sealed class StickerSettings
{
    public List<StickerItem> Items { get; set; } = new();

    /// <summary>Background-removal model file (U²-Net family, ONNX); downloaded on first use when missing.</summary>
    public string ModelUrl { get; set; } = "https://github.com/danielgatis/rembg/releases/download/v0.0.0/u2netp.onnx";

    public void Normalize()
    {
        Items ??= new List<StickerItem>();
        Items.RemoveAll(i => i is null || string.IsNullOrEmpty(i.File));
        if (string.IsNullOrWhiteSpace(ModelUrl)) ModelUrl = new StickerSettings().ModelUrl;
    }
}

/// <summary>A sticker placed on the player: offset from its anchor element (cover, clock, playlist or window).</summary>
internal sealed class StickerItem
{
    public string File { get; set; } = "";
    public string Anchor { get; set; } = "window";
    public double X { get; set; }
    public double Y { get; set; }
    public double Size { get; set; } = 96;
    public double Angle { get; set; }

    // How it is drawn on the stage: an outline (a CSS colour, "" for none) and its width, a shadow, mirrored,
    // see-through (0.2..1) and rounded corners (0..50 % of the side).
    public string Outline { get; set; } = "";
    public double OutlineWidth { get; set; } = 4;
    public bool Shadow { get; set; } = true;
    public bool Flip { get; set; }
    public double Opacity { get; set; } = 1;
    public double Round { get; set; }
}

internal sealed class LicenseSettings
{
    /// <summary>Optional revocation endpoint (POST JSON). Empty = fully offline licences.</summary>
    public string? CheckUrl { get; set; }
}

internal sealed class UpdateSettings
{
    /// <summary>GitHub repository with the releases, "owner/name". Empty = no update checks.</summary>
    public string? Repository { get; set; }

    public bool AutoCheck { get; set; } = true;
    public bool IncludePrerelease { get; set; }

    /// <summary>For a GitHub Enterprise server or tests.</summary>
    public string ApiBase { get; set; } = "https://api.github.com";

    /// <summary>A version the user chose to skip.</summary>
    public string? SkippedVersion { get; set; }
}

/// <summary>Stage mode settings.</summary>
internal sealed class IslandSettings
{
    public bool On { get; set; } = true;

    /// <summary>left, center or right, under the top edge of the main screen.</summary>
    public string Place { get; set; } = "center";
}

internal sealed class MiniSettings
{
    /// <summary>Place on the screen; null: bottom middle.</summary>
    public double? Left { get; set; }
    public double? Top { get; set; }
    public bool OnTop { get; set; } = true;
}

internal sealed class SoundSettings
{
    /// <summary>Bring every track of the web players to the same loudness.</summary>
    public bool Level { get; set; } = true;

    /// <summary>Fade out at a track's end and in at the next one's start.</summary>
    public bool Fade { get; set; } = true;
    public double FadeSeconds { get; set; } = 5;

    /// <summary>Where Cueflow's own sound plays: the device's MMDevice id and Windows name; null = the Windows default.</summary>
    public string? DeviceId { get; set; }
    public string? DeviceName { get; set; }
}

internal sealed class StageSettings
{
    /// <summary>A lighter stage: no blur, no turning covers (for a slower computer).</summary>
    public bool Lite { get; set; }

    public bool Enabled { get; set; }

    /// <summary>Look up the song's music video on YouTube and play it, muted, behind the desktop.</summary>
    public bool MusicVideo { get; set; } = true;

    /// <summary>An ordinary window instead of the whole screen, and where it was left.</summary>
    public bool Window { get; set; }

    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Width { get; set; } = 1180;
    public double Height { get; set; } = 760;
    public bool Maximized { get; set; }

    /// <summary>How the clock and the lyrics look (the page's own settings, see "Look" in stage.js).</summary>
    public System.Text.Json.Nodes.JsonObject? Look { get; set; }
}
