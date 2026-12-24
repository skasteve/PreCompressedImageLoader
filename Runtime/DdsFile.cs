using System;
using UnityEngine;

namespace PreCompressedImageLoader
{
    public struct DdsHeader
    {
        public int Width { get; internal set; }
        public int Height { get; internal set; }
        public int MipCount { get; internal set; }
        public TextureFormat Format { get; internal set; }
        public int BlockSize { get; internal set; }
        public int DataOffset { get; internal set; }
        public string FourCC { get; internal set; }

        /// <summary>0 when there is no DX10 header.</summary>
        public int DxgiFormat { get; internal set; }

        /// <summary>Width of a mip level, at least 1.</summary>
        public int GetLevelWidth(int level) => Math.Max(1, Width >> level);

        /// <summary>Height of a mip level, at least 1.</summary>
        public int GetLevelHeight(int level) => Math.Max(1, Height >> level);

        /// <summary>Size of one mip level in bytes.</summary>
        public int GetLevelSize(int level)
        {
            int blocksX = Math.Max(1, (GetLevelWidth(level) + 3) / 4);
            int blocksY = Math.Max(1, (GetLevelHeight(level) + 3) / 4);
            return blocksX * blocksY * BlockSize;
        }

        /// <summary>Size of the first <paramref name="mipCount"/> levels in bytes.</summary>
        public int GetDataSize(int mipCount)
        {
            int size = 0;
            for (int level = 0; level < mipCount; level++)
            {
                size += GetLevelSize(level);
            }

            return size;
        }
    }

    /// <summary>Block data is copied as-is, so files must store the bottom row first.</summary>
    public static class DdsFile
    {
        public const int HeaderSize = 128;
        public const int Dx10HeaderSize = 20;

        /// <summary>"DDS "</summary>
        public const uint Magic = 0x20534444;

        // Flag values from the DDS spec: DDSD_MIPMAPCOUNT, DDPF_FOURCC, DDSCAPS2_CUBEMAP, DDSCAPS2_VOLUME.
        private const uint MipMapCountFlag = 0x20000;
        private const uint FourCCFlag = 0x4;
        private const uint CubeMapFlag = 0x200;
        private const uint VolumeFlag = 0x200000;

        /// <summary>Checks for the DDS magic number only.</summary>
        public static bool HasMagic(byte[] data)
        {
            return data != null && data.Length >= 4 && ByteUtility.ReadUInt32(data, 0) == Magic;
        }

        /// <summary>Checks that the data is a complete, supported .dds file.</summary>
        public static bool IsValid(byte[] data)
        {
            return TryReadHeader(data, data?.Length ?? 0, out _, out _);
        }

        /// <summary>Reads the header of a complete .dds file.</summary>
        public static bool TryReadHeader(byte[] data, out DdsHeader header)
        {
            return TryReadHeader(data, data?.Length ?? 0, out header, out _);
        }

        /// <summary>Reads the header of a complete .dds file, or throws a CompressedTextureException.</summary>
        public static DdsHeader ReadHeader(byte[] data)
        {
            if (!TryReadHeader(data, data?.Length ?? 0, out var header, out var error))
            {
                throw new CompressedTextureException(error);
            }

            return header;
        }

        /// <summary>Creates a texture from a .dds file. The caller must destroy it.</summary>
        public static Texture2D CreateTexture(byte[] data, TextureLoadOptions options = null)
        {
            options ??= TextureLoadOptions.Default;
            return TextureFactory.CreateFromBytes(data, GetLayout(ReadHeader(data), options), options);
        }

        internal static TextureLayout GetLayout(DdsHeader header, TextureLoadOptions options)
        {
            int mipCount = options.LoadMipmaps ? header.MipCount : 1;
            return new TextureLayout
            {
                Width = header.Width,
                Height = header.Height,
                Format = header.Format,
                MipCount = mipCount,
                DataOffset = header.DataOffset,
                DataSize = header.GetDataSize(mipCount),
            };
        }

        /// <summary><paramref name="data"/> needs only the header; <paramref name="length"/> is the file's.</summary>
        internal static bool TryReadHeader(byte[] data, long length, out DdsHeader header, out string error)
        {
            header = default;
            error = GetPrefixError(data) ?? GetSurfaceError(data);
            if (error != null)
            {
                return false;
            }

            var parsed = new DdsHeader
            {
                Height = ByteUtility.ReadInt32(data, 12),
                Width = ByteUtility.ReadInt32(data, 16),
            };

            if (!TryReadPixelFormat(data, ref parsed, out error))
            {
                return false;
            }

            parsed.MipCount = ReadMipCount(data, parsed.Width, parsed.Height);

            long required = (long)parsed.DataOffset + parsed.GetDataSize(parsed.MipCount);
            if (length < required)
            {
                error = $"DDS data is truncated: {length} bytes, expected {required} for "
                    + $"{parsed.Width}x{parsed.Height} {parsed.Format} with {parsed.MipCount} mips.";
                return false;
            }

            header = parsed;
            return true;
        }

        private static string GetPrefixError(byte[] data)
        {
            if (data == null)
            {
                return "DDS data is null.";
            }

            if (data.Length < HeaderSize)
            {
                return $"DDS data is {data.Length} bytes; the header alone is {HeaderSize}.";
            }

            if (!HasMagic(data))
            {
                return "Data does not start with the DDS magic \"DDS \".";
            }

            uint headerSize = ByteUtility.ReadUInt32(data, 4);
            if (headerSize != 124)
            {
                return $"DDS header size is {headerSize}, expected 124.";
            }

            return null;
        }

        private static string GetSurfaceError(byte[] data)
        {
            int height = ByteUtility.ReadInt32(data, 12);
            int width = ByteUtility.ReadInt32(data, 16);
            uint pixelFormatFlags = ByteUtility.ReadUInt32(data, 80);
            uint caps2 = ByteUtility.ReadUInt32(data, 112);

            if (width <= 0 || height <= 0)
            {
                return $"DDS header has an invalid size ({width}x{height}).";
            }

            if ((caps2 & (CubeMapFlag | VolumeFlag)) != 0)
            {
                return "Cube map and volume DDS files are not supported.";
            }

            if ((pixelFormatFlags & FourCCFlag) == 0)
            {
                return "Uncompressed DDS files are not supported.";
            }

            return null;
        }

        private static bool TryReadPixelFormat(byte[] data, ref DdsHeader header, out string error)
        {
            error = null;
            header.FourCC = ByteUtility.ReadFourCC(data, 84);
            header.DataOffset = HeaderSize;

            switch (header.FourCC)
            {
                case "DXT1":
                    header.Format = TextureFormat.DXT1;
                    break;
                case "DXT5":
                    header.Format = TextureFormat.DXT5;
                    break;
                case "ATI1":
                case "BC4U":
                    header.Format = TextureFormat.BC4;
                    break;
                case "ATI2":
                case "BC5U":
                    header.Format = TextureFormat.BC5;
                    break;
                case "DX10":
                    if (!TryReadDx10Format(data, ref header, out error))
                    {
                        return false;
                    }

                    break;
                case "DXT2":
                case "DXT3":
                case "DXT4":
                    error = $"{header.FourCC} has no Unity TextureFormat. Re-encode as DXT5/BC3.";
                    return false;
                default:
                    error = $"Unsupported DDS FourCC \"{header.FourCC}\".";
                    return false;
            }

            header.BlockSize = GetBlockSize(header.Format);
            return true;
        }

        private static bool TryReadDx10Format(byte[] data, ref DdsHeader header, out string error)
        {
            if (data.Length < HeaderSize + Dx10HeaderSize)
            {
                error = "DDS file declares a DX10 header but is too short to hold one.";
                return false;
            }

            int arraySize = ByteUtility.ReadInt32(data, 140);
            if (arraySize > 1)
            {
                error = $"DDS texture arrays are not supported (array size {arraySize}).";
                return false;
            }

            header.DxgiFormat = ByteUtility.ReadInt32(data, 128);
            header.DataOffset = HeaderSize + Dx10HeaderSize;
            if (!TryMapDxgiFormat(header.DxgiFormat, out var format))
            {
                error = $"Unsupported DXGI format {header.DxgiFormat} in DDS DX10 header.";
                return false;
            }

            header.Format = format;
            error = null;
            return true;
        }

        /// <summary>Capped at a full chain, as some tools write larger counts.</summary>
        private static int ReadMipCount(byte[] data, int width, int height)
        {
            uint flags = ByteUtility.ReadUInt32(data, 8);
            int fileMipCount = ByteUtility.ReadInt32(data, 28);
            int mipCount = (flags & MipMapCountFlag) != 0 && fileMipCount > 0 ? fileMipCount : 1;
            int fullChain = 1 + (int)Math.Floor(Math.Log(Math.Max(width, height), 2));
            return Math.Min(mipCount, fullChain);
        }

        private static int GetBlockSize(TextureFormat format)
        {
            return format == TextureFormat.DXT1 || format == TextureFormat.BC4 ? 8 : 16;
        }

        private static bool TryMapDxgiFormat(int dxgiFormat, out TextureFormat format)
        {
            switch (dxgiFormat)
            {
                case 70: // BC1_TYPELESS
                case 71: // BC1_UNORM
                case 72: // BC1_UNORM_SRGB
                    format = TextureFormat.DXT1;
                    return true;
                case 76: // BC3_TYPELESS
                case 77: // BC3_UNORM
                case 78: // BC3_UNORM_SRGB
                    format = TextureFormat.DXT5;
                    return true;
                case 79: // BC4_TYPELESS
                case 80: // BC4_UNORM
                    format = TextureFormat.BC4;
                    return true;
                case 82: // BC5_TYPELESS
                case 83: // BC5_UNORM
                    format = TextureFormat.BC5;
                    return true;
                case 94: // BC6H_TYPELESS
                case 95: // BC6H_UF16
                    format = TextureFormat.BC6H;
                    return true;
                case 97: // BC7_TYPELESS
                case 98: // BC7_UNORM
                case 99: // BC7_UNORM_SRGB
                    format = TextureFormat.BC7;
                    return true;
                default:
                    format = default;
                    return false;
            }
        }
    }
}
