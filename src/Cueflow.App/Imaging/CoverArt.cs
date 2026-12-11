using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Imaging;

namespace Cueflow.Imaging;

/// <summary>Decoded, downscaled cover plus its accent colour.</summary>
internal sealed class CoverArt : IDisposable
{
    private CoverArt(Bitmap bitmap, Color accent)
    {
        Bitmap = bitmap;
        Accent = accent;
    }

    public Bitmap Bitmap { get; }
    public Color Accent { get; }

    public static readonly Color DefaultAccent = Color.FromArgb(255, 168, 120, 255);

    public static CoverArt? FromBytes(byte[]? bytes, int size = 96)
    {
        if (bytes is null || bytes.Length == 0) return null;
        try
        {
            using var ms = new MemoryStream(bytes);
            using var img = Image.FromStream(ms);
            var bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                // Centre-crop to a square.
                int side = Math.Min(img.Width, img.Height);
                var src = new Rectangle((img.Width - side) / 2, (img.Height - side) / 2, side, side);
                g.DrawImage(img, new Rectangle(0, 0, size, size), src, GraphicsUnit.Pixel);
            }
            return new CoverArt(bmp, AccentOf(bmp));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Quick accent pick for the tray: the most frequent vivid hue bucket.
    /// (Stage 2 replaces this with K-Means in LAB for the full Edge Light palette.)
    /// </summary>
    private static Color AccentOf(Bitmap bmp)
    {
        const int buckets = 24;
        var weight = new double[buckets];
        var r = new double[buckets];
        var gr = new double[buckets];
        var b = new double[buckets];

        for (int y = 0; y < bmp.Height; y += 3)
        for (int x = 0; x < bmp.Width; x += 3)
        {
            var c = bmp.GetPixel(x, y);
            float sat = c.GetSaturation();
            float bri = c.GetBrightness();
            if (bri < 0.15f || bri > 0.92f || sat < 0.25f) continue;
            int k = (int)(c.GetHue() / 360f * buckets) % buckets;
            double w = sat * (1 - Math.Abs(bri - 0.55));
            weight[k] += w; r[k] += c.R * w; gr[k] += c.G * w; b[k] += c.B * w;
        }

        int best = Array.IndexOf(weight, weight.Max());
        if (weight[best] <= 0) return DefaultAccent;
        var col = Color.FromArgb((int)(r[best] / weight[best]), (int)(gr[best] / weight[best]), (int)(b[best] / weight[best]));
        return Brighten(col);
    }

    private static Color Brighten(Color c)
    {
        // Lift dark accents so the ring stays visible on a dark taskbar.
        float max = Math.Max(c.R, Math.Max(c.G, c.B));
        if (max >= 200) return c;
        float k = 220f / Math.Max(1, max);
        return Color.FromArgb(Math.Min(255, (int)(c.R * k)), Math.Min(255, (int)(c.G * k)), Math.Min(255, (int)(c.B * k)));
    }

    public void Dispose() => Bitmap.Dispose();
}
