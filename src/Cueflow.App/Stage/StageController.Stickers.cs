using System.IO;
using System.Text.Json.Nodes;
using Cueflow.Core;
using Cueflow.Stickers;

namespace Cueflow.Stage;

/// <summary>
/// Stickers on the stage: a photo (its subject cut out, or as it is) kept in %USERPROFILE%\Cueflow\stickers and
/// shown by the page over the covers. Places are kept as parts of the window, so they stay put when it changes size.
/// </summary>
internal sealed partial class StageController
{
    public const string StickerAnchor = "stage";
    private bool _stickerBusy;

    private List<StickerItem> StageStickers => _config.Current.Stickers.Items.Where(i => i.Anchor == StickerAnchor).ToList();

    private void SendStickers()
    {
        _window?.Send(new JsonObject
        {
            ["type"] = "stickers",
            ["items"] = new JsonArray(StageStickers.Select((s, i) => (JsonNode)new JsonObject
            {
                ["i"] = i,
                ["url"] = $"https://{StageWindow.StickerHost}/{Uri.EscapeDataString(s.File)}",
                ["x"] = s.X, ["y"] = s.Y, ["size"] = s.Size, ["angle"] = s.Angle,
                ["outline"] = s.Outline, ["outlineWidth"] = s.OutlineWidth, ["shadow"] = s.Shadow,
                ["flip"] = s.Flip, ["opacity"] = s.Opacity, ["round"] = s.Round,
            }).ToArray()),
        });
    }

    private async Task AddStickerAsync(bool cut)
    {
        if (_stickerBusy || _window is null) return;
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = $"{Loc.T("sticker.photos")}|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif;*.tif;*.tiff" };
        if (dialog.ShowDialog(_window) != true || !StickerMaker.ImageExtension(dialog.FileName)) return;
        _stickerBusy = true;
        try
        {
            string path;
            if (cut)
            {
                var progress = new Progress<string>(key => Notice(Loc.T(key)));
                path = await StickerMaker.MakeAsync(dialog.FileName, _config.Current.Stickers.ModelUrl, progress, CancellationToken.None);
            }
            else
            {
                Directory.CreateDirectory(StickerMaker.Folder);
                path = Path.Combine(StickerMaker.Folder, $"photo-{DateTime.Now:yyyyMMdd-HHmmss}{Path.GetExtension(dialog.FileName).ToLowerInvariant()}");
                File.Copy(dialog.FileName, path, overwrite: true);
            }
            var count = StageStickers.Count;
            _config.Current.Stickers.Items.Add(new StickerItem
            {
                File = Path.GetFileName(path), Anchor = StickerAnchor, Size = 150, Angle = 0,
                X = 0.5 + (count % 5) * 0.04, Y = 0.4 + (count % 5) * 0.04, // a new one does not land on the last
            });
            _config.Save();
            SendStickers();
            Notice(Loc.T("sticker.readyStage"));
        }
        catch (Exception ex)
        {
            Log.Warn($"Stage sticker: {ex.Message}");
            Notice(Loc.T("sticker.failed", ex.Message));
        }
        finally { _stickerBusy = false; }
    }

    private void OnStickerChange(JsonObject m, bool remove)
    {
        var list = StageStickers;
        int i = m["i"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : -1;
        if (i < 0 || i >= list.Count) return;
        var s = list[i];
        if (remove)
        {
            _config.Current.Stickers.Items.Remove(s);
            // The picture goes too when nothing else shows it (the stickers folder is the app's own).
            if (_config.Current.Stickers.Items.All(o => o.File != s.File))
                try { File.Delete(Path.Combine(StickerMaker.Folder, Path.GetFileName(s.File))); } catch (Exception ex) { Log.Warn($"Sticker file: {ex.Message}"); }
            SendStickers();
        }
        else
        {
            static double D(JsonNode? n, double was) => n is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : was;
            s.X = Math.Clamp(D(m["x"], s.X), 0, 1);
            s.Y = Math.Clamp(D(m["y"], s.Y), 0, 1);
            s.Size = Math.Clamp(D(m["size"], s.Size), 40, 600);
            s.Angle = D(m["angle"], s.Angle) % 360;
            s.OutlineWidth = Math.Clamp(D(m["outlineWidth"], s.OutlineWidth), 1, 16);
            s.Opacity = Math.Clamp(D(m["opacity"], s.Opacity), 0.2, 1);
            s.Round = Math.Clamp(D(m["round"], s.Round), 0, 50);
            // Only a plain colour reaches the page's style: #rgb / #rrggbb, or the cover's colour.
            if (m["outline"] is JsonValue o && o.TryGetValue<string>(out var color) && (color is "" or "accent" || System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9a-fA-F]{3}([0-9a-fA-F]{3})?$")))
                s.Outline = color;
            if (m["shadow"] is JsonValue sh && sh.TryGetValue<bool>(out var shadow)) s.Shadow = shadow;
            if (m["flip"] is JsonValue fl && fl.TryGetValue<bool>(out var flip)) s.Flip = flip;
        }
        _config.Save();
    }
}
