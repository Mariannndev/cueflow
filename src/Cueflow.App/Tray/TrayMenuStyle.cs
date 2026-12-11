using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Cueflow.Tray;

/// <summary>
/// The tray menu in Windows 11's own look: rounded corners and shadow from the system, light or dark as Windows is set,
/// rounded highlight, Segoe UI and the system's icon font for the check marks and arrows.
/// </summary>
internal static class TrayMenuStyle
{
    private sealed record Palette(Color Back, Color Text, Color Muted, Color Hover, Color Line, Color Border);

    private static readonly Palette Dark = new(Color.FromArgb(44, 44, 44), Color.FromArgb(255, 255, 255), Color.FromArgb(150, 150, 150),
        Color.FromArgb(61, 61, 61), Color.FromArgb(64, 64, 64), Color.FromArgb(70, 70, 70));
    private static readonly Palette Light = new(Color.FromArgb(249, 249, 249), Color.FromArgb(26, 26, 26), Color.FromArgb(130, 130, 130),
        Color.FromArgb(234, 234, 234), Color.FromArgb(224, 224, 224), Color.FromArgb(214, 214, 214));

    public static bool SystemIsDark()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("SystemUsesLightTheme") is not int light || light == 0;
        }
        catch { return true; }
    }

    /// <summary>Called before each opening: the theme may have changed since.</summary>
    public static void Apply(ToolStripDropDown menu)
    {
        var p = SystemIsDark() ? Dark : Light;
        menu.Renderer = new Renderer(p);
        menu.Font = new Font("Segoe UI", 9.5f);
        menu.Padding = new Padding(4, 5, 4, 5);
        menu.BackColor = p.Back;
        menu.ForeColor = p.Text;
        if (menu is ToolStripDropDownMenu m) m.ShowImageMargin = false;
        Style(menu.Items, p);
        menu.Opened -= Round;
        menu.Opened += Round;
    }

    private static void Style(ToolStripItemCollection items, Palette p)
    {
        foreach (ToolStripItem item in items)
        {
            item.ForeColor = item.Enabled ? p.Text : p.Muted;
            if (item is ToolStripSeparator) continue;
            item.Padding = new Padding(26, 5, 18, 5); // room for the check on the left, the arrow on the right
            item.AutoSize = true;
            if (item is ToolStripMenuItem { DropDown: ToolStripDropDownMenu sub } mi && mi.HasDropDownItems)
            {
                sub.Renderer = new Renderer(p);
                sub.Font = new Font("Segoe UI", 9.5f);
                sub.Padding = new Padding(4, 5, 4, 5);
                sub.BackColor = p.Back;
                sub.ShowImageMargin = false;
                Style(sub.Items, p);
                sub.Opened -= Round;
                sub.Opened += Round;
            }
        }
    }

    // ---------- the window: rounded by Windows 11 itself ----------

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    private const int CornerPreference = 33, Round8 = 2, DarkMode = 20, BorderColor = 34;

    private static void Round(object? sender, EventArgs e)
    {
        if (sender is not ToolStripDropDown d || !d.IsHandleCreated) return;
        int round = Round8, dark = SystemIsDark() ? 1 : 0;
        DwmSetWindowAttribute(d.Handle, CornerPreference, ref round, sizeof(int));
        DwmSetWindowAttribute(d.Handle, DarkMode, ref dark, sizeof(int));
        var c = (d.Renderer as Renderer)?.P.Border ?? Color.Gray;
        int colorRef = c.R | (c.G << 8) | (c.B << 16);
        DwmSetWindowAttribute(d.Handle, BorderColor, ref colorRef, sizeof(int));
    }

    // ---------- the drawing ----------

    private sealed class Renderer : ToolStripProfessionalRenderer
    {
        public readonly Palette P;
        private static readonly Font Glyphs = new("Segoe Fluent Icons", 8f);

        public Renderer(Palette p) : base(new Colors(p)) { P = p; RoundedEdges = false; }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(P.Back);
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { } // Windows draws it (rounded)
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(2, 1, e.Item.Width - 4, e.Item.Height - 2);
            using var path = RoundRect(r, 4);
            using var b = new SolidBrush(P.Hover);
            g.FillPath(b, path);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using var pen = new Pen(P.Line);
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? P.Text : P.Muted;
            e.TextFormat |= TextFormatFlags.VerticalCenter;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) => Glyph(e.Graphics, "", new Rectangle(4, 0, 22, e.Item.Height), e.Item.Enabled);

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) =>
            Glyph(e.Graphics, "", new Rectangle(e.Item!.Width - 22, 0, 18, e.Item.Height), e.Item.Enabled);

        private void Glyph(Graphics g, string glyph, Rectangle r, bool enabled) =>
            TextRenderer.DrawText(g, glyph, Glyphs, r, enabled ? P.Text : P.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        private static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    private sealed class Colors : ProfessionalColorTable
    {
        private readonly Palette _p;
        public Colors(Palette p) { _p = p; UseSystemColors = false; }
        public override Color ToolStripDropDownBackground => _p.Back;
        public override Color MenuBorder => _p.Border;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => _p.Hover;
        public override Color ImageMarginGradientBegin => _p.Back;
        public override Color ImageMarginGradientMiddle => _p.Back;
        public override Color ImageMarginGradientEnd => _p.Back;
        public override Color SeparatorDark => _p.Line;
        public override Color SeparatorLight => _p.Back;
    }
}
