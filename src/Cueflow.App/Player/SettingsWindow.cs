using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Cueflow.Core;
using Cueflow.Browser;
using Cueflow.Integrations.Spotify;

namespace Cueflow.Player;

/// <summary>
/// Settings window styled to match the Stage dark glass. Every change applies immediately;
/// </summary>
internal sealed partial class SettingsWindow : Window
{
    private readonly ConfigStore _config;
    private readonly SpotifyAuth? _spotify;
    private readonly System.Windows.Threading.DispatcherTimer _rebuild = new() { Interval = TimeSpan.FromMilliseconds(350) };

    private readonly License.LicenseService? _license;
    private readonly Update.Updater? _updater;
    private readonly Action _installUpdate;

    private readonly Streaming.WebPlayerHost? _webPlayers;

    private (string Key, Action<StackPanel> Fill)[] _tabs = Array.Empty<(string, Action<StackPanel>)>();
    private Action<int>? _selectTab;
    private ScrollViewer? _pageScroller;
    private Border? _shell;

    /// <summary>Used by offline snapshot diagnostics so throw-away runs never write %USERPROFILE%\Cueflow\config.json.</summary>
    internal bool SuppressConfigSave { get; set; }

    internal int TabCount => _tabs.Length;
    internal string TabKey(int index) => _tabs[index].Key;
    internal ScrollViewer? PageScroller => _pageScroller;
    internal void SelectTab(int index) => _selectTab?.Invoke(index);

    public SettingsWindow(ConfigStore config, SpotifyAuth spotify, License.LicenseService license, Update.Updater updater, Action installUpdate,
        Streaming.WebPlayerHost webPlayers)
    {
        _webPlayers = webPlayers;
        _config = config;
        _license = license;
        _updater = updater;
        _installUpdate = installUpdate;
        _spotify = spotify;

        Title = "Cueflow — " + Loc.T("settings.window");
        AppIcon.Attach(this);
        Width = 920;
        Height = 640;
        MinWidth = 780;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.CanResize;
        StageStyle.SetupWindow(this);

        StateChanged += (_, _) =>
        {
            if (_shell is not null)
                _shell.Padding = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        };

        _rebuild.Tick += (_, _) => _rebuild.Stop();
        Content = Build();
    }


    /// <summary>The tabs: a calm glass side rail on the left, the page on the right (built when first opened).</summary>
    private UIElement Build()
    {
        _tabs = new (string Key, Action<StackPanel> Fill)[]
        {
            ("settings.tab.general", root => { root.Children.Add(StageStyle.PageTitle(Loc.T("settings.tab.general"))); BuildGeneral(root); BuildPerformance(root); }),
            ("settings.tab.player", root => { root.Children.Add(StageStyle.PageTitle(Loc.T("settings.tab.player"))); BuildMini(root); BuildHotkeys(root); }),
            ("settings.tab.wallpaper", root => { root.Children.Add(StageStyle.PageTitle(Loc.T("settings.tab.wallpaper"))); BuildWallpaper(root); }),
            ("settings.tab.accounts", BuildAccountsTab),
            ("settings.tab.about", root => { root.Children.Add(StageStyle.PageTitle(Loc.T("settings.tab.about"))); BuildLicenseAndUpdates(root); }),
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(228) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Side rail: quiet 40 px text rows; selected row is a rounded 11 px accent-tinted card.
        var rail = new StackPanel { Margin = new Thickness(12, 16, 12, 16) };
        var brand = new StackPanel { Margin = new Thickness(10, 4, 10, 20) };
        brand.Children.Add(new TextBlock
        {
            Text = "Cueflow",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = StageStyle.TextBrush,
        });
        brand.Children.Add(new TextBlock
        {
            Text = Loc.T("settings.window"),
            FontSize = 12,
            Foreground = StageStyle.MutedBrush,
            Margin = new Thickness(0, 2, 0, 0),
        });
        rail.Children.Add(brand);

        var railBorder = new Border
        {
            Background = StageStyle.RailBgBrush,
            BorderBrush = StageStyle.DividerBrush,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = rail,
        };
        grid.Children.Add(railBorder);

        // Right column: top custom chrome strip + scrollable page content.
        var right = new Grid();
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        right.Children.Add(StageStyle.ChromeButtons(this, allowMinimize: true));

        var page = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            PanningMode = PanningMode.VerticalOnly,
        };
        _pageScroller = page;
        Grid.SetRow(page, 1);
        right.Children.Add(page);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);

        var pages = new UIElement?[_tabs.Length];
        var navItems = new List<RadioButton>();
        var navStyle = StageStyle.StyleOf(this, StageStyle.NavItemKey);

        int current = 0;
        StackPanel Page(int i)
        {
            if (pages[i] is null)
            {
                var root = new StackPanel { Margin = new Thickness(28, 4, 28, 28) };
                _tabs[i].Fill(root);
                pages[i] = root;
            }
            return (StackPanel)pages[i]!;
        }

        void Select(int i)
        {
            i = Math.Clamp(i, 0, _tabs.Length - 1);
            current = i;
            page.Content = Page(i);
            page.ScrollToTop();
            if (navItems[i].IsChecked != true) navItems[i].IsChecked = true;
            _config.Current.SettingsTab = i;
        }
        _selectTab = Select;

        SearchBox(Page, Select, results => { page.Content = results ?? Page(current); page.ScrollToTop(); });
        rail.Children.Insert(rail.Children.IndexOf(brand) + 1, _searchHolder!);

        for (int i = 0; i < _tabs.Length; i++)
        {
            int index = i;
            var item = new RadioButton
            {
                Style = navStyle,
                GroupName = "SettingsNav",
                Content = new TextBlock
                {
                    Text = Loc.T(_tabs[i].Key),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            item.Checked += (_, _) => Select(index);
            navItems.Add(item);
            rail.Children.Add(item);
        }

        var tab = Environment.GetEnvironmentVariable("CUEFLOW_SETTINGS_TAB") is { } t && int.TryParse(t, out var ti) ? ti : _config.Current.SettingsTab;
        Select(Math.Clamp(tab, 0, _tabs.Length - 1));

        _shell = new Border { Background = StageStyle.WindowBackground, Child = grid };
        return _shell;
    }

    private void BuildAccountsTab(StackPanel root)
    {
        root.Children.Add(StageStyle.PageTitle(Loc.T("settings.tab.accounts")));
        root.Children.Add(StageStyle.SectionHeading(Loc.T("accounts.title"), first: true));
        root.Children.Add(new Streaming.AccountsPanel(_webPlayers!));
        BuildIntegrations(root);
    }

    private void BuildGeneral(StackPanel root)
    {
        root.Children.Add(StageStyle.SectionHeading(Loc.T("settings.general"), first: true));

        var lang = new ComboBox { Width = 220 };
        foreach (var (_, name) in Loc.Available) lang.Items.Add(name);
        lang.SelectedIndex = Math.Max(0, Loc.Available.ToList().FindIndex(x => x.Code == Loc.Language));
        lang.SelectionChanged += (_, _) =>
        {
            if (lang.SelectedIndex < 0) return;
            _config.Current.Language = Loc.Available[lang.SelectedIndex].Code;
            Changed(rebuild: false);
        };

        bool autostart = false;
        try { autostart = WindowsIntegration.StartsWithWindows; } catch { }

        var status = new TextBlock { Visibility = Visibility.Collapsed };
        var shortcut = StageStyle.QuietButton(Loc.T("general.shortcut"), () =>
        {
            try
            {
                var path = WindowsIntegration.CreateShortcuts();
                status.Text = Loc.T("general.shortcutDone", path);
            }
            catch (Exception ex)
            {
                status.Text = Loc.T("general.shortcutFailed", ex.Message);
            }
            status.Visibility = Visibility.Visible;
        });

        root.Children.Add(StageStyle.RowsCard(
            StageStyle.Row(Loc.T("tray.language"), lang),
            StageStyle.ToggleRow(Loc.T("general.autostart"), autostart, v =>
            {
                try { WindowsIntegration.StartsWithWindows = v; }
                catch (Exception ex) { Log.Warn($"Autostart: {ex.Message}"); }
            }),
            StageStyle.Row(Loc.T("general.shortcut"), shortcut, descriptionBlock: status)));
    }

    /// <summary>
    /// The palette picker: each palette is shown as the mascot in its own colours on its own background, so the choice is
    /// seen, not read. The 16 named ones first, then one of the 10 groups at a time, and "by the cover" as before.
    /// </summary>
    private void BuildMini(StackPanel root)
    {
        var c = _config.Current;
        root.Children.Add(StageStyle.SectionHeading(Loc.T("settings.mini"), first: true));
        root.Children.Add(StageStyle.RowsCard(
            StageStyle.ToggleRow(Loc.T("mini.onTop"), c.Mini.OnTop, v => { _config.Current.Mini.OnTop = v; Changed(rebuild: false); })));
        root.Children.Add(StageStyle.SectionHeading(Loc.T("settings.stage")));
        root.Children.Add(StageStyle.RowsCard(
            StageStyle.ToggleRow(Loc.T("stage.musicVideo"), c.Stage.MusicVideo, v => { _config.Current.Stage.MusicVideo = v; Changed(rebuild: false); }),
            StageStyle.ToggleRow(Loc.T("stage.lite"), c.Stage.Lite, v => { _config.Current.Stage.Lite = v; Changed(rebuild: false); }),
            StageStyle.ToggleRow(Loc.T("island.on"), c.Island.On, v => { _config.Current.Island.On = v; Changed(rebuild: false); })));
        root.Children.Add(StageStyle.SectionHeading(Loc.T("settings.sound")));
        var fade = StageStyle.SliderRow(Loc.T("sound.fadeSeconds"), 1, 12, c.Sound.FadeSeconds, v => Loc.T("sound.seconds", v.ToString("0")), v => { _config.Current.Sound.FadeSeconds = Math.Round(v); Changed(rebuild: false); }).Row;
        fade.Visibility = c.Sound.Fade ? Visibility.Visible : Visibility.Collapsed;
        root.Children.Add(StageStyle.RowsCard(
            DeviceRow(),
            StageStyle.ToggleRow(Loc.T("sound.level"), c.Sound.Level, v => { _config.Current.Sound.Level = v; Changed(rebuild: false); }),
            StageStyle.ToggleRow(Loc.T("sound.fade"), c.Sound.Fade, v => { _config.Current.Sound.Fade = v; fade.Visibility = v ? Visibility.Visible : Visibility.Collapsed; Changed(rebuild: false); }),
            fade,
            StageStyle.ToggleRow(Loc.T("general.lockScreen"), c.LockScreenPlayer, v => { _config.Current.LockScreenPlayer = v; Changed(rebuild: false); }),
            StageStyle.ToggleRow(Loc.T("general.lockScreenArt"), c.LockScreenArt, v => { _config.Current.LockScreenArt = v; Changed(rebuild: false); })));
    }

    /// <summary>Where Cueflow plays: the Windows default or one of the active output devices.</summary>
    private UIElement DeviceRow()
    {
        var box = new ComboBox { MinWidth = 220, MaxWidth = 320 };
        var devices = new List<(string? Id, string? Name)> { (null, null) };
        try { devices.AddRange(Audio.LoopbackAnalyzer.ListOutputDevices().Select(d => ((string?)d.Id, (string?)d.Name))); }
        catch (Exception ex) { Log.Warn($"Output devices: {ex.Message}"); }
        var s = _config.Current.Sound;
        if (s.DeviceId is { } saved && devices.All(d => d.Id != saved)) devices.Add((saved, s.DeviceName + " · " + Loc.T("sound.deviceAway")));
        foreach (var d in devices) box.Items.Add(d.Id is null ? Loc.T("sound.deviceDefault") : d.Name);
        box.SelectedIndex = Math.Max(0, devices.FindIndex(d => d.Id == s.DeviceId));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex < 0) return;
            var (id, name) = devices[box.SelectedIndex];
            _config.Current.Sound.DeviceId = id;
            if (id is null || !name!.EndsWith(Loc.T("sound.deviceAway"))) _config.Current.Sound.DeviceName = name;
            Changed(rebuild: false);
        };
        return StageStyle.Row(Loc.T("sound.device"), box, Loc.T("sound.deviceNote"));
    }

    public Action? OpenDiagnostics { get; set; }
    private void BuildPerformance(StackPanel root)
    {
        root.Children.Add(StageStyle.SectionHeading(Loc.T("tray.optimized")));
        var opt = new ComboBox { MinWidth = 220, MaxWidth = 380 };
        var keys = new[] { "auto", "on", "off" };
        foreach (var k in keys) opt.Items.Add(Loc.T("optimized." + k));
        opt.SelectedIndex = Math.Max(0, Array.IndexOf(keys, _config.Current.OptimizedMode));
        opt.SelectionChanged += (_, _) =>
        {
            if (opt.SelectedIndex < 0) return;
            _config.Current.OptimizedMode = keys[opt.SelectedIndex];
            Changed(rebuild: false);
        };
        root.Children.Add(StageStyle.RowsCard(StageStyle.Row(Loc.T("tray.optimized"), opt),
            StageStyle.ToggleRow(Loc.T("audit.game"), _config.Current.GameMode, enabled =>
            {
                _config.Current.GameMode = enabled;
                Changed(rebuild: false);
            }, Loc.T("audit.gameInfo")),
            StageStyle.Row(Loc.T("audit.status"), StageStyle.QuietButton(Loc.T("audit.open"), () => OpenDiagnostics?.Invoke()))));
    }

    // ---------- lyrics & wallpaper ----------

    private void BuildWallpaper(StackPanel root)
    {
        var wp = _config.Current.Wallpaper;
        root.Children.Add(StageStyle.RowsCard(
            StageStyle.ToggleRow(Loc.T("settings.wallpaper.all"), wp.Monitors == "all", v => { wp.Monitors = v ? "all" : "primary"; Changed(rebuild: false); }),
            StageStyle.ToggleRow(Loc.T("settings.wallpaper.pause"), wp.PauseWhenCovered, v => { wp.PauseWhenCovered = v; Changed(rebuild: false); })));
        root.Children.Add(StageStyle.MutedNote(Loc.T("settings.wallpaper.help")));
    }

    // ---------- integrations ----------

    private void BuildIntegrations(StackPanel root)
    {
        // Spotify Web API (playlists, liked, search, queue). Each user registers a free app: no secret, PKCE.
        root.Children.Add(StageStyle.SectionHeading(Loc.T("settings.integrations")));

        var spCard = new StackPanel();
        spCard.Children.Add(new TextBlock
        {
            Text = Loc.T("settings.spotify.help", SpotifyAuth.RedirectUri),
            Foreground = StageStyle.MutedBrush,
            FontSize = 12,
            LineHeight = 17,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(16, 14, 16, 12),
        });
        spCard.Children.Add(StageStyle.Divider());

        var redirect = new TextBox
        {
            Text = SpotifyAuth.RedirectUri,
            IsReadOnly = true,
            FontFamily = StageStyle.MonoFont,
            FontSize = 12,
            Margin = new Thickness(16, 12, 16, 12),
        };
        spCard.Children.Add(redirect);
        spCard.Children.Add(StageStyle.Divider());

        var idBox = new TextBox
        {
            Text = _config.Current.Spotify.ClientId ?? "",
            Width = 280,
            FontFamily = StageStyle.MonoFont,
            FontSize = 12.5,
        };
        idBox.LostFocus += (_, _) =>
        {
            var v = idBox.Text.Trim();
            _config.Current.Spotify.ClientId = v.Length == 0 ? null : v;
            SaveConfig();
        };
        spCard.Children.Add(StageStyle.Row(Loc.T("settings.spotify.clientId"), idBox));
        spCard.Children.Add(StageStyle.Divider());

        var status = new TextBlock
        {
            Foreground = StageStyle.MutedBrush,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
        };
        var connect = StageStyle.PrimaryButton("");
        var dev = StageStyle.QuietButton(Loc.T("settings.spotify.dashboard"), () => OpenUrl("https://developer.spotify.com/dashboard"));
        dev.Margin = new Thickness(8, 0, 8, 0);

        void Update()
        {
            bool connected = _spotify?.IsConnected == true;
            status.Text = connected ? Loc.T("settings.spotify.connected") : Loc.T("settings.spotify.notConnected");
            status.Foreground = connected ? StageStyle.SuccessBrush : StageStyle.MutedBrush;
            connect.Content = connected ? Loc.T("settings.spotify.disconnect") : Loc.T("settings.spotify.connect");
            connect.Style = connected ? (Style)FindResource(typeof(Button)) : StageStyle.StyleOf(this, StageStyle.PrimaryButtonKey);
        }

        connect.Click += async (_, _) =>
        {
            if (_spotify is null) return;
            if (_spotify.IsConnected) { _spotify.Disconnect(); Update(); return; }
            _config.Current.Spotify.ClientId = idBox.Text.Trim() is { Length: > 0 } v ? v : null;
            SaveConfig();
            if (_config.Current.Spotify.ClientId is null) { status.Text = Loc.T("settings.spotify.needId"); return; }
            connect.IsEnabled = false;
            status.Text = Loc.T("settings.spotify.waiting");
            bool ok = false;
            try
            {
                ok = await _spotify.ConnectAsync();
            }
            catch (Exception ex)
            {
                Log.Warn($"Spotify connect: {ex.Message}");
            }
            finally
            {
                connect.IsEnabled = true;
                Update();
                if (!ok) status.Text = Loc.T("spotify.authFailed");
            }
        };
        Update();

        var spFooter = new WrapPanel { Margin = new Thickness(16, 12, 16, 12), VerticalAlignment = VerticalAlignment.Center };
        spFooter.Children.Add(connect);
        spFooter.Children.Add(dev);
        spFooter.Children.Add(status);
        spCard.Children.Add(spFooter);
        root.Children.Add(StageStyle.Card(spCard));

        // Browser extension (YouTube Music, SoundCloud, Amazon Music, Apple Music, Spotify Web).
        root.Children.Add(StageStyle.SectionHeading(Loc.T("settings.extension")));
        var extCard = new StackPanel();
        extCard.Children.Add(new TextBlock
        {
            Text = Loc.T("settings.extension.help"),
            Foreground = StageStyle.MutedBrush,
            FontSize = 12,
            LineHeight = 17,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(16, 14, 16, 12),
        });
        extCard.Children.Add(StageStyle.Divider());

        var folder = ExtensionFolder();
        var pages = new WrapPanel { Margin = new Thickness(16, 12, 16, 12) };
        var open = StageStyle.QuietButton(Loc.T("settings.extension.openFolder"), () => { if (folder is not null) OpenUrl(folder); });
        open.IsEnabled = folder is not null;
        open.Margin = new Thickness(0, 0, 8, 0);
        pages.Children.Add(open);

        foreach (var (name, url) in new[] { ("Chrome", "chrome://extensions"), ("Edge", "edge://extensions") })
        {
            var b = StageStyle.QuietButton(name, () => Clipboard.SetText(url));
            b.Margin = new Thickness(0, 0, 8, 0);
            b.ToolTip = Loc.T("settings.extension.copyUrl", url);
            pages.Children.Add(b);
        }
        extCard.Children.Add(pages);
        root.Children.Add(StageStyle.Card(extCard));
        root.Children.Add(StageStyle.MutedNote($"ID: {BridgeNames.ExtensionId}"));
    }

    private void BuildLicenseAndUpdates(StackPanel root)
    {
        // Licence: verified offline, so it never depends on the network or a slow start.
        root.Children.Add(StageStyle.SectionHeading(Loc.T("settings.license"), first: true));

        var licBody = new StackPanel { Margin = new Thickness(16, 14, 16, 14) };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13.5, LineHeight = 19 };
        var key = new TextBox
        {
            Margin = new Thickness(0, 12, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 56,
            MaxHeight = 84,
            VerticalContentAlignment = VerticalAlignment.Top,
            FontFamily = StageStyle.MonoFont,
            FontSize = 12,
        };
        var activate = StageStyle.PrimaryButton(Loc.T("license.activate"));
        activate.Margin = new Thickness(0, 12, 8, 0);
        var remove = StageStyle.QuietButton(Loc.T("license.deactivate"));
        remove.Margin = new Thickness(0, 12, 8, 0);

        void Refresh()
        {
            var state = _license?.State ?? License.LicenseState.None;
            status.Text = _license?.Describe() ?? Loc.T("license.none");
            status.Foreground = state == License.LicenseState.Active ? StageStyle.SuccessBrush : StageStyle.TextBrush;
            bool has = state != License.LicenseState.None;
            key.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
            activate.Visibility = key.Visibility;
            remove.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        }

        activate.Click += (_, _) =>
        {
            if (_license is null) return;
            if (_license.Activate(key.Text)) key.Clear();
            else status.Text = Loc.T("license.wrongKey");
            if (_license.State != License.LicenseState.None) Refresh();
        };
        remove.Click += (_, _) => { _license?.Deactivate(); Refresh(); };

        licBody.Children.Add(status);
        licBody.Children.Add(key);
        var lr = new WrapPanel();
        lr.Children.Add(activate);
        lr.Children.Add(remove);
        licBody.Children.Add(lr);
        Refresh();
        root.Children.Add(StageStyle.Card(licBody));

        // Updates from GitHub Releases.
        root.Children.Add(StageStyle.SectionHeading(Loc.T("settings.updates")));
        var u = _config.Current.Update;
        var repo = new TextBox
        {
            Text = u.Repository ?? "",
            Width = 260,
            ToolTip = "owner/repository",
            FontFamily = StageStyle.MonoFont,
            FontSize = 12.5,
        };
        repo.LostFocus += (_, _) =>
        {
            var v = repo.Text.Trim();
            u.Repository = v.Length == 0 ? null : v.Replace("https://github.com/", "").Trim('/');
            repo.Text = u.Repository ?? "";
            SaveConfig();
        };

        var upStatus = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = StageStyle.MutedBrush,
            FontSize = 12,
            LineHeight = 17,
            Margin = new Thickness(0, 8, 0, 0),
        };
        var check = StageStyle.QuietButton(Loc.T("update.checkNow"));
        check.Margin = new Thickness(0, 0, 8, 0);
        var install = StageStyle.PrimaryButton(Loc.T("update.install"));
        install.Margin = new Thickness(0, 0, 8, 0);
        var skip = StageStyle.QuietButton(Loc.T("update.skip"));
        skip.Margin = new Thickness(0, 0, 8, 0);

        void Sync()
        {
            var raw = _updater?.Status ?? "";
            upStatus.Text = raw.Length > 0 ? raw : string.IsNullOrWhiteSpace(u.Repository) ? Loc.T("update.noRepo") : "";
            upStatus.Visibility = string.IsNullOrEmpty(upStatus.Text) ? Visibility.Collapsed : Visibility.Visible;
            var vis = _updater?.Available is null ? Visibility.Collapsed : Visibility.Visible;
            install.Visibility = skip.Visibility = vis;
            if (_updater?.Available is { } a) install.Content = Loc.T("update.installVersion", a.Tag);
        }

        EventHandler onChange = (_, _) => Dispatcher.BeginInvoke(new Action(Sync));
        if (_updater is not null)
        {
            _updater.Changed += onChange;
            Closed += (_, _) => _updater.Changed -= onChange;
        }
        check.Click += async (_, _) =>
        {
            if (_updater is null) return;
            repo.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            await _updater.CheckAsync(manual: true);
        };
        install.Click += (_, _) => _installUpdate();
        skip.Click += (_, _) => _updater?.Skip();

        var footer = new StackPanel { Margin = new Thickness(16, 12, 16, 14) };
        var ur = new WrapPanel();
        ur.Children.Add(check);
        ur.Children.Add(install);
        ur.Children.Add(skip);
        footer.Children.Add(ur);
        footer.Children.Add(upStatus);

        var versionRow = new Grid { MinHeight = 48, Margin = new Thickness(16, 10, 16, 10) };
        versionRow.Children.Add(new TextBlock
        {
            Text = Loc.T("update.current", Update.Updater.Current.ToString(3)),
            FontSize = 13.5,
            Foreground = StageStyle.TextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        });

        root.Children.Add(StageStyle.RowsCard(
            versionRow,
            StageStyle.Row(Loc.T("update.repository"), repo),
            StageStyle.ToggleRow(Loc.T("update.auto"), u.AutoCheck, v => { u.AutoCheck = v; SaveConfig(); }),
            StageStyle.ToggleRow(Loc.T("update.prerelease"), u.IncludePrerelease, v => { u.IncludePrerelease = v; SaveConfig(); }),
            footer));
        Sync();
    }

    /// <summary>The unpacked extension shipped next to the app (or in the source tree when run from it).</summary>
    private static string? ExtensionFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 7 && dir is not null; i++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "browser-extension");
            if (File.Exists(Path.Combine(candidate, "manifest.json"))) return candidate;
        }
        return null;
    }

    private static void OpenUrl(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn($"Open {target}: {ex.Message}"); }
    }

    private void SaveConfig()
    {
        if (!SuppressConfigSave) _config.Save();
    }

    private void Changed(bool rebuild)
    {
        SaveConfig();
        _config.RaiseChanged();
        if (rebuild) { _rebuild.Stop(); _rebuild.Start(); }
    }

    private static UIElement SliderRow(string label, double min, double max, double value, Action<double> set) =>
        StageStyle.SliderRow(label, min, max, value, v => v.ToString("0.##"), set).Row;
}
