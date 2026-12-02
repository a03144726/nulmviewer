using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace nulmviewer.Ui;

internal static class Px
{
    public static int S(this Control c, int v) => c.LogicalToDeviceUnits(v);

    internal const TextFormatFlags Line = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
    internal const TextFormatFlags Measure = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

    public static int TextWidth(Graphics g, string s, Font f) => s.Length == 0 ? 0 : TextRenderer.MeasureText(g, s, f, Size.Empty, Measure).Width;
}

/// <summary>
/// SplitContainer のつまみ領域 (数 px) を Surface で塗り、中央に 1px の暗線だけを引く。
/// 見た目は 1px の境界線、掴める幅は SplitterWidth のまま。
/// </summary>
public static class Splitters
{
    public static void Style(SplitContainer s, int width)
    {
        s.SplitterWidth = width;
        s.BackColor = Theme.Base;
        s.Paint += (_, e) =>
        {
            var r = s.SplitterRectangle;
            Theme.Fill(e.Graphics, Theme.Base, r);
            if (s.Orientation == Orientation.Vertical)
                Theme.Fill(e.Graphics, Theme.Border, new Rectangle(r.X + r.Width / 2, r.Y, 1, r.Height));
            else
                Theme.Fill(e.Graphics, Theme.Border, new Rectangle(r.X, r.Y + r.Height / 2, r.Width, 1));
        };
    }
}

/// <summary>
/// ドッキングパネル。角丸や浮きは使わず、見出し帯 (Header 色 + 下 1px 線) と面だけで構成する。
/// 件数などは見出し右端に等幅の控えめな文字で出す。
/// </summary>
public class Card : Panel
{
    private string title = "", hint = "", badge = "";
    private int innerPadding;
    public int HeaderHeight => Title.Length > 0 ? this.S(26) : 0;

    [DefaultValue("")] public string Title { get => title; set { title = value; UpdatePadding(); Invalidate(); } }
    [DefaultValue("")] public string Hint { get => hint; set { hint = value; Invalidate(); } }
    [DefaultValue("")] public string Badge { get => badge; set { if (badge != value) { badge = value; Invalidate(); } } }
    [DefaultValue(0)] public int InnerPadding { get => innerPadding; set { innerPadding = value; UpdatePadding(); } }

    public Card()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        UpdatePadding();
    }

    private void UpdatePadding()
    {
        int p = this.S(innerPadding);
        Padding = new Padding(p, HeaderHeight + (HeaderHeight > 0 ? 1 : 0) + p, p, p);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Surface);
        if (HeaderHeight == 0) return;

        Theme.Fill(g, Theme.Header, new Rectangle(0, 0, Width, HeaderHeight));
        using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, 0, HeaderHeight, Width, HeaderHeight);

        int x = this.S(10), right = Width - this.S(10);
        if (badge.Length > 0)
        {
            int bw = Px.TextWidth(g, badge, Theme.MonoSmall);
            TextRenderer.DrawText(g, badge, Theme.MonoSmall, new Rectangle(right - bw, 0, bw, HeaderHeight), Theme.TextFaint, Px.Line);
            right -= bw + this.S(10);
        }
        int tw = Px.TextWidth(g, title, Theme.UiStrong);
        TextRenderer.DrawText(g, title, Theme.UiStrong, new Rectangle(x, 0, Math.Min(tw, right - x), HeaderHeight), Theme.Text, Px.Line | TextFormatFlags.EndEllipsis);
        if (hint.Length > 0)
        {
            int hx = x + tw + this.S(8);
            if (right - hx > this.S(24))
                TextRenderer.DrawText(g, hint, Theme.UiSmall, new Rectangle(hx, 1, right - hx, HeaderHeight), Theme.TextFaint, Px.Line | TextFormatFlags.EndEllipsis);
        }
    }
}

/// <summary>リスト行の表示内容。</summary>
public enum SegStyle { Primary, Dim, Faint, Mono, Accent }
public sealed record Seg(string Text, SegStyle Style = SegStyle.Primary);
public interface IRow
{
    IEnumerable<Seg> Left { get; }
    Seg? Right { get; }
}

/// <summary>フラットなリスト。選択行は全幅の淡いハイライト + 左端 2px のアクセント線。</summary>
public sealed class DarkList : ListBox
{
    private int hover = -1;

    public DarkList()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Font = Theme.UiFont;
        IntegralHeight = false;
        ItemHeight = this.S(24);
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        Theme.UseDarkScrollBars(this);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int i = IndexFromPoint(e.Location);
        if (i != hover) { InvalidateRow(hover); hover = i; InvalidateRow(hover); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        InvalidateRow(hover);
        hover = -1;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    private void InvalidateRow(int i)
    {
        if (i >= 0 && i < Items.Count) Invalidate(GetItemRectangle(i));
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        var g = e.Graphics;
        Theme.Fill(g, BackColor, e.Bounds);
        if (e.Index < 0 || e.Index >= Items.Count) return;

        bool sel = (e.State & DrawItemState.Selected) != 0;
        var r = e.Bounds;
        if (sel)
        {
            Theme.Fill(g, Focused ? Theme.Selection : Theme.SelectionInactive, r);
            Theme.Fill(g, Focused ? Theme.Accent : Theme.TextFaint, new Rectangle(r.X, r.Y, this.S(2), r.Height));
        }
        else if (e.Index == hover) Theme.Fill(g, Theme.Header, r);

        int x = r.X + this.S(10), right = r.Right - this.S(10);
        var item = Items[e.Index];
        if (item is IRow row)
        {
            if (row.Right is Seg rs)
            {
                var (font, col) = Style(rs.Style, sel);
                int w = Px.TextWidth(g, rs.Text, font);
                TextRenderer.DrawText(g, rs.Text, font, new Rectangle(right - w, r.Y, w, r.Height), col, Px.Line);
                right -= w + this.S(12);
            }
            foreach (var s in row.Left)
            {
                if (x >= right) break;
                var (font, col) = Style(s.Style, sel);
                int w = Px.TextWidth(g, s.Text, font);
                TextRenderer.DrawText(g, s.Text, font, new Rectangle(x, r.Y, right - x, r.Height), col, Px.Line | TextFormatFlags.EndEllipsis);
                x += w + this.S(8);
            }
        }
        else
            TextRenderer.DrawText(g, item.ToString(), Font, new Rectangle(x, r.Y, right - x, r.Height), Theme.Text, Px.Line | TextFormatFlags.EndEllipsis);
    }

    private static (Font, Color) Style(SegStyle s, bool sel) => s switch
    {
        SegStyle.Dim => (Theme.UiFont, Theme.TextDim),
        SegStyle.Faint => (Theme.UiSmall, sel ? Theme.TextDim : Theme.TextFaint),
        SegStyle.Mono => (Theme.Mono, sel ? Theme.Text : Theme.TextDim),
        SegStyle.Accent => (Theme.UiSmall, Theme.AccentHover),
        _ => (Theme.UiFont, Theme.Text),
    };
}

/// <summary>タイムライン風のシークバー。細いトラック + 縦線の再生ヘッド、ラベル位置に目盛り。</summary>
public sealed class SeekBar : Control
{
    private int max, value;
    private bool hot;
    public event EventHandler? Scroll;
    public bool Dragging { get; private set; }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<int> Marks { get; set; } = Array.Empty<int>();

    [DefaultValue(0)] public int Maximum { get => max; set { value = Math.Max(0, value); if (max != value) { max = value; this.value = Math.Min(this.value, max); Invalidate(); } } }
    [DefaultValue(0)] public int Value { get => value; set { value = Math.Clamp(value, 0, max); if (this.value != value) { this.value = value; Invalidate(); } } }

    public SeekBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.Surface;
    }

    private Rectangle Track
    {
        get
        {
            int pad = this.S(6), h = this.S(6);
            return new Rectangle(pad, (Height - h) / 2, Math.Max(1, Width - pad * 2), h);
        }
    }

    private float XOf(int v) => Track.X + (max == 0 ? 0 : (Track.Width - 1f) * v / max);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        var t = Track;
        // トラック (凹み) と再生済み範囲
        Theme.Fill(g, Theme.Base, t);
        int x = (int)Math.Round(XOf(value));
        if (x > t.X) Theme.Fill(g, Theme.Raised, new Rectangle(t.X, t.Y, x - t.X, t.Height));
        Theme.DrawFrame(g, Theme.Border, t);

        // ラベル目盛り
        using (var mark = new SolidBrush(Theme.TextFaint))
            foreach (var m in Marks)
                if (m >= 0 && m <= max)
                    g.FillRectangle(mark, (int)Math.Round(XOf(m)), t.Y - this.S(5), 1, this.S(4));

        // 再生ヘッド: 縦線 + 上部のつまみ
        var head = hot || Dragging ? Theme.AccentHover : Theme.Accent;
        Theme.Fill(g, head, new Rectangle(x - this.S(1), t.Y - this.S(6), this.S(2), t.Height + this.S(12)));
        Theme.Fill(g, head, new Rectangle(x - this.S(4), t.Y - this.S(7), this.S(8), this.S(4)));
    }

    private void SetFromMouse(int mx)
    {
        var t = Track;
        int v = max == 0 ? 0 : (int)Math.Round((mx - t.X) / (float)Math.Max(1, t.Width - 1) * max);
        v = Math.Clamp(v, 0, max);
        if (v != value) { value = v; Invalidate(); Scroll?.Invoke(this, EventArgs.Empty); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Dragging = true;
        Capture = true;
        value = -1;
        SetFromMouse(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Dragging) SetFromMouse(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Dragging = false;
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Cursor = Cursors.Hand; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
}

/// <summary>現在フレーム / 総フレーム (等幅) と停止状態・ラベル名。</summary>
public sealed class FrameReadout : Control
{
    private string current = "-", total = "", label = "";
    private bool stopped;
    [DefaultValue(false)] public bool ShowLabel { get; set; } = true;

    public FrameReadout()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.Surface;
    }

    public void Set(string cur, string tot, string lab, bool stop)
    {
        if (cur == current && tot == total && lab == label && stop == stopped) return;
        current = cur; total = tot; label = lab; stopped = stop;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        int x = 0;
        // 桁数が変わっても位置が揺れないよう、総フレームの桁数で右寄せ
        int digits = Math.Max(3, total.Length);
        string cur = current.PadLeft(digits);
        int w = Px.TextWidth(g, cur, Theme.MonoLarge);
        TextRenderer.DrawText(g, cur, Theme.MonoLarge, new Rectangle(x, 0, w, Height), Theme.Text, Px.Line);
        x += w;
        if (total.Length > 0)
        {
            var t = " / " + total;
            w = Px.TextWidth(g, t, Theme.MonoLarge);
            TextRenderer.DrawText(g, t, Theme.MonoLarge, new Rectangle(x, 0, w, Height), Theme.TextFaint, Px.Line);
            x += w + this.S(12);
        }
        if (stopped)
        {
            const string s = "STOP";
            w = Px.TextWidth(g, s, Theme.MonoSmall) + this.S(10);
            var r = new Rectangle(x, (Height - this.S(16)) / 2, w, this.S(16));
            Theme.DrawFrame(g, Color.FromArgb(150, Theme.Warn), r);
            TextRenderer.DrawText(g, s, Theme.MonoSmall, r, Theme.Warn, Px.Line | TextFormatFlags.HorizontalCenter);
            x += w + this.S(10);
        }
        if (label.Length > 0)
        {
            // ラベル名: 小さな旗印 + 名前
            int fy = Height / 2;
            Theme.Fill(g, Theme.TextFaint, new Rectangle(x, fy - this.S(5), 1, this.S(10)));
            using var flag = new SolidBrush(Theme.TextFaint);
            g.FillPolygon(flag, new[] { new Point(x + 1, fy - this.S(5)), new Point(x + this.S(6), fy - this.S(3)), new Point(x + 1, fy - this.S(1)) });
            x += this.S(10);
            TextRenderer.DrawText(g, label, Theme.UiFont, new Rectangle(x, 0, Math.Max(0, Width - x), Height), Theme.TextDim, Px.Line | TextFormatFlags.EndEllipsis);
        }
    }
}

/// <summary>
/// ツールバー用ボタン。通常は控えめな面、ホバーで明るく、
/// Active (再生中など) はベタ塗りせずアクセント色の 1px 枠と文字色で示す。
/// </summary>
public sealed class PillButton : Button
{
    private bool hot, down, active;

    /// <summary>旧 API 互換 (Active と同義)。</summary>
    [DefaultValue(false)] public bool Primary { get => active; set { active = value; Invalidate(); } }
    [DefaultValue(false)] public bool Active { get => active; set { active = value; Invalidate(); } }

    public PillButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        FlatStyle = FlatStyle.Flat;
        Font = Theme.UiFont;
        ForeColor = Theme.Text;
        BackColor = Theme.Surface;
        Height = this.S(26);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
    protected override bool ShowFocusCues => false;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        var r = new Rectangle(0, 0, Width, Height);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var fill = down ? Theme.Pressed : hot ? Theme.Hover : Theme.Raised;
        Theme.FillRound(g, fill, new RectangleF(0, 0, Width, Height), this.S(3));
        if (active) Theme.DrawRound(g, Color.FromArgb(170, Theme.Accent), new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), this.S(3));
        else if (hot) Theme.DrawRound(g, Theme.BorderStrong, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), this.S(3));
        g.SmoothingMode = SmoothingMode.None;

        var fg = active ? Theme.AccentHover : hot ? Theme.Text : Theme.TextDim;
        int tw = Text.Length > 0 ? Px.TextWidth(g, Text, Font) : 0;
        int iw = icon == ButtonIcon.None ? 0 : this.S(9) + (tw > 0 ? this.S(7) : 0);
        int x = (Width - tw - iw) / 2;
        if (icon != ButtonIcon.None)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawIcon(g, new RectangleF(x, Height / 2f - this.S(9) / 2f, this.S(9), this.S(9)), fg);
            g.SmoothingMode = SmoothingMode.None;
        }
        if (tw > 0) TextRenderer.DrawText(g, Text, Font, new Rectangle(x + iw, 0, tw + 2, Height), fg, Px.Line);
    }

    [DefaultValue(ButtonIcon.None)] public ButtonIcon Icon { get => icon; set { icon = value; Invalidate(); } }
    private ButtonIcon icon;

    private void DrawIcon(Graphics g, RectangleF r, Color c)
    {
        using var b = new SolidBrush(c);
        float bar = Math.Max(2, r.Width * 0.22f);
        PointF[] Tri(float x0, float x1, bool right) => right
            ? new[] { new PointF(x0, r.Top), new PointF(x1, r.Top + r.Height / 2), new PointF(x0, r.Bottom) }
            : new[] { new PointF(x1, r.Top), new PointF(x0, r.Top + r.Height / 2), new PointF(x1, r.Bottom) };
        switch (icon)
        {
            case ButtonIcon.Play:
                g.FillPolygon(b, Tri(r.Left + 1, r.Right, true));
                break;
            case ButtonIcon.Pause:
                g.FillRectangle(b, r.Left + 1, r.Top, bar, r.Height);
                g.FillRectangle(b, r.Right - bar - 1, r.Top, bar, r.Height);
                break;
            case ButtonIcon.Restart:
                g.FillRectangle(b, r.Left, r.Top, bar, r.Height);
                g.FillPolygon(b, Tri(r.Left + bar + 0.5f, r.Right, false));
                break;
            case ButtonIcon.Step:
                g.FillPolygon(b, Tri(r.Left, r.Right - bar - 0.5f, true));
                g.FillRectangle(b, r.Right - bar, r.Top, bar, r.Height);
                break;
        }
    }
}

public enum ButtonIcon { None, Play, Pause, Restart, Step }

/// <summary>
/// ツール向けのフラットなチェックボックス (クラス名は互換のため ToggleSwitch のまま)。
/// 13px の角四角 + チェック記号。色はニュートラルのみ。
/// </summary>
public sealed class ToggleSwitch : CheckBox
{
    private bool hot;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Font = Theme.UiFont;
        ForeColor = Theme.TextDim;
        BackColor = Theme.Surface;
        AutoSize = false;
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Size = GetPreferredSize(Size.Empty); }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }

    public override Size GetPreferredSize(Size proposed)
    {
        var t = TextRenderer.MeasureText(Text, Font, Size.Empty, Px.Measure);
        return new Size(this.S(13) + this.S(7) + t.Width + this.S(2), Math.Max(this.S(22), t.Height));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        int s = this.S(13);
        var box = new Rectangle(0, (Height - s) / 2, s, s);
        Theme.Fill(g, Checked ? Theme.Raised : Theme.Base, box);
        Theme.DrawFrame(g, hot || Focused ? Theme.TextFaint : Theme.BorderStrong, box);
        if (Checked)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(Theme.Text, Math.Max(1.5f, this.S(2) * 0.8f));
            float x = box.X, y = box.Y, k = s / 13f;
            g.DrawLines(pen, new[] { new PointF(x + 3 * k, y + 6.5f * k), new PointF(x + 5.5f * k, y + 9 * k), new PointF(x + 10 * k, y + 4 * k) });
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(s + this.S(7), 0, Width - s - this.S(7), Height),
                              hot ? Theme.Text : Theme.TextDim, Px.Line);
    }
}

/// <summary>再生速度 (0.05〜8 倍)。− / + クリック、ホイール、中央のダブルクリックで 1.00 に戻す。</summary>
public sealed class SpeedControl : Control
{
    private static readonly decimal[] Steps = { 0.05m, 0.1m, 0.25m, 0.5m, 0.75m, 1m, 1.25m, 1.5m, 2m, 3m, 4m, 6m, 8m };
    private decimal value = 1m;
    private int hotZone = -1;
    public event EventHandler? ValueChanged;

    [DefaultValue(typeof(decimal), "1")]
    public decimal Value
    {
        get => value;
        set { value = Math.Clamp(value, Steps[0], Steps[^1]); if (this.value != value) { this.value = value; Invalidate(); ValueChanged?.Invoke(this, EventArgs.Empty); } }
    }

    public SpeedControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
        BackColor = Theme.Surface;
        Size = new Size(this.S(100), this.S(24));
        Cursor = Cursors.Hand;
    }

    private int ZoneW => this.S(22);
    private int Zone(int x) => x < ZoneW ? 0 : x > Width - ZoneW ? 2 : 1;

    public void StepBy(int dir)
    {
        if (dir > 0) Value = Steps.FirstOrDefault(s => s > value, Steps[^1]);
        else Value = Steps.LastOrDefault(s => s < value, Steps[0]);
    }

    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int z = Zone(e.X); if (z != hotZone) { hotZone = z; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hotZone = -1; Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); StepBy(e.Delta > 0 ? 1 : -1); }
    protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); if (Zone(e.X) == 1) Value = 1m; }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        int z = Zone(e.X);
        if (z == 0) StepBy(-1);
        else if (z == 2) StepBy(1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        var r = new Rectangle(0, 0, Width, Height);
        Theme.Fill(g, Theme.Base, r);
        if (hotZone == 0) Theme.Fill(g, Theme.Hover, new Rectangle(1, 1, ZoneW - 1, Height - 2));
        if (hotZone == 2) Theme.Fill(g, Theme.Hover, new Rectangle(Width - ZoneW, 1, ZoneW - 1, Height - 2));
        using (var pen = new Pen(Theme.BorderStrong))
        {
            g.DrawLine(pen, ZoneW, 1, ZoneW, Height - 2);
            g.DrawLine(pen, Width - ZoneW - 1, 1, Width - ZoneW - 1, Height - 2);
        }
        Theme.DrawFrame(g, hotZone >= 0 ? Theme.TextFaint : Theme.BorderStrong, r);
        var f = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g, "−", Theme.UiFont, new Rectangle(0, 0, ZoneW, Height), hotZone == 0 ? Theme.Text : Theme.TextDim, f);
        TextRenderer.DrawText(g, "+", Theme.UiFont, new Rectangle(Width - ZoneW, 0, ZoneW, Height), hotZone == 2 ? Theme.Text : Theme.TextDim, f);
        TextRenderer.DrawText(g, $"{value:0.00}×", Theme.Mono, new Rectangle(ZoneW, 0, Width - ZoneW * 2, Height),
                              value == 1m ? Theme.Text : Theme.Warn, f);
    }
}

/// <summary>ショートカット案内。キーは細枠のキーキャップ、説明は淡色。入りきらない分は省略する。</summary>
public sealed class KeyHints : Control
{
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public (string key, string action)[] Items { get; set; } = Array.Empty<(string, string)>();
    [DefaultValue(false)] public bool AlignLeft { get; set; }

    public KeyHints()
    {
        BackColor = Theme.Surface;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        int pad = this.S(5), gap = this.S(5), between = this.S(16), capH = this.S(16);

        var widths = Items.Select(it => (kw: Px.TextWidth(g, it.key, Theme.UiSmall) + pad * 2, aw: Px.TextWidth(g, it.action, Theme.UiSmall))).ToArray();

        // 入るだけ描く (左寄せなら末尾から、右寄せなら先頭から省略)
        int total = 0, first = 0, last = Items.Length;
        if (AlignLeft)
        {
            for (last = 0; last < Items.Length; last++)
            {
                int w = widths[last].kw + gap + widths[last].aw + (last > 0 ? between : 0);
                if (total + w > Width) break;
                total += w;
            }
        }
        else
        {
            first = Items.Length;
            for (int i = Items.Length - 1; i >= 0; i--)
            {
                int w = widths[i].kw + gap + widths[i].aw + (i < Items.Length - 1 ? between : 0);
                if (total + w > Width) break;
                total += w;
                first = i;
            }
        }
        int x = AlignLeft ? 0 : Width - total;
        for (int i = first; i < last; i++)
        {
            var (kw, aw) = widths[i];
            var cap = new Rectangle(x, (Height - capH) / 2, kw, capH);
            Theme.DrawFrame(g, Theme.BorderStrong, cap);
            TextRenderer.DrawText(g, Items[i].key, Theme.UiSmall, cap, Theme.TextDim, Px.Line | TextFormatFlags.HorizontalCenter);
            x += kw + gap;
            TextRenderer.DrawText(g, Items[i].action, Theme.UiSmall, new Rectangle(x, 0, aw, Height), Theme.TextFaint, Px.Line);
            x += aw + between;
        }
    }
}

/// <summary>
/// 情報パネル。行間を詰めた key / value 表示で、数値は等幅で揃える。
/// Grid は幅が許せば 2 列に並べ、縦に間延びしないようにする。右クリックでテキストをコピー。
/// </summary>
public sealed class InfoView : ScrollableControl
{
    public abstract record Row;
    public sealed record Section(string Title) : Row;
    public sealed record KeyValue(string Key, string Value, bool Warn = false) : Row;
    public sealed record Grid(IReadOnlyList<(string Key, string Value)> Items) : Row;
    public sealed record Note(string Text, string? Sub = null) : Row;

    private List<Row> rows = new();
    private string placeholder = "";

    public InfoView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.Surface;
        AutoScroll = true;
        Theme.UseDarkScrollBars(this);
        var menu = new ContextMenuStrip { Renderer = new DarkToolStripRenderer() };
        menu.Items.Add("情報をコピー", null, (_, _) => { var t = PlainText(); if (t.Length > 0) Clipboard.SetText(t); });
        ContextMenuStrip = menu;
    }

    public void SetRows(IEnumerable<Row> r, string emptyText = "")
    {
        rows = r.ToList();
        placeholder = emptyText;
        AutoScrollPosition = Point.Empty;
        Relayout();
    }

    public string PlainText() => string.Join("\r\n", rows.Select(r => r switch
    {
        Section s => "\r\n[" + s.Title + "]",
        KeyValue kv => $"{kv.Key}: {kv.Value}",
        Grid gr => string.Join("\r\n", gr.Items.Select(i => $"{i.Key}: {i.Value}")),
        Note n => n.Sub != null ? $"  {n.Text}  {n.Sub}" : "  " + n.Text,
        _ => "",
    })).Trim();

    private int KeyWidth => this.S(78);
    private int GridKeyWidth => this.S(64);
    private int Pad => this.S(10);
    private int RowH => this.S(19);
    private bool TwoColumns => ClientSize.Width >= this.S(250);

    protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

    private const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    private int Measure(Row r, int width)
    {
        int vw = Math.Max(20, width - Pad * 2 - KeyWidth);
        return r switch
        {
            Section => this.S(24),
            KeyValue kv => Math.Max(RowH, TextRenderer.MeasureText(kv.Value, Theme.Mono, new Size(vw, 0), Wrap).Height + this.S(4)),
            Grid gr => RowH * (TwoColumns ? (gr.Items.Count + 1) / 2 : gr.Items.Count),
            Note => RowH,
            _ => 0,
        };
    }

    private void Relayout()
    {
        int w = ClientSize.Width;
        int h = this.S(2) + rows.Sum(r => Measure(r, w)) + this.S(6);
        AutoScrollMinSize = new Size(0, h);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        int w = ClientSize.Width;
        if (rows.Count == 0)
        {
            TextRenderer.DrawText(g, placeholder, Theme.UiSmall, new Rectangle(0, 0, w, ClientSize.Height), Theme.TextFaint,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        int y = this.S(2) + AutoScrollPosition.Y;
        foreach (var r in rows)
        {
            int h = Measure(r, w);
            if (y + h >= 0 && y <= ClientSize.Height)
            {
                switch (r)
                {
                    case Section s:
                    {
                        // 見出し + 右へ伸びる区切り線
                        int tw = Px.TextWidth(g, s.Title, Theme.UiSmall);
                        int cy = y + h / 2 + this.S(2);
                        TextRenderer.DrawText(g, s.Title, Theme.UiSmall, new Rectangle(Pad, y + this.S(4), tw + 2, h - this.S(4)), Theme.TextFaint, Px.Line);
                        using var pen = new Pen(Theme.Header);
                        g.DrawLine(pen, Pad + tw + this.S(8), cy, w - Pad, cy);
                        break;
                    }
                    case KeyValue kv:
                        TextRenderer.DrawText(g, kv.Key, Theme.UiFont, new Rectangle(Pad, y, KeyWidth, RowH), Theme.TextDim, Px.Line | TextFormatFlags.EndEllipsis);
                        TextRenderer.DrawText(g, kv.Value, Theme.Mono, new Rectangle(Pad + KeyWidth, y + this.S(2), w - Pad * 2 - KeyWidth, h), kv.Warn ? Theme.Warn : Theme.Text, Wrap);
                        break;
                    case Grid gr:
                    {
                        int cols = TwoColumns ? 2 : 1;
                        int colW = (w - Pad * 2) / cols;
                        for (int i = 0; i < gr.Items.Count; i++)
                        {
                            int cx = Pad + (i % cols) * colW, ry = y + (i / cols) * RowH;
                            var (k, v) = gr.Items[i];
                            TextRenderer.DrawText(g, k, Theme.UiFont, new Rectangle(cx, ry, GridKeyWidth, RowH), Theme.TextDim, Px.Line | TextFormatFlags.EndEllipsis);
                            // 値は列の右端に揃える (桁が揃う)
                            int vw = colW - GridKeyWidth - this.S(14);
                            TextRenderer.DrawText(g, v, Theme.Mono, new Rectangle(cx + GridKeyWidth, ry, vw, RowH), Theme.Text, Px.Line | TextFormatFlags.Right);
                        }
                        break;
                    }
                    case Note n:
                    {
                        var rect = new Rectangle(Pad, y, w - Pad * 2, RowH);
                        int tw = Px.TextWidth(g, n.Text, Theme.Mono);
                        TextRenderer.DrawText(g, n.Text, Theme.Mono, rect, Theme.Text, Px.Line | TextFormatFlags.EndEllipsis);
                        if (n.Sub != null && tw < rect.Width - this.S(40))
                            TextRenderer.DrawText(g, n.Sub, Theme.UiSmall, new Rectangle(rect.X + tw + this.S(10), y, rect.Width - tw - this.S(10), RowH),
                                                  Theme.TextFaint, Px.Line | TextFormatFlags.EndEllipsis);
                        break;
                    }
                }
            }
            y += h;
        }
    }
}

/// <summary>検索ボックス。凹んだ入力欄 + 虫めがね。フォーカス時のみアクセントの 1px 枠。</summary>
public sealed class SearchBox : Panel
{
    public TextBox Box { get; } = new()
    {
        BorderStyle = BorderStyle.None,
        BackColor = Theme.Base,
        ForeColor = Theme.Text,
        Font = Theme.UiFont,
    };

    public SearchBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.Surface;
        Height = this.S(26);
        Controls.Add(Box);
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Cursor = Cursors.IBeam;
        Click += (_, _) => Box.Focus();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int left = this.S(26);
        Box.SetBounds(left, (Height - Box.PreferredHeight) / 2, Math.Max(10, Width - left - this.S(8)), Box.PreferredHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        var r = new Rectangle(0, 0, Width, Height);
        Theme.Fill(g, Theme.Base, r);
        Theme.DrawFrame(g, Box.Focused ? Theme.Accent : Theme.BorderStrong, r);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Theme.TextFaint, 1.4f);
        float cx = this.S(13), cy = Height / 2f - 1, rad = this.S(4);
        g.DrawEllipse(pen, cx - rad, cy - rad, rad * 2, rad * 2);
        g.DrawLine(pen, cx + rad * 0.7f, cy + rad * 0.7f, cx + rad * 1.6f, cy + rad * 1.6f);
    }
}
