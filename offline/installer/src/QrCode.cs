// QR-Code fuer die Download-Adresse; unveraendert aus acp-reborn (MIT) uebernommen.
using System;
using System.Collections.Generic;
using System.Text;

namespace WarriorsOfflinePatcher
{
    /// <summary>
    /// Minimal QR code encoder (byte mode, error correction level M, versions 1-10), following
    /// Project Nayuki's reference implementation. Enough for a URL on screen.
    /// </summary>
    sealed class QrCode
    {
        public readonly int Size;
        readonly bool[,] _modules; // [y, x], true = dark
        readonly bool[,] _function;

        public bool this[int x, int y] => _modules[y, x];

        // level M, index = version
        static readonly int[] EccPerBlock = { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
        static readonly int[] NumBlocks = { -1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };

        public static QrCode Encode(string text)
        {
            byte[] data = Encoding.UTF8.GetBytes(text);
            for (int ver = 1; ver <= 10; ver++)
            {
                int capacityBits = DataCodewords(ver) * 8;
                int needed = 4 + 8 + data.Length * 8; // mode, count (8 bits up to version 9), data
                if (ver >= 10)
                    needed += 8;
                if (needed <= capacityBits)
                    return new QrCode(ver, data);
            }
            throw new ArgumentException("text too long for a QR code");
        }

        static int RawDataModules(int ver)
        {
            int result = (16 * ver + 128) * ver + 64;
            if (ver >= 2)
            {
                int numAlign = ver / 7 + 2;
                result -= (25 * numAlign - 10) * numAlign - 55;
                if (ver >= 7)
                    result -= 36;
            }
            return result;
        }

        static int DataCodewords(int ver) => RawDataModules(ver) / 8 - EccPerBlock[ver] * NumBlocks[ver];

        QrCode(int ver, byte[] data)
        {
            Size = ver * 4 + 17;
            _modules = new bool[Size, Size];
            _function = new bool[Size, Size];

            // data bits
            var bits = new List<bool>();
            void Append(int value, int len)
            {
                for (int i = len - 1; i >= 0; i--)
                    bits.Add(((value >> i) & 1) != 0);
            }
            Append(4, 4); // byte mode
            Append(data.Length, ver < 10 ? 8 : 16);
            foreach (byte b in data)
                Append(b, 8);
            int capacity = DataCodewords(ver) * 8;
            Append(0, Math.Min(4, capacity - bits.Count));
            Append(0, (8 - bits.Count % 8) % 8);
            for (int pad = 0xEC; bits.Count < capacity; pad ^= 0xEC ^ 0x11)
                Append(pad, 8);
            var codewords = new byte[bits.Count / 8];
            for (int i = 0; i < bits.Count; i++)
                if (bits[i])
                    codewords[i >> 3] |= (byte)(1 << (7 - (i & 7)));

            DrawFunctionPatterns(ver);
            DrawCodewords(AddEccAndInterleave(ver, codewords));

            // choose the mask with the lowest penalty
            int best = 0, bestPenalty = int.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                ApplyMask(m);
                DrawFormatBits(m);
                int p = Penalty();
                if (p < bestPenalty)
                {
                    best = m;
                    bestPenalty = p;
                }
                ApplyMask(m); // undo (XOR)
            }
            ApplyMask(best);
            DrawFormatBits(best);
        }

        void Set(int x, int y, bool dark)
        {
            _modules[y, x] = dark;
            _function[y, x] = true;
        }

        void DrawFunctionPatterns(int ver)
        {
            for (int i = 0; i < Size; i++)
            {
                Set(6, i, i % 2 == 0);
                Set(i, 6, i % 2 == 0);
            }
            DrawFinder(3, 3);
            DrawFinder(Size - 4, 3);
            DrawFinder(3, Size - 4);

            int[] align = AlignmentPositions(ver);
            for (int i = 0; i < align.Length; i++)
                for (int j = 0; j < align.Length; j++)
                    if (!((i == 0 && j == 0) || (i == 0 && j == align.Length - 1) || (i == align.Length - 1 && j == 0)))
                        for (int dy = -2; dy <= 2; dy++)
                            for (int dx = -2; dx <= 2; dx++)
                                Set(align[i] + dx, align[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);

            DrawFormatBits(0); // reserve the area; redrawn with the real mask later
            if (ver >= 7)
            {
                int rem = ver;
                for (int i = 0; i < 12; i++)
                    rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                int vbits = (ver << 12) | rem;
                for (int i = 0; i < 18; i++)
                {
                    bool bit = ((vbits >> i) & 1) != 0;
                    int a = Size - 11 + i % 3, b = i / 3;
                    Set(a, b, bit);
                    Set(b, a, bit);
                }
            }
        }

        void DrawFinder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || x >= Size || y < 0 || y >= Size)
                        continue;
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    Set(x, y, dist != 2 && dist != 4);
                }
        }

        int[] AlignmentPositions(int ver)
        {
            if (ver == 1)
                return new int[0];
            int num = ver / 7 + 2;
            int step = (ver * 4 + num * 2 + 1) / (num * 2 - 2) * 2;
            var result = new int[num];
            result[0] = 6;
            for (int i = num - 1, pos = Size - 7; i >= 1; i--, pos -= step)
                result[i] = pos;
            return result;
        }

        void DrawFormatBits(int mask)
        {
            int data = (0 << 3) | mask; // level M = 0b00
            int rem = data;
            for (int i = 0; i < 10; i++)
                rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = ((data << 10) | rem) ^ 0x5412;
            bool Bit(int i) => ((bits >> i) & 1) != 0;

            for (int i = 0; i <= 5; i++)
                Set(8, i, Bit(i));
            Set(8, 7, Bit(6));
            Set(8, 8, Bit(7));
            Set(7, 8, Bit(8));
            for (int i = 9; i < 15; i++)
                Set(14 - i, 8, Bit(i));
            for (int i = 0; i < 8; i++)
                Set(Size - 1 - i, 8, Bit(i));
            for (int i = 8; i < 15; i++)
                Set(8, Size - 15 + i, Bit(i));
            Set(8, Size - 8, true); // dark module
        }

        static byte[] AddEccAndInterleave(int ver, byte[] data)
        {
            int numBlocks = NumBlocks[ver], eccLen = EccPerBlock[ver];
            int rawCodewords = RawDataModules(ver) / 8;
            int numShort = numBlocks - rawCodewords % numBlocks;
            int shortLen = rawCodewords / numBlocks;
            byte[] divisor = RsDivisor(eccLen);

            var blocks = new List<byte[]>();
            for (int i = 0, k = 0; i < numBlocks; i++)
            {
                int datLen = shortLen - eccLen + (i < numShort ? 0 : 1);
                var dat = new byte[datLen];
                Array.Copy(data, k, dat, 0, datLen);
                k += datLen;
                byte[] ecc = RsRemainder(dat, divisor);
                var block = new byte[shortLen + 1];
                Array.Copy(dat, block, datLen);
                Array.Copy(ecc, 0, block, block.Length - eccLen, eccLen);
                blocks.Add(block);
            }
            var result = new List<byte>();
            for (int i = 0; i < blocks[0].Length; i++)
                for (int j = 0; j < blocks.Count; j++)
                    if (i != shortLen - eccLen || j >= numShort) // skip the short blocks' padding
                        result.Add(blocks[j][i]);
            return result.ToArray();
        }

        static byte Multiply(int x, int y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--)
            {
                z = (z << 1) ^ ((z >> 7) * 0x11D);
                z ^= ((y >> i) & 1) * x;
            }
            return (byte)z;
        }

        static byte[] RsDivisor(int degree)
        {
            var result = new byte[degree];
            result[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    result[j] = Multiply(result[j], root);
                    if (j + 1 < degree)
                        result[j] ^= result[j + 1];
                }
                root = Multiply(root, 2);
            }
            return result;
        }

        static byte[] RsRemainder(byte[] data, byte[] divisor)
        {
            var result = new byte[divisor.Length];
            foreach (byte b in data)
            {
                int factor = b ^ result[0];
                Array.Copy(result, 1, result, 0, result.Length - 1);
                result[result.Length - 1] = 0;
                for (int i = 0; i < result.Length; i++)
                    result[i] ^= Multiply(divisor[i], factor);
            }
            return result;
        }

        void DrawCodewords(byte[] data)
        {
            int i = 0;
            for (int right = Size - 1; right >= 1; right -= 2)
            {
                if (right == 6)
                    right = 5;
                for (int vert = 0; vert < Size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? Size - 1 - vert : vert;
                        if (!_function[y, x] && i < data.Length * 8)
                        {
                            _modules[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                            i++;
                        }
                    }
            }
        }

        void ApplyMask(int mask)
        {
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    bool invert;
                    switch (mask)
                    {
                        case 0: invert = (x + y) % 2 == 0; break;
                        case 1: invert = y % 2 == 0; break;
                        case 2: invert = x % 3 == 0; break;
                        case 3: invert = (x + y) % 3 == 0; break;
                        case 4: invert = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: invert = x * y % 2 + x * y % 3 == 0; break;
                        case 6: invert = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: invert = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (invert && !_function[y, x])
                        _modules[y, x] = !_modules[y, x];
                }
        }

        /// <summary>Simplified penalty: runs, 2x2 blocks, finder-like patterns, dark balance.</summary>
        int Penalty()
        {
            int penalty = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int a = 0; a < Size; a++)
                {
                    int run = 0;
                    bool last = false;
                    int pattern = 0;
                    for (int b = 0; b < Size; b++)
                    {
                        bool m = pass == 0 ? _modules[a, b] : _modules[b, a];
                        if (b > 0 && m == last)
                        {
                            run++;
                            if (run == 5)
                                penalty += 3;
                            else if (run > 5)
                                penalty++;
                        }
                        else
                            run = 1;
                        last = m;
                        pattern = ((pattern << 1) | (m ? 1 : 0)) & 0x7FF;
                        if (b >= 10 && (pattern == 0x5D0 || pattern == 0x05D)) // 10111010000 / 00001011101
                            penalty += 40;
                    }
                }
            int dark = 0;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    if (_modules[y, x])
                        dark++;
                    if (x < Size - 1 && y < Size - 1)
                    {
                        bool c = _modules[y, x];
                        if (c == _modules[y, x + 1] && c == _modules[y + 1, x] && c == _modules[y + 1, x + 1])
                            penalty += 3;
                    }
                }
            int total = Size * Size;
            int k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
            return penalty + Math.Max(0, k) * 10;
        }
    }
}
