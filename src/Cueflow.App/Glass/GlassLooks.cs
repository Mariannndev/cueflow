namespace Cueflow.Liquid;

/// <summary>
/// One liquid-glass look. Lengths are in "look units" as in charles-liquid-glass, where the tile is 608.56 across;
/// they are scaled to the glass's shorter side (clamped like the kit's tile, 96–360 DIP), so a look keeps its
/// proportions on any window. Blur and corner radius are in DIPs, the way the user tunes them.
/// </summary>
internal sealed record GlassLook
{
    public const double Unit = 608.56;

    public double Refract { get; init; }
    public double Bevel { get; init; } = 116.5;
    public double Curve { get; init; } = 3.53;
    public bool AimCentre { get; init; }
    public (double R, double G, double B) Disperse { get; init; } = (1, 1, 1);
    /// <summary>Prism: dispersion widens with the bass (0 = steady).</summary>
    public double Shimmer { get; init; }
    public double BlurDip { get; init; }
    public (double Lo, double Hi) RimSharp { get; init; }

    public (byte R, byte G, byte B) TintColor { get; init; } = (255, 255, 255);
    public double Tint { get; init; } = 0.059;

    public double LightAngle { get; init; } = 31;
    public double LightGain { get; init; } = 0.0533;
    public double LightReach { get; init; } = 110.2;
    public double LightCurve { get; init; } = 2.09;
    public double LightLift { get; init; } = 0.0007;

    public double RimWidth { get; init; } = 4.85;
    public double RimSoft { get; init; } = 0.79;
    public double RimAlpha { get; init; } = 1;
    public double RimSideNarrow { get; init; } = 0.096;
    public double RimSideDim { get; init; } = 0.023;
    public double RimFaceWide { get; init; }
    public double RimFaceAngle { get; init; }

    public double LipBottom { get; init; } = 0.551;
    public double LipTop { get; init; } = 0.903;
    public double Specular { get; init; }

    public double Saturation { get; init; } = 1;
    public double Brightness { get; init; } = 1;
    public double Grain { get; init; }
    public double Neon { get; init; }
    /// <summary>The scrim under the player's content: 0 shows the glass bare, 0.9 is almost solid.</summary>
    public double Scrim { get; init; } = 0.4;
    /// <summary>Colour the scrim with the album (1) or keep it neutral (0).</summary>
    public double AlbumTint { get; init; } = 0.6;
    public double Radius { get; init; } = 22;
}

internal static class GlassLooks
{
    public static readonly string[] Ids = { "apple", "acrylic", "album", "prism", "water", "hud", "velvet", "neon" };
    public const string Default = "apple";

    // 1 px of rim at the kit's largest tile (360 DIP): 608.56 / 360.
    private const double Px = 1.69;

    public static GlassLook Get(string? id) => id switch
    {
        // Clear crystal from the kit (middle true, rim bent hard), with the saturation boost of Apple's glass.
        "apple" => new GlassLook
        {
            Refract = 121.1, Disperse = (1.0078, 1, 0.992), BlurDip = 1.5, Specular = 0.35,
            Saturation = 1.8, Brightness = 1.04, Scrim = 0.42, AlbumTint = 0.45, Radius = 26,
        },
        // Smoky acrylic: no bend, heavy blur, a hairline rim.
        "acrylic" => new GlassLook
        {
            Refract = 0, BlurDip = 32, TintColor = (15, 15, 22), Tint = 0.55, LightGain = 0, LightLift = 0,
            RimWidth = Px, RimSoft = 0.5, RimAlpha = 0.12, RimSideNarrow = 0, RimSideDim = 0,
            LipBottom = 0, LipTop = 0.08, Saturation = 1.1, Scrim = 0.25, AlbumTint = 0.2, Radius = 14,
        },
        // Frost veil from the kit, coloured by the cover.
        "album" => new GlassLook
        {
            Refract = 40, BlurDip = 20, LightGain = 0.05, LightReach = 165, LightCurve = 1.9, LightLift = 0.002,
            RimAlpha = 0.55, LipBottom = 0.4, LipTop = 0.6, Saturation = 1.25, Scrim = 0.5, AlbumTint = 1, Radius = 22,
        },
        // Prism warp from the kit: the outer third bends toward the centre, red most and blue least.
        "prism" => new GlassLook
        {
            Refract = 197.6, Bevel = 195.7, Curve = 3.593, AimCentre = true, Disperse = (1.094, 1, 0.9055), Shimmer = 1.5,
            BlurDip = 1.5, TintColor = (0, 0, 0), Tint = 0.0054,
            LightAngle = -60.2, LightGain = 0.0148, LightReach = 188.7, LightCurve = 1.22, LightLift = 0.0015,
            RimWidth = 1.89, RimSoft = 0.83, RimAlpha = 0.885, RimSideNarrow = 0, RimSideDim = 0, RimFaceWide = 0.9, RimFaceAngle = -90,
            LipBottom = 0, LipTop = 0, Scrim = 0.42, AlbumTint = 0.4, Radius = 30,
        },
        // A drop of water: the kit's deep dome (sharp, bent rim round a soft middle), bent wider, very glossy.
        "water" => new GlassLook
        {
            Refract = 165, Bevel = 150, Curve = 2.2, Disperse = (1.01, 1, 0.99), BlurDip = 8, RimSharp = (0.35, 0.65),
            Tint = 0.03, LightGain = 0.08, LightReach = 140, Specular = 0.6, LipBottom = 0.7, LipTop = 0.95,
            Saturation = 1.2, Scrim = 0.32, AlbumTint = 0.4, Radius = 32,
        },
        // Hardly there: a breath of white and a light blur, for wallpapers and videos.
        "hud" => new GlassLook
        {
            Refract = 20, BlurDip = 16, Tint = 0.04, LightGain = 0.02, RimWidth = 2 * Px, RimAlpha = 0.35,
            LipBottom = 0.15, LipTop = 0.3, Specular = 0.1, Saturation = 1.1, Scrim = 0.14, AlbumTint = 0.3, Radius = 18,
        },
        // Velvet: scattered light, fine grain, no glints.
        "velvet" => new GlassLook
        {
            Refract = 0, BlurDip = 40, TintColor = (40, 36, 48), Tint = 0.35, LightGain = 0, LightLift = 0,
            RimAlpha = 0.1, LipBottom = 0.1, LipTop = 0.15, Grain = 0.04, Saturation = 0.9, Scrim = 0.35, AlbumTint = 0.5, Radius = 22,
        },
        // Dark glass whose rim glows in the album's colours and breathes with the bass.
        "neon" => new GlassLook
        {
            Refract = 40, BlurDip = 24, TintColor = (8, 8, 14), Tint = 0.6, LightGain = 0, LightLift = 0,
            RimWidth = 3.5 * Px, RimSoft = 1.2, RimSideNarrow = 0, RimSideDim = 0, LipBottom = 0, LipTop = 0,
            Neon = 1, Saturation = 1.2, Scrim = 0.3, AlbumTint = 0.4, Radius = 20,
        },
        _ => Get(Default),
    };

    /// <summary>The look with the user's slider values on top.</summary>
    public static GlassLook Resolve(GlassSettings s, string? id = null)
    {
        id ??= s.Preset;
        var look = Get(id);
        if (!s.Tune.TryGetValue(id, out var t) || t is null) return look;
        double spec = t.Specular ?? 1;
        return look with
        {
            BlurDip = t.Blur ?? look.BlurDip,
            Refract = t.Refraction ?? look.Refract,
            Scrim = t.Opacity ?? look.Scrim,
            Saturation = t.Saturation ?? look.Saturation,
            Radius = t.Radius ?? look.Radius,
            LightGain = look.LightGain * spec,
            LightLift = look.LightLift * spec,
            LipBottom = Math.Min(1, look.LipBottom * spec),
            LipTop = Math.Min(1, look.LipTop * spec),
            Specular = Math.Min(1, look.Specular * spec),
            RimAlpha = Math.Min(1, look.RimAlpha * Math.Sqrt(spec)),
        };
    }
}

/// <summary>config.json → Glass.</summary>
internal sealed class GlassSettings
{
    /// <summary>apple, acrylic, album, prism, water, hud, velvet or neon.</summary>
    public string Preset { get; set; } = GlassLooks.Default;

    /// <summary>The sliders, per look; a missing value keeps the look's own.</summary>
    public Dictionary<string, GlassTune> Tune { get; set; } = new();

    public void Normalize()
    {
        if (!GlassLooks.Ids.Contains(Preset)) Preset = GlassLooks.Default;
        Tune ??= new();
        foreach (var t in Tune.Values) t?.Normalize();
    }
}

internal sealed class GlassTune
{
    public double? Blur { get; set; }        // DIP, 0–48
    public double? Refraction { get; set; }  // look units, 0–250
    public double? Specular { get; set; }    // × the look's light, 0–2
    public double? Opacity { get; set; }     // scrim, 0–0.9
    public double? Saturation { get; set; }  // 0.5–2.5
    public double? Radius { get; set; }      // DIP, 0–40

    public void Normalize()
    {
        Blur = Clamp(Blur, 0, 48);
        Refraction = Clamp(Refraction, 0, 250);
        Specular = Clamp(Specular, 0, 2);
        Opacity = Clamp(Opacity, 0, 0.9);
        Saturation = Clamp(Saturation, 0.5, 2.5);
        Radius = Clamp(Radius, 0, 40);
    }

    private static double? Clamp(double? v, double lo, double hi) =>
        v is { } x && double.IsFinite(x) ? Math.Clamp(x, lo, hi) : null;
}
