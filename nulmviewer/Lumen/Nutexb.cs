namespace nulmviewer.Lumen;

/// <summary>
/// nutexb テクスチャ。末尾 0x70 バイトがフッタ ("46XT" ... " XET")、
/// その直前にレイヤ毎のミップサイズ表 (0x40 バイト x レイヤ数) が付く。データは先頭から線形配置。
/// </summary>
public sealed class Nutexb
{
    public int Width { get; private set; }
    public int Height { get; private set; }
    public int Depth { get; private set; }
    public int Format { get; private set; }
    public int MipCount { get; private set; }
    public int LayerCount { get; private set; }
    public string Name { get; private set; } = "";

    /// <summary>レイヤ毎の BGRA8 ピクセル (mip0)。</summary>
    public List<byte[]> Layers { get; } = new();

    public static Nutexb Load(string path)
    {
        var data = File.ReadAllBytes(path);
        if (data.Length < 0x70) throw new InvalidDataException("nutexb が短すぎます");
        int f = data.Length - 0x70;
        var t = new Nutexb
        {
            Name = System.Text.Encoding.ASCII.GetString(data, f + 4, 0x40).TrimEnd('\0'),
            Width = BitConverter.ToInt32(data, f + 0x44),
            Height = BitConverter.ToInt32(data, f + 0x48),
            Depth = BitConverter.ToInt32(data, f + 0x4C),
            Format = data[f + 0x50],
            MipCount = BitConverter.ToInt32(data, f + 0x58),
            LayerCount = Math.Max(1, BitConverter.ToInt32(data, f + 0x60)),
        };
        int dataSize = BitConverter.ToInt32(data, f + 0x64);
        int layerSize = dataSize / t.LayerCount;

        // ミップサイズ表: レイヤ毎に 16 個の u32
        int mipTable = f - 0x40 * t.LayerCount;
        for (int l = 0; l < t.LayerCount; l++)
        {
            int mip0 = mipTable >= 0 ? BitConverter.ToInt32(data, mipTable + l * 0x40) : 0;
            int offset = l * layerSize;
            if (offset >= data.Length) break;
            int size = mip0 > 0 ? mip0 : layerSize;
            var span = data.AsSpan(offset, Math.Min(size, data.Length - offset));
            t.Layers.Add(DecodeLayer(span, t.Width, t.Height, t.Format));
        }
        return t;
    }

    private static byte[] DecodeLayer(ReadOnlySpan<byte> src, int w, int h, int format)
    {
        switch (format)
        {
            case 0xE0: // BC7 UNORM
            case 0xE5: // BC7 SRGB
                return Bc7.Decode(src, w, h);
            case 0x40: // R8G8B8A8 UNORM
            case 0x45:
            {
                var o = new byte[w * h * 4];
                for (int i = 0; i + 3 < o.Length && i + 3 < src.Length; i += 4)
                {
                    o[i] = src[i + 2]; o[i + 1] = src[i + 1]; o[i + 2] = src[i]; o[i + 3] = src[i + 3];
                }
                return o;
            }
            case 0x50: // B8G8R8A8 UNORM
            case 0x55:
                return src[..Math.Min(src.Length, w * h * 4)].ToArray();
            default:
                throw new NotSupportedException($"未対応の nutexb フォーマット 0x{format:X2}");
        }
    }
}
