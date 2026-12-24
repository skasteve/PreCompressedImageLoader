using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace PreCompressedImageLoader
{
    public static class CompressedTexture
    {
        /// <summary>Detects the format from the magic number.</summary>
        public static CompressedFileFormat Detect(byte[] data)
        {
            if (AstcFile.HasMagic(data))
            {
                return CompressedFileFormat.Astc;
            }

            if (DdsFile.HasMagic(data))
            {
                return CompressedFileFormat.Dds;
            }

            return CompressedFileFormat.Unknown;
        }

        /// <summary>Checks that the data is a complete ASTC or DDS file this package can load.</summary>
        public static bool IsValid(byte[] data)
        {
            switch (Detect(data))
            {
                case CompressedFileFormat.Astc: return AstcFile.IsValid(data);
                case CompressedFileFormat.Dds: return DdsFile.IsValid(data);
                default: return false;
            }
        }

        /// <summary>Creates a texture from ASTC or DDS data. The caller must destroy it.</summary>
        public static Texture2D Create(byte[] data, TextureLoadOptions options = null)
        {
            switch (Detect(data))
            {
                case CompressedFileFormat.Astc: return AstcFile.CreateTexture(data, options);
                case CompressedFileFormat.Dds: return DdsFile.CreateTexture(data, options);
                default: throw new CompressedTextureException("Data is neither an ASTC nor a DDS file.");
            }
        }

        /// <summary>Loads an ASTC or DDS file. Await from the main thread; the caller must destroy it.</summary>
        public static async Task<Texture2D> LoadFileAsync(
            string path,
            TextureLoadOptions options = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentException("Path is empty.", nameof(path));
            }

            options = (options ?? TextureLoadOptions.Default).CloneWithDefaultName(Path.GetFileName(path));
            return await CompressedFileReader.LoadAsync(path, options, cancellationToken);
        }
    }
}
