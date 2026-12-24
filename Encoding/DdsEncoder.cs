using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PreCompressedImageLoader.Encoding
{
    public enum DdsFormat
    {
        /// <summary>No alpha, 4 bpp.</summary>
        Bc1,

        /// <summary>1-bit alpha, 4 bpp.</summary>
        Bc1Alpha,

        /// <summary>Full alpha, 8 bpp.</summary>
        Bc3,

        /// <summary>One channel.</summary>
        Bc4,

        /// <summary>Two channels, e.g. normal maps.</summary>
        Bc5,

        /// <summary>Best quality RGBA, 8 bpp.</summary>
        Bc7,
    }

    public enum DdsQuality
    {
        Fast,
        Normal,
        Production,
        Highest,
    }

    public sealed class DdsEncodeOptions
    {
        public DdsFormat Format { get; set; } = DdsFormat.Bc3;
        public DdsQuality Quality { get; set; } = DdsQuality.Normal;

        /// <summary>Losslessly flips the source first so the file loads upright. Needs a non-interlaced PNG.</summary>
        public bool FlipVertically { get; set; } = true;

        public bool GenerateMipmaps { get; set; } = true;

        public bool HasAlpha { get; set; } = true;

        public bool IsNormalMap { get; set; }

        public bool UseCuda { get; set; } = true;

        public string ExtraArguments { get; set; }
    }

    /// <summary>Wraps nvcompress (NVIDIA Texture Tools 3), which must be installed separately.</summary>
    public sealed class DdsEncoder
    {
        public string ExecutablePath { get; }

        public DdsEncoder(string executablePath)
        {
            if (string.IsNullOrEmpty(executablePath))
            {
                throw new ArgumentException("Executable path is empty.", nameof(executablePath));
            }

            ExecutablePath = Path.GetFullPath(executablePath);
        }

        /// <summary>Finds nvcompress, checks that it runs, and creates an encoder for it.</summary>
        public static async Task<DdsEncoder> CreateAsync(
            string configuredPath = null,
            CancellationToken cancellationToken = default)
        {
            string path = await EncoderTools.RequireAsync(EncoderTool.Nvcompress, configuredPath, cancellationToken);
            return new DdsEncoder(path);
        }

        /// <summary>Encodes an image to a .dds file. With FlipVertically on, the source must be a PNG.</summary>
        public async Task EncodeAsync(
            string sourcePath,
            string destinationPath,
            DdsEncodeOptions options = null,
            CancellationToken cancellationToken = default)
        {
            options ??= new DdsEncodeOptions();

            if (!File.Exists(ExecutablePath))
            {
                throw new EncoderToolException(EncoderTool.Nvcompress, $"nvcompress not found at {ExecutablePath}.");
            }

            if (!File.Exists(sourcePath))
            {
                throw new FileNotFoundException("Source image not found.", sourcePath);
            }

            string destination = Path.GetFullPath(destinationPath);
            ToolProcess.EnsureDirectoryFor(destination);

            string input = Path.GetFullPath(sourcePath);
            string flippedSource = options.FlipVertically ? CreateFlippedSource(input) : null;
            try
            {
                await RunNvcompressAsync(flippedSource ?? input, destination, options, cancellationToken);
            }
            finally
            {
                if (flippedSource != null)
                {
                    TryDeleteFile(flippedSource);
                }
            }
        }

        private static string CreateFlippedSource(string sourcePath)
        {
            if (!string.Equals(Path.GetExtension(sourcePath), ".png", StringComparison.OrdinalIgnoreCase))
            {
                string message = $"Flipping needs a PNG source, got \"{Path.GetFileName(sourcePath)}\". "
                    + "Convert it to PNG, or set "
                    + $"{nameof(DdsEncodeOptions.FlipVertically)} to false if it's already flipped.";
                throw new ArgumentException(message, nameof(sourcePath));
            }

            string flippedSource = Path.Combine(Path.GetTempPath(), $"dds-flip-{Guid.NewGuid():N}.png");
            PngFlip.FlipFile(sourcePath, flippedSource);
            return flippedSource;
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // A leftover temp file is harmless.
            }
        }

        private async Task RunNvcompressAsync(
            string input,
            string destination,
            DdsEncodeOptions options,
            CancellationToken cancellationToken)
        {
            var argumentBuilder = new StringBuilder("-silent");
            argumentBuilder.Append(' ').Append(GetFormatArgument(options.Format));

            if (options.IsNormalMap)
            {
                argumentBuilder.Append(" -normal");
            }
            else if (HasAlphaChannel(options.Format))
            {
                argumentBuilder.Append(options.HasAlpha ? " -alpha" : " -noalpha");
            }

            string quality = GetQualityArgument(options.Quality);
            if (quality != null)
            {
                argumentBuilder.Append(' ').Append(quality);
            }

            if (!options.GenerateMipmaps)
            {
                argumentBuilder.Append(" -nomips");
            }

            if (!options.UseCuda)
            {
                argumentBuilder.Append(" -nocuda");
            }

            if (!string.IsNullOrWhiteSpace(options.ExtraArguments))
            {
                argumentBuilder.Append(' ').Append(options.ExtraArguments);
            }

            argumentBuilder.Append(' ').Append(ToolProcess.Quote(input));
            argumentBuilder.Append(' ').Append(ToolProcess.Quote(destination));

            // So a silent failure can't leave a stale file looking like success.
            if (File.Exists(destination))
            {
                File.Delete(destination);
            }

            string arguments = argumentBuilder.ToString();
            var result = await ToolProcess.RunAsync(ExecutablePath, arguments, cancellationToken);

            if (result.ExitCode != 0 || !File.Exists(destination))
            {
                string reason = result.ExitCode != 0 ? $"exited with code {result.ExitCode}" : "wrote no output file";
                throw new EncoderToolException(EncoderTool.Nvcompress,
                    $"nvcompress {reason} ({arguments}):\n{result.Output.Trim()}", result.ExitCode);
            }
        }

        private static bool HasAlphaChannel(DdsFormat format)
        {
            return format == DdsFormat.Bc1Alpha || format == DdsFormat.Bc3 || format == DdsFormat.Bc7;
        }

        private static string GetFormatArgument(DdsFormat format)
        {
            switch (format)
            {
                case DdsFormat.Bc1: return "-bc1";
                case DdsFormat.Bc1Alpha: return "-bc1a";
                case DdsFormat.Bc3: return "-bc3";
                case DdsFormat.Bc4: return "-bc4";
                case DdsFormat.Bc5: return "-bc5";
                case DdsFormat.Bc7: return "-bc7";
                default: throw new ArgumentOutOfRangeException(nameof(format), format, null);
            }
        }

        private static string GetQualityArgument(DdsQuality quality)
        {
            switch (quality)
            {
                case DdsQuality.Fast: return "-fast";
                case DdsQuality.Normal: return null;
                case DdsQuality.Production: return "-production";
                case DdsQuality.Highest: return "-highest";
                default: throw new ArgumentOutOfRangeException(nameof(quality), quality, null);
            }
        }
    }
}
