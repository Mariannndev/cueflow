using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Cueflow.Core;

namespace Cueflow.Player;

/// <summary>Search across every settings page: the hits list where each setting lives; a click opens its page
/// and briefly lights the row up.</summary>
internal sealed partial class SettingsWindow
{
    private TextBox? _search;

    internal TextBox? SearchField => _search;

    /// <param name="page">Builds (if needed) and returns a tab's page without showing it.</param>
    private TextBox SearchBox(Func<int, StackPanel> page, Action<int> select, Action<UIElement?> show)
    {
        var box = new TextBox
        {
            FontSize = 13,
            Padding = new Thickness(4, 7, 10, 7),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            MinHeight = 34,
        };
        box.SetValue(AutomationPropertiesName, Loc.T("settings.search"));
        _search = box;

        // A magnifier (Lucide "search") and a hint beside the field, in one rounded frame.
        var hint = new TextBlock { Text = Loc.T("settings.search"), Foreground = StageStyle.MutedBrush, FontSize = 13, IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        var glass = StageStyle.VectorIcon("M11 3a8 8 0 1 0 0 16a8 8 0 1 0 0-16M21 21l-4.3-4.3", 14, 14, StageStyle.MutedBrush);
        glass.IsHitTestVisible = false;
        glass.Margin = new Thickness(11, 0, 0, 0);
        glass.VerticalAlignment = VerticalAlignment.Center;

        box.TextChanged += (_, _) =>
        {
            var q = box.Text.Trim();
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (q.Length < 2) { show(null); return; }
            var hits = new List<(int Tab, TextBlock Label)>();
            for (int i = 0; i < _tabs.Length; i++)
                foreach (var tb in Labels(page(i)))
                    if (tb.Text.Contains(q, StringComparison.CurrentCultureIgnoreCase) && hits.Count < 40) hits.Add((i, tb));
            show(Results(q, hits, (tab, label) =>
            {
                box.Text = "";
                select(tab);
                var root = page(tab);
                Dispatcher.BeginInvoke(() => Light(label, root), System.Windows.Threading.DispatcherPriority.Loaded);
            }));
        };
        box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && box.Text.Length > 0) { box.Text = ""; e.Handled = true; } };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { box.Focus(); box.SelectAll(); e.Handled = true; }
        };

        var inner = new Grid();
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inner.Children.Add(glass);
        Grid.SetColumn(box, 1);
        Grid.SetColumn(hint, 1);
        inner.Children.Add(box);
        inner.Children.Add(hint);
        var holder = new Border
        {
            Child = inner,
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(0x0D, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 14),
            Cursor = Cursors.IBeam,
        };
        holder.MouseLeftButtonDown += (_, _) => box.Focus();
        _searchHolder = holder;
        return box;
    }

    private Border? _searchHolder;

    private static readonly DependencyProperty AutomationPropertiesName = System.Windows.Automation.AutomationProperties.NameProperty;

    /// <summary>Every visible text of a page that names something: labels, headings, choices.</summary>
    private static IEnumerable<TextBlock> Labels(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is TextBlock { Text.Length: > 1 } tb && tb.FontSize >= 13) yield return tb;
            foreach (var inner in Labels(child)) yield return inner;
        }
    }

    private UIElement Results(string query, List<(int Tab, TextBlock Label)> hits, Action<int, TextBlock> open)
    {
        var root = new StackPanel { Margin = new Thickness(28, 4, 28, 28) };
        root.Children.Add(StageStyle.PageTitle(Loc.T("settings.searchResults", query)));
        if (hits.Count == 0)
        {
            root.Children.Add(StageStyle.MutedNote(Loc.T("settings.searchNone")));
            return root;
        }
        var rows = new List<UIElement>();
        foreach (var (tab, label) in hits)
        {
            var line = new StackPanel();
            line.Children.Add(new TextBlock { Text = label.Text, FontSize = 13.5, Foreground = StageStyle.TextBrush, TextWrapping = TextWrapping.Wrap });
            line.Children.Add(new TextBlock { Text = Loc.T(_tabs[tab].Key), FontSize = 12, Foreground = StageStyle.MutedBrush, Margin = new Thickness(0, 2, 0, 0) });
            var b = new Button
            {
                Content = line,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(16, 10, 16, 10),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Template = PlainButton(),
            };
            b.Click += (_, _) => open(tab, label);
            rows.Add(b);
        }
        root.Children.Add(StageStyle.RowsCard(rows.ToArray()));
        return root;
    }

    private static ControlTemplate PlainButton()
    {
        var t = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border), "b");
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        border.AppendChild(content);
        t.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)), "b"));
        t.Triggers.Add(hover);
        var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)), "b"));
        t.Triggers.Add(focus);
        return t;
    }

    /// <summary>Scrolls to a setting and lights its row for a moment.</summary>
    private static void Light(TextBlock label, StackPanel page)
    {
        // Up to the setting's row (a Row grid), never past the page itself.
        DependencyObject? row = label;
        while (row is not null && row != page && row is not Grid { MinHeight: >= 40 }) row = LogicalTreeHelper.GetParent(row);
        if (row == page) row = null;
        var target = row as Panel ?? (FrameworkElement)label;
        target.BringIntoView();
        if (target is not Panel panel) return;
        var before = panel.Background;
        var glow = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
        panel.Background = glow;
        var fade = new System.Windows.Media.Animation.ColorAnimation(Color.FromArgb(0, 0xFF, 0xFF, 0xFF), TimeSpan.FromSeconds(1.6))
        {
            BeginTime = TimeSpan.FromSeconds(0.6),
        };
        fade.Completed += (_, _) => panel.Background = before;
        glow.BeginAnimation(SolidColorBrush.ColorProperty, fade);
    }
}
