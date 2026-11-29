using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace BetterCursors
{
    // Same byte layout as UnityEngine.Color32, so arrays can be copied across in one go.
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rgba32
    {
        public byte R, G, B, A;

        public Rgba32(byte r, byte g, byte b, byte a)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }
    }

    // PNG reading and writing in plain C#. The game's own ImageConversion.LoadImage can't be
    // called on SPT 5.0 (its engine call isn't mapped), so cursor sets are decoded here.
    // Pixels are stored bottom row first, the way Unity's GetPixels32/SetPixels32 expect.
    internal static class Png
    {
        private const int MaxSide = 4096;

        private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
        private static readonly int[] StartX = { 0, 4, 0, 2, 0, 1, 0 };
        private static readonly int[] StartY = { 0, 0, 4, 0, 2, 0, 1 };
        private static readonly int[] StepX = { 8, 8, 4, 4, 2, 2, 1 };
        private static readonly int[] StepY = { 8, 8, 8, 4, 4, 2, 2 };
        private static uint[] _crcTable;

        public static Rgba32[] Decode(byte[] file, out int width, out int height, out string error)
        {
            width = height = 0;
            error = null;
            try
            {
                return DecodeUnchecked(file, out width, out height, out error);
            }
            catch (Exception e) when (e is InvalidDataException || e is EndOfStreamException || e is IndexOutOfRangeException
                                      || e is ArgumentException || e is OverflowException)
            {
                error = "it is damaged (" + e.Message + ")";
                return null;
            }
        }

        private static Rgba32[] DecodeUnchecked(byte[] file, out int width, out int height, out string error)
        {
            width = height = 0;
            error = null;
            if (file.Length < Signature.Length + 12 || !file.AsSpan(0, Signature.Length).SequenceEqual(Signature))
            {
                error = "it isn't a PNG file";
                return null;
            }

            int depth = 0, colourType = -1, interlace = 0;
            byte[] palette = null, paletteAlpha = null, transparent = null;
            var idat = new MemoryStream();
            int pos = Signature.Length;
            bool seenHeader = false;
            while (pos + 12 <= file.Length)
            {
                int length = (int)ReadUInt32(file, pos);
                string type = System.Text.Encoding.ASCII.GetString(file, pos + 4, 4);
                int data = pos + 8;
                if (length < 0 || data + length + 4 > file.Length)
                    throw new InvalidDataException("chunk " + type + " runs past the end of the file");

                switch (type)
                {
                    case "IHDR":
                        width = (int)ReadUInt32(file, data);
                        height = (int)ReadUInt32(file, data + 4);
                        depth = file[data + 8];
                        colourType = file[data + 9];
                        interlace = file[data + 12];
                        if (file[data + 10] != 0 || file[data + 11] != 0 || interlace > 1)
                        {
                            error = "it uses a PNG compression, filter or interlace method that doesn't exist";
                            return null;
                        }

                        seenHeader = true;
                        break;
                    case "PLTE":
                        palette = file.AsSpan(data, length).ToArray();
                        break;
                    case "tRNS":
                        if (colourType == 3)
                            paletteAlpha = file.AsSpan(data, length).ToArray();
                        else
                            transparent = file.AsSpan(data, length).ToArray();
                        break;
                    case "IDAT":
                        idat.Write(file, data, length);
                        break;
                }

                pos = data + length + 4;
                if (type == "IEND")
                    break;
            }

            if (!seenHeader)
            {
                error = "it has no PNG header";
                return null;
            }

            if (width <= 0 || height <= 0 || width > MaxSide || height > MaxSide)
            {
                error = $"it is {width}x{height}, cursors can be at most {MaxSide}x{MaxSide}";
                return null;
            }

            int channels;
            bool depthOk;
            switch (colourType)
            {
                case 0:
                    channels = 1;
                    depthOk = depth == 1 || depth == 2 || depth == 4 || depth == 8 || depth == 16;
                    break;
                case 2:
                    channels = 3;
                    depthOk = depth == 8 || depth == 16;
                    break;
                case 3:
                    channels = 1;
                    depthOk = depth == 1 || depth == 2 || depth == 4 || depth == 8;
                    break;
                case 4:
                    channels = 2;
                    depthOk = depth == 8 || depth == 16;
                    break;
                case 6:
                    channels = 4;
                    depthOk = depth == 8 || depth == 16;
                    break;
                default:
                    error = "it has an unknown PNG colour type " + colourType;
                    return null;
            }

            if (!depthOk)
            {
                error = $"bit depth {depth} isn't allowed with PNG colour type {colourType}";
                return null;
            }

            if (colourType == 3 && palette == null)
            {
                error = "it is a palette PNG with no palette";
                return null;
            }

            int bitsPerPixel = channels * depth;
            int filterStep = Math.Max(1, bitsPerPixel / 8);
            int passes = interlace == 1 ? 7 : 1;

            long expected = 0;
            for (int p = 0; p < passes; p++)
            {
                PassSize(interlace, p, width, height, out int pw, out int ph);
                if (pw > 0 && ph > 0)
                    expected += (long)ph * (1 + RowBytes(pw, bitsPerPixel));
            }

            var raw = new byte[expected];
            idat.Position = 0;
            using (var zlib = new ZLibStream(idat, CompressionMode.Decompress))
                zlib.ReadExactly(raw);

            var pixels = new Rgba32[width * height];
            int offset = 0;
            for (int p = 0; p < passes; p++)
            {
                PassSize(interlace, p, width, height, out int pw, out int ph);
                if (pw == 0 || ph == 0)
                    continue;

                int rowBytes = RowBytes(pw, bitsPerPixel);
                var previous = new byte[rowBytes];
                var row = new byte[rowBytes];
                int sx = interlace == 1 ? StartX[p] : 0, sy = interlace == 1 ? StartY[p] : 0;
                int dx = interlace == 1 ? StepX[p] : 1, dy = interlace == 1 ? StepY[p] : 1;
                for (int y = 0; y < ph; y++)
                {
                    byte filter = raw[offset];
                    Buffer.BlockCopy(raw, offset + 1, row, 0, rowBytes);
                    offset += 1 + rowBytes;
                    Unfilter(filter, row, previous, filterStep);

                    int outY = height - 1 - (sy + y * dy);
                    for (int x = 0; x < pw; x++)
                        pixels[outY * width + sx + x * dx] = Pixel(row, x, colourType, depth, palette, paletteAlpha, transparent);

                    (previous, row) = (row, previous);
                }
            }

            return pixels;
        }

        private static void PassSize(int interlace, int pass, int width, int height, out int pw, out int ph)
        {
            if (interlace == 0)
            {
                pw = width;
                ph = height;
                return;
            }

            pw = (width - StartX[pass] + StepX[pass] - 1) / StepX[pass];
            ph = (height - StartY[pass] + StepY[pass] - 1) / StepY[pass];
        }

        private static int RowBytes(int pixels, int bitsPerPixel)
        {
            return (int)(((long)pixels * bitsPerPixel + 7) / 8);
        }

        private static void Unfilter(byte filter, byte[] row, byte[] previous, int step)
        {
            switch (filter)
            {
                case 0:
                    return;
                case 1:
                    for (int i = step; i < row.Length; i++)
                        row[i] += row[i - step];
                    return;
                case 2:
                    for (int i = 0; i < row.Length; i++)
                        row[i] += previous[i];
                    return;
                case 3:
                    for (int i = 0; i < row.Length; i++)
                        row[i] += (byte)(((i >= step ? row[i - step] : 0) + previous[i]) >> 1);
                    return;
                case 4:
                    for (int i = 0; i < row.Length; i++)
                    {
                        int a = i >= step ? row[i - step] : 0, b = previous[i], c = i >= step ? previous[i - step] : 0;
                        int pa = Math.Abs(b - c), pb = Math.Abs(a - c), pc = Math.Abs(a + b - 2 * c);
                        row[i] += (byte)(pa <= pb && pa <= pc ? a : pb <= pc ? b : c);
                    }

                    return;
                default:
                    throw new InvalidDataException("unknown row filter " + filter);
            }
        }

        private static Rgba32 Pixel(byte[] row, int x, int colourType, int depth, byte[] palette, byte[] paletteAlpha, byte[] transparent)
        {
            switch (colourType)
            {
                case 0:
                {
                    int v = Sample(row, x, depth);
                    byte g = ToByte(v, depth);
                    byte a = transparent != null && transparent.Length >= 2 && v == ReadUInt16(transparent, 0) ? (byte)0 : (byte)255;
                    return new Rgba32(g, g, g, a);
                }
                case 2:
                {
                    int r = Sample(row, x * 3, depth), g = Sample(row, x * 3 + 1, depth), b = Sample(row, x * 3 + 2, depth);
                    byte a = transparent != null && transparent.Length >= 6 && r == ReadUInt16(transparent, 0)
                             && g == ReadUInt16(transparent, 2) && b == ReadUInt16(transparent, 4)
                        ? (byte)0
                        : (byte)255;
                    return new Rgba32(ToByte(r, depth), ToByte(g, depth), ToByte(b, depth), a);
                }
                case 3:
                {
                    int i = Sample(row, x, depth);
                    if (i * 3 + 2 >= palette.Length)
                        return default;
                    byte a = paletteAlpha != null && i < paletteAlpha.Length ? paletteAlpha[i] : (byte)255;
                    return new Rgba32(palette[i * 3], palette[i * 3 + 1], palette[i * 3 + 2], a);
                }
                case 4:
                {
                    byte g = ToByte(Sample(row, x * 2, depth), depth);
                    return new Rgba32(g, g, g, ToByte(Sample(row, x * 2 + 1, depth), depth));
                }
                default:
                    return new Rgba32(ToByte(Sample(row, x * 4, depth), depth), ToByte(Sample(row, x * 4 + 1, depth), depth),
                        ToByte(Sample(row, x * 4 + 2, depth), depth), ToByte(Sample(row, x * 4 + 3, depth), depth));
            }
        }

        private static int Sample(byte[] row, int index, int depth)
        {
            switch (depth)
            {
                case 8:
                    return row[index];
                case 16:
                    return (row[index * 2] << 8) | row[index * 2 + 1];
                default:
                    int bit = index * depth;
                    int shift = 8 - depth - (bit & 7);
                    return (row[bit >> 3] >> shift) & ((1 << depth) - 1);
            }
        }

        private static byte ToByte(int value, int depth)
        {
            switch (depth)
            {
                case 8:
                    return (byte)value;
                case 16:
                    return (byte)((value * 255 + 32767) / 65535);
                default:
                    return (byte)(value * 255 / ((1 << depth) - 1));
            }
        }

        public static byte[] Encode(Rgba32[] pixels, int width, int height)
        {
            var raw = new byte[height * (1 + width * 4)];
            int o = 0;
            for (int y = height - 1; y >= 0; y--)
            {
                raw[o++] = 0;
                for (int x = 0; x < width; x++)
                {
                    var p = pixels[y * width + x];
                    raw[o++] = p.R;
                    raw[o++] = p.G;
                    raw[o++] = p.B;
                    raw[o++] = p.A;
                }
            }

            var compressed = new MemoryStream();
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, true))
                zlib.Write(raw);

            var header = new byte[13];
            WriteUInt32(header, 0, (uint)width);
            WriteUInt32(header, 4, (uint)height);
            header[8] = 8;
            header[9] = 6;

            var output = new MemoryStream();
            output.Write(Signature);
            WriteChunk(output, "IHDR", header);
            WriteChunk(output, "IDAT", compressed.ToArray());
            WriteChunk(output, "IEND", Array.Empty<byte>());
            return output.ToArray();
        }

        private static void WriteChunk(Stream output, string type, byte[] data)
        {
            var head = new byte[8];
            WriteUInt32(head, 0, (uint)data.Length);
            System.Text.Encoding.ASCII.GetBytes(type, 0, 4, head, 4);
            output.Write(head);
            output.Write(data);
            uint crc = Crc(Crc(0xFFFFFFFFu, head.AsSpan(4, 4)), data) ^ 0xFFFFFFFFu;
            var tail = new byte[4];
            WriteUInt32(tail, 0, crc);
            output.Write(tail);
        }

        private static uint Crc(uint crc, ReadOnlySpan<byte> data)
        {
            if (_crcTable == null)
            {
                var table = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    uint c = n;
                    for (int k = 0; k < 8; k++)
                        c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    table[n] = c;
                }

                _crcTable = table;
            }

            foreach (byte b in data)
                crc = _crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
            return crc;
        }

        private static uint ReadUInt32(byte[] b, int i)
        {
            return ((uint)b[i] << 24) | ((uint)b[i + 1] << 16) | ((uint)b[i + 2] << 8) | b[i + 3];
        }

        private static int ReadUInt16(byte[] b, int i)
        {
            return (b[i] << 8) | b[i + 1];
        }

        private static void WriteUInt32(byte[] b, int i, uint v)
        {
            b[i] = (byte)(v >> 24);
            b[i + 1] = (byte)(v >> 16);
            b[i + 2] = (byte)(v >> 8);
            b[i + 3] = (byte)v;
        }
    }
}
