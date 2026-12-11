using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Cueflow.Core;
using Cueflow.Lyrics;

namespace Cueflow.Wallpaper;

/// <summary>Every saved desktop video: switch to one, detach it from a song, or remove it.</summary>
internal sealed class VideoManagerWindow : LyricsDialog
{
    private readonly WallpaperController _wallpaper;
    private readonly ListView _list = new() { Background = Brushes.Transparent, Foreground = Brushes.White, BorderThickness = new Thickness(0) };
    private readonly TextBlock _empty = new() { Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };

    public VideoManagerWindow(WallpaperController wallpaper) : base(Loc.T("wallpaper.manager"), 720, 460)
    {
        _wallpaper = wallpaper;
        var view = new GridView();
        view.Columns.Add(new GridViewColumn { Header = Loc.T("wallpaper.col.artist"), Width = 150, DisplayMemberBinding = new System.Windows.Data.Binding("Artist") });
        view.Columns.Add(new GridViewColumn { Header = Loc.T("wallpaper.col.song"), Width = 180, DisplayMemberBinding = new System.Windows.Data.Binding("Song") });
        view.Columns.Add(new GridViewColumn { Header = Loc.T("wallpaper.col.file"), Width = 330, DisplayMemberBinding = new System.Windows.Data.Binding("File") });
        _list.View = view;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(Btn(Loc.T("wallpaper.playNow"), () => { if (Selected is { } v) _wallpaper.Choose(v); }, 110));
        buttons.Children.Add(Btn(Loc.T("wallpaper.anyOfArtist"), () =>
        {
            if (Selected is { } v) _wallpaper.AddVideoFor(v.Path, v.Artist, null); // same file, any song of the artist
        }, 150));
        buttons.Children.Add(Btn(Loc.T("wallpaper.openFolder"), () =>
        {
            if (Selected is { } v) System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{v.Path}\"");
        }, 110));
        buttons.Children.Add(Btn(Loc.T("player.remove"), () => { if (Selected is { } v) _wallpaper.RemoveVideo(v.Id); }, 90));

        var root = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        DockPanel.SetDock(_empty, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(_empty);
        root.Children.Add(_list);
        Content = root;

        _list.MouseDoubleClick += (_, _) => { if (Selected is { } v) _wallpaper.Choose(v); };
        _wallpaper.Changed += OnChanged;
        Closed += (_, _) => _wallpaper.Changed -= OnChanged;
        Fill();
    }

    private sealed record Row(VideoEntry Entry)
    {
        public string Artist => Entry.Artist;
        public string Song => Entry.Title ?? "—";
        public string File => System.IO.File.Exists(Entry.Path) ? Entry.Path : "⚠ " + Entry.Path;
    }

    private VideoEntry? Selected => (_list.SelectedItem as Row)?.Entry;

    private void OnChanged(object? sender, EventArgs e) => Fill();

    private void Fill()
    {
        var sel = Selected?.Id;
        var rows = _wallpaper.AllVideos.Select(v => new Row(v)).ToList();
        _list.ItemsSource = rows;
        _list.SelectedItem = rows.FirstOrDefault(r => r.Entry.Id == sel);
        _empty.Text = rows.Count == 0 ? Loc.T("wallpaper.emptyHelp") : "";
    }
}
