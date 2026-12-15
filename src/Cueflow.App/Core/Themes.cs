using System.Text.Json;
using System.Windows.Media;

namespace Cueflow.Core;

/// <summary>One colour palette: three tones of the mascot (light centre, middle cards, outer cards) and a background.</summary>
internal sealed record Theme(string Id, string Name, Color Main, Color Mid, Color Deep, Color Back)
{
    /// <summary>The palette is drawn on a light background (Ice, Powder, Graphite, Pastel…).</summary>
    public bool LightBack => Luma(Back) > 0.5;

    /// <summary>The dark surface the app's panels are tinted with: the palette's own background, or a deep shade of it when that is light.</summary>
    public Color Surface => LightBack ? Mix(Darkest, Color.FromRgb(10, 10, 14), 0.78) : Back;

    // The native window, WebView2 and the launch page share this base, even before the first message.
    public Color LaunchSurface => Mix(Surface, Color.FromRgb(6, 8, 15), .75);

    /// <summary>The colour that marks things on the dark UI: the brightest tone, so it reads on dark panels.</summary>
    public Color Accent => new[] { Main, Mid, Deep }.OrderByDescending(Luma).First();

    private Color Darkest => new[] { Main, Mid, Deep }.OrderBy(Luma).First();

    public static double Luma(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    public static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

    public static string Hex(Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";
}

internal sealed record ThemeGroup(string Id, string Name, IReadOnlyList<Theme> Items);

/// <summary>
/// Cueflow's one palette, silver, for the mascot and the icon. The rest of the colours always follow the cover.
/// </summary>
internal static class Themes
{
    public const string Cover = "cover";
    public const string DefaultId = "silver";

    private static (List<Theme> Named, List<ThemeGroup> Groups)? _all;

    public static IReadOnlyList<Theme> Named => Load().Named;
    public static IReadOnlyList<ThemeGroup> Groups => Load().Groups;

    public static Theme Default => Named[0];

    /// <summary>The chosen palette's id (from the settings), or "cover".</summary>
    public static string CurrentId { get; private set; } = Cover;

    /// <summary>The chosen palette; null when the colours follow the cover.</summary>
    public static Theme? Active => CurrentId == Cover ? null : Get(CurrentId);

    /// <summary>The mascot's palette: the chosen one, or the first when the colours follow the cover.</summary>
    public static Theme Brand => Active ?? Default;

    public static event Action? Changed;

    public static void Set(string? id)
    {
        id = Cover; // no palettes to choose any more: the colours follow the cover (a palette saved before is dropped)
        if (id == CurrentId) return;
        CurrentId = id;
        Changed?.Invoke();
    }

    /// <summary>The palette with this id; the default one for an unknown id or "cover".</summary>
    public static Theme Get(string? id) =>
        Named.FirstOrDefault(t => t.Id == id) ?? Groups.SelectMany(g => g.Items).FirstOrDefault(t => t.Id == id) ?? Default;

    private static (List<Theme> Named, List<ThemeGroup> Groups) Load()
    {
        if (_all is { } all) return all;
        using var s = typeof(Themes).Assembly.GetManifestResourceStream("Cueflow.Assets.themes.json")
            ?? throw new InvalidOperationException("themes.json is not in the build");
        using var doc = JsonDocument.Parse(s);
        bool uk = Loc.Language.StartsWith("uk", StringComparison.Ordinal);
        Theme Read(JsonElement e, string name)
        {
            var c = e.GetProperty("c").EnumerateArray().Select(x => Parse(x.GetString()!)).ToArray();
            return new Theme(e.GetProperty("id").GetString()!, name, c[0], c[1], c[2], Parse(e.GetProperty("bg").GetString()!));
        }
        var named = doc.RootElement.GetProperty("named").EnumerateArray()
            .Select(e => Read(e, e.GetProperty(uk ? "uk" : "en").GetString()!)).ToList();
        var groups = doc.RootElement.GetProperty("groups").EnumerateArray().Select(g =>
        {
            var name = g.GetProperty(uk ? "uk" : "en").GetString()!;
            var items = g.GetProperty("items").EnumerateArray().Select((e, i) => Read(e, $"{name} {i + 1}")).ToList();
            return new ThemeGroup(g.GetProperty("id").GetString()!, name, items);
        }).ToList();
        _all = (named, groups);
        return (named, groups);
    }

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
