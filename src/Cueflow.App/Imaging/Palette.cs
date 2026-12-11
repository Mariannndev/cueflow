using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;

namespace Cueflow.Imaging;

/// <summary>Colours for the Edge Light and player, as linear-ish sRGB floats 0..1.</summary>
internal readonly record struct Palette(Vector3 Primary, Vector3 Secondary, Vector3 Accent, Vector3 Deep)
{
    public static Palette Default { get; } = new(
        Rgb(168, 120, 255), Rgb(90, 160, 255), Rgb(255, 110, 200), Rgb(40, 24, 80));

    public static Vector3 Rgb(int r, int g, int b) => new(r / 255f, g / 255f, b / 255f);

    public System.Windows.Media.Color ToWpf(Vector3 c, byte a = 255) =>
        System.Windows.Media.Color.FromArgb(a, (byte)(Math.Clamp(c.X, 0, 1) * 255), (byte)(Math.Clamp(c.Y, 0, 1) * 255), (byte)(Math.Clamp(c.Z, 0, 1) * 255));
}

/// <summary>
/// Palette extraction: K-Means in CIE LAB on a downscaled cover. Clusters are ranked by
/// population (dominant) and by chroma × population (accent), so a small vivid detail on a
/// dull cover still becomes the accent colour.
/// </summary>
internal static class PaletteExtractor
{
    public static Palette FromBytes(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return Palette.Default;
        try
        {
            using var ms = new MemoryStream(bytes);
            using var img = Image.FromStream(ms);
            using var small = new Bitmap(img, 48, 48);
            return FromBitmap(small);
        }
        catch
        {
            return Palette.Default;
        }
    }

    public static unsafe Palette FromBitmap(Bitmap bmp)
    {
        var samples = new List<Vector3>(bmp.Width * bmp.Height);
        var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < bmp.Height; y++)
            {
                byte* row = (byte*)data.Scan0 + y * data.Stride;
                for (int x = 0; x < bmp.Width; x++)
                {
                    byte b = row[x * 4], g = row[x * 4 + 1], r = row[x * 4 + 2], a = row[x * 4 + 3];
                    if (a < 128) continue;
                    samples.Add(Lab.FromRgb(new Vector3(r / 255f, g / 255f, b / 255f)));
                }
            }
        }
        finally
        {
            bmp.UnlockBits(data);
        }
        if (samples.Count < 8) return Palette.Default;

        var clusters = KMeans(samples, k: 6, iterations: 12);

        // Dominant: most populated cluster that is not near-black / near-white.
        var usable = clusters.Where(c => c.Center.X > 12 && c.Center.X < 95).ToList();
        if (usable.Count == 0) usable = clusters;

        var byPop = usable.OrderByDescending(c => c.Count).ToList();
        var byVivid = usable.OrderByDescending(c => Chroma(c.Center) * MathF.Sqrt(c.Count)).ToList();

        var primary = byVivid[0].Center;
        var secondary = byVivid.Skip(1).Select(c => c.Center)
            .OrderByDescending(c => Vector3.Distance(c, primary)).FirstOrDefault(primary);
        var accent = byVivid.Count > 2 ? byVivid[2].Center : Lighten(primary, 15);
        var deep = byPop[0].Center;

        return new Palette(
            Vivid(primary), Vivid(secondary), Vivid(accent),
            Lab.ToRgb(deep with { X = Math.Min(deep.X, 25) }));
    }

    private static float Chroma(Vector3 lab) => MathF.Sqrt(lab.Y * lab.Y + lab.Z * lab.Z);

    private static Vector3 Lighten(Vector3 lab, float dl) => lab with { X = Math.Min(90, lab.X + dl) };

    /// <summary>Glow needs light, saturated colours: lift lightness, boost chroma a little.</summary>
    private static Vector3 Vivid(Vector3 lab)
    {
        float l = Math.Clamp(lab.X, 55, 85);
        float c = Chroma(lab);
        float boost = c < 1 ? 1 : Math.Clamp(45f / c, 1f, 1.6f);
        return Lab.ToRgb(new Vector3(l, lab.Y * boost, lab.Z * boost));
    }

    private sealed class Cluster
    {
        public Vector3 Center;
        public Vector3 Sum;
        public int Count;
    }

    private static List<Cluster> KMeans(List<Vector3> pts, int k, int iterations)
    {
        // k-means++ style seeding (deterministic: farthest point) for stable results per cover.
        var centers = new List<Vector3> { pts[pts.Count / 2] };
        while (centers.Count < k)
        {
            Vector3 far = pts[0];
            float best = -1;
            foreach (var p in pts)
            {
                float d = centers.Min(c => Vector3.DistanceSquared(c, p));
                if (d > best) { best = d; far = p; }
            }
            centers.Add(far);
        }

        var clusters = centers.Select(c => new Cluster { Center = c }).ToList();
        for (int it = 0; it < iterations; it++)
        {
            foreach (var c in clusters) { c.Sum = Vector3.Zero; c.Count = 0; }
            foreach (var p in pts)
            {
                int bi = 0;
                float bd = float.MaxValue;
                for (int i = 0; i < clusters.Count; i++)
                {
                    float d = Vector3.DistanceSquared(clusters[i].Center, p);
                    if (d < bd) { bd = d; bi = i; }
                }
                clusters[bi].Sum += p;
                clusters[bi].Count++;
            }
            foreach (var c in clusters)
                if (c.Count > 0) c.Center = c.Sum / c.Count;
        }
        return clusters.Where(c => c.Count > 0).ToList();
    }
}

/// <summary>sRGB ↔ CIE LAB (D65).</summary>
internal static class Lab
{
    public static Vector3 FromRgb(Vector3 rgb)
    {
        static float Lin(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        float r = Lin(rgb.X), g = Lin(rgb.Y), b = Lin(rgb.Z);
        float x = (r * 0.4124f + g * 0.3576f + b * 0.1805f) / 0.95047f;
        float y = r * 0.2126f + g * 0.7152f + b * 0.0722f;
        float z = (r * 0.0193f + g * 0.1192f + b * 0.9505f) / 1.08883f;
        static float F(float t) => t > 0.008856f ? MathF.Cbrt(t) : 7.787f * t + 16f / 116f;
        float fx = F(x), fy = F(y), fz = F(z);
        return new Vector3(116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz));
    }

    public static Vector3 ToRgb(Vector3 lab)
    {
        float fy = (lab.X + 16) / 116f, fx = fy + lab.Y / 500f, fz = fy - lab.Z / 200f;
        static float Fi(float t) => t * t * t > 0.008856f ? t * t * t : (t - 16f / 116f) / 7.787f;
        float x = Fi(fx) * 0.95047f, y = Fi(fy), z = Fi(fz) * 1.08883f;
        float r = x * 3.2406f + y * -1.5372f + z * -0.4986f;
        float g = x * -0.9689f + y * 1.8758f + z * 0.0415f;
        float b = x * 0.0557f + y * -0.2040f + z * 1.0570f;
        static float Gam(float c) => Math.Clamp(c <= 0.0031308f ? 12.92f * c : 1.055f * MathF.Pow(c, 1 / 2.4f) - 0.055f, 0, 1);
        return new Vector3(Gam(r), Gam(g), Gam(b));
    }
}

/// <summary>Smoothly morphs between palettes in LAB space when the song changes.</summary>
internal sealed class PaletteMorpher
{
    private readonly object _gate = new();
    private Palette _from = Palette.Default, _to = Palette.Default;
    private double _t = 1;
    private const double Seconds = 1.5;

    public void SetTarget(Palette target)
    {
        lock (_gate)
        {
            _from = CurrentUnlocked();
            _to = target;
            _t = 0;
        }
    }

    public bool IsMorphing { get { lock (_gate) return _t < 1; } }

    public Palette Advance(double dt)
    {
        lock (_gate)
        {
            _t = Math.Min(1, _t + dt / Seconds);
            return CurrentUnlocked();
        }
    }

    private Palette CurrentUnlocked()
    {
        if (_t >= 1) return _to;
        float e = (float)(_t * _t * (3 - 2 * _t)); // smoothstep
        Vector3 M(Vector3 a, Vector3 b) => Lab.ToRgb(Vector3.Lerp(Lab.FromRgb(a), Lab.FromRgb(b), e));
        return new Palette(M(_from.Primary, _to.Primary), M(_from.Secondary, _to.Secondary),
            M(_from.Accent, _to.Accent), M(_from.Deep, _to.Deep));
    }
}
