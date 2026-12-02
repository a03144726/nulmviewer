using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace nulmviewer.Ui;

public static class Theme
{
    // 中央のグラフィックが最も映えるよう、ビューポートは素直な中間ダーク
    public static readonly Color Viewport = Color.FromArgb(26, 26, 26);
    public static readonly Color Base = Color.FromArgb(31, 31, 31);
    public static readonly Color Surface = Color.FromArgb(37, 37, 38);
    public static readonly Color Header = Color.FromArgb(43, 43, 44);
    public static readonly Color Raised = Color.FromArgb(51, 51, 52);
    public static readonly Color Hover = Color.FromArgb(58, 58, 60);
    public static readonly Color Pressed = Color.FromArgb(68, 68, 70);

    /// <summary>ドック間の区切り (背景より暗い 1px 線)。</summary>
    public static readonly Color Border = Color.FromArgb(18, 18, 18);
    /// <summary>入力欄やボタンの輪郭 (背景より明るい 1px 線)。</summary>
    public static readonly Color BorderStrong = Color.FromArgb(66, 66, 68);

    public static readonly Color Text = Color.FromArgb(214, 214, 214);
    public static readonly Color TextDim = Color.FromArgb(156, 156, 156);
    public static readonly Color TextFaint = Color.FromArgb(112, 112, 112);

    /// <summary>彩度を抑えたアクセント。選択マーカー・フォーカス・再生ヘッドにのみ使う。</summary>
    public static readonly Color Accent = Color.FromArgb(104, 151, 214);
    public static readonly Color AccentHover = Color.FromArgb(134, 172, 224);
    public static readonly Color Selection = Color.FromArgb(55, 59, 66);
    public static readonly Color SelectionInactive = Color.FromArgb(48, 49, 52);
    public static readonly Color Warn = Color.FromArgb(214, 164, 92);

    public static readonly Font UiFont = Pick(9f, FontStyle.Regular, "Yu Gothic UI", "Meiryo UI", "Segoe UI");
    public static readonly Font UiSmall = Pick(8.25f, FontStyle.Regular, "Yu Gothic UI", "Meiryo UI", "Segoe UI");
    public static readonly Font UiStrong = Pick(9f, FontStyle.Regular, "Yu Gothic UI Semibold", "Meiryo UI")
                                           is { Name: "Yu Gothic UI Semibold" } f ? f
                                           : Pick(9f, FontStyle.Bold, "Yu Gothic UI", "Meiryo UI", "Segoe UI");
    public static readonly Font Mono = Pick(9f, FontStyle.Regular, "Cascadia Mono", "Consolas");
    public static readonly Font MonoSmall = Pick(8.25f, FontStyle.Regular, "Cascadia Mono", "Consolas");
    public static readonly Font MonoLarge = Pick(10f, FontStyle.Regular, "Cascadia Mono", "Consolas");

    private static Font Pick(float size, FontStyle style, params string[] names)
    {
        foreach (var n in names)
        {
            var f = new Font(n, size, style);
            if (string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)) return f;
            f.Dispose();
        }
        return new Font(FontFamily.GenericSansSerif, size, style);
    }

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0.5f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRound(Graphics g, Color c, RectangleF r, float radius)
    {
        using var path = RoundRect(r, radius);
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
    }

    public static void DrawRound(Graphics g, Color c, RectangleF r, float radius)
    {
        using var path = RoundRect(r, radius);
        using var pen = new Pen(c);
        g.DrawPath(pen, path);
    }

    /// <summary>ピクセル境界にそろえた 1px の矩形枠。</summary>
    public static void DrawFrame(Graphics g, Color c, Rectangle r)
    {
        using var pen = new Pen(c);
        g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
    }

    public static void Fill(Graphics g, Color c, Rectangle r)
    {
        using var b = new SolidBrush(c);
        g.FillRectangle(b, r);
    }

    // ------------------------------------------------------------ OS 連携

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);

    /// <summary>
    /// タイトルバーをダークにする。DWMWA_USE_IMMERSIVE_DARK_MODE (20, 旧 19)。
    /// Windows 11 ではキャプション色 (35) と枠線色 (34) もメニューバーと同じ色にそろえる。非対応環境では無視される。
    /// </summary>
    public static void UseDarkTitleBar(IntPtr hwnd)
    {
        int on = 1;
        if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0)
            DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int));
        int caption = ToColorRef(Base), border = ToColorRef(Border), text = ToColorRef(TextDim);
        DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));
        DwmSetWindowAttribute(hwnd, 34, ref border, sizeof(int));
        DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));
    }

    private static int ToColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    /// <summary>スクロールバーやツリーの展開記号をダーク版にする。</summary>
    public static void UseDarkScrollBars(Control c)
    {
        if (c.IsHandleCreated) SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
        else c.HandleCreated += (_, _) => SetWindowTheme(c.Handle, "DarkMode_Explorer", null);
    }
}

/// <summary>メニュー / ステータスバー用の配色。</summary>
public sealed class DarkColorTable : ProfessionalColorTable
{
    public override Color MenuStripGradientBegin => Theme.Base;
    public override Color MenuStripGradientEnd => Theme.Base;
    public override Color StatusStripGradientBegin => Theme.Base;
    public override Color StatusStripGradientEnd => Theme.Base;
    public override Color ToolStripDropDownBackground => Theme.Header;
    public override Color ImageMarginGradientBegin => Theme.Header;
    public override Color ImageMarginGradientMiddle => Theme.Header;
    public override Color ImageMarginGradientEnd => Theme.Header;
    public override Color MenuBorder => Theme.Border;
    public override Color MenuItemBorder => Theme.Hover;
    public override Color MenuItemSelected => Theme.Hover;
    public override Color MenuItemSelectedGradientBegin => Theme.Hover;
    public override Color MenuItemSelectedGradientEnd => Theme.Hover;
    public override Color MenuItemPressedGradientBegin => Theme.Header;
    public override Color MenuItemPressedGradientEnd => Theme.Header;
    public override Color SeparatorDark => Theme.BorderStrong;
    public override Color SeparatorLight => Theme.BorderStrong;
    public override Color CheckBackground => Theme.Raised;
    public override Color CheckSelectedBackground => Theme.Raised;
    public override Color CheckPressedBackground => Theme.Raised;
}

public sealed class DarkToolStripRenderer : ToolStripProfessionalRenderer
{
    public DarkToolStripRenderer() : base(new DarkColorTable()) { RoundedEdges = false; }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = !e.Item.Enabled ? Theme.TextFaint
                    : e.Item.Owner is StatusStrip ? Theme.TextDim
                    : Theme.Text;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = Theme.TextDim;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var r = e.ImageRectangle;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Theme.Text, 1.6f);
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
        g.DrawLines(pen, new[] { new PointF(cx - 4, cy), new PointF(cx - 1, cy + 3), new PointF(cx + 4, cy - 3) });
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown)
        {
            using var pen = new Pen(Theme.Border);
            var r = e.AffectedBounds;
            e.Graphics.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
        }
        else
        {
            using var pen = new Pen(Theme.Border);
            var r = e.AffectedBounds;
            if (e.ToolStrip is StatusStrip) e.Graphics.DrawLine(pen, r.Left, r.Top, r.Right, r.Top);
            else e.Graphics.DrawLine(pen, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
        }
    }
}
