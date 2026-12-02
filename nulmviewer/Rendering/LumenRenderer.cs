using System.Text;
using System.Runtime.InteropServices;
using DxLibDLL;
using nulmviewer.Lumen;

namespace nulmviewer.Rendering;

/// <summary>Lumen の表示リストを DxLib で描画する。</summary>
public sealed class LumenRenderer : IDisposable
{
    private readonly List<int> textures = new();
    private int whiteTex = -1;
    private int maskScreen = -1, maskW, maskH;
    private bool maskActive;
    private LmbFile? file;
    private DX.VERTEX2D[] vbuf = new DX.VERTEX2D[64];

    public bool ShowText = true;
    public bool UseMask = true;
    public bool ShowBounds;
    public bool UvInset = true;
    private readonly Dictionary<GraphicDef, float[]> uvCache = new();
    private int texW = 2048, texH = 2048;
    public int DrawTarget = DX.DX_SCREEN_BACK;

    public void SetFile(LmbFile? f, Nutexb? tex)
    {
        ReleaseTextures();
        file = f;
        uvCache.Clear();
        if (tex == null) return;
        texW = tex.Width; texH = tex.Height;
        foreach (var layer in tex.Layers) textures.Add(CreateGraph(layer, tex.Width, tex.Height));
    }

    public static int CreateGraph(byte[] bgra, int w, int h)
    {
        int si = DX.MakeARGB8ColorSoftImage(w, h);
        if (si == -1) return -1;
        IntPtr p = DX.GetImageAddressSoftImage(si);
        int pitch = DX.GetPitchSoftImage(si);
        for (int y = 0; y < h; y++) Marshal.Copy(bgra, y * w * 4, p + y * pitch, w * 4);
        int gh = DX.CreateGraphFromSoftImage(si);
        DX.DeleteSoftImage(si);
        return gh;
    }

    private int WhiteTex()
    {
        if (whiteTex == -1)
        {
            var b = new byte[8 * 8 * 4];
            Array.Fill(b, (byte)255);
            whiteTex = CreateGraph(b, 8, 8);
        }
        return whiteTex;
    }

    private void ReleaseTextures()
    {
        foreach (var t in textures) if (t != -1) DX.DeleteGraph(t);
        textures.Clear();
    }

    public void Dispose()
    {
        ReleaseTextures();
        foreach (var f in uploadedFonts)
            foreach (var h in f.Graphs.Distinct()) if (h != -1) DX.DeleteGraph(h);
        uploadedFonts.Clear();
        if (whiteTex != -1) DX.DeleteGraph(whiteTex);
        if (maskScreen != -1) DX.DeleteGraph(maskScreen);
    }

    // ---------------------------------------------------------------- 描画

    public void Draw(SpriteInstance root, in Matrix2D view)
    {
        file = root.File;
        DX.SetDrawMode(DX.DX_DRAWMODE_BILINEAR);
        DrawSprite(root, view, ColorXf.Identity, 1);
        DX.SetDrawBlendMode(DX.DX_BLENDMODE_NOBLEND, 0);
        DX.SetDrawAddColor(0, 0, 0);
    }

    /// <summary>現在の表示内容の外接矩形 (画面座標) を求める。</summary>
    public RectF? Measure(SpriteInstance root, in Matrix2D view)
    {
        file = root.File;
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        void Add(float x, float y)
        {
            if (x < x0) x0 = x; if (y < y0) y0 = y;
            if (x > x1) x1 = x; if (y > y1) y1 = y;
        }
        void Walk(SpriteInstance s, Matrix2D world, float alpha)
        {
            foreach (var o in s.List.Values)
            {
                if (o.ClipDepth > 0) continue;
                float a = alpha * o.Color.Ma + o.Color.Aa;
                if (a <= 0.001f) continue;
                var m = o.Matrix.Then(world);
                if (o.Sprite != null) { Walk(o.Sprite, m, a); continue; }
                if (file == null || !file.Characters.TryGetValue(o.CharacterId, out var def)) continue;
                if (def is ShapeDef shape)
                {
                    foreach (var g in shape.Graphics)
                        for (int i = 0; i + 3 < g.Vertices.Length; i += 4)
                        {
                            var (x, y) = m.Apply(g.Vertices[i], g.Vertices[i + 1]);
                            Add(x, y);
                        }
                }
                else if (def is TextDef t && ShowText && t.BoundsId >= 0 && t.BoundsId < file.Bounds.Count)
                {
                    var r = file.Bounds[t.BoundsId];
                    var p0 = m.Apply(r.X0, r.Y0); var p1 = m.Apply(r.X1, r.Y1);
                    Add(p0.x, p0.y); Add(p1.x, p1.y);
                }
            }
        }
        Walk(root, view, 1);
        return x0 <= x1 ? new RectF(x0, y0, x1, y1) : null;
    }

    private void DrawSprite(SpriteInstance s, in Matrix2D world, in ColorXf color, int blend)
    {
        int maskUntil = -1;
        bool ownMask = false;
        foreach (var o in s.List.Values)
        {
            if (ownMask && o.Depth > maskUntil)
            {
                EndMask();
                ownMask = false;
            }
            var m = o.Matrix.Then(world);
            if (o.ClipDepth > 0)
            {
                if (UseMask && !maskActive)
                {
                    BeginMask(o, m);
                    ownMask = true;
                    maskUntil = o.ClipDepth;
                }
                continue;
            }
            var c = o.Color.Then(color);
            if (c.Ma <= 0.001f && c.Aa <= 0) continue;
            int b = o.Blend is 0 or 1 or 2 ? blend : o.Blend;
            DrawObject(o, m, c, b);
        }
        if (ownMask) EndMask();
    }

    private void DrawObject(DisplayObject o, in Matrix2D m, in ColorXf c, int blend)
    {
        if (o.Sprite != null)
        {
            DrawSprite(o.Sprite, m, c, blend);
            return;
        }
        if (file == null || !file.Characters.TryGetValue(o.CharacterId, out var def)) return;
        switch (def)
        {
            case ShapeDef shape:
                SetBlend(blend, c);
                foreach (var g in shape.Graphics) DrawGraphic(g, m, c);
                if (ShowBounds && shape.BoundsId >= 0 && shape.BoundsId < file.Bounds.Count)
                    DrawRect(file.Bounds[shape.BoundsId], m, 0xFF00FF00);
                break;
            case TextDef text:
                if (ShowText) DrawText(text, m, c);
                if (ShowBounds && text.BoundsId >= 0 && text.BoundsId < file.Bounds.Count)
                    DrawRect(file.Bounds[text.BoundsId], m, 0xFFFF8800);
                break;
        }
    }

    private void SetBlend(int blend, in ColorXf c)
    {
        int mode = blend switch
        {
            3 => DX.DX_BLENDMODE_MULA,  // multiply
            4 => DX.DX_BLENDMODE_ADD,   // screen (加算で近似)
            8 => DX.DX_BLENDMODE_ADD,   // add
            9 => DX.DX_BLENDMODE_SUB,   // subtract
            _ => DX.DX_BLENDMODE_ALPHA,
        };
        DX.SetDrawBlendMode(mode, 255);
        DX.SetDrawAddColor(ToByte(c.Ar), ToByte(c.Ag), ToByte(c.Ab));
    }

    private static int ToByte(float v) => (int)Math.Clamp(MathF.Round(v * 255f), 0, 255);

    private void DrawGraphic(GraphicDef g, in Matrix2D m, in ColorXf c)
    {
        int nv = g.Vertices.Length / 4;
        if (nv == 0 || g.Indices.Length < 3) return;
        if (vbuf.Length < nv) vbuf = new DX.VERTEX2D[nv * 2];

        var dif = new DX.COLOR_U8
        {
            r = (byte)ToByte(c.Mr), g = (byte)ToByte(c.Mg), b = (byte)ToByte(c.Mb),
            a = (byte)ToByte(c.Ma + c.Aa),
        };
        for (int i = 0; i < nv; i++)
        {
            var (x, y) = m.Apply(g.Vertices[i * 4], g.Vertices[i * 4 + 1]);
            vbuf[i].pos = new DX.VECTOR { x = x, y = y, z = 0 };
            vbuf[i].rhw = 1;
            vbuf[i].dif = dif;
        }
        var uv = UvInset ? InsetUvs(g) : null;
        for (int i = 0; i < nv; i++)
        {
            vbuf[i].u = uv != null ? uv[i * 2] : g.Vertices[i * 4 + 2];
            vbuf[i].v = uv != null ? uv[i * 2 + 1] : g.Vertices[i * 4 + 3];
        }
        int tex = TextureFor(g.AtlasId);
        DX.DrawPolygonIndexed2D(vbuf, nv, g.Indices, g.Indices.Length / 3, tex, DX.TRUE);
    }

    /// <summary>
    /// アトラス上の領域ぎりぎりに UV が置かれており、拡大描画するとバイリニアで隣の透明画素がにじむ。
    /// UV の外接矩形を半テクセル内側へ縮めて回避する。
    /// </summary>
    private float[] InsetUvs(GraphicDef g)
    {
        if (uvCache.TryGetValue(g, out var res)) return res;
        int nv = g.Vertices.Length / 4;
        float tw = texW, th = texH;
        var atlas = file?.Atlases.FirstOrDefault(a => a.Id == g.AtlasId);
        if (atlas != null && atlas.Width > 0) { tw = atlas.Width; th = atlas.Height; }
        float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
        for (int i = 0; i < nv; i++)
        {
            float u = g.Vertices[i * 4 + 2], v = g.Vertices[i * 4 + 3];
            u0 = Math.Min(u0, u); u1 = Math.Max(u1, u); v0 = Math.Min(v0, v); v1 = Math.Max(v1, v);
        }
        float du = 0.5f / tw, dv = 0.5f / th;
        res = new float[nv * 2];
        for (int i = 0; i < nv; i++)
        {
            float u = g.Vertices[i * 4 + 2], v = g.Vertices[i * 4 + 3];
            res[i * 2] = u1 - u0 > du * 2 ? u0 + du + (u - u0) * (u1 - u0 - du * 2) / (u1 - u0) : u;
            res[i * 2 + 1] = v1 - v0 > dv * 2 ? v0 + dv + (v - v0) * (v1 - v0 - dv * 2) / (v1 - v0) : v;
        }
        uvCache[g] = res;
        return res;
    }

    private int TextureFor(int atlasId)
    {
        if (file != null)
        {
            int idx = file.Atlases.FindIndex(a => a.Id == atlasId);
            if (idx >= 0 && idx < textures.Count && textures[idx] != -1) return textures[idx];
        }
        if (atlasId >= 0 && atlasId < textures.Count && textures[atlasId] != -1) return textures[atlasId];
        return WhiteTex();
    }

    // ---------------------------------------------------------------- テキスト (ゲームのビットマップフォント)

    /// <summary>font フォルダのフォント。xml と nutexb が揃ったものが無ければテキストは描画しない。</summary>
    public FontLibrary? Fonts;
    /// <summary>null なら自動選択、フォント名を入れるとそのフォントで描く。</summary>
    public string? FontOverride;
    private readonly List<BitmapFont> uploadedFonts = new();
    private DX.VERTEX2D[] tvbuf = new DX.VERTEX2D[256];
    private ushort[] tibuf = new ushort[384];

    /// <summary>フォントのテクスチャを返す。初回はバックグラウンドでデコードを始め、終わるまでは -1。</summary>
    private int FontGraph(BitmapFont f, int level)
    {
        if (f.Failed) return -1;
        if (f.Graphs[0] != -1) return f.Graphs[Math.Clamp(level, 0, 2)];
        f.Decoding ??= Task.Run(() =>
        {
            try { return f.DecodeLevels(); }
            catch (Exception ex) { f.Error = ex.Message; return null; }
        });
        if (!f.Decoding.IsCompleted) return -1;
        var levels = f.Decoding.Result;
        f.Decoding = null;
        if (levels == null) { f.Failed = true; return -1; }
        f.Graphs[0] = CreateGraph(levels[0], f.TexWidth, f.TexHeight);
        f.Graphs[1] = CreateGraph(levels[1], Math.Max(1, f.TexWidth / 2), Math.Max(1, f.TexHeight / 2));
        f.Graphs[2] = CreateGraph(levels[2], Math.Max(1, f.TexWidth / 4), Math.Max(1, f.TexHeight / 4));
        if (f.Graphs[0] == -1) { f.Failed = true; f.Error = "テクスチャを作成できません"; return -1; }
        for (int i = 1; i < 3; i++) if (f.Graphs[i] == -1) f.Graphs[i] = f.Graphs[0];
        uploadedFonts.Add(f);
        return f.Graphs[Math.Clamp(level, 0, 2)];
    }

    /// <summary>フォント一覧を差し替える (読み込み済みテクスチャは破棄)。</summary>
    public void SetFonts(FontLibrary? lib)
    {
        foreach (var f in uploadedFonts)
            foreach (var h in f.Graphs.Distinct()) if (h != -1) DX.DeleteGraph(h);
        uploadedFonts.Clear();
        Fonts = lib;
    }

    /// <summary>まだテクスチャを読み込み中のフォントがあるか。</summary>
    public bool FontsLoading => Fonts?.Fonts.Any(f => f.Decoding != null && !f.Decoding.IsCompleted) == true;

    private readonly record struct PlacedGlyph(Glyph Glyph, float X);
    private sealed record TextLine(List<PlacedGlyph> Glyphs, float Width);

    /// <summary>枠からはみ出す文字列を縮小する (ゲームと同じ処理。表示メニューで切り替え可)。</summary>
    public bool ShrinkToFit = true;
    /// <summary>縁取りを描く (ゲームと同じ処理。表示メニューで切り替え可)。</summary>
    public bool DrawEdges = true;

    /// <summary>縁取りの 16 方向 (ゲームのフォント読み込み処理と同じく k * π/8)。</summary>
    private static readonly (float X, float Y)[] EdgeDirs =
        Enumerable.Range(0, 16).Select(k => (MathF.Cos(k * 0.3926991f), MathF.Sin(k * 0.3926991f))).ToArray();

    /// <summary>
    /// DynamicText の描画。ゲーム本体 (Taiko.exe) のテキスト処理を再現している:
    /// ・フォントは nulm のフォント表のスロットから決める (FontLibrary.Resolve)
    /// ・倍率 = 文字サイズ / fontPoint。行の高さ = fontSize (xml)。改行は \n のみ
    /// ・文字送り = グリフの width (固定幅指定なら fontSize か fixedHalfWidth)。収録外の文字は描かない
    /// ・縁取りの太さ e (w15): 幅・高さに 2e を足して測り、文字は e だけ内側から並べる。
    ///   縁はグリフを 16 方向に e ずらして縁色で重ね描きし、その上に本体を描く。
    ///   縁色は文字色が黒 (RGB=0) なら白、それ以外は黒。アルファは 4 乗。
    /// ・枠 (左右の余白を引いたもの) より大きければ縦横同率で縮小 (キーごとの最小サイズまで、縁の太さも同率)
    /// ・枠の上下中央に置き、横は行ごとに 左 / 中央 / 右 揃え
    /// general.bin の補正値は扱わない (ゲームでも読み込み時は 0)。
    /// </summary>
    private void DrawText(TextDef t, in Matrix2D m, in ColorXf c)
    {
        if (file == null || Fonts == null || Fonts.Fonts.Count == 0 || string.IsNullOrEmpty(t.Text) || t.Size <= 0) return;
        var rf = FontOverride != null ? Fonts.ResolveByName(FontOverride) : Fonts.Resolve(t.FontSlot);
        if (rf == null) return;
        var font = rf.Font;
        var bounds = t.BoundsId >= 0 && t.BoundsId < file.Bounds.Count ? file.Bounds[t.BoundsId] : new RectF(0, 0, 0, 0);
        float x0 = bounds.X0 + t.MarginLeft, x1 = bounds.X1 - t.MarginRight;
        float boxW = x1 - x0, boxH = bounds.Y1 - bounds.Y0;

        float Advance(Glyph? g)
        {
            if (!t.FixedAdvance) return g?.W ?? font.CellSize;
            if (t.HalfWidthAdvance) return font.FixedHalfWidth > 0 ? font.FixedHalfWidth : font.CellSize * 0.5f;
            return font.CellSize;
        }

        // 行ごとにグリフを並べる (フォントのピクセル単位)。固定幅ではグリフを送り幅の中央に置く
        var lines = new List<TextLine>();
        foreach (var para in t.Text.Split('\n'))
        {
            var glyphs = new List<PlacedGlyph>();
            float x = 0;
            foreach (var rune in para.EnumerateRunes())
            {
                if (font.Glyphs.TryGetValue(rune.Value, out var g))
                {
                    float adv = Advance(g);
                    if (g.W > 0 && g.H > 0) glyphs.Add(new PlacedGlyph(g, t.FixedAdvance ? x + (adv - g.W) * 0.5f : x));
                    x += adv;
                }
                else x += Advance(null);
            }
            lines.Add(new TextLine(glyphs, x));
        }

        float scale = t.Size / font.Point;
        float edge = Math.Max(0, t.EdgeWidth);
        float maxW = lines.Max(l => l.Width);
        if (maxW <= 0) return;
        float textW = maxW * scale + edge * 2, textH = lines.Count * font.CellSize * scale + edge * 2;
        if (ShrinkToFit && boxW > 0 && boxH > 0)
        {
            float rw = boxW / textW, rh = boxH / textH;
            if (rw < 1 || rh < 1)
            {
                float size = Math.Max(rf.MinSize, Math.Min(rw, rh) * t.Size);
                float k = size / t.Size;
                scale *= k;
                edge *= k;
                textH = lines.Count * font.CellSize * scale + edge * 2;
            }
        }

        // 色: 文字色 = カラー表 / 256、縁色 = 黒文字なら白・それ以外は黒。どちらもカラートランスフォームを掛ける
        var tc = t.ColorId >= 0 && t.ColorId < file.Colors.Count ? file.Colors[t.ColorId] : new LmColor(256, 256, 256, 256);
        var cx = c;
        DX.COLOR_U8 Col(float r, float g, float b, float a) => new()
        {
            r = (byte)ToByte(r * cx.Mr + cx.Ar), g = (byte)ToByte(g * cx.Mg + cx.Ag), b = (byte)ToByte(b * cx.Mb + cx.Ab),
            a = (byte)ToByte(a),
        };
        float fillA = tc.A / 256f * c.Ma + c.Aa;
        var fill = Col(tc.R / 256f, tc.G / 256f, tc.B / 256f, fillA);
        float edgeBase = tc.R == 0 && tc.G == 0 && tc.B == 0 ? 1f : 0f;
        float edgeA = Math.Clamp(1f * c.Ma + c.Aa, 0, 1);
        var edgeCol = Col(edgeBase, edgeBase, edgeBase, edgeA * edgeA * edgeA * edgeA);
        if (fill.a == 0 && (edgeCol.a == 0 || edge <= 0)) return;

        DX.SetDrawBlendMode(DX.DX_BLENDMODE_ALPHA, 255);
        DX.SetDrawAddColor(0, 0, 0);
        float worldScale = MathF.Sqrt(m.C * m.C + m.D * m.D);
        float screenK = scale * worldScale;
        int level = screenK < 0.35f ? 2 : screenK < 0.7f ? 1 : 0;
        int tex = FontGraph(font, level);
        if (tex == -1) return;

        bool drawEdge = DrawEdges && edge > 0 && edgeCol.a > 0;
        float top = bounds.Y0 + (boxH - textH) * 0.5f + edge;
        for (int pass = drawEdge ? 0 : 1; pass < 2; pass++)
        {
            float y = top;
            foreach (var line in lines)
            {
                float lw = line.Width * scale;
                float ox = x0 + edge + t.Align switch
                {
                    "center" => (boxW - lw) * 0.5f,
                    "right" => boxW - lw,
                    _ => 0f,
                };
                if (line.Glyphs.Count > 0)
                {
                    if (pass == 0)
                        foreach (var (dx, dy) in EdgeDirs)
                            DrawGlyphs(line.Glyphs, font, ox + dx * edge, y + dy * edge, scale, m, edgeCol, tex);
                    else
                        DrawGlyphs(line.Glyphs, font, ox, y, scale, m, fill, tex);
                }
                y += font.CellSize * scale;
            }
        }
    }

    private void DrawGlyphs(List<PlacedGlyph> glyphs, BitmapFont font, float ox, float lineTop, float scale, in Matrix2D m, DX.COLOR_U8 dif, int tex)
    {
        int nv = glyphs.Count * 4, ni = glyphs.Count * 6;
        if (nv > 65532) return;
        if (tvbuf.Length < nv) tvbuf = new DX.VERTEX2D[nv * 2];
        if (tibuf.Length < ni) tibuf = new ushort[ni * 2];
        float tw = font.TexWidth, th = font.TexHeight;
        for (int i = 0; i < glyphs.Count; i++)
        {
            var (g, gx) = glyphs[i];
            float x0 = ox + gx * scale, x1 = x0 + g.W * scale, y0 = lineTop, y1 = lineTop + g.H * scale;
            float u0 = g.U / tw, u1 = (g.U + g.W) / tw, v0 = g.V / th, v1 = (g.V + g.H) / th;
            int b = i * 4;
            SetV(b, m, x0, y0, u0, v0, dif);
            SetV(b + 1, m, x1, y0, u1, v0, dif);
            SetV(b + 2, m, x1, y1, u1, v1, dif);
            SetV(b + 3, m, x0, y1, u0, v1, dif);
            int j = i * 6;
            tibuf[j] = (ushort)b; tibuf[j + 1] = (ushort)(b + 1); tibuf[j + 2] = (ushort)(b + 2);
            tibuf[j + 3] = (ushort)b; tibuf[j + 4] = (ushort)(b + 2); tibuf[j + 5] = (ushort)(b + 3);
        }
        DX.DrawPolygonIndexed2D(tvbuf, nv, tibuf, glyphs.Count * 2, tex, DX.TRUE);
    }
    private void SetV(int i, in Matrix2D m, float x, float y, float u, float v, DX.COLOR_U8 dif)
    {
        var (px, py) = m.Apply(x, y);
        tvbuf[i].pos = new DX.VECTOR { x = px, y = py, z = 0 };
        tvbuf[i].rhw = 1;
        tvbuf[i].dif = dif;
        tvbuf[i].u = u;
        tvbuf[i].v = v;
    }
    // ---------------------------------------------------------------- マスク (clipDepth)

    public int MaskCount;
    private void BeginMask(DisplayObject o, in Matrix2D m)
    {
        MaskCount++;
        DX.GetDrawScreenSize(out int w, out int h);
        if (maskScreen == -1 || maskW != w || maskH != h)
        {
            if (maskScreen != -1) DX.DeleteGraph(maskScreen);
            maskScreen = DX.MakeScreen(w, h, DX.TRUE);
            maskW = w; maskH = h;
        }
        DX.FillGraph(maskScreen, 0, 0, 0, 0);
        DX.SetDrawScreen(maskScreen);
        DX.SetDrawMode(DX.DX_DRAWMODE_BILINEAR);
        // アルファは MAX 合成で書き込む
        DX.SetDrawCustomBlendMode(DX.TRUE, DX.DX_BLEND_ONE, DX.DX_BLEND_ONE, DX.DX_BLENDOP_MAX,
                                  DX.DX_BLEND_ONE, DX.DX_BLEND_ONE, DX.DX_BLENDOP_MAX, 255);
        DX.SetDrawAddColor(0, 0, 0);
        DrawMaskShape(o, m);
        DX.SetDrawCustomBlendMode(DX.FALSE, 0, 0, 0, 0, 0, 0, 255);
        DX.SetDrawScreen(DrawTarget);
        DX.SetDrawMode(DX.DX_DRAWMODE_BILINEAR);

        DX.SetMaskScreenGraph(maskScreen);
        DX.SetMaskScreenGraphUseChannel(DX.DX_MASKGRAPH_CH_A);
        DX.SetMaskReverseEffectFlag(DX.TRUE);
        DX.SetUseMaskScreenFlag(DX.TRUE);
        maskActive = true;
    }

    private void DrawMaskShape(DisplayObject o, in Matrix2D m)
    {
        if (o.Sprite != null)
        {
            foreach (var child in o.Sprite.List.Values)
                if (child.ClipDepth == 0) DrawMaskShape(child, child.Matrix.Then(m));
            return;
        }
        if (file != null && file.Characters.TryGetValue(o.CharacterId, out var def) && def is ShapeDef shape)
            foreach (var g in shape.Graphics) DrawGraphic(g, m, ColorXf.Identity);
    }

    private void EndMask()
    {
        DX.SetUseMaskScreenFlag(DX.FALSE);
        DX.SetMaskScreenGraph(-1);
        maskActive = false;
    }

    private void DrawRect(RectF r, in Matrix2D m, uint color)
    {
        DX.SetDrawBlendMode(DX.DX_BLENDMODE_NOBLEND, 0);
        DX.SetDrawAddColor(0, 0, 0);
        var p0 = m.Apply(r.X0, r.Y0); var p1 = m.Apply(r.X1, r.Y0);
        var p2 = m.Apply(r.X1, r.Y1); var p3 = m.Apply(r.X0, r.Y1);
        DX.DrawLineAA(p0.x, p0.y, p1.x, p1.y, color);
        DX.DrawLineAA(p1.x, p1.y, p2.x, p2.y, color);
        DX.DrawLineAA(p2.x, p2.y, p3.x, p3.y, color);
        DX.DrawLineAA(p3.x, p3.y, p0.x, p0.y, color);
    }
}
