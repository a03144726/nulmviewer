namespace nulmviewer.Lumen;

/// <summary>BC7 (BPTC) ブロックデコーダ。出力は BGRA8。</summary>
public static class Bc7
{
    private static readonly int[] W2 = { 0, 21, 43, 64 };
    private static readonly int[] W3 = { 0, 9, 18, 27, 37, 46, 55, 64 };
    private static readonly int[] W4 = { 0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64 };

    // mode: subsets, partitionBits, rotationBits, indexSelBits, colorBits, alphaBits, endpointPBits, sharedPBits, indexBits, index2Bits
    private static readonly int[,] Modes =
    {
        { 3, 4, 0, 0, 4, 0, 1, 0, 3, 0 },
        { 2, 6, 0, 0, 6, 0, 0, 1, 3, 0 },
        { 3, 6, 0, 0, 5, 0, 0, 0, 2, 0 },
        { 2, 6, 0, 0, 7, 0, 1, 0, 2, 0 },
        { 1, 0, 2, 1, 5, 6, 0, 0, 2, 3 },
        { 1, 0, 2, 0, 7, 8, 0, 0, 2, 2 },
        { 1, 0, 0, 0, 7, 7, 1, 0, 4, 0 },
        { 2, 6, 0, 0, 5, 5, 1, 0, 2, 0 },
    };

    // 2 分割パターン (bit i = ピクセル i のサブセット)
    private static readonly ushort[] P2 =
    {
        0xCCCC, 0x8888, 0xEEEE, 0xECC8, 0xC880, 0xFEEC, 0xFEC8, 0xEC80,
        0xC800, 0xFFEC, 0xFE80, 0xE800, 0xFFE8, 0xFF00, 0xFFF0, 0xF000,
        0xF710, 0x008E, 0x7100, 0x08CE, 0x008C, 0x7310, 0x3100, 0x8CCE,
        0x088C, 0x3110, 0x6666, 0x366C, 0x17E8, 0x0FF0, 0x718E, 0x399C,
        0xAAAA, 0xF0F0, 0x5A5A, 0x33CC, 0x3C3C, 0x55AA, 0x9696, 0xA55A,
        0x73CE, 0x13C8, 0x324C, 0x3BDC, 0x6996, 0xC33C, 0x9966, 0x0660,
        0x0272, 0x04E4, 0x4E40, 0x2720, 0xC936, 0x936C, 0x39C6, 0x639C,
        0x9336, 0x9CC6, 0x817E, 0xE718, 0xCCF0, 0x0FCC, 0x7744, 0xEE22,
    };

    private static readonly string[] P3 =
    {
        "0011001102212222", "0001001122112221", "0000200122112211", "0222002200110111",
        "0000000011221122", "0011001100220022", "0022002211111111", "0011001122112211",
        "0000000011112222", "0000111111112222", "0000111122222222", "0012001200120012",
        "0112011201120112", "0122012201220122", "0011011211221222", "0011200122002220",
        "0001001101121122", "0111001120012200", "0000112211221122", "0022002200221111",
        "0111011102220222", "0001000122212221", "0000001101220122", "0000110022102210",
        "0122012200110000", "0012001211222222", "0110122112210110", "0000011012211221",
        "0022110211020022", "0110011020022222", "0011012201220011", "0000200022112221",
        "0000000211221222", "0222002200120011", "0011001200220222", "0120012001200120",
        "0000111122220000", "0120120120120120", "0120201212010120", "0011220011220011",
        "0011112222000011", "0101010122222222", "0000000021212121", "0022112200221122",
        "0022001100220011", "0220122102201221", "0101222222220101", "0000212121212121",
        "0101010101012222", "0222011102220111", "0002111200021112", "0000211221122112",
        "0222011101110222", "0002111211120002", "0110011001102222", "0000000021122112",
        "0110011022222222", "0022001100110022", "0022112211220022", "0000000000002112",
        "0002000100020001", "0222122202221222", "0101222222222222", "0111201122012220",
    };

    private static readonly byte[] Anchor2 =
    {
        15,15,15,15,15,15,15,15, 15,15,15,15,15,15,15,15,
        15, 2, 8, 2, 2, 8, 8,15,  2, 8, 2, 2, 8, 8, 2, 2,
        15,15, 6, 8, 2, 8,15,15,  2, 8, 2, 2, 2,15,15, 6,
         6, 2, 6, 8,15,15, 2, 2, 15,15,15,15,15, 2, 2,15,
    };

    private static readonly byte[] Anchor3a =
    {
         3, 3,15,15, 8, 3,15,15,  8, 8, 6, 6, 6, 5, 3, 3,
         3, 3, 8,15, 3, 3, 6,10,  5, 8, 8, 6, 8, 5,15,15,
         8,15, 3, 5, 6,10, 8,15, 15, 3,15, 5,15,15,15,15,
         3,15, 5, 5, 5, 8, 5,10,  5,10, 8,13,15,12, 3, 3,
    };

    private static readonly byte[] Anchor3b =
    {
        15, 8, 8, 3,15,15, 3, 8, 15,15,15,15,15,15,15, 8,
        15, 8,15, 3,15, 8,15, 8,  3,15, 6,10,15,15,10, 8,
        15, 3,15,10,10, 8, 9,10,  6,15, 8,15, 3, 6, 6, 8,
        15, 3,15,15,15,15,15,15, 15,15,15,15, 3,15,15, 8,
    };

    private static readonly byte[,] Part3 = BuildPart3();

    private static byte[,] BuildPart3()
    {
        var t = new byte[64, 16];
        for (int p = 0; p < 64; p++)
            for (int i = 0; i < 16; i++) t[p, i] = (byte)(P3[p][i] - '0');
        return t;
    }

    /// <summary>テーブルの整合性チェック (アンカーが該当サブセットに含まれるか)。</summary>
    public static string? SelfCheck()
    {
        for (int p = 0; p < 64; p++)
        {
            if (((P2[p] >> Anchor2[p]) & 1) != 1) return $"P2 anchor {p}";
            if (Part3[p, Anchor3a[p]] != 1) return $"P3 anchor a {p}";
            if (Part3[p, Anchor3b[p]] != 2) return $"P3 anchor b {p}";
            if ((P2[p] & 1) != 0 || Part3[p, 0] != 0) return $"pixel0 {p}";
        }
        return null;
    }

    private ref struct Bits
    {
        private ulong lo, hi;
        private int pos;

        public Bits(ReadOnlySpan<byte> b)
        {
            lo = BitConverter.ToUInt64(b);
            hi = BitConverter.ToUInt64(b[8..]);
            pos = 0;
        }

        public int Read(int n)
        {
            if (n == 0) return 0;
            ulong v;
            if (pos >= 64) v = hi >> (pos - 64);
            else if (pos + n <= 64) v = lo >> pos;
            else v = (lo >> pos) | (hi << (64 - pos));
            pos += n;
            return (int)(v & ((1UL << n) - 1));
        }
    }

    public static void DecodeBlock(ReadOnlySpan<byte> block, Span<byte> outBgra, int outStride)
    {
        var bits = new Bits(block);
        int mode = 0;
        while (mode < 8 && bits.Read(1) == 0) mode++;
        if (mode >= 8)
        {
            for (int y = 0; y < 4; y++) outBgra.Slice(y * outStride, 16).Clear();
            return;
        }

        int ns = Modes[mode, 0], pb = Modes[mode, 1], rb = Modes[mode, 2], isb = Modes[mode, 3];
        int cb = Modes[mode, 4], ab = Modes[mode, 5], epb = Modes[mode, 6], spb = Modes[mode, 7];
        int ib = Modes[mode, 8], ib2 = Modes[mode, 9];

        int partition = bits.Read(pb);
        int rotation = bits.Read(rb);
        int indexSel = bits.Read(isb);

        Span<int> ep = stackalloc int[6 * 4]; // [endpoint][channel] 最大 3 サブセット x 2
        int ne = ns * 2;
        for (int c = 0; c < 3; c++)
            for (int e = 0; e < ne; e++) ep[e * 4 + c] = bits.Read(cb);
        for (int e = 0; e < ne; e++) ep[e * 4 + 3] = ab > 0 ? bits.Read(ab) : 255;

        int cbits = cb, abits = ab;
        if (epb != 0)
        {
            for (int e = 0; e < ne; e++)
            {
                int p = bits.Read(1);
                for (int c = 0; c < 3; c++) ep[e * 4 + c] = (ep[e * 4 + c] << 1) | p;
                if (ab > 0) ep[e * 4 + 3] = (ep[e * 4 + 3] << 1) | p;
            }
            cbits++; if (ab > 0) abits++;
        }
        else if (spb != 0)
        {
            for (int s = 0; s < ns; s++)
            {
                int p = bits.Read(1);
                for (int e = s * 2; e < s * 2 + 2; e++)
                {
                    for (int c = 0; c < 3; c++) ep[e * 4 + c] = (ep[e * 4 + c] << 1) | p;
                    if (ab > 0) ep[e * 4 + 3] = (ep[e * 4 + 3] << 1) | p;
                }
            }
            cbits++; if (ab > 0) abits++;
        }

        for (int e = 0; e < ne; e++)
        {
            for (int c = 0; c < 3; c++) ep[e * 4 + c] = Expand(ep[e * 4 + c], cbits);
            if (ab > 0) ep[e * 4 + 3] = Expand(ep[e * 4 + 3], abits);
        }

        Span<int> subset = stackalloc int[16];
        for (int i = 0; i < 16; i++)
            subset[i] = ns == 1 ? 0 : ns == 2 ? (P2[partition] >> i) & 1 : Part3[partition, i];

        Span<int> idx = stackalloc int[16];
        Span<int> idx2 = stackalloc int[16];
        for (int i = 0; i < 16; i++)
        {
            bool anchor = i == 0 || (ns == 2 && i == Anchor2[partition]) ||
                          (ns == 3 && (i == Anchor3a[partition] || i == Anchor3b[partition]));
            idx[i] = bits.Read(anchor ? ib - 1 : ib);
        }
        if (ib2 > 0)
            for (int i = 0; i < 16; i++) idx2[i] = bits.Read(i == 0 ? ib2 - 1 : ib2);

        for (int i = 0; i < 16; i++)
        {
            int s = subset[i];
            int e0 = s * 2 * 4, e1 = (s * 2 + 1) * 4;
            int r, g, b, a;
            if (ib2 == 0)
            {
                int w = Weight(ib, idx[i]);
                r = Interp(ep[e0], ep[e1], w);
                g = Interp(ep[e0 + 1], ep[e1 + 1], w);
                b = Interp(ep[e0 + 2], ep[e1 + 2], w);
                a = Interp(ep[e0 + 3], ep[e1 + 3], w);
            }
            else
            {
                int wc, wa;
                if (indexSel == 0) { wc = Weight(ib, idx[i]); wa = Weight(ib2, idx2[i]); }
                else { wc = Weight(ib2, idx2[i]); wa = Weight(ib, idx[i]); }
                r = Interp(ep[e0], ep[e1], wc);
                g = Interp(ep[e0 + 1], ep[e1 + 1], wc);
                b = Interp(ep[e0 + 2], ep[e1 + 2], wc);
                a = Interp(ep[e0 + 3], ep[e1 + 3], wa);
            }
            switch (rotation)
            {
                case 1: (a, r) = (r, a); break;
                case 2: (a, g) = (g, a); break;
                case 3: (a, b) = (b, a); break;
            }
            int o = (i >> 2) * outStride + (i & 3) * 4;
            outBgra[o] = (byte)b;
            outBgra[o + 1] = (byte)g;
            outBgra[o + 2] = (byte)r;
            outBgra[o + 3] = (byte)a;
        }
    }

    private static int Expand(int v, int n) => n >= 8 ? v : (v << (8 - n)) | (v >> (2 * n - 8));

    private static int Weight(int bitsCount, int index) => bitsCount switch
    {
        2 => W2[index],
        3 => W3[index],
        _ => W4[index],
    };

    private static int Interp(int e0, int e1, int w) => ((64 - w) * e0 + w * e1 + 32) >> 6;

    /// <summary>BC7 の画像 (幅 w, 高さ h) を BGRA8 にデコード。</summary>
    public static byte[] Decode(ReadOnlySpan<byte> src, int w, int h)
    {
        int bw = (w + 3) / 4, bh = (h + 3) / 4;
        int pw = bw * 4;
        var full = new byte[pw * bh * 4 * 4];
        var arr = src.ToArray();
        Parallel.For(0, bh, by =>
        {
            Span<byte> tmp = stackalloc byte[64];
            for (int bx = 0; bx < bw; bx++)
            {
                int off = (by * bw + bx) * 16;
                if (off + 16 > arr.Length) return;
                DecodeBlock(arr.AsSpan(off, 16), full.AsSpan((by * 4 * pw + bx * 4) * 4), pw * 4);
            }
        });
        if (pw == w && bh * 4 == h) return full;
        var res = new byte[w * h * 4];
        for (int y = 0; y < h; y++) Buffer.BlockCopy(full, y * pw * 4, res, y * w * 4, w * 4);
        return res;
    }
}
