using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PreCompressedImageLoader.Encoding
{
    public enum AstcBlockSize
    {
        Block4x4,
        Block5x5,
        Block6x6,
        Block8x8,
        Block10x10,
        Block12x12,
    }

    public enum AstcQuality
    {
        Fastest,
        Fast,
        Medium,
        Thorough,
        VeryThorough,
        Exhaustive,
    }

    public sealed class AstcEncodeOptions
    {
        public AstcBlockSize BlockSize { get; set; } = AstcBlockSize.Block6x6;
        public AstcQuality Quality { get; set; } = AstcQuality.Medium;

        /// <summary>ASTC can't be flipped on load, so leave this on.</summary>
        public bool FlipVertically { get; set; } = true;

        public bool IsLinear { get; set; }

        public string ExtraArguments { get; set; }
    }

    public sealed class AstcDecodeOptions
    {
        /// <summary>Keep on for files encoded with -yflip, so the image comes out upright.</summary>
        public bool FlipVertically { get; set; } = true;

        public bool IsLinear { get; set; }
    }

    /// <summary>Wraps Arm astcenc, which must be installed separately.</summary>
    public sealed class AstcEncoder
    {
        public string ExecutablePath { get; }

        public AstcEncoder(string executablePath)
        {
            if (string.IsNullOrEmpty(executablePath))
            {
                throw new ArgumentException("Executable path is empty.", nameof(executablePath));
            }

            ExecutablePath = Path.GetFullPath(executablePath);
        }

        /// <summary>Finds astcenc, checks that it runs, and creates an encoder for it.</summary>
        public static async Task<AstcEncoder> CreateAsync(
            string configuredPath = null,
            CancellationToken cancellationToken = default)
        {
            string path = await EncoderTools.RequireAsync(EncoderTool.Astcenc, configuredPath, cancellationToken);
            return new AstcEncoder(path);
        }

        /// <summary>Encodes an image (PNG, JPEG, TGA, ...) to a .astc file.</summary>
        public Task EncodeAsync(
            string sourcePath,
            string destinationPath,
            AstcEncodeOptions options = null,
            CancellationToken cancellationToken = default)
        {
            options ??= new AstcEncodeOptions();

            var argumentBuilder = new StringBuilder();
            argumentBuilder.Append(options.IsLinear ? "-cl" : "-cs");
            argumentBuilder.Append(' ').Append(ToolProcess.Quote(Path.GetFullPath(sourcePath)));
            argumentBuilder.Append(' ').Append(ToolProcess.Quote(Path.GetFullPath(destinationPath)));
            argumentBuilder.Append(' ').Append(GetBlockSizeArgument(options.BlockSize));
            argumentBuilder.Append(' ').Append(GetQualityArgument(options.Quality));
            if (options.FlipVertically)
            {
                argumentBuilder.Append(" -yflip");
            }

            if (!string.IsNullOrWhiteSpace(options.ExtraArguments))
            {
                argumentBuilder.Append(' ').Append(options.ExtraArguments);
            }

            return RunAsync(sourcePath, destinationPath, argumentBuilder.ToString(), cancellationToken);
        }

        /// <summary>Decodes a .astc file to an image. The format comes from the destination extension.</summary>
        public Task DecodeAsync(
            string astcPath,
            string destinationPath,
            AstcDecodeOptions options = null,
            CancellationToken cancellationToken = default)
        {
            options ??= new AstcDecodeOptions();

            var argumentBuilder = new StringBuilder();
            argumentBuilder.Append(options.IsLinear ? "-dl" : "-ds");
            argumentBuilder.Append(' ').Append(ToolProcess.Quote(Path.GetFullPath(astcPath)));
            argumentBuilder.Append(' ').Append(ToolProcess.Quote(Path.GetFullPath(destinationPath)));
            if (options.FlipVertically)
            {
                argumentBuilder.Append(" -yflip");
            }

            return RunAsync(astcPath, destinationPath, argumentBuilder.ToString(), cancellationToken);
        }

        private async Task RunAsync(
            string sourcePath,
            string destinationPath,
            string arguments,
            CancellationToken cancellationToken)
        {
            if (!File.Exists(ExecutablePath))
            {
                throw new EncoderToolException(EncoderTool.Astcenc, $"astcenc not found at {ExecutablePath}.");
            }

            if (!File.Exists(sourcePath))
            {
                throw new FileNotFoundException("Source image not found.", sourcePath);
            }

            ToolProcess.EnsureDirectoryFor(destinationPath);

            var result = await ToolProcess.RunAsync(ExecutablePath, arguments, cancellationToken);
            if (result.ExitCode != 0)
            {
                string message = $"astcenc exited with code {result.ExitCode} ({arguments}):\n{result.Output.Trim()}";
                throw new EncoderToolException(EncoderTool.Astcenc, message, result.ExitCode);
            }
        }

        private static string GetBlockSizeArgument(AstcBlockSize blockSize)
        {
            switch (blockSize)
            {
                case AstcBlockSize.Block4x4: return "4x4";
                case AstcBlockSize.Block5x5: return "5x5";
                case AstcBlockSize.Block6x6: return "6x6";
                case AstcBlockSize.Block8x8: return "8x8";
                case AstcBlockSize.Block10x10: return "10x10";
                case AstcBlockSize.Block12x12: return "12x12";
                default: throw new ArgumentOutOfRangeException(nameof(blockSize), blockSize, null);
            }
        }

        private static string GetQualityArgument(AstcQuality quality)
        {
            switch (quality)
            {
                case AstcQuality.Fastest: return "-fastest";
                case AstcQuality.Fast: return "-fast";
                case AstcQuality.Medium: return "-medium";
                case AstcQuality.Thorough: return "-thorough";
                case AstcQuality.VeryThorough: return "-verythorough";
                case AstcQuality.Exhaustive: return "-exhaustive";
                default: throw new ArgumentOutOfRangeException(nameof(quality), quality, null);
            }
        }
    }
}
