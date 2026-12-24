using System;
using UnityEngine;

namespace PreCompressedImageLoader
{
    /// <summary>Container formats this package can read.</summary>
    public enum CompressedFileFormat
    {
        Unknown,
        Astc,
        Dds,
    }

    public class CompressedTextureException : Exception
    {
        public CompressedTextureException(string message) : base(message) { }
        public CompressedTextureException(string message, Exception inner) : base(message, inner) { }
    }

    public class CompressedTextureDownloadException : Exception
    {
        public string Url { get; }
        public long ResponseCode { get; }

        public CompressedTextureDownloadException(string url, long responseCode, string error)
            : base($"Download failed ({responseCode}) for {url}: {error}")
        {
            Url = url;
            ResponseCode = responseCode;
        }
    }

    /// <summary>Data is never flipped on load: files must store the bottom row first.</summary>
    public sealed class TextureLoadOptions
    {
        public static TextureLoadOptions Default => new TextureLoadOptions();

        /// <summary>Linear (non-sRGB) sampling, for data such as normal maps.</summary>
        public bool IsLinear { get; set; }

        /// <summary>Frees the CPU copy after upload. Turn off to read pixels back.</summary>
        public bool MakeNoLongerReadable { get; set; } = true;

        /// <summary>DDS only; .astc files hold one level.</summary>
        public bool LoadMipmaps { get; set; } = true;

        public TextureWrapMode WrapMode { get; set; } = TextureWrapMode.Clamp;
        public FilterMode FilterMode { get; set; } = FilterMode.Bilinear;

        public string Name { get; set; }

        internal TextureLoadOptions CloneWithDefaultName(string name)
        {
            var copy = (TextureLoadOptions)MemberwiseClone();
            if (string.IsNullOrEmpty(copy.Name))
            {
                copy.Name = name;
            }

            return copy;
        }
    }

    /// <summary>Set <see cref="Logger"/> to null to silence the package.</summary>
    public static class CompressedTextureLog
    {
        public const string Tag = "PreCompressedImageLoader";
        public static ILogger Logger { get; set; } = Debug.unityLogger;
    }
}
