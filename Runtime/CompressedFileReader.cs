using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.IO.LowLevel.Unsafe;
using UnityEngine;

namespace PreCompressedImageLoader
{
    /// <summary>
    /// Loads a file without a managed copy of it: only the header is read into a byte[], and the block data
    /// is read by AsyncReadManager straight into the texture's own buffer.
    /// </summary>
    internal static class CompressedFileReader
    {
        private const int MaxHeaderSize = DdsFile.HeaderSize + DdsFile.Dx10HeaderSize;

        public static async Task<Texture2D> LoadAsync(
            string path,
            TextureLoadOptions options,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            path = Path.GetFullPath(path);
            var layout = ReadLayout(path, options);
            var texture = TextureFactory.Create(layout, options);
            try
            {
                await ReadAsync(path, layout.DataOffset, texture.GetRawTextureData<byte>(), cancellationToken);
                texture.Apply(false, options.MakeNoLongerReadable);
                return texture;
            }
            catch
            {
                ObjectUtility.Destroy(texture);
                throw;
            }
        }

        private static TextureLayout ReadLayout(string path, TextureLoadOptions options)
        {
            byte[] header;
            long length;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1))
            {
                length = stream.Length;
                header = new byte[(int)Math.Min(MaxHeaderSize, length)];
                int read = 0;
                while (read < header.Length)
                {
                    int bytesRead = stream.Read(header, read, header.Length - read);
                    if (bytesRead == 0)
                    {
                        break;
                    }

                    read += bytesRead;
                }
            }

            string error;
            if (AstcFile.HasMagic(header))
            {
                if (AstcFile.TryReadHeader(header, length, out var astc, out error))
                {
                    return AstcFile.GetLayout(astc);
                }
            }
            else if (DdsFile.HasMagic(header))
            {
                if (DdsFile.TryReadHeader(header, length, out var dds, out error))
                {
                    return DdsFile.GetLayout(dds, options);
                }
            }
            else
            {
                error = "Data is neither an ASTC nor a DDS file.";
            }

            throw new CompressedTextureException($"{Path.GetFileName(path)}: {error}");
        }

        private static async Task ReadAsync(
            string path,
            long offset,
            NativeArray<byte> destination,
            CancellationToken cancellationToken)
        {
            var commands = new NativeArray<ReadCommand>(1, Allocator.Persistent);
            ReadHandle handle;
            unsafe
            {
                commands[0] = new ReadCommand
                {
                    Offset = offset,
                    Size = destination.Length,
                    Buffer = NativeArrayUnsafeUtility.GetUnsafePtr(destination),
                };
                handle = AsyncReadManager.Read(path, (ReadCommand*)commands.GetUnsafePtr(), 1);
            }

            try
            {
                // The read writes into the texture's memory, so wait for it to stop even when cancelled.
                bool isCancelRequested = false;
                while (handle.Status == ReadStatus.InProgress)
                {
                    if (!isCancelRequested && cancellationToken.IsCancellationRequested)
                    {
                        handle.Cancel();
                        isCancelRequested = true;
                    }

                    await Task.Yield();
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (handle.Status != ReadStatus.Complete)
                {
                    throw new IOException($"Reading {path} failed ({handle.Status}).");
                }
            }
            finally
            {
                handle.Dispose();
                commands.Dispose();
            }
        }
    }
}
