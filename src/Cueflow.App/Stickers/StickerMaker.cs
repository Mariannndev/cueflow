using System.Windows.Media;
using System.Windows.Media.Imaging;
using Cueflow.Core;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Cueflow.Stickers;

/// <summary>
/// Photo → sticker: U²-Net (RMBG family, ONNX) finds the subject, the rest of the photo becomes transparent,
/// the result is cropped to the subject and saved as PNG under %USERPROFILE%\Cueflow\stickers.
/// The model (≈4.7 MB u2netp) is downloaded once on first use; the session is dropped after each sticker
/// so it costs no memory while idle.
/// </summary>
internal static class StickerMaker
{
    private const int Side = 320;
    private static readonly float[] Mean = { 0.485f, 0.456f, 0.406f };
    private static readonly float[] Std = { 0.229f, 0.224f, 0.225f };
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static string Folder { get; } = Core.AppFolders.In("stickers");
    private static string ModelFolder { get; } = Core.AppFolders.In("models");

    public static bool ImageExtension(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp" or ".gif" or ".tif" or ".tiff" or ".heic";

    /// <summary>Makes a sticker and returns its PNG path. Progress texts are localization keys.</summary>
    public static async Task<string> MakeAsync(string photo, string modelUrl, IProgress<string>? progress, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            var model = await EnsureModelAsync(modelUrl, progress, ct);
            progress?.Report("sticker.cutting");
            return await Task.Run(() => Cut(photo, model), ct);
        }
        finally { Gate.Release(); }
    }

    private static async Task<string> EnsureModelAsync(string url, IProgress<string>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(ModelFolder);
        var name = Path.GetFileName(new Uri(url).AbsolutePath);
        if (!name.EndsWith(".onnx", StringComparison.OrdinalIgnoreCase)) name = "rmbg.onnx";
        var path = Path.Combine(ModelFolder, name);
        if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) return path;

        progress?.Report("sticker.downloading");
        Log.Info($"Stickers: downloading model {url}");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Cueflow/0.5");
        var tmp = path + ".part";
        using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var dst = File.Create(tmp);
            await src.CopyToAsync(dst, ct);
        }
        File.Move(tmp, path, overwrite: true);
        Log.Info($"Stickers: model saved ({new FileInfo(path).Length / 1024} KB)");
        return path;
    }

    private static string Cut(string photo, string modelPath)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        // Decode (large photos are capped at 1600 px: plenty for a sticker).
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.UriSource = new Uri(photo);
        bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bi.EndInit();
        BitmapSource src = bi;
        if (Math.Max(src.PixelWidth, src.PixelHeight) > 1600)
        {
            double k = 1600.0 / Math.Max(src.PixelWidth, src.PixelHeight);
            src = new TransformedBitmap(src, new ScaleTransform(k, k));
        }
        src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = src.PixelWidth, h = src.PixelHeight;
        var px = new byte[w * h * 4];
        src.CopyPixels(px, w * 4, 0);

        // Model input: 320×320 RGB, scaled to the brightest value, ImageNet mean/std, NCHW.
        var small = new FormatConvertedBitmap(new TransformedBitmap(src, new ScaleTransform((double)Side / w, (double)Side / h)), PixelFormats.Bgra32, null, 0);
        var sp = new byte[Side * Side * 4];
        small.CopyPixels(sp, Side * 4, 0);
        float max = 1;
        for (int i = 0; i < sp.Length; i += 4) max = Math.Max(max, Math.Max(sp[i], Math.Max(sp[i + 1], sp[i + 2])));
        var input = new DenseTensor<float>(new[] { 1, 3, Side, Side });
        for (int y = 0; y < Side; y++)
            for (int x = 0; x < Side; x++)
            {
                int o = (y * Side + x) * 4;
                input[0, 0, y, x] = (sp[o + 2] / max - Mean[0]) / Std[0];
                input[0, 1, y, x] = (sp[o + 1] / max - Mean[1]) / Std[1];
                input[0, 2, y, x] = (sp[o] / max - Mean[2]) / Std[2];
            }

        float[] mask = new float[Side * Side];
        using (var options = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL, IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount / 2) })
        using (var session = new InferenceSession(modelPath, options))
        {
            var name = session.InputMetadata.Keys.First();
            using var results = session.Run(new[] { NamedOnnxValue.CreateFromTensor(name, input) });
            var d0 = results.First().AsTensor<float>();
            float lo = float.MaxValue, hi = float.MinValue;
            for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                {
                    float v = d0[0, 0, y, x];
                    mask[y * Side + x] = v;
                    lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                }
            float range = Math.Max(1e-6f, hi - lo);
            for (int i = 0; i < mask.Length; i++) mask[i] = (mask[i] - lo) / range;
        }

        // Mask → alpha at full size (bilinear), soft edges kept; find the subject's box.
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
        {
            float my = Math.Clamp((y + 0.5f) * Side / h - 0.5f, 0, Side - 1);
            int y0 = (int)my, y1 = Math.Min(Side - 1, y0 + 1);
            float fy = my - y0;
            for (int x = 0; x < w; x++)
            {
                float mx = Math.Clamp((x + 0.5f) * Side / w - 0.5f, 0, Side - 1);
                int x0 = (int)mx, x1 = Math.Min(Side - 1, x0 + 1);
                float fx = mx - x0;
                float m = (mask[y0 * Side + x0] * (1 - fx) + mask[y0 * Side + x1] * fx) * (1 - fy)
                        + (mask[y1 * Side + x0] * (1 - fx) + mask[y1 * Side + x1] * fx) * fy;
                // Crisper edge: remap 0.1…0.9 → 0…1.
                m = Math.Clamp((m - 0.1f) / 0.8f, 0, 1);
                int o = (y * w + x) * 4;
                byte a = (byte)(m * px[o + 3]);
                px[o + 3] = a;
                if (a > 24)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        if (maxX < 0) throw new InvalidOperationException("No subject found in the photo");

        int pad = Math.Max(4, Math.Max(maxX - minX, maxY - minY) / 40);
        minX = Math.Max(0, minX - pad); minY = Math.Max(0, minY - pad);
        maxX = Math.Min(w - 1, maxX + pad); maxY = Math.Min(h - 1, maxY + pad);
        var full = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        var cropped = new CroppedBitmap(full, new System.Windows.Int32Rect(minX, minY, maxX - minX + 1, maxY - minY + 1));

        Directory.CreateDirectory(Folder);
        var outPath = Path.Combine(Folder, $"sticker-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}.png");
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(cropped));
        using (var f = File.Create(outPath)) enc.Save(f);
        Log.Info($"Stickers: {Path.GetFileName(photo)} → {Path.GetFileName(outPath)} {cropped.PixelWidth}x{cropped.PixelHeight} in {sw.ElapsedMilliseconds} ms");
        return outPath;
    }
}
