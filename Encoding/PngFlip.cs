using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace PreCompressedImageLoader.Encoding
{
    /// <summary>Lossless vertical flip. Adam7-interlaced PNGs aren't supported.</summary>
    internal static class PngFlip
    {
        private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        /// <summary>Writes a vertically flipped copy of a PNG file.</summary>
        public static void FlipFile(string sourcePath, string destinationPath)
        {
            byte[] flipped = Flip(File.ReadAllBytes(sourcePath));
            File.WriteAllBytes(destinationPath, flipped);
        }

        /// <summary>Returns a vertically flipped copy of PNG file data.</summary>
        public static byte[] Flip(byte[] png)
        {
            if (png == null || png.Length < Signature.Length || !StartsWithSignature(png))
            {
                throw new InvalidDataException("Not a PNG file.");
            }

            var chunks = ReadChunks(png);
            var image = ReadImageInfo(png, chunks.Header);

            byte[] raw = Inflate(chunks.CompressedData.ToArray());
            long expected = (long)image.Height * (image.Stride + 1);
            if (raw.Length < expected)
            {
                throw new InvalidDataException($"PNG pixel data is {raw.Length} bytes, expected {expected}.");
            }

            Unfilter(raw, image);
            byte[] flipped = ReverseRows(raw, image);
            return WritePng(png, chunks, Deflate(flipped));
        }

        private static ChunkSet ReadChunks(byte[] png)
        {
            var chunks = new ChunkSet();
            bool hasHeader = false;
            bool hasSeenData = false;

            int offset = Signature.Length;
            while (offset + 12 <= png.Length)
            {
                int length = ReadInt32BigEndian(png, offset);
                if (length < 0 || offset + 12L + length > png.Length)
                {
                    throw new InvalidDataException("PNG chunk runs past the end of the file.");
                }

                string type = System.Text.Encoding.ASCII.GetString(png, offset + 4, 4);
                var chunk = new Chunk(type, offset + 8, length);
                offset += 12 + length;

                if (type == "IHDR")
                {
                    chunks.Header = chunk;
                    chunks.Before.Add(chunk);
                    hasHeader = true;
                }
                else if (type == "IDAT")
                {
                    chunks.CompressedData.Write(png, chunk.Offset, chunk.Length);
                    hasSeenData = true;
                }
                else
                {
                    (hasSeenData ? chunks.After : chunks.Before).Add(chunk);
                }

                if (type == "IEND")
                {
                    break;
                }
            }

            if (!hasHeader || !hasSeenData)
            {
                throw new InvalidDataException("PNG has no IHDR or IDAT chunk.");
            }

            return chunks;
        }

        private static ImageInfo ReadImageInfo(byte[] png, Chunk header)
        {
            if (header.Length < 13)
            {
                throw new InvalidDataException("PNG IHDR chunk is too short.");
            }

            int width = ReadInt32BigEndian(png, header.Offset);
            int bitDepth = png[header.Offset + 8];
            int colorType = png[header.Offset + 9];
            int interlace = png[header.Offset + 12];

            if (interlace != 0)
            {
                throw new NotSupportedException(
                    "Interlaced (Adam7) PNGs can't be flipped. Save the image without interlacing.");
            }

            long bitsPerPixel = (long)GetChannelCount(colorType) * bitDepth;
            return new ImageInfo
            {
                Height = ReadInt32BigEndian(png, header.Offset + 4),
                Stride = checked((int)((width * bitsPerPixel + 7) / 8)),
                BytesPerPixel = (int)Math.Max(1, (bitsPerPixel + 7) / 8),
            };
        }

        /// <summary>Each row is written with filter type 0 (None).</summary>
        private static byte[] ReverseRows(byte[] raw, ImageInfo image)
        {
            int rowSize = image.Stride + 1;
            var flipped = new byte[(long)image.Height * rowSize];
            for (int y = 0; y < image.Height; y++)
            {
                int source = (image.Height - 1 - y) * rowSize;
                int target = y * rowSize;
                flipped[target] = 0;
                Buffer.BlockCopy(raw, source + 1, flipped, target + 1, image.Stride);
            }

            return flipped;
        }

        private static byte[] WritePng(byte[] png, ChunkSet chunks, byte[] pixelData)
        {
            var output = new MemoryStream(png.Length + png.Length / 4);
            output.Write(Signature, 0, Signature.Length);
            foreach (var chunk in chunks.Before)
            {
                WriteChunk(output, chunk.Type, new ArraySegment<byte>(png, chunk.Offset, chunk.Length));
            }

            WriteChunk(output, "IDAT", new ArraySegment<byte>(pixelData));

            foreach (var chunk in chunks.After)
            {
                WriteChunk(output, chunk.Type, new ArraySegment<byte>(png, chunk.Offset, chunk.Length));
            }

            return output.ToArray();
        }

        private static int GetChannelCount(int colorType)
        {
            switch (colorType)
            {
                case 0: return 1; // grayscale
                case 2: return 3; // RGB
                case 3: return 1; // palette index
                case 4: return 2; // grayscale + alpha
                case 6: return 4; // RGBA
                default: throw new InvalidDataException($"Unknown PNG color type {colorType}.");
            }
        }

        /// <summary>Undoes PNG row filters in place. Each row is a filter-type byte, then the pixel bytes.</summary>
        private static void Unfilter(byte[] data, ImageInfo image)
        {
            int stride = image.Stride;
            int bytesPerPixel = image.BytesPerPixel;
            for (int y = 0; y < image.Height; y++)
            {
                int row = y * (stride + 1);
                int previous = row - (stride + 1);
                int filter = data[row];
                int start = row + 1;

                for (int i = 0; i < stride; i++)
                {
                    int left = i >= bytesPerPixel ? data[start + i - bytesPerPixel] : 0;
                    int up = y > 0 ? data[previous + 1 + i] : 0;
                    int upLeft = y > 0 && i >= bytesPerPixel ? data[previous + 1 + i - bytesPerPixel] : 0;

                    int predictor = filter switch
                    {
                        0 => 0,
                        1 => left,
                        2 => up,
                        3 => (left + up) >> 1,
                        4 => Paeth(left, up, upLeft),
                        _ => throw new InvalidDataException($"Unknown PNG filter type {filter} in row {y}."),
                    };

                    data[start + i] = (byte)(data[start + i] + predictor);
                }

                data[row] = 0;
            }
        }

        private static int Paeth(int a, int b, int c)
        {
            int p = a + b - c;
            int pa = Math.Abs(p - a);
            int pb = Math.Abs(p - b);
            int pc = Math.Abs(p - c);
            if (pa <= pb && pa <= pc)
            {
                return a;
            }

            return pb <= pc ? b : c;
        }

        /// <summary>Skips the 2-byte zlib header; the Adler-32 trailer is ignored.</summary>
        private static byte[] Inflate(byte[] zlib)
        {
            if (zlib.Length < 2 || (zlib[0] & 0x0F) != 8)
            {
                throw new InvalidDataException("PNG pixel data is not a zlib/deflate stream.");
            }

            using var input = new MemoryStream(zlib, 2, zlib.Length - 2);
            using var inflater = new DeflateStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            inflater.CopyTo(output);
            return output.ToArray();
        }

        private static byte[] Deflate(byte[] raw)
        {
            using var output = new MemoryStream();
            output.WriteByte(0x78);
            output.WriteByte(0x9C);

            using (var deflater = new DeflateStream(output, CompressionLevel.Fastest, leaveOpen: true))
            {
                deflater.Write(raw, 0, raw.Length);
            }

            uint adler = Adler32(raw);
            output.WriteByte((byte)(adler >> 24));
            output.WriteByte((byte)(adler >> 16));
            output.WriteByte((byte)(adler >> 8));
            output.WriteByte((byte)adler);
            return output.ToArray();
        }

        private static uint Adler32(byte[] data)
        {
            const uint Mod = 65521;
            uint a = 1;
            uint b = 0;
            int index = 0;
            while (index < data.Length)
            {
                // 5552 is the largest block that can't overflow before the modulo.
                int end = Math.Min(index + 5552, data.Length);
                for (; index < end; index++)
                {
                    a += data[index];
                    b += a;
                }

                a %= Mod;
                b %= Mod;
            }

            return (b << 16) | a;
        }

        private static void WriteChunk(Stream output, string type, ArraySegment<byte> data)
        {
            var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
            WriteInt32BigEndian(output, data.Count);
            output.Write(typeBytes, 0, 4);
            output.Write(data.Array, data.Offset, data.Count);

            uint crc = Crc32.Update(0xFFFFFFFF, new ArraySegment<byte>(typeBytes));
            crc = Crc32.Update(crc, data) ^ 0xFFFFFFFF;
            WriteInt32BigEndian(output, (int)crc);
        }

        private static bool StartsWithSignature(byte[] data)
        {
            for (int i = 0; i < Signature.Length; i++)
            {
                if (data[i] != Signature[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static int ReadInt32BigEndian(byte[] data, int offset)
        {
            return (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
        }

        private static void WriteInt32BigEndian(Stream output, int value)
        {
            output.WriteByte((byte)(value >> 24));
            output.WriteByte((byte)(value >> 16));
            output.WriteByte((byte)(value >> 8));
            output.WriteByte((byte)value);
        }

        private static class Crc32
        {
            private static readonly uint[] Table = CreateTable();

            /// <summary>Adds bytes to a running CRC-32.</summary>
            public static uint Update(uint crc, ArraySegment<byte> data)
            {
                for (int i = data.Offset; i < data.Offset + data.Count; i++)
                {
                    crc = Table[(crc ^ data.Array[i]) & 0xFF] ^ (crc >> 8);
                }

                return crc;
            }

            private static uint[] CreateTable()
            {
                var table = new uint[256];
                for (uint index = 0; index < 256; index++)
                {
                    uint value = index;
                    for (int bit = 0; bit < 8; bit++)
                    {
                        value = (value & 1) != 0 ? 0xEDB88320 ^ (value >> 1) : value >> 1;
                    }

                    table[index] = value;
                }

                return table;
            }
        }

        private readonly struct Chunk
        {
            public string Type { get; }
            public int Offset { get; }
            public int Length { get; }

            public Chunk(string type, int offset, int length)
            {
                Type = type;
                Offset = offset;
                Length = length;
            }
        }

        private sealed class ChunkSet
        {
            public Chunk Header { get; set; }
            public List<Chunk> Before { get; } = new List<Chunk>();
            public List<Chunk> After { get; } = new List<Chunk>();
            public MemoryStream CompressedData { get; } = new MemoryStream();
        }

        private struct ImageInfo
        {
            public int Height { get; set; }
            public int Stride { get; set; }
            public int BytesPerPixel { get; set; }
        }
    }
}
