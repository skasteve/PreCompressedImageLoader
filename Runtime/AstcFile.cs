using UnityEngine;

namespace PreCompressedImageLoader
{
    public struct AstcHeader
    {
        public int BlockWidth { get; internal set; }
        public int BlockHeight { get; internal set; }
        public int Width { get; internal set; }
        public int Height { get; internal set; }
        public TextureFormat Format { get; internal set; }

        public int BlocksX => (Width + BlockWidth - 1) / BlockWidth;
        public int BlocksY => (Height + BlockHeight - 1) / BlockHeight;
        public int DataSize => BlocksX * BlocksY * AstcFile.BlockBytes;
    }

    public static class AstcFile
    {
        public const int HeaderSize = 16;
        public const int BlockBytes = 16;
        public const uint Magic = 0x5CA1AB13;

        /// <summary>Checks for the ASTC magic number only.</summary>
        public static bool HasMagic(byte[] data)
        {
            return data != null && data.Length >= 4 && ByteUtility.ReadUInt32(data, 0) == Magic;
        }

        /// <summary>Checks that the data is a complete, supported .astc file.</summary>
        public static bool IsValid(byte[] data)
        {
            return TryReadHeader(data, data?.Length ?? 0, out _, out _);
        }

        /// <summary>Reads the header of a complete .astc file.</summary>
        public static bool TryReadHeader(byte[] data, out AstcHeader header)
        {
            return TryReadHeader(data, data?.Length ?? 0, out header, out _);
        }

        /// <summary>Reads the header of a complete .astc file, or throws a CompressedTextureException.</summary>
        public static AstcHeader ReadHeader(byte[] data)
        {
            if (!TryReadHeader(data, data?.Length ?? 0, out var header, out var error))
            {
                throw new CompressedTextureException(error);
            }

            return header;
        }

        /// <summary>Maps a block size to Unity's ASTC format. Only square blocks are supported.</summary>
        public static bool TryGetTextureFormat(int blockWidth, int blockHeight, out TextureFormat format)
        {
            format = default;
            if (blockWidth != blockHeight)
            {
                return false;
            }

            switch (blockWidth)
            {
                case 4:
                    format = TextureFormat.ASTC_4x4;
                    return true;
                case 5:
                    format = TextureFormat.ASTC_5x5;
                    return true;
                case 6:
                    format = TextureFormat.ASTC_6x6;
                    return true;
                case 8:
                    format = TextureFormat.ASTC_8x8;
                    return true;
                case 10:
                    format = TextureFormat.ASTC_10x10;
                    return true;
                case 12:
                    format = TextureFormat.ASTC_12x12;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Creates a texture from a .astc file. The caller must destroy it.</summary>
        public static Texture2D CreateTexture(byte[] data, TextureLoadOptions options = null)
        {
            var layout = GetLayout(ReadHeader(data));
            return TextureFactory.CreateFromBytes(data, layout, options ?? TextureLoadOptions.Default);
        }

        internal static TextureLayout GetLayout(AstcHeader header)
        {
            return new TextureLayout
            {
                Width = header.Width,
                Height = header.Height,
                Format = header.Format,
                MipCount = 1,
                DataOffset = HeaderSize,
                DataSize = header.DataSize,
            };
        }

        /// <summary><paramref name="data"/> needs only the header; <paramref name="length"/> is the file's.</summary>
        internal static bool TryReadHeader(byte[] data, long length, out AstcHeader header, out string error)
        {
            header = default;
            error = GetPrefixError(data);
            if (error != null)
            {
                return false;
            }

            var parsed = new AstcHeader
            {
                BlockWidth = data[4],
                BlockHeight = data[5],
                Width = ByteUtility.ReadUInt24(data, 7),
                Height = ByteUtility.ReadUInt24(data, 10),
            };

            error = GetShapeError(data, parsed);
            if (error != null)
            {
                return false;
            }

            TryGetTextureFormat(parsed.BlockWidth, parsed.BlockHeight, out var format);
            parsed.Format = format;

            long required = (long)HeaderSize + parsed.DataSize;
            if (length < required)
            {
                error = $"ASTC data is truncated: {length} bytes, expected {required} for "
                    + $"{parsed.Width}x{parsed.Height} {parsed.BlockWidth}x{parsed.BlockHeight}.";
                return false;
            }

            header = parsed;
            return true;
        }

        private static string GetPrefixError(byte[] data)
        {
            if (data == null)
            {
                return "ASTC data is null.";
            }

            if (data.Length < HeaderSize)
            {
                return $"ASTC data is {data.Length} bytes; the header alone is {HeaderSize}.";
            }

            if (!HasMagic(data))
            {
                return "Data does not start with the ASTC magic number (13 AB A1 5C).";
            }

            return null;
        }

        private static string GetShapeError(byte[] data, AstcHeader header)
        {
            int blockDepth = data[6];
            int depth = ByteUtility.ReadUInt24(data, 13);

            if (header.Width == 0 || header.Height == 0)
            {
                return $"ASTC header has an empty size ({header.Width}x{header.Height}).";
            }

            if (blockDepth != 1 || depth != 1)
            {
                return $"3D ASTC textures are not supported (block depth {blockDepth}, depth {depth}).";
            }

            if (!TryGetTextureFormat(header.BlockWidth, header.BlockHeight, out _))
            {
                return $"Unsupported ASTC block size {header.BlockWidth}x{header.BlockHeight}. "
                    + "Unity supports 4x4, 5x5, 6x6, 8x8, 10x10 and 12x12.";
            }

            return null;
        }
    }
}
