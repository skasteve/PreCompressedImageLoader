using System.Threading;
using System.Threading.Tasks;
using PreCompressedImageLoader.Encoding;
using UnityEditor;

namespace PreCompressedImageLoader.Editor
{
    /// <summary>Stored in EditorPrefs because install paths differ per machine. Empty means search.</summary>
    public static class EncoderToolSettings
    {
        private const string AstcencKey = "PreCompressedImageLoader.AstcencPath";
        private const string NvcompressKey = "PreCompressedImageLoader.NvcompressPath";

        public static string AstcencPath
        {
            get => EditorPrefs.GetString(AstcencKey, string.Empty);
            set => EditorPrefs.SetString(AstcencKey, value ?? string.Empty);
        }

        public static string NvcompressPath
        {
            get => EditorPrefs.GetString(NvcompressKey, string.Empty);
            set => EditorPrefs.SetString(NvcompressKey, value ?? string.Empty);
        }

        /// <summary>Returns the saved path for a tool, or an empty string.</summary>
        public static string GetConfiguredPath(EncoderTool tool)
        {
            return tool == EncoderTool.Astcenc ? AstcencPath : NvcompressPath;
        }

        /// <summary>Saves the path for a tool. Empty means search.</summary>
        public static void SetConfiguredPath(EncoderTool tool, string path)
        {
            if (tool == EncoderTool.Astcenc)
            {
                AstcencPath = path;
            }
            else
            {
                NvcompressPath = path;
            }
        }

        /// <summary>Checks a tool using the saved path.</summary>
        public static Task<EncoderToolStatus> CheckAsync(
            EncoderTool tool,
            CancellationToken cancellationToken = default)
        {
            return EncoderTools.CheckAsync(tool, ToNullIfEmpty(GetConfiguredPath(tool)), cancellationToken);
        }

        /// <summary>Creates an astcenc wrapper from the saved path. Errors point to the setup window.</summary>
        public static Task<AstcEncoder> CreateAstcEncoderAsync(CancellationToken cancellationToken = default)
        {
            return AddSetupHintAsync(AstcEncoder.CreateAsync(ToNullIfEmpty(AstcencPath), cancellationToken));
        }

        /// <summary>Creates an nvcompress wrapper from the saved path. Errors point to the setup window.</summary>
        public static Task<DdsEncoder> CreateDdsEncoderAsync(CancellationToken cancellationToken = default)
        {
            return AddSetupHintAsync(DdsEncoder.CreateAsync(ToNullIfEmpty(NvcompressPath), cancellationToken));
        }

        private static async Task<T> AddSetupHintAsync<T>(Task<T> task)
        {
            try
            {
                return await task;
            }
            catch (EncoderToolException ex)
            {
                string message = $"{ex.Message}\nOpen {EncoderSetupWindow.MenuPath} to check the installs.";
                throw new EncoderToolException(ex.Tool, message, ex.ExitCode);
            }
        }

        private static string ToNullIfEmpty(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
    }
}
