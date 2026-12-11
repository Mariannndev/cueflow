using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gdi = System.Drawing;

namespace Cueflow.Core;

/// <summary>
/// The app's icon in the chosen palette: the windows (and so their taskbar buttons) and the shortcuts take the mascot in
/// its colours. The exe's own icon can't change; everything that points to an icon file can.
/// </summary>
internal static class AppIcon
{
    private static readonly List<WeakReference<Window>> Windows = new();
    private static ImageSource? _image;
    private static string? _path;
    private static string? _forTheme;

    /// <summary>The .ico of the current palette (written on first use).</summary>
    public static string? FilePath => _path;

    /// <summary>The window shows the palette's icon now and after every change.</summary>
    public static void Attach(Window window)
    {
        Windows.Add(new WeakReference<Window>(window));
        if (Image() is { } icon) window.Icon = icon;
    }

    /// <summary>The palette changed: new icon file, windows and shortcuts.</summary>
    public static void Apply()
    {
        var t = Themes.Brand;
        if (t.Id == _forTheme) return;
        _forTheme = t.Id;
        _image = null;
        try
        {
            _path = Write(t);
            var icon = Image();
            Windows.RemoveAll(w => !w.TryGetTarget(out _));
            foreach (var w in Windows)
                if (w.TryGetTarget(out var win) && icon is not null) win.Icon = icon;
            WindowsIntegration.SetShortcutIcons(_path);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // icons changed: Explorer draws the shortcuts again
        }
        catch (Exception ex) { Log.Warn($"App icon: {ex.Message}"); }
    }

    private static ImageSource? Image()
    {
        if (_image is not null) return _image;
        if (_path is null || !File.Exists(_path)) return null;
        using var s = File.OpenRead(_path);
        var frames = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
        var best = frames.OrderByDescending(f => f.PixelWidth).First(); // WPF picks the small sizes for the taskbar itself
        best.Freeze();
        return _image = best;
    }

    /// <summary>The mascot in the palette's colours at the sizes Windows asks for, as PNG frames of one .ico.</summary>
    private static string Write(Theme t)
    {
        var dir = Path.Combine(AppFolders.Data, "icons");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"cueflow-{t.Id}.ico");
        // A new name per palette: Explorer keeps icons by file name, so reusing one would show the old colours.
        foreach (var old in Directory.GetFiles(dir, "cueflow-*.ico"))
            if (!string.Equals(old, path, StringComparison.OrdinalIgnoreCase)) try { File.Delete(old); } catch { }
        if (File.Exists(path)) return path;

        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
        var pngs = new List<byte[]>();
        foreach (var size in sizes)
        {
            using var bmp = new Gdi.Bitmap(size, size, Gdi.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Gdi.Graphics.FromImage(bmp))
            {
                g.Clear(Gdi.Color.Transparent);
                float pad = size * 0.02f;
                Mascot.Draw(g, new Gdi.RectangleF(pad, pad, size - 2 * pad, size - 2 * pad), t);
            }
            using var ms = new MemoryStream();
            bmp.Save(ms, Gdi.Imaging.ImageFormat.Png);
            pngs.Add(ms.ToArray());
        }

        var tmp = path + ".tmp";
        using (var f = new BinaryWriter(File.Create(tmp)))
        {
            f.Write((short)0); f.Write((short)1); f.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                f.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); f.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                f.Write((byte)0); f.Write((byte)0);
                f.Write((short)1); f.Write((short)32);
                f.Write(pngs[i].Length); f.Write(offset);
                offset += pngs[i].Length;
            }
            foreach (var p in pngs) f.Write(p);
        }
        File.Move(tmp, path, overwrite: true);
        return path;
    }

    [DllImport("shell32.dll")] private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
