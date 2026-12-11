using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Cueflow.Player;

internal static class Images
{
    /// <summary>Decodes cover bytes into a frozen, downscaled bitmap (safe to pass across threads).</summary>
    public static ImageSource? FromBytes(byte[]? bytes, int decodeSize = 320)
    {
        if (bytes is null || bytes.Length == 0) return null;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = decodeSize;
            bmp.StreamSource = new MemoryStream(bytes);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
