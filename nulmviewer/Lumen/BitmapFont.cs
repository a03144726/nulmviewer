using System.Xml;

namespace nulmviewer.Lumen;

/// <summary>ゲーム用ビットマップフォントの 1 文字 (テクスチャ上のピクセル矩形)。</summary>
public readonly record struct Glyph(int U, int V, int W, int H);

/// <summary>
/// ゲームのビットマップフォント (例: jp_32_DB.xml + jp_32_DB.nutexb)。
/// xml の &lt;font texWidth texHeight fontSize fontPoint fixedHalfWidth glyphNum&gt; と
/// &lt;glyph index="コードポイント" offsetU offsetV width height&gt; を読む。
/// 白い文字 + アルファのテクスチャなので頂点色で着色できる。
/// </summary>
public sealed class BitmapFont
{
    public string Name { get; private init; } = "";
    public string TexturePath { get; private init; } = "";
    public int TexWidth { get; private init; }
    public int TexHeight { get; private init; }
    /// <summary>xml の fontSize。1 行の高さ (px)。</summary>
    public int CellSize { get; private init; }
    /// <summary>xml の fontPoint。ゲームは 文字サイズ / fontPoint を倍率にする。</summary>
    public int Point { get; private init; }
    public int FixedHalfWidth { get; private init; }
    public Dictionary<int, Glyph> Glyphs { get; } = new();

    // テクスチャ (遅延ロード)。Levels[0] = 等倍, [1] = 1/2, [2] = 1/4
    internal Task<byte[][]?>? Decoding;
    internal int[] Graphs = { -1, -1, -1 };
    internal bool Failed;
    public string? Error { get; internal set; }

    public static BitmapFont Load(string xmlPath, string texPath)
    {
        var f = (BitmapFont?)null;
        using var r = XmlReader.Create(xmlPath, new XmlReaderSettings { IgnoreComments = true, IgnoreWhitespace = true });
        while (r.Read())
        {
            if (r.NodeType != XmlNodeType.Element) continue;
            if (r.Name == "font")
            {
                f = new BitmapFont
                {
                    Name = Path.GetFileNameWithoutExtension(xmlPath),
                    TexturePath = texPath,
                    TexWidth = Int(r, "texWidth"),
                    TexHeight = Int(r, "texHeight"),
                    CellSize = Int(r, "fontSize"),
                    Point = Int(r, "fontPoint"),
                    FixedHalfWidth = Int(r, "fixedHalfWidth"),
                };
            }
            else if (r.Name == "glyph" && f != null)
            {
                int w = Int(r, "width"), h = Int(r, "height");
                f.Glyphs[Int(r, "index")] = new Glyph(Int(r, "offsetU"), Int(r, "offsetV"), w, h);
            }
        }
        // ゲームと同じ妥当性チェック (texWidth/texHeight/fontSize/glyphNum > 0, fontPoint > 0)
        if (f == null || f.TexWidth <= 0 || f.TexHeight <= 0 || f.CellSize <= 0 || f.Point <= 0)
            throw new InvalidDataException($"{Path.GetFileName(xmlPath)}: <font> 要素が不正です");
        return f;
    }

    private static int Int(XmlReader r, string name) => int.TryParse(r.GetAttribute(name), out int v) ? v : 0;

    /// <summary>nutexb をデコードし、縮小描画用に 1/2・1/4 の版も作る (バックグラウンドで実行)。</summary>
    internal byte[][] DecodeLevels()
    {
        var t = Nutexb.Load(TexturePath);
        if (t.Layers.Count == 0) throw new InvalidDataException("テクスチャが空です");
        if (t.Width != TexWidth || t.Height != TexHeight)
            throw new InvalidDataException($"テクスチャサイズ {t.Width}x{t.Height} が xml ({TexWidth}x{TexHeight}) と一致しません");
        var l0 = t.Layers[0];
        var l1 = Half(l0, TexWidth, TexHeight);
        var l2 = Half(l1, TexWidth / 2, TexHeight / 2);
        return new[] { l0, l1, l2 };
    }

    /// <summary>2x2 平均で縮小 (BGRA)。</summary>
    private static byte[] Half(byte[] src, int w, int h)
    {
        int hw = Math.Max(1, w / 2), hh = Math.Max(1, h / 2);
        var dst = new byte[hw * hh * 4];
        Parallel.For(0, hh, y =>
        {
            int r0 = (y * 2) * w * 4, r1 = Math.Min(y * 2 + 1, h - 1) * w * 4;
            for (int x = 0; x < hw; x++)
            {
                int a = r0 + x * 8, b = a + (x * 2 + 1 < w ? 4 : 0), c = r1 + x * 8, d = c + (x * 2 + 1 < w ? 4 : 0);
                int o = (y * hw + x) * 4;
                for (int k = 0; k < 4; k++)
                    dst[o + k] = (byte)((src[a + k] + src[b + k] + src[c + k] + src[d + k] + 2) >> 2);
            }
        });
        return dst;
    }
}

/// <summary>テキスト 1 つに使うフォントの解決結果。</summary>
public sealed record ResolvedFont(BitmapFont Font, string Key, float MinSize);

/// <summary>
/// font フォルダのビットマップフォント一覧。xml と同名の nutexb が揃っているものだけを使う。
/// フォント画像は同梱できないため、利用者が各自 exe と同じ場所の font フォルダへ置く想定。
///
/// フォントの選び方はゲーム本体 (Taiko.exe) の処理をそのまま再現している:
///   1. DynamicText のフォント番号 (w3) で nulm のフォント表 (tag 0x000A) を引き、その項目の
///      1 つ目の文字列 ("0"〜"4" のスロット番号) を得る。書体名 (ＭＳ 明朝 など) は使われない。
///   2. スロット → キー: "0"→"64", "1"→"30", "2"→"32_EB", "3"→"32_B", "4"→"32_DB"。
///      表に無い・空ならキーは "30"。
///   3. (言語, キー) でフォントを引く。jp: "64"→jp_64, "30"→jp_30, "32_EB"→jp_32_EB, "32_B"→jp_32_B, "32_DB"→jp_32_DB。
///      見つからなければ ("jp", "64") を使う。
///   各キーには縮小時の最小サイズ (64: 20, 30: 12, 32_*: 16) も設定されている。
/// </summary>
public sealed class FontLibrary
{
    public static string DefaultFolder => Path.Combine(AppContext.BaseDirectory, "font");

    private static readonly Dictionary<string, string> SlotToKey = new()
    {
        ["0"] = "64", ["1"] = "30", ["2"] = "32_EB", ["3"] = "32_B", ["4"] = "32_DB",
    };

    private static readonly Dictionary<string, (string File, float MinSize)> JpKeys = new()
    {
        ["64"] = ("jp_64", 20f),
        ["30"] = ("jp_30", 12f),
        ["32_EB"] = ("jp_32_EB", 16f),
        ["32_B"] = ("jp_32_B", 16f),
        ["32_DB"] = ("jp_32_DB", 16f),
    };

    public string Folder { get; }
    public IReadOnlyList<BitmapFont> Fonts { get; }
    public IReadOnlyList<string> Errors { get; }

    private FontLibrary(string folder, List<BitmapFont> fonts, List<string> errors)
    {
        Folder = folder;
        Fonts = fonts;
        Errors = errors;
    }

    public static FontLibrary Empty(string folder) => new(folder, new(), new());

    public static FontLibrary Load(string folder)
    {
        var fonts = new List<BitmapFont>();
        var errors = new List<string>();
        if (Directory.Exists(folder))
        {
            foreach (var xml in Directory.EnumerateFiles(folder, "*.xml").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                var tex = Path.ChangeExtension(xml, ".nutexb");
                if (!File.Exists(tex)) continue; // nutexb と xml が揃っていなければ使わない
                try { fonts.Add(BitmapFont.Load(xml, tex)); }
                catch (Exception ex) { errors.Add($"{Path.GetFileName(xml)}: {ex.Message}"); }
            }
        }
        return new FontLibrary(folder, fonts, errors);
    }

    public BitmapFont? Find(string name) => Fonts.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>nulm のフォント表のスロット文字列から、ゲームと同じ手順でフォントを決める。</summary>
    public ResolvedFont? Resolve(string? slot)
    {
        string key = slot != null && SlotToKey.TryGetValue(slot, out var k) ? k : "30";
        var (file, min) = JpKeys[key];
        if (Find(file) is { } f) return new ResolvedFont(f, key, min);
        var (fallbackFile, fallbackMin) = JpKeys["64"];
        return Find(fallbackFile) is { } fb ? new ResolvedFont(fb, "64", fallbackMin) : null;
    }

    /// <summary>スロットが指すキーと、本来使うフォントファイル名 (情報表示用)。</summary>
    public static (string Key, string File) Describe(string? slot)
    {
        string key = slot != null && SlotToKey.TryGetValue(slot, out var k) ? k : "30";
        return (key, JpKeys[key].File);
    }

    /// <summary>表示メニューで手動固定したとき用。表にあるファイルならそのキーの最小サイズ、無ければ縮小下限なし。</summary>
    public ResolvedFont? ResolveByName(string name)
    {
        var f = Find(name);
        if (f == null) return null;
        var entry = JpKeys.FirstOrDefault(kv => string.Equals(kv.Value.File, name, StringComparison.OrdinalIgnoreCase));
        return new ResolvedFont(f, entry.Key ?? "", entry.Key != null ? entry.Value.MinSize : 0f);
    }
}
