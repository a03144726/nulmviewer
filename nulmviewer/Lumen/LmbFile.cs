using System.Text;

namespace nulmviewer.Lumen;

// Lumen (LMB) バイナリ: 0x40 バイトのヘッダの後に [u32 tag][u32 sizeInWords][payload] が並ぶ。
// Shape/Sprite/Frame はコンテナで、子タグはその直後に続く。
public static class Tags
{
    public const uint ShowFrame = 0x0001;
    public const uint PlaceObject = 0x0004;
    public const uint RemoveObject = 0x0005;
    public const uint Fonts = 0x000A;
    public const uint DoAction = 0x000C;
    public const uint DynamicText = 0x0025;
    public const uint DefineSprite = 0x0027;
    public const uint FrameLabel = 0x002B;
    public const uint Symbols = 0xF001;
    public const uint Colors = 0xF002;
    public const uint Transforms = 0xF003;
    public const uint Bounds = 0xF004;
    public const uint ActionScript = 0xF005;
    public const uint TextureAtlases = 0xF007;
    public const uint Properties = 0xF00C;
    public const uint Defines = 0xF00D;
    public const uint Shape = 0xF022;
    public const uint Graphic = 0xF024;
    public const uint Positions = 0xF103;
    public const uint Keyframe = 0xF105;
    public const uint End = 0xFF00;
}

public readonly record struct Matrix2D(float A, float B, float C, float D, float X, float Y)
{
    public static readonly Matrix2D Identity = new(1, 0, 0, 1, 0, 0);

    public static Matrix2D Translate(float x, float y) => new(1, 0, 0, 1, x, y);

    /// <summary>this を先に適用し、その後 parent を適用する行列 (parent * this)。</summary>
    public Matrix2D Then(in Matrix2D p) => new(
        p.A * A + p.C * B,
        p.B * A + p.D * B,
        p.A * C + p.C * D,
        p.B * C + p.D * D,
        p.A * X + p.C * Y + p.X,
        p.B * X + p.D * Y + p.Y);

    public (float x, float y) Apply(float x, float y) => (A * x + C * y + X, B * x + D * y + Y);
}

/// <summary>Flash 形式のカラートランスフォーム (乗算 / 加算, 1.0 = 等倍)。</summary>
public readonly record struct ColorXf(float Mr, float Mg, float Mb, float Ma, float Ar, float Ag, float Ab, float Aa)
{
    public static readonly ColorXf Identity = new(1, 1, 1, 1, 0, 0, 0, 0);

    /// <summary>this (子) を先に適用し、その後 p (親) を適用。</summary>
    public ColorXf Then(in ColorXf p) => new(
        Mr * p.Mr, Mg * p.Mg, Mb * p.Mb, Ma * p.Ma,
        Ar * p.Mr + p.Ar, Ag * p.Mg + p.Ag, Ab * p.Mb + p.Ab, Aa * p.Ma + p.Aa);
}

public readonly record struct LmColor(short R, short G, short B, short A);

public readonly record struct RectF(float X0, float Y0, float X1, float Y1);

public sealed record TextureAtlas(int Id, int NameId, float Width, float Height);

/// <summary>
/// フォント表 (tag 0x000A) の 1 項目。Slot はゲームが使うフォントのスロット番号 ("0"〜"4")、
/// Name はオーサリング時の書体名 (ＭＳ 明朝 など、ゲームは使わない)。
/// </summary>
public sealed record FontDef(int Id, string Slot, string Name);

public abstract class CharacterDef
{
    public int Id { get; init; }
}

public sealed class GraphicDef
{
    public int AtlasId;
    public int FillType;
    public float[] Vertices = []; // x, y, u, v の繰り返し
    public ushort[] Indices = [];
}

public sealed class ShapeDef : CharacterDef
{
    public int BoundsId;
    public List<GraphicDef> Graphics { get; } = new();
}

public sealed class TextDef : CharacterDef
{
    public int PlaceholderId;
    public int FontId;
    public int ColorId;
    public int BoundsId;
    public float Size;
    public string Text = "";
    /// <summary>"left" / "right" / "center" (DynamicText の揃え指定 0 / 1 / 2)。</summary>
    public string Align = "left";
    /// <summary>フォント表の書体名 (表示用)。</summary>
    public string? FontName;
    /// <summary>フォント表のスロット文字列 ("0"〜"4")。ゲームはこれでフォントを決める。</summary>
    public string? FontSlot;
    /// <summary>縁取りの太さ (w15)。ゲームは 16 方向にずらして描く。</summary>
    public float EdgeWidth;
    /// <summary>枠の左右の余白 (w12 + w14 を左、w13 を右から差し引く)。</summary>
    public float MarginLeft, MarginRight;
    /// <summary>文字送りを固定幅にする (w9 の byte0 == 0 かつ byte1 != 0)。</summary>
    public bool FixedAdvance;
    /// <summary>固定幅のとき半角幅を使う (w10 の byte1 == 0)。</summary>
    public bool HalfWidthAdvance;
}

public abstract class FrameCommand { }

public sealed class PlaceObjectCmd : FrameCommand
{
    public int CharacterId;
    public int PlacementId;
    public int NameId;
    public int Mode;       // 1 = 配置, 2 = 変更, 3 = 置換
    public int Blend;      // 0 = 変更なし, 1 = normal, 3 = multiply, 4 = screen, 8 = add, 9 = subtract ...
    public int Depth;
    public int ClipDepth;
    public int PositionId; // -1 = 変更なし
    public bool UsePositionTable;
    public int ColorMultId; // -1 = 変更なし
    public int ColorAddId;
}

public sealed class RemoveObjectCmd : FrameCommand
{
    public int Depth;
}

public sealed class DoActionCmd : FrameCommand
{
    public int ActionId;
}

public sealed class FrameDef
{
    public int Id;
    public List<FrameCommand> Commands { get; } = new();
}

public sealed record FrameLabel(int NameId, string Name, int Frame);

public sealed class SpriteDef : CharacterDef
{
    public int NameId;
    public string Name = "";
    public List<FrameLabel> Labels { get; } = new();
    public List<FrameDef> Frames { get; } = new();
    public SortedDictionary<int, FrameDef> Keyframes { get; } = new();
    public int FrameCount => Frames.Count;

    public int FindLabel(int nameId)
    {
        foreach (var l in Labels) if (l.NameId == nameId) return l.Frame;
        return -1;
    }

    public int FindLabel(string name)
    {
        foreach (var l in Labels) if (l.Name == name) return l.Frame;
        return -1;
    }
}

public sealed class LmbFile
{
    public string Path { get; private set; } = "";
    public List<string> Symbols { get; } = new();
    public List<LmColor> Colors { get; } = new();
    public List<Matrix2D> Transforms { get; } = new();
    public List<(float x, float y)> Positions { get; } = new();
    public List<RectF> Bounds { get; } = new();
    public List<byte[]> Actions { get; } = new();
    public List<TextureAtlas> Atlases { get; } = new();
    public List<FontDef> Fonts { get; } = new();
    public Dictionary<int, CharacterDef> Characters { get; } = new();
    public List<SpriteDef> Sprites { get; } = new();
    public int ShapeCount { get; private set; }
    public int RootId { get; private set; } = -1;
    public float FrameRate { get; private set; } = 60;
    public float Width { get; private set; } = 1920;
    public float Height { get; private set; } = 1080;

    public SpriteDef? Root => Characters.TryGetValue(RootId, out var c) ? c as SpriteDef : Sprites.LastOrDefault();

    public string Sym(int id) => id >= 0 && id < Symbols.Count ? Symbols[id] : "";

    public static LmbFile Load(string path)
    {
        var f = new LmbFile { Path = path };
        f.Parse(File.ReadAllBytes(path));
        return f;
    }

    private void Parse(byte[] data)
    {
        if (data.Length < 0x40 || data[0] != 'L' || data[1] != 'M' || data[2] != 'B')
            throw new InvalidDataException("LMB ヘッダではありません");

        var r = new BinaryReader(new MemoryStream(data));
        int o = 0x40;
        ShapeDef? shape = null;
        SpriteDef? sprite = null;
        FrameDef? frame = null;

        while (o + 8 <= data.Length)
        {
            uint tag = BitConverter.ToUInt32(data, o);
            int size = (int)BitConverter.ToUInt32(data, o + 4) * 4;
            int p = o + 8;
            if (p + size > data.Length) throw new InvalidDataException($"タグ 0x{tag:X} がファイル終端を超えています (0x{o:X})");
            r.BaseStream.Position = p;

            switch (tag)
            {
                case Tags.Symbols:
                {
                    int n = r.ReadInt32();
                    for (int i = 0; i < n; i++)
                    {
                        int len = r.ReadInt32();
                        var s = Encoding.UTF8.GetString(r.ReadBytes(len));
                        Symbols.Add(s);
                        r.BaseStream.Position += 4 - (len % 4); // NUL + 4 バイト境界
                    }
                    break;
                }
                case Tags.Colors:
                {
                    int n = r.ReadInt32();
                    for (int i = 0; i < n; i++) Colors.Add(new LmColor(r.ReadInt16(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16()));
                    break;
                }
                case Tags.Transforms:
                {
                    int n = r.ReadInt32();
                    for (int i = 0; i < n; i++)
                        Transforms.Add(new Matrix2D(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                    break;
                }
                case Tags.Positions:
                {
                    int n = r.ReadInt32();
                    for (int i = 0; i < n; i++) Positions.Add((r.ReadSingle(), r.ReadSingle()));
                    break;
                }
                case Tags.Bounds:
                {
                    int n = r.ReadInt32();
                    for (int i = 0; i < n; i++) Bounds.Add(new RectF(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
                    break;
                }
                case Tags.ActionScript:
                {
                    int n = r.ReadInt32();
                    for (int i = 0; i < n; i++)
                    {
                        int len = r.ReadInt32();
                        Actions.Add(r.ReadBytes(len));
                        r.BaseStream.Position += (4 - len % 4) % 4;
                    }
                    break;
                }
                case Tags.TextureAtlases:
                {
                    int n = r.ReadInt32();
                    for (int i = 0; i < n; i++) Atlases.Add(new TextureAtlas(r.ReadInt32(), r.ReadInt32(), r.ReadSingle(), r.ReadSingle()));
                    break;
                }
                case Tags.Fonts:
                {
                    int n = r.ReadInt32();
                    for (int i = 0; i < n; i++)
                    {
                        int id = r.ReadInt32();
                        int slotId = r.ReadInt32();
                        int nameId = r.ReadInt32();
                        r.ReadInt32(); r.ReadInt32();
                        Fonts.Add(new FontDef(id, Sym(slotId), Sym(nameId)));
                    }
                    break;
                }
                case Tags.Properties:
                {
                    r.ReadInt32(); r.ReadInt32(); r.ReadInt32();
                    r.ReadInt32(); // max character id
                    r.ReadInt32();
                    RootId = r.ReadInt32();
                    r.ReadInt32(); // max depth
                    FrameRate = r.ReadSingle();
                    Width = r.ReadSingle();
                    Height = r.ReadSingle();
                    if (FrameRate <= 0 || FrameRate > 1000) FrameRate = 60;
                    break;
                }
                case Tags.Shape:
                {
                    shape = new ShapeDef { Id = r.ReadInt32() };
                    r.ReadInt32();
                    shape.BoundsId = r.ReadInt32();
                    Characters[shape.Id] = shape;
                    ShapeCount++;
                    sprite = null; frame = null;
                    break;
                }
                case Tags.Graphic:
                {
                    var g = new GraphicDef { AtlasId = r.ReadInt32(), FillType = r.ReadUInt16() };
                    int nv = r.ReadUInt16();
                    int ni = r.ReadInt32();
                    g.Vertices = new float[nv * 4];
                    for (int i = 0; i < g.Vertices.Length; i++) g.Vertices[i] = r.ReadSingle();
                    g.Indices = new ushort[ni];
                    for (int i = 0; i < ni; i++) g.Indices[i] = r.ReadUInt16();
                    shape?.Graphics.Add(g);
                    break;
                }
                case Tags.DynamicText:
                {
                    var t = new TextDef { Id = r.ReadInt32() };
                    r.ReadInt32();
                    t.PlaceholderId = r.ReadInt32();
                    t.FontId = r.ReadInt32();
                    t.ColorId = r.ReadInt32();
                    t.BoundsId = r.ReadInt32();
                    r.ReadInt32(); r.ReadInt32();
                    // 0 = left, 1 = right, 2 = center (全 507 件で HTML の align と一致)
                    int align = r.ReadUInt16();
                    r.ReadUInt16();
                    uint w9 = r.ReadUInt32(), w10 = r.ReadUInt32();
                    t.Size = r.ReadSingle();     // HTML の size と一致
                    float w12 = r.ReadSingle(), w13 = r.ReadSingle(), w14 = r.ReadSingle();
                    t.EdgeWidth = r.ReadSingle();
                    // 以下の対応はゲーム本体 (lumen::DynamicText の生成処理) が読むオフセットから決めている
                    t.MarginLeft = Math.Max(0, w12 + w14);
                    t.MarginRight = w13;
                    t.FixedAdvance = (w9 & 0xFF) == 0 && ((w9 >> 8) & 0xFF) != 0;
                    t.HalfWidthAdvance = ((w10 >> 8) & 0xFF) == 0;
                    ParseHtml(Sym(t.PlaceholderId), t);
                    t.Align = align switch { 1 => "right", 2 => "center", _ => "left" };
                    Characters[t.Id] = t;
                    break;
                }
                case Tags.DefineSprite:
                {
                    sprite = new SpriteDef { Id = r.ReadInt32(), NameId = r.ReadInt32() };
                    sprite.Name = Sym(sprite.NameId);
                    Characters[sprite.Id] = sprite;
                    Sprites.Add(sprite);
                    shape = null; frame = null;
                    break;
                }
                case Tags.FrameLabel:
                {
                    int nameId = r.ReadInt32();
                    int start = r.ReadInt32();
                    sprite?.Labels.Add(new FrameLabel(nameId, Sym(nameId), start));
                    break;
                }
                case Tags.ShowFrame:
                case Tags.Keyframe:
                {
                    frame = new FrameDef { Id = r.ReadInt32() };
                    if (sprite != null)
                    {
                        if (tag == Tags.ShowFrame) sprite.Frames.Add(frame);
                        else sprite.Keyframes[frame.Id] = frame;
                    }
                    break;
                }
                case Tags.PlaceObject:
                {
                    var c = new PlaceObjectCmd
                    {
                        CharacterId = r.ReadInt32(),
                        PlacementId = r.ReadInt32(),
                    };
                    r.ReadInt32();
                    c.NameId = r.ReadInt32();
                    c.Mode = r.ReadUInt16();
                    c.Blend = r.ReadUInt16();
                    c.Depth = r.ReadUInt16();
                    c.ClipDepth = r.ReadUInt16();  // 0 以外ならマスク (Flash の clipDepth)
                    r.ReadUInt32();                // ratio (配置されたフレーム番号)
                    int pos = r.ReadUInt16();
                    int flags = r.ReadUInt16();
                    c.PositionId = pos == 0xFFFF ? -1 : pos;
                    c.UsePositionTable = (flags & 0x8000) != 0;
                    c.ColorMultId = r.ReadInt32();
                    c.ColorAddId = r.ReadInt32();
                    frame?.Commands.Add(c);
                    break;
                }
                case Tags.RemoveObject:
                {
                    r.ReadInt32();
                    frame?.Commands.Add(new RemoveObjectCmd { Depth = r.ReadUInt16() });
                    break;
                }
                case Tags.DoAction:
                {
                    frame?.Commands.Add(new DoActionCmd { ActionId = r.ReadInt32() });
                    break;
                }
                case Tags.End:
                    o = data.Length;
                    continue;
            }
            o = p + size;
        }

        foreach (var t in Characters.Values.OfType<TextDef>())
        {
            // DynamicText のフォント番号はフォント表の id (全 503 件で HTML の face と表の書体名が一致)
            var font = Fonts.FirstOrDefault(x => x.Id == t.FontId);
            if (font == null) continue;
            t.FontSlot = font.Slot;
            t.FontName ??= font.Name;
        }
    }

    // プレースホルダは "<p align=..><font face=.. size=.. color=..>text</font></p>" 形式の HTML
    private static void ParseHtml(string html, TextDef t)
    {
        var f = System.Text.RegularExpressions.Regex.Match(html, "face=\"([^\"]+)\"");
        if (f.Success) t.FontName = f.Groups[1].Value;
        var text = System.Text.RegularExpressions.Regex.Replace(html, "<br\\s*/?>|</p>\\s*<p[^>]*>", "\n");
        text = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]*>", "");
        t.Text = System.Net.WebUtility.HtmlDecode(text).Trim('\n');
    }
}

