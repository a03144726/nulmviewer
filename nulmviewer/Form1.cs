using System.Diagnostics;
using System.Runtime.InteropServices;
using DxLibDLL;
using nulmviewer.Lumen;
using nulmviewer.Rendering;
using nulmviewer.Ui;

namespace nulmviewer
{
    public partial class Form1 : Form
    {
        // DxLib はバックバッファをパネルへ等倍で転送するので、パネルの実ピクセルサイズで描画する。
        // ScreenW/ScreenH = 現在の描画範囲 (バックバッファ左上)、bbW/bbH = バックバッファ全体 (モニタ最大サイズ)。
        private int ScreenW = 1920, ScreenH = 1080;
        private readonly int bbW = Math.Max(1920, Screen.AllScreens.Max(s => s.Bounds.Width));
        private readonly int bbH = Math.Max(1080, Screen.AllScreens.Max(s => s.Bounds.Height));
        // 最後に開いたフォルダは %APPDATA%\nulmviewer\lastfolder.txt に保存する
        private static readonly string SettingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "nulmviewer", "lastfolder.txt");

        // UI
        private readonly Panel renderHost = new() { Dock = DockStyle.Fill, BackColor = Theme.Viewport };
        private readonly Panel renderPanel = new() { BackColor = Theme.Viewport, Dock = DockStyle.Fill };
        private readonly TreeView tree = new();
        private readonly SearchBox search = new() { Dock = DockStyle.Top };
        private TextBox filterBox => search.Box;
        private readonly DarkList spriteList = new() { Dock = DockStyle.Fill };
        private readonly DarkList labelList = new() { Dock = DockStyle.Fill };
        private readonly InfoView infoBox = new() { Dock = DockStyle.Fill };
        private readonly Card fileCard = new() { Title = "ファイル", Dock = DockStyle.Fill };
        private readonly Card spriteCard = new() { Title = "スプライト", Hint = "選択で単体再生", Dock = DockStyle.Fill };
        private readonly Card labelCard = new() { Title = "フレームラベル", Hint = "クリックで gotoAndPlay", Dock = DockStyle.Fill };
        private readonly Card infoCard = new() { Title = "情報", Hint = "右クリックでコピー", Dock = DockStyle.Fill };
        private readonly SeekBar frameBar = new() { Dock = DockStyle.Fill };
        private readonly FrameReadout frameLabel = new() { Dock = DockStyle.Right };
        private readonly PillButton playButton = new() { Text = "一時停止", Active = true, Icon = ButtonIcon.Pause };
        private readonly PillButton restartButton = new() { Text = "最初から", Icon = ButtonIcon.Restart };
        private readonly PillButton stepButton = new() { Text = "1コマ", Icon = ButtonIcon.Step };
        private readonly SpeedControl speedBox = new();
        private readonly ToggleSwitch actionsCheck = new() { Text = "stop()/goto を実行", Checked = true };
        private readonly ToggleSwitch centerCheck = new() { Text = "単体スプライトを中央に", Checked = true };
        private readonly KeyHints hints = new() { Dock = DockStyle.Fill };
        private readonly ToolStripStatusLabel status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly ToolStripMenuItem textMenu = new("テキスト表示") { Checked = true, CheckOnClick = true };
        private readonly ToolStripMenuItem maskMenu = new("マスク (clipDepth)") { Checked = true, CheckOnClick = true };
        private readonly ToolStripMenuItem boundsMenu = new("シェイプの境界を表示") { CheckOnClick = true };
        private readonly ToolStripMenuItem checkerMenu = new("チェッカー背景") { Checked = true, CheckOnClick = true };
        private readonly ToolStripMenuItem uvMenu = new("UV 端のにじみ補正") { Checked = true, CheckOnClick = true };
        private readonly ToolStripMenuItem fontMenu = new("テキストフォント");
        private readonly ToolStripMenuItem fitTextMenu = new("枠からはみ出す文字を縮小 (ゲームと同じ)") { Checked = true, CheckOnClick = true };
        private readonly ToolStripMenuItem edgeMenu = new("文字の縁取り (ゲームと同じ)") { Checked = true, CheckOnClick = true };
        private FontLibrary fontLib = FontLibrary.Empty(FontLibrary.DefaultFolder);

        // 状態
        private bool dxReady;
        private LumenRenderer? renderer;
        private LmbFile? file;
        private Player? player;
        private SpriteDef? viewSprite;
        private bool playing = true;
        private double tickAccum;
        private readonly Stopwatch clock = new();
        private double lastTime;
        private float zoom = 1f, panX, panY;
        private Point? dragStart;
        private Color bgColor = Color.FromArgb(42, 42, 42);
        private string rootFolder = LoadLastFolder();
        private List<string> allFiles = new();
        private bool updatingUi;
        private readonly string? startupFile;
        private readonly string[]? exportArgs;

        public Form1(string[] args)
        {
            InitializeComponent();
            if (args.Length >= 3 && args[0] == "--export") exportArgs = args;
            else if (args.Length >= 1 && File.Exists(args[0])) startupFile = args[0];
            else if (args.Length >= 1 && Directory.Exists(args[0])) rootFolder = args[0];
            BuildUi();
        }

        // ------------------------------------------------------------ UI 構築

        private void BuildUi()
        {
            Text = "nulmviewer - Lumen (.nulm) ビューア";
            Font = Theme.UiFont;
            BackColor = Theme.Base;
            ForeColor = Theme.Text;
            ClientSize = new Size(this.S(1500), this.S(900));
            MinimumSize = new Size(this.S(1200), this.S(700));
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            var menu = new MenuStrip { Renderer = new DarkToolStripRenderer(), BackColor = Theme.Base, ForeColor = Theme.Text, Padding = new Padding(this.S(4), 2, 0, 2) };
            var fileMenu = new ToolStripMenuItem("ファイル(&F)");
            fileMenu.DropDownItems.Add("フォルダを開く(&O)...", null, (_, _) => ChooseFolder());
            fileMenu.DropDownItems.Add("ファイルを開く...", null, (_, _) => ChooseFile());
            fileMenu.DropDownItems.Add("現在のフレームを PNG 保存(&S)...", null, (_, _) => SavePng());
            fileMenu.DropDownItems.Add(new ToolStripSeparator());
            fileMenu.DropDownItems.Add("font フォルダを開く", null, (_, _) => OpenFontFolder());
            fileMenu.DropDownItems.Add("フォントを再読み込み", null, (_, _) => _ = LoadFonts());
            fileMenu.DropDownItems.Add(new ToolStripSeparator());
            fileMenu.DropDownItems.Add("終了(&X)", null, (_, _) => Close());
            var viewMenu = new ToolStripMenuItem("表示(&V)");
            viewMenu.DropDownItems.Add(textMenu);
            viewMenu.DropDownItems.Add(maskMenu);
            viewMenu.DropDownItems.Add(boundsMenu);
            viewMenu.DropDownItems.Add(checkerMenu);
            viewMenu.DropDownItems.Add(uvMenu);
            viewMenu.DropDownItems.Add(fontMenu);
            viewMenu.DropDownItems.Add(fitTextMenu);
            viewMenu.DropDownItems.Add(edgeMenu);
            viewMenu.DropDownItems.Add("背景色...", null, (_, _) => ChooseBg());
            viewMenu.DropDownItems.Add(new ToolStripSeparator());
            viewMenu.DropDownItems.Add("表示位置をリセット (ダブルクリック)", null, (_, _) => ResetView());
            viewMenu.DropDownItems.Add(new ToolStripMenuItem("内容に合わせて表示 (F)", null, (_, _) => FitToContent()));
            menu.Items.Add(fileMenu);
            menu.Items.Add(viewMenu);
            MainMenuStrip = menu;

            var statusStrip = new StatusStrip { Renderer = new DarkToolStripRenderer(), BackColor = Theme.Base, ForeColor = Theme.TextDim, SizingGrip = false, Padding = new Padding(this.S(6), 1, 0, 1) };
            statusStrip.Items.Add(status);

            // ---- 左: ファイル (検索 + ツリー)
            filterBox.PlaceholderText = "ファイル名で絞り込み";
            StyleTree();
            var searchWrap = new Panel { Dock = DockStyle.Top, Height = search.Height + this.S(12), BackColor = Theme.Surface, Padding = new Padding(this.S(6)) };
            search.Dock = DockStyle.Fill;
            searchWrap.Controls.Add(search);
            fileCard.Controls.Add(tree);
            fileCard.Controls.Add(searchWrap);

            // ---- 右: スプライト / ラベル / 情報 (1px の暗線で区切って縦に積む)
            spriteCard.Controls.Add(spriteList);
            labelCard.Controls.Add(labelList);
            infoCard.Controls.Add(infoBox);
            infoBox.SetRows(Array.Empty<InfoView.Row>(), "ファイルを選ぶと情報を表示します");
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Border, Margin = Padding.Empty, Padding = Padding.Empty };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 33));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 47));
            foreach (var c in new[] { spriteCard, labelCard, infoCard })
            {
                c.Margin = new Padding(0, 0, 0, c == infoCard ? 0 : 1);
                right.Controls.Add(c);
            }

            // ---- 下: 再生ストリップ
            //   1 段目: ━━━━━━━━━━ タイムライン (全幅) ━━━━━━━━━━
            //   2 段目: [最初から][再生/停止][1コマ] | 現在/総フレーム STOP ラベル ........ 速度 [− 1.00× +]
            //   3 段目: 表示オプション ........................................ ショートカット案内
            var transport = new Panel { Dock = DockStyle.Bottom, Height = this.S(26) + this.S(34) + this.S(26) + 2, BackColor = Theme.Surface };
            var timeline = new Panel { Dock = DockStyle.Top, Height = this.S(26), BackColor = Theme.Surface, Padding = new Padding(this.S(4), this.S(2), this.S(4), 0) };
            frameBar.Dock = DockStyle.Fill;
            timeline.Controls.Add(frameBar);

            var row1 = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(this.S(8), 0, this.S(8), 0) };
            var transportGroup = Flow();
            transportGroup.Dock = DockStyle.Left;
            restartButton.Width = this.S(86);
            playButton.Width = this.S(92);
            stepButton.Width = this.S(72);
            foreach (var b in new Control[] { restartButton, playButton, stepButton })
            {
                b.Margin = new Padding(0, 0, this.S(4), 0);
                transportGroup.Controls.Add(b);
            }
            frameLabel.Dock = DockStyle.Fill;
            var speedGroup = Flow();
            speedGroup.Dock = DockStyle.Right;
            speedGroup.Controls.Add(new Label { Text = "速度", AutoSize = true, ForeColor = Theme.TextFaint, BackColor = Theme.Surface, Margin = new Padding(0, this.S(4), this.S(6), 0) });
            speedBox.Margin = Padding.Empty;
            speedGroup.Controls.Add(speedBox);
            row1.Controls.Add(frameLabel);
            row1.Controls.Add(VSep(DockStyle.Left));
            row1.Controls.Add(transportGroup);
            row1.Controls.Add(VSep(DockStyle.Right));
            row1.Controls.Add(speedGroup);

            var row2 = new Panel { Dock = DockStyle.Bottom, Height = this.S(26), BackColor = Theme.Surface, Padding = new Padding(this.S(8), 0, this.S(10), 0) };
            var optionGroup = Flow();
            optionGroup.Dock = DockStyle.Left;
            optionGroup.Padding = new Padding(0, this.S(2), 0, 0);
            foreach (var t in new Control[] { actionsCheck, centerCheck })
            {
                t.Margin = new Padding(0, 0, this.S(18), 0);
                optionGroup.Controls.Add(t);
            }
            hints.Dock = DockStyle.Fill;
            hints.AlignLeft = false;
            hints.Items = new[] { ("Space", "再生 / 停止"), ("← →", "コマ送り"), ("Home", "最初から"), ("F", "全体表示"), ("ホイール", "ズーム"), ("ドラッグ", "移動") };
            row2.Controls.Add(hints);
            row2.Controls.Add(optionGroup);

            transport.Controls.Add(row1);
            transport.Controls.Add(timeline);
            transport.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Border });
            transport.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Theme.Header });
            transport.Controls.Add(row2);

            // ---- 中央: ビューポート + 再生ストリップ (余白なしで画面を広く使う)
            renderHost.Controls.Add(renderPanel);
            var center = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Viewport };
            center.Controls.Add(renderHost);
            center.Controls.Add(transport);

            var splitRight = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel2 };
            Splitters.Style(splitRight, this.S(3));
            splitRight.Panel1.Controls.Add(center);
            splitRight.Panel2.Controls.Add(right);
            var splitMain = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
            Splitters.Style(splitMain, this.S(3));
            splitMain.Panel1.Controls.Add(fileCard);
            splitMain.Panel2.Controls.Add(splitRight);

            Controls.Add(splitMain);
            Controls.Add(statusStrip);
            Controls.Add(menu);

            Load += (_, _) =>
            {
                splitMain.SplitterDistance = this.S(280);
                splitRight.SplitterDistance = Math.Max(this.S(200), splitRight.Width - this.S(330));
            };
            HandleCreated += (_, _) => Theme.UseDarkTitleBar(Handle);

            renderPanel.Resize += (_, _) => LayoutRenderPanel();
            tree.BeforeExpand += (_, e) => PopulateNode(e.Node!);
            tree.AfterSelect += (_, e) => { if (e.Node?.Tag is FileTag ft && File.Exists(ft.Path)) _ = OpenFile(ft.Path); };
            filterBox.TextChanged += (_, _) => ApplyFilter();
            spriteList.SelectedIndexChanged += (_, _) => { if (!updatingUi) SelectSprite(); };
            labelList.Click += (_, _) => GotoLabel();
            labelList.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) GotoLabel(); };
            playButton.Click += (_, _) => SetPlaying(!playing);
            restartButton.Click += (_, _) => Restart();
            stepButton.Click += (_, _) => { SetPlaying(false); Step(); };
            frameBar.Scroll += (_, _) => Seek(frameBar.Value);
            actionsCheck.CheckedChanged += (_, _) => { if (player != null) player.EnableActions = actionsCheck.Checked; };
            centerCheck.CheckedChanged += (_, _) => ResetView();

            renderPanel.MouseWheel += OnWheel;
            renderPanel.MouseDown += (_, e) => { if (e.Button is MouseButtons.Left or MouseButtons.Middle) dragStart = e.Location; renderPanel.Focus(); };
            renderPanel.MouseUp += (_, _) => dragStart = null;
            renderPanel.MouseMove += OnDrag;
            renderPanel.DoubleClick += (_, _) => ResetView();
            KeyDown += OnKey;
            EnableDrop(this);
        }

        // ------------------------------------------------------------ ドラッグ & ドロップ

        /// <summary>
        /// .nulm / .lm ファイルをドロップすると開き、フォルダをドロップするとファイル一覧のルートにする。
        /// WinForms のドラッグイベントは親へ伝わらないので、全ての子コントロールに登録する。
        /// </summary>
        private void EnableDrop(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += OnDragEnter;
            c.DragOver += OnDragEnter;
            c.DragDrop += OnDragDrop;
            foreach (Control child in c.Controls) EnableDrop(child);
            c.ControlAdded += (_, e) => { if (e.Control != null) EnableDrop(e.Control); };
        }

        private static string? DroppedPath(DragEventArgs e)
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0) return null;
            var p = paths[0];
            if (Directory.Exists(p)) return p;
            var ext = Path.GetExtension(p);
            return File.Exists(p) && (ext.Equals(".nulm", StringComparison.OrdinalIgnoreCase) || ext.Equals(".lm", StringComparison.OrdinalIgnoreCase)) ? p : null;
        }

        private void OnDragEnter(object? sender, DragEventArgs e)
        {
            e.Effect = DroppedPath(e) != null ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private void OnDragDrop(object? sender, DragEventArgs e)
        {
            var p = DroppedPath(e);
            if (p == null) return;
            Activate();
            if (Directory.Exists(p)) LoadFolder(p);
            else _ = OpenFile(p);
        }

        private static FlowLayoutPanel Flow() => new()
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            BackColor = Theme.Surface,
            Margin = Padding.Empty,
            Padding = new Padding(0, 5, 0, 0),
        };

        /// <summary>ツールバー内の縦区切り (中央に 1px 線)。</summary>
        private Panel VSep(DockStyle dock)
        {
            var p = new Panel { Dock = dock, Width = this.S(17), BackColor = Theme.Surface };
            p.Paint += (_, e) => Theme.Fill(e.Graphics, Theme.BorderStrong, new Rectangle(p.Width / 2, this.S(9), 1, Math.Max(0, p.Height - this.S(18))));
            return p;
        }

        private void StyleTree()
        {
            tree.Dock = DockStyle.Fill;
            tree.HideSelection = false;
            tree.BorderStyle = BorderStyle.None;
            tree.BackColor = Theme.Surface;
            tree.ForeColor = Theme.Text;
            tree.LineColor = Theme.BorderStrong;
            tree.ShowLines = false;
            tree.FullRowSelect = true;
            tree.HotTracking = true;
            tree.ItemHeight = this.S(22);
            tree.Indent = this.S(16);
            tree.ShowNodeToolTips = true;
            tree.DrawMode = TreeViewDrawMode.OwnerDrawText;
            tree.DrawNode += DrawTreeNode;
            Theme.UseDarkScrollBars(tree);
        }

        private void DrawTreeNode(object? sender, DrawTreeNodeEventArgs e)
        {
            var node = e.Node;
            if (node == null || e.Bounds.IsEmpty) return;
            var g = e.Graphics;
            // 行全体をフラットに塗る (角丸なし)
            var row = new Rectangle(e.Bounds.X - this.S(2), e.Bounds.Y, tree.ClientSize.Width - e.Bounds.X + this.S(2), e.Bounds.Height);
            bool sel = (e.State & TreeNodeStates.Selected) != 0;
            bool hot = (e.State & TreeNodeStates.Hot) != 0;
            Theme.Fill(g, sel ? (tree.Focused ? Theme.Selection : Theme.SelectionInactive) : hot ? Theme.Header : Theme.Surface, row);

            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            int right = row.Right - this.S(8);
            string? sub = node.Tag switch
            {
                DirTag d => d.Count.ToString(),
                FileTag f => f.Sub,
                _ => null,
            };
            if (sub != null)
            {
                var subFont = node.Tag is DirTag ? Theme.MonoSmall : Theme.UiSmall;
                var w = TextRenderer.MeasureText(g, sub, subFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                w = Math.Min(w, Math.Max(0, (right - row.X) / 2));
                TextRenderer.DrawText(g, sub, subFont, new Rectangle(right - w, row.Y, w, row.Height), sel ? Theme.TextDim : Theme.TextFaint, flags);
                right -= w + this.S(8);
            }
            var color = node.Tag is DirTag ? Theme.TextDim : Theme.Text;
            if (sel) color = Theme.Text;
            TextRenderer.DrawText(g, node.Text, Theme.UiFont,
                                  new Rectangle(row.X + this.S(4), row.Y, Math.Max(0, right - row.X - this.S(4)), row.Height), color, flags);
        }

        private sealed record FileTag(string Path, string? Sub = null);

        private void LayoutRenderPanel() => UpdateDisplayArea();

        private void UpdateDisplayArea()
        {
            int w = Math.Clamp(renderPanel.ClientSize.Width, 1, bbW), h = Math.Clamp(renderPanel.ClientSize.Height, 1, bbH);
            ScreenW = w; ScreenH = h;
            if (dxReady) DX.SetGraphDisplayArea(0, 0, w, h);
        }

        // ------------------------------------------------------------ DxLib

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            LayoutRenderPanel();
            InitDx();
            _ = LoadFonts();
            if (exportArgs != null) { RunExport(exportArgs); return; }
            if (Directory.Exists(rootFolder)) LoadFolder(rootFolder);
            else status.Text = "ファイル → フォルダを開く で .nulm を含むフォルダ (例: Data/x64/lumen) を選んでください";
            if (startupFile != null) _ = OpenFile(startupFile);
            Application.Idle += OnIdle;
            clock.Start();
        }

        private void InitDx()
        {
            DX.SetOutApplicationLogValidFlag(DX.FALSE);
            DX.ChangeWindowMode(DX.TRUE);
            DX.SetUserWindow(renderPanel.Handle);
            DX.SetUserWindowMessageProcessDXLibFlag(DX.FALSE);
            DX.SetGraphMode(bbW, bbH, 32);
            DX.SetAlwaysRunFlag(DX.TRUE);
            DX.SetDoubleStartValidFlag(DX.TRUE);
            DX.SetWaitVSyncFlag(DX.TRUE);
            if (DX.DxLib_Init() == -1)
            {
                MessageBox.Show(this, "DxLib の初期化に失敗しました。", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            DX.SetDrawScreen(DX.DX_SCREEN_BACK);
            DX.CreateMaskScreen();
            renderer = new LumenRenderer();
            dxReady = true;
            UpdateDisplayArea();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Application.Idle -= OnIdle;
            if (dxReady)
            {
                renderer?.Dispose();
                DX.DxLib_End();
                dxReady = false;
            }
            base.OnFormClosed(e);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeMessage { public IntPtr hWnd; public uint msg; public IntPtr wParam, lParam; public uint time; public Point p; }

        [DllImport("user32.dll")]
        private static extern bool PeekMessage(out NativeMessage msg, IntPtr hWnd, uint min, uint max, uint remove);

        private static bool AppIdle => !PeekMessage(out _, IntPtr.Zero, 0, 0, 0);

        private void OnIdle(object? sender, EventArgs e)
        {
            while (dxReady && AppIdle)
            {
                if (WindowState == FormWindowState.Minimized) { Thread.Sleep(50); return; }
                double now = clock.Elapsed.TotalSeconds;
                double dt = Math.Min(now - lastTime, 0.25);
                lastTime = now;
                if (playing && player != null && file != null)
                {
                    tickAccum += dt * file.FrameRate * (double)speedBox.Value;
                    int n = 0;
                    while (tickAccum >= 1 && n++ < 8) { player.Tick(); tickAccum -= 1; }
                    if (tickAccum > 1) tickAccum = 0;
                }
                RenderFrame(DX.DX_SCREEN_BACK);
                DX.ScreenFlip();
                UpdateFrameUi();
            }
        }

        private Matrix2D ViewMatrix()
        {
            float sw = file?.Width ?? ScreenW, sh = file?.Height ?? ScreenH;
            float fit = Math.Min(ScreenW / sw, ScreenH / sh);
            float s = fit * zoom;
            float ox = (ScreenW - sw * s) / 2 + panX, oy = (ScreenH - sh * s) / 2 + panY;
            return new Matrix2D(s, 0, 0, s, ox, oy);
        }

        private Matrix2D ContentMatrix()
        {
            var view = ViewMatrix();
            if (file != null && viewSprite != null && viewSprite != file.Root && centerCheck.Checked)
                return Matrix2D.Translate(file.Width / 2, file.Height / 2).Then(view);
            return view;
        }

        private void RenderFrame(int target)
        {
            DX.SetDrawScreen(target);
            if (renderer != null) renderer.DrawTarget = target;
            DX.SetBackgroundColor(Theme.Viewport.R, Theme.Viewport.G, Theme.Viewport.B);
            DX.ClearDrawScreen();

            var view = ViewMatrix();
            float sw = file?.Width ?? ScreenW, sh = file?.Height ?? ScreenH;
            var (x0, y0) = view.Apply(0, 0);
            var (x1, y1) = view.Apply(sw, sh);
            DrawBackground((int)x0, (int)y0, (int)Math.Ceiling(x1), (int)Math.Ceiling(y1));

            if (player?.Root != null && renderer != null)
            {
                renderer.ShowText = textMenu.Checked;
                renderer.UseMask = maskMenu.Checked;
                renderer.ShowBounds = boundsMenu.Checked;
                renderer.UvInset = uvMenu.Checked;
                renderer.ShrinkToFit = fitTextMenu.Checked;
                renderer.DrawEdges = edgeMenu.Checked;
                renderer.Draw(player.Root, ContentMatrix());
            }
            DX.SetDrawBlendMode(DX.DX_BLENDMODE_NOBLEND, 0);
            DX.DrawBox((int)x0 - 1, (int)y0 - 1, (int)x1 + 1, (int)y1 + 1, DX.GetColor(70, 70, 70), DX.FALSE);
        }

        private void DrawBackground(int x0, int y0, int x1, int y1)
        {
            DX.SetDrawBlendMode(DX.DX_BLENDMODE_NOBLEND, 0);
            DX.SetDrawAddColor(0, 0, 0);
            DX.DrawBox(x0, y0, x1, y1, DX.GetColor(bgColor.R, bgColor.G, bgColor.B), DX.TRUE);
            if (!checkerMenu.Checked) return;
            const int cell = 24;
            uint alt = DX.GetColor(Math.Min(255, bgColor.R + 10), Math.Min(255, bgColor.G + 10), Math.Min(255, bgColor.B + 10));
            int cx0 = Math.Max(x0, 0), cy0 = Math.Max(y0, 0), cx1 = Math.Min(x1, ScreenW), cy1 = Math.Min(y1, ScreenH);
            for (int y = cy0; y < cy1; y += cell)
                for (int x = cx0 + ((((y - cy0) / cell) & 1) * cell); x < cx1; x += cell * 2)
                    DX.DrawBox(x, y, Math.Min(x + cell, cx1), Math.Min(y + cell, cy1), alt, DX.TRUE);
        }

        // ------------------------------------------------------------ ファイル

        // ------------------------------------------------------------ フォント

        private Task? fontTask;

        /// <summary>exe と同じ場所の font フォルダから xml + nutexb の組を読む (画像は同梱しない)。</summary>
        private Task LoadFonts()
        {
            fontTask = LoadFontsCore();
            return fontTask;
        }

        private async Task LoadFontsCore()
        {
            var folder = FontLibrary.DefaultFolder;
            var lib = await Task.Run(() => FontLibrary.Load(folder));
            fontLib = lib;
            renderer?.SetFonts(lib);
            BuildFontMenu();
            if (lib.Fonts.Count == 0)
                status.Text = $"フォント未設定: {folder} に .xml と .nutexb を置くとテキストを描画します";
            else
                status.Text = $"フォント {lib.Fonts.Count} 個を読み込みました ({folder})" + (lib.Errors.Count > 0 ? $"  エラー {lib.Errors.Count} 件" : "");
        }

        private void BuildFontMenu()
        {
            fontMenu.DropDownItems.Clear();
            var current = renderer?.FontOverride;
            var auto = new ToolStripMenuItem("nulm の指定に従う (既定)") { Checked = current == null };
            auto.Click += (_, _) => SetFontOverride(null);
            fontMenu.DropDownItems.Add(auto);
            if (fontLib.Fonts.Count > 0) fontMenu.DropDownItems.Add(new ToolStripSeparator());
            foreach (var font in fontLib.Fonts)
            {
                var item = new ToolStripMenuItem($"{font.Name}  ({font.Point}pt, {font.Glyphs.Count} 文字)") { Checked = current == font.Name };
                var name = font.Name;
                item.Click += (_, _) => SetFontOverride(name);
                fontMenu.DropDownItems.Add(item);
            }
            if (fontLib.Fonts.Count == 0)
                fontMenu.DropDownItems.Add(new ToolStripMenuItem("(font フォルダにフォントがありません)") { Enabled = false });
        }

        private void SetFontOverride(string? name)
        {
            if (renderer != null) renderer.FontOverride = name;
            BuildFontMenu();
        }

        private void OpenFontFolder()
        {
            var folder = FontLibrary.DefaultFolder;
            try
            {
                Directory.CreateDirectory(folder);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
            }
            catch (Exception ex) { status.Text = $"font フォルダを開けません: {ex.Message}"; }
        }

        private void ChooseFolder()
        {
            using var dlg = new FolderBrowserDialog { SelectedPath = rootFolder, Description = ".nulm を含むフォルダ" };
            if (dlg.ShowDialog(this) == DialogResult.OK) LoadFolder(dlg.SelectedPath);
        }

        private void ChooseFile()
        {
            using var dlg = new OpenFileDialog { Filter = "Lumen (*.nulm;*.lm)|*.nulm;*.lm|すべて (*.*)|*.*" };
            if (dlg.ShowDialog(this) == DialogResult.OK) _ = OpenFile(dlg.FileName);
        }

        private async void LoadFolder(string folder)
        {
            if (!Directory.Exists(folder)) { status.Text = $"フォルダが見つかりません: {folder}"; return; }
            rootFolder = folder;
            SaveLastFolder(folder);
            status.Text = $"{folder} を検索中...";
            tree.Nodes.Clear();
            allFiles = await Task.Run(() =>
            {
                var list = new List<string>();
                var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
                foreach (var p in Directory.EnumerateFiles(folder, "*.nulm", opts)) list.Add(p);
                list.Sort(StringComparer.OrdinalIgnoreCase);
                return list;
            });
            ApplyFilter();
            fileCard.Badge = allFiles.Count.ToString();
            status.Text = $"{allFiles.Count} 個の .nulm ファイル ({folder})";
        }

        private static string LoadLastFolder()
        {
            try { return File.Exists(SettingsPath) ? File.ReadAllText(SettingsPath).Trim() : ""; }
            catch { return ""; }
        }

        private static void SaveLastFolder(string folder)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
                File.WriteAllText(SettingsPath, folder);
            }
            catch { }
        }

        private void ApplyFilter()
        {
            tree.BeginUpdate();
            tree.Nodes.Clear();
            string q = filterBox.Text.Trim();
            if (q.Length > 0)
            {
                foreach (var p in allFiles.Where(p => Path.GetFileName(p).Contains(q, StringComparison.OrdinalIgnoreCase)).Take(2000))
                    tree.Nodes.Add(new TreeNode(Path.GetFileName(p)) { Tag = new FileTag(p, Path.GetRelativePath(rootFolder, Path.GetDirectoryName(p)!)), ToolTipText = p });
            }
            else
            {
                var root = new TreeNode(Path.GetFileName(rootFolder.TrimEnd('\\')) is { Length: > 0 } rn ? rn : rootFolder) { Tag = new DirTag(rootFolder, allFiles.Count), ToolTipText = rootFolder };
                root.Nodes.Add(new TreeNode("..."));
                tree.Nodes.Add(root);
                PopulateNode(root);
                root.Expand();
                // 1 つしか子が無い階層は自動で展開
                var n = root;
                while (n.Nodes.Count == 1 && n.Nodes[0].Tag is DirTag) { n = n.Nodes[0]; PopulateNode(n); n.Expand(); }
            }
            tree.EndUpdate();
        }

        private sealed record DirTag(string Path, int Count) { public bool Loaded; }

        private void PopulateNode(TreeNode node)
        {
            if (node.Tag is not DirTag dt || dt.Loaded) return;
            dt.Loaded = true;
            node.Nodes.Clear();
            string prefix = dt.Path.TrimEnd('\\') + "\\";
            var dirs = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = new List<string>();
            foreach (var p in allFiles)
            {
                if (!p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                var rest = p[prefix.Length..];
                int i = rest.IndexOf('\\');
                if (i < 0) files.Add(p);
                else dirs.Add(rest[..i]);
            }
            foreach (var d in dirs)
            {
                var full = prefix + d;
                int count = allFiles.Count(p => p.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase));
                var n = new TreeNode(d) { Tag = new DirTag(full, count), ToolTipText = full };
                n.Nodes.Add(new TreeNode("..."));
                node.Nodes.Add(n);
            }
            foreach (var f in files) node.Nodes.Add(new TreeNode(Path.GetFileName(f)) { Tag = new FileTag(f), ToolTipText = f });
        }

        private static string? FindTexture(string nulmPath)
        {
            var dir = Path.GetDirectoryName(nulmPath)!;
            var stem = Path.GetFileNameWithoutExtension(nulmPath);
            var stb = Path.Combine(dir, stem + ".nulstb");
            if (File.Exists(stb))
            {
                // nulstb (HBSS/TSLN) には nulm と nutexb のファイル名が並んでいる
                var text = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(stb));
                foreach (var s in text.Split('\0'))
                {
                    if (!s.EndsWith(".nutexb", StringComparison.OrdinalIgnoreCase)) continue;
                    var name = s[(s.LastIndexOfAny(['/', '\\']) + 1)..];
                    var p = Path.Combine(dir, name);
                    if (File.Exists(p)) return p;
                }
            }
            var guess = Path.Combine(dir, stem + ".nutexb");
            return File.Exists(guess) ? guess : null;
        }

        private int loadSerial;

        private async Task OpenFile(string path)
        {
            if (!dxReady || renderer == null) return;
            int serial = ++loadSerial;
            status.Text = $"読み込み中: {path}";
            var sw = Stopwatch.StartNew();
            LmbFile f;
            Nutexb? tex = null;
            string? texPath = null, texError = null;
            try
            {
                (f, tex, texPath, texError) = await Task.Run(() =>
                {
                    var lf = LmbFile.Load(path);
                    var tp = FindTexture(path);
                    Nutexb? t = null;
                    string? err = null;
                    if (tp != null)
                    {
                        try { t = Nutexb.Load(tp); }
                        catch (Exception ex) { err = ex.Message; }
                    }
                    return (lf, t, tp, err);
                });
            }
            catch (Exception ex)
            {
                if (serial == loadSerial) status.Text = $"読み込み失敗: {ex.Message}";
                return;
            }
            if (serial != loadSerial) return;

            file = f;
            renderer.SetFile(f, tex);
            player = new Player(f) { EnableActions = actionsCheck.Checked };
            viewSprite = f.Root;
            player.Start(viewSprite);
            tickAccum = 0;
            AutoFit();
            SetPlaying(true);
            FillSpriteList();
            FillLabels();
            FillInfo(texPath, tex, texError);
            Text = $"nulmviewer - {Path.GetFileName(path)}";
            status.Text = $"{path}   ({sw.ElapsedMilliseconds} ms)" + (texError != null ? $"   テクスチャ: {texError}" : texPath == null ? "   テクスチャなし" : "");
        }

        private void FillInfo(string? texPath, Nutexb? tex, string? texError)
        {
            if (file == null) return;
            var texts = file.Characters.Values.OfType<TextDef>().ToList();
            var rows = new List<InfoView.Row>
            {
                new InfoView.Section("ステージ"),
                new InfoView.KeyValue("サイズ", $"{file.Width} × {file.Height}"),
                new InfoView.KeyValue("フレームレート", $"{file.FrameRate} fps"),
                new InfoView.KeyValue("ルート", $"#{file.RootId}"),
                new InfoView.Section("内容"),
                // 件数は 2 列のグリッドにまとめて縦の間延びを防ぐ
                new InfoView.Grid(new (string, string)[]
                {
                    ("シェイプ", file.ShapeCount.ToString()),
                    ("スプライト", file.Sprites.Count.ToString()),
                    ("テキスト", texts.Count.ToString()),
                    ("シンボル", file.Symbols.Count.ToString()),
                    ("色", file.Colors.Count.ToString()),
                    ("変換", file.Transforms.Count.ToString()),
                    ("位置", file.Positions.Count.ToString()),
                    ("アクション", file.Actions.Count.ToString()),
                }),
                new InfoView.Section("テクスチャ"),
                new InfoView.KeyValue("アトラス", string.Join(", ", file.Atlases.Select(a => $"#{a.Id} {a.Width}×{a.Height}"))),
            };
            if (tex != null)
            {
                rows.Add(new InfoView.KeyValue("ファイル", Path.GetFileName(texPath) ?? ""));
                rows.Add(new InfoView.KeyValue("形式", $"{tex.Width}×{tex.Height} ×{tex.LayerCount} (fmt 0x{tex.Format:X2})"));
            }
            else if (texError != null) rows.Add(new InfoView.KeyValue("読込エラー", texError, Warn: true));
            else rows.Add(new InfoView.KeyValue("ファイル", "見つかりません", Warn: true));
            if (texts.Count > 0)
            {
                rows.Add(new InfoView.Section($"テキスト ({texts.Count})"));
                foreach (var t in texts.Take(40))
                    {
                        var (key, fontFile) = FontLibrary.Describe(t.FontSlot);
                        rows.Add(new InfoView.Note($"#{t.Id}  \"{t.Text}\"", $"{t.Size}px  スロット {(string.IsNullOrEmpty(t.FontSlot) ? "-" : t.FontSlot)} → {fontFile}"));
                    }
            }
            rows.Add(new InfoView.Section("フォント"));
            if (fontLib.Fonts.Count > 0)
                rows.Add(new InfoView.KeyValue("使用可能", $"{fontLib.Fonts.Count} ({string.Join(", ", fontLib.Fonts.Select(x => x.Name))})"));
            else
                rows.Add(new InfoView.KeyValue("未設定", "font フォルダに .xml と .nutexb を置くとテキストを描画します", Warn: true));
            foreach (var err in fontLib.Errors.Take(5)) rows.Add(new InfoView.KeyValue("エラー", err, Warn: true));
            infoBox.SetRows(rows);
            infoCard.Badge = Path.GetFileName(file.Path);
        }

        private void FillSpriteList()
        {
            updatingUi = true;
            spriteList.BeginUpdate();
            spriteList.Items.Clear();
            if (file != null)
            {
                foreach (var s in file.Sprites.AsEnumerable().Reverse())
                    spriteList.Items.Add(new SpriteItem(s, s == file.Root));
                spriteList.SelectedIndex = spriteList.Items.Count > 0 ? 0 : -1;
            }
            spriteList.EndUpdate();
            spriteCard.Badge = spriteList.Items.Count > 0 ? spriteList.Items.Count.ToString() : "";
            updatingUi = false;
        }

        private sealed record SpriteItem(SpriteDef Def, bool IsRoot) : IRow
        {
            public IEnumerable<Seg> Left
            {
                get
                {
                    yield return new Seg($"#{Def.Id}".PadLeft(4), SegStyle.Mono);
                    if (IsRoot) yield return new Seg("ルート", SegStyle.Accent);
                    else if (Def.Name.Length > 0) yield return new Seg(Def.Name);
                    if (Def.Labels.Count > 0)
                        yield return new Seg(string.Join(", ", Def.Labels.Take(6).Select(l => l.Name)) + (Def.Labels.Count > 6 ? ", …" : ""), SegStyle.Faint);
                }
            }
            public Seg? Right => new($"{Def.FrameCount}f", SegStyle.Mono);
            public override string ToString() => $"#{Def.Id}";
        }

        private sealed record LabelItem(FrameLabel Label) : IRow
        {
            // フレーム番号を等幅の固定桁で左に置き、ラベル名の開始位置を揃える
            public IEnumerable<Seg> Left
            {
                get
                {
                    yield return new Seg(Label.Frame.ToString().PadLeft(5), SegStyle.Mono);
                    yield return new Seg(Label.Name);
                }
            }
            public Seg? Right => null;
            public override string ToString() => Label.Name;
        }

        private void FillLabels()
        {
            labelList.BeginUpdate();
            labelList.Items.Clear();
            if (viewSprite != null)
                foreach (var l in viewSprite.Labels.OrderBy(l => l.Frame)) labelList.Items.Add(new LabelItem(l));
            labelList.EndUpdate();
            labelCard.Badge = labelList.Items.Count > 0 ? labelList.Items.Count.ToString() : "";
            frameBar.Maximum = Math.Max(0, (viewSprite?.FrameCount ?? 1) - 1);
            frameBar.Marks = viewSprite?.Labels.Select(l => l.Frame).ToArray() ?? Array.Empty<int>();
            frameBar.Invalidate();
        }

        private void SelectSprite()
        {
            if (spriteList.SelectedItem is not SpriteItem item || player == null) return;
            viewSprite = item.Def;
            player.Start(viewSprite);
            tickAccum = 0;
            FillLabels();
            AutoFit();
            SetPlaying(true);
        }

        private void GotoLabel()
        {
            if (labelList.SelectedItem is not LabelItem li || player?.Root == null) return;
            player.Root.GotoAndPlay(li.Label.Frame);
            SetPlaying(true);
        }

        // ------------------------------------------------------------ 再生制御

        private void SetPlaying(bool p)
        {
            playing = p;
            playButton.Text = p ? "一時停止" : "再生";
            playButton.Icon = p ? ButtonIcon.Pause : ButtonIcon.Play;
            playButton.Active = p;
        }

        private void Restart()
        {
            if (player == null) return;
            player.Start(viewSprite);
            tickAccum = 0;
            SetPlaying(true);
        }

        private void Step() => player?.Tick();

        private void Seek(int frame)
        {
            if (player?.Root == null) return;
            SetPlaying(false);
            player.Root.GotoAndStop(frame);
        }

        private void UpdateFrameUi()
        {
            var root = player?.Root;
            if (root == null) { frameLabel.Set("-", "", "", false); return; }
            int cur = Math.Max(0, root.CurrentFrame);
            if (frameBar.Maximum != Math.Max(0, root.Def.FrameCount - 1)) frameBar.Maximum = Math.Max(0, root.Def.FrameCount - 1);
            if (frameBar.Value != cur && !frameBar.Dragging) frameBar.Value = Math.Min(cur, frameBar.Maximum);
            var label = root.Def.Labels.Where(l => l.Frame <= cur).OrderBy(l => l.Frame).LastOrDefault();
            frameLabel.Set((cur + 1).ToString(), root.Def.FrameCount.ToString(), label?.Name ?? "", !root.Playing);
        }

        // ------------------------------------------------------------ 表示操作

        private void ResetView() { zoom = 1; panX = panY = 0; }

        /// <summary>現在フレームで描画される範囲が画面に収まるようズームする。</summary>
        private bool FitToContent()
        {
            if (player?.Root == null || renderer == null) return false;
            zoom = 1; panX = panY = 0;
            var b = renderer.Measure(player.Root, ContentMatrix());
            if (b == null) return false;
            var r = b.Value;
            float bw = Math.Max(4, r.X1 - r.X0), bh = Math.Max(4, r.Y1 - r.Y0);
            zoom = Math.Clamp(0.9f * Math.Min(ScreenW / bw, ScreenH / bh), 0.05f, 40f);
            panX = -zoom * ((r.X0 + r.X1) / 2 - ScreenW / 2f);
            panY = -zoom * ((r.Y0 + r.Y1) / 2 - ScreenH / 2f);
            return true;
        }

        /// <summary>内容の大半がステージ外にある場合だけ自動で全体表示にする。</summary>
        private void AutoFit()
        {
            if (player?.Root == null || renderer == null || file == null) return;
            ResetView();
            var b = renderer.Measure(player.Root, ContentMatrix());
            if (b == null) return;
            var r = b.Value;
            var view = ViewMatrix();
            var (sx0, sy0) = view.Apply(0, 0);
            var (sx1, sy1) = view.Apply(file.Width, file.Height);
            float iw = Math.Max(0, Math.Min(r.X1, sx1) - Math.Max(r.X0, sx0));
            float ih = Math.Max(0, Math.Min(r.Y1, sy1) - Math.Max(r.Y0, sy0));
            float area = Math.Max(1, (r.X1 - r.X0) * (r.Y1 - r.Y0));
            if (iw * ih < area * 0.6f) FitToContent();
        }

        private void OnWheel(object? sender, MouseEventArgs e)
        {
            // パネル座標 -> バックバッファ座標
            float px = e.X * (float)ScreenW / Math.Max(1, renderPanel.Width);
            float py = e.Y * (float)ScreenH / Math.Max(1, renderPanel.Height);
            float old = zoom;
            zoom = Math.Clamp(zoom * (e.Delta > 0 ? 1.15f : 1 / 1.15f), 0.05f, 40f);
            // カーソル位置を固定してズーム
            float cx = ScreenW / 2f + panX, cy = ScreenH / 2f + panY;
            float k = zoom / old;
            panX += (px - cx) * (1 - k);
            panY += (py - cy) * (1 - k);
        }

        private void OnDrag(object? sender, MouseEventArgs e)
        {
            if (dragStart is not Point s) return;
            panX += (e.X - s.X) * (float)ScreenW / Math.Max(1, renderPanel.Width);
            panY += (e.Y - s.Y) * (float)ScreenH / Math.Max(1, renderPanel.Height);
            dragStart = e.Location;
        }

        private void OnKey(object? sender, KeyEventArgs e)
        {
            if (ActiveControl is TextBox) return;
            switch (e.KeyCode)
            {
                case Keys.Space: SetPlaying(!playing); e.Handled = e.SuppressKeyPress = true; break;
                case Keys.Right when !tree.Focused && !spriteList.Focused && !labelList.Focused:
                    SetPlaying(false); Step(); e.Handled = true; break;
                case Keys.Left when !tree.Focused && !spriteList.Focused && !labelList.Focused:
                    if (player?.Root != null) Seek(Math.Max(0, player.Root.CurrentFrame - 1));
                    e.Handled = true; break;
                case Keys.Home: Restart(); break;
                case Keys.F when !tree.Focused && !spriteList.Focused && !labelList.Focused: FitToContent(); break;
            }
        }

        private void ChooseBg()
        {
            using var dlg = new ColorDialog { Color = bgColor, FullOpen = true };
            if (dlg.ShowDialog(this) == DialogResult.OK) bgColor = dlg.Color;
        }

        // ------------------------------------------------------------ PNG 出力

        private void SavePng()
        {
            if (file == null || player?.Root == null) return;
            using var dlg = new SaveFileDialog
            {
                Filter = "PNG (*.png)|*.png",
                FileName = $"{Path.GetFileNameWithoutExtension(file.Path)}_{Math.Max(0, player.Root.CurrentFrame):D4}.png",
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            ExportPng(dlg.FileName);
            status.Text = $"保存しました: {dlg.FileName}";
        }

        /// <summary>ステージ全体を等倍 (最大 1920x1080 に収まるよう) で書き出す。</summary>
        private void ExportPng(string path)
        {
            if (file == null) return;
            // パネルの大きさに関係なくステージ解像度 (バックバッファに収まる範囲) で書き出す
            float z = zoom, px = panX, py = panY;
            int vw = ScreenW, vh = ScreenH;
            ScreenW = Math.Min(bbW, (int)Math.Ceiling(file.Width));
            ScreenH = Math.Min(bbH, (int)Math.Ceiling(file.Height));
            zoom = 1; panX = panY = 0;
            RenderFrame(DX.DX_SCREEN_BACK);
            var view = ViewMatrix();
            var (x0, y0) = view.Apply(0, 0);
            var (x1, y1) = view.Apply(file.Width, file.Height);
            DX.SaveDrawScreenToPNG((int)x0, (int)y0, (int)Math.Ceiling(x1), (int)Math.Ceiling(y1), path);
            zoom = z; panX = px; panY = py;
            ScreenW = vw; ScreenH = vh;
        }

        // nulmviewer.exe --export <file.nulm> <out.png> [ticks] [label]
        private async void RunExport(string[] args)
        {
            try
            {
                if (args.Contains("--nomask")) maskMenu.Checked = false;
                if (args.Contains("--bounds")) boundsMenu.Checked = true;
                bool fit = args.Contains("--fit");
                var spriteArg = args.FirstOrDefault(a => a.StartsWith("--sprite="));
                args = args.Where(a => a is not ("--nomask" or "--fit" or "--bounds") && !a.StartsWith("--sprite=")).ToArray();
                await OpenFile(args[1]);
                if (spriteArg != null && file != null && player != null &&
                    file.Characters.TryGetValue(int.Parse(spriteArg[9..]), out var sc) && sc is SpriteDef sdef)
                {
                    viewSprite = sdef;
                    player.Start(sdef);
                }
                if (args.Length >= 5 && player?.Root != null)
                {
                    int f = player.Root.Def.FindLabel(args[4]);
                    if (f >= 0) player.Root.GotoAndPlay(f);
                }
                int ticks = args.Length >= 4 ? int.Parse(args[3]) : 0;
                for (int i = 0; i < ticks; i++) player?.Tick();
                checkerMenu.Checked = false;
                if (file == null) throw new InvalidOperationException(status.Text + " dxReady=" + dxReady);
                // フォントのテクスチャはバックグラウンドで読むので、使う分が揃うまで待ってから書き出す
                if (fontTask != null) await fontTask;
                for (int i = 0; i < 3; i++)
                {
                    RenderFrame(DX.DX_SCREEN_BACK);
                    var sw = Stopwatch.StartNew();
                    while (renderer?.FontsLoading == true && sw.ElapsedMilliseconds < 60000) await Task.Delay(50);
                }
                if (fit)
                {
                    ScreenW = 1920; ScreenH = 1080;
                    FitToContent();
                    RenderFrame(DX.DX_SCREEN_BACK);
                    DX.SaveDrawScreenToPNG(0, 0, ScreenW, ScreenH, args[2]);
                }
                else ExportPng(args[2]);

                if (!File.Exists(args[2])) throw new InvalidOperationException("PNG 保存に失敗しました");
                if (Environment.GetEnvironmentVariable("NULM_DEBUG") == "1")
                    File.WriteAllText(args[2] + ".log", $"masks={renderer?.MaskCount} useMask={maskMenu.Checked} frame={player?.Root?.CurrentFrame} playing={player?.Root?.Playing}");
            }
            catch (Exception ex)
            {
                File.WriteAllText(args[2] + ".error.txt", ex.ToString());
            }
            Close();
        }
    }
}
