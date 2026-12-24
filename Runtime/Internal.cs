using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Collections;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PreCompressedImageLoader
{
    internal static class ByteUtility
    {
        /// <summary>Reads a little-endian uint.</summary>
        public static uint ReadUInt32(byte[] data, int offset)
        {
            return (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24));
        }

        /// <summary>Reads a little-endian int.</summary>
        public static int ReadInt32(byte[] data, int offset) => (int)ReadUInt32(data, offset);

        /// <summary>Reads a little-endian 24-bit unsigned value.</summary>
        public static int ReadUInt24(byte[] data, int offset)
        {
            return data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);
        }

        /// <summary>Reads four bytes as ASCII characters.</summary>
        public static string ReadFourCC(byte[] data, int offset)
        {
            var chars = new char[4];
            for (int i = 0; i < 4; i++)
            {
                chars[i] = (char)data[offset + i];
            }

            return new string(chars);
        }
    }

    internal static class ObjectUtility
    {
        /// <summary>Also works in edit mode.</summary>
        public static void Destroy(Object obj)
        {
            if (obj == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(obj);
            }
            else
            {
                Object.DestroyImmediate(obj);
            }
        }
    }

    /// <summary>Where the block data sits in a file and the texture it fills.</summary>
    internal struct TextureLayout
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public TextureFormat Format { get; set; }
        public int MipCount { get; set; }
        public int DataOffset { get; set; }
        public int DataSize { get; set; }
    }

    internal static class TextureFactory
    {
        private static readonly HashSet<TextureFormat> WarnedFormats = new HashSet<TextureFormat>();

        /// <summary>Creates an empty texture and checks its size matches the layout.</summary>
        public static Texture2D Create(TextureLayout layout, TextureLoadOptions options)
        {
            if (!SystemInfo.SupportsTextureFormat(layout.Format) && WarnedFormats.Add(layout.Format))
            {
                string message = $"{layout.Format} is not supported by this GPU ({SystemInfo.graphicsDeviceType}). "
                    + "Textures in this format may not render.";
                CompressedTextureLog.Logger?.LogWarning(CompressedTextureLog.Tag, message);
            }

            int width = layout.Width;
            int height = layout.Height;
            var texture = new Texture2D(width, height, layout.Format, layout.MipCount, options.IsLinear)
            {
                wrapMode = options.WrapMode,
                filterMode = options.FilterMode,
            };

            if (!string.IsNullOrEmpty(options.Name))
            {
                texture.name = options.Name;
            }

            int expected = texture.GetRawTextureData<byte>().Length;
            if (expected != layout.DataSize)
            {
                ObjectUtility.Destroy(texture);
                throw new CompressedTextureException(
                    $"Unity expects {expected} bytes for a {width}x{height} {layout.Format} texture "
                    + $"with {layout.MipCount} mips, but the file holds {layout.DataSize}.");
            }

            return texture;
        }

        public static Texture2D CreateFromBytes(byte[] data, TextureLayout layout, TextureLoadOptions options)
        {
            var texture = Create(layout, options);
            try
            {
                var destination = texture.GetRawTextureData<byte>();
                NativeArray<byte>.Copy(data, layout.DataOffset, destination, 0, layout.DataSize);
                texture.Apply(false, options.MakeNoLongerReadable);
                return texture;
            }
            catch
            {
                ObjectUtility.Destroy(texture);
                throw;
            }
        }
    }

    internal static class TaskUtility
    {
        /// <summary>Stops waiting when the token is cancelled; the task itself keeps running.</summary>
        public static async Task<T> WaitOrCancelAsync<T>(Task<T> task, CancellationToken cancellationToken)
        {
            if (!cancellationToken.CanBeCanceled || task.IsCompleted)
            {
                return await task;
            }

            var cancellationSignal = new TaskCompletionSource<bool>();
            using (cancellationToken.Register(() => cancellationSignal.TrySetResult(true)))
            {
                if (await Task.WhenAny(task, cancellationSignal.Task) != task)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
            }

            return await task;
        }

        /// <summary>Observes the exception so it is not reported as unobserved when nobody is waiting.</summary>
        public static void ObserveExceptions(Task task)
        {
            var options = TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously;
            task.ContinueWith(faulted => _ = faulted.Exception, options);
        }
    }
}
