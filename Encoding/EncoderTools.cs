using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PreCompressedImageLoader.Encoding
{
    public enum EncoderTool
    {
        Astcenc,
        Nvcompress,
    }

    public class EncoderToolException : Exception
    {
        public EncoderTool Tool { get; }

        /// <summary>Null if the tool didn't run.</summary>
        public int? ExitCode { get; }

        public EncoderToolException(EncoderTool tool, string message, int? exitCode = null)
            : base(message)
        {
            Tool = tool;
            ExitCode = exitCode;
        }
    }

    public sealed class EncoderToolStatus
    {
        public EncoderTool Tool { get; internal set; }

        public bool IsAvailable { get; internal set; }

        public string Path { get; internal set; }

        public string Source { get; internal set; }

        public string Version { get; internal set; }

        public string Problem { get; internal set; }

        public override string ToString()
        {
            return IsAvailable
                ? $"{Tool}: {Version} ({Path}, from {Source})"
                : $"{Tool}: not available. {Problem}";
        }
    }

    /// <summary>Search order: configured path, environment variable, PATH, default install locations.</summary>
    public static class EncoderTools
    {
        public const string AstcencPathVariable = "ASTCENC_PATH";
        public const string NvcompressPathVariable = "NVCOMPRESS_PATH";

        public const string AstcencDownloadUrl = "https://github.com/ARM-software/astc-encoder/releases";
        public const string NvcompressDownloadUrl = "https://developer.nvidia.com/gpu-accelerated-texture-compression";

        private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(15);

        /// <summary>Returns the download page for a tool.</summary>
        public static string GetDownloadUrl(EncoderTool tool)
        {
            return tool == EncoderTool.Astcenc ? AstcencDownloadUrl : NvcompressDownloadUrl;
        }

        /// <summary>Returns the executable name without extension.</summary>
        public static string GetToolName(EncoderTool tool)
        {
            return tool == EncoderTool.Astcenc ? "astcenc" : "nvcompress";
        }

        /// <summary>Returns the first executable found, or null. Use CheckAsync to run it.</summary>
        public static string Find(EncoderTool tool, string configuredPath = null)
        {
            foreach (var candidate in GetCandidates(tool, configuredPath))
            {
                return candidate.Path;
            }

            return null;
        }

        /// <summary>Finds and runs the tool. Tries each candidate, so an unusable astcenc build is skipped.</summary>
        public static async Task<EncoderToolStatus> CheckAsync(
            EncoderTool tool,
            string configuredPath = null,
            CancellationToken cancellationToken = default)
        {
            var status = new EncoderToolStatus { Tool = tool };
            if (!IsSupportedPlatform(tool))
            {
                status.Problem = "NVIDIA Texture Tools is only available for Windows and Linux.";
                return status;
            }

            string lastProblem = null;
            foreach (var candidate in GetCandidates(tool, configuredPath))
            {
                status.Path = candidate.Path;
                status.Source = candidate.Source;

                try
                {
                    status.Version = await ProbeVersionAsync(tool, candidate.Path, cancellationToken);
                    if (status.Version != null)
                    {
                        status.IsAvailable = true;
                        return status;
                    }

                    lastProblem = $"{candidate.Path} ran but didn't report a {GetToolName(tool)} version.";
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    lastProblem = $"{candidate.Path} couldn't be run: {ex.Message}";
                }
            }

            if (lastProblem == null)
            {
                status.Path = null;
                status.Source = null;
                lastProblem = GetNotFoundProblem(tool, configuredPath);
            }

            status.Problem = lastProblem;
            return status;
        }

        /// <summary>Returns the tool's path, or throws an EncoderToolException if it isn't usable.</summary>
        public static async Task<string> RequireAsync(
            EncoderTool tool,
            string configuredPath = null,
            CancellationToken cancellationToken = default)
        {
            var status = await CheckAsync(tool, configuredPath, cancellationToken);
            if (!status.IsAvailable)
            {
                throw new EncoderToolException(tool, status.Problem);
            }

            return status.Path;
        }

        private static bool IsSupportedPlatform(EncoderTool tool)
        {
            bool isWindowsOrLinux = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                || RuntimeInformation.IsOSPlatform(OSPlatform.Linux);
            return tool != EncoderTool.Nvcompress || isWindowsOrLinux;
        }

        private static string GetNotFoundProblem(EncoderTool tool, string configuredPath)
        {
            string name = GetToolName(tool);
            if (!string.IsNullOrEmpty(configuredPath))
            {
                return $"No {name} executable at \"{configuredPath}\".";
            }

            return $"{name} not found. Install it from {GetDownloadUrl(tool)}, then set its path or add it to PATH.";
        }

        private static IEnumerable<Candidate> GetCandidates(EncoderTool tool, string configuredPath)
        {
            var names = GetExecutableNames(tool);

            // A configured path is authoritative: don't silently fall back to another install.
            var candidates = !string.IsNullOrEmpty(configuredPath)
                ? GetConfiguredCandidates(configuredPath, names)
                : GetSearchCandidates(tool, names);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var candidate in candidates)
            {
                if (seen.Add(candidate.Path))
                {
                    yield return candidate;
                }
            }
        }

        private static IEnumerable<Candidate> GetConfiguredCandidates(string configuredPath, string[] names)
        {
            foreach (string path in ExpandConfiguredPath(configuredPath, names))
            {
                yield return new Candidate(path, "configured path");
            }
        }

        private static IEnumerable<Candidate> GetSearchCandidates(EncoderTool tool, string[] names)
        {
            string variable = tool == EncoderTool.Astcenc ? AstcencPathVariable : NvcompressPathVariable;
            string fromVariable = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrEmpty(fromVariable))
            {
                foreach (string path in ExpandConfiguredPath(fromVariable, names))
                {
                    yield return new Candidate(path, variable);
                }
            }

            string pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (string directory in pathVariable.Split(System.IO.Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(directory))
                {
                    continue;
                }

                foreach (string path in GetPathsInDirectory(directory.Trim().Trim('"'), names))
                {
                    yield return new Candidate(path, "PATH");
                }
            }

            foreach (string directory in GetDefaultInstallDirectories(tool))
            {
                foreach (string path in GetPathsInDirectory(directory, names))
                {
                    yield return new Candidate(path, "default install location");
                }
            }
        }

        /// <summary>Folders are also searched in bin/, as astcenc release zips use one.</summary>
        private static IEnumerable<string> ExpandConfiguredPath(string configured, string[] names)
        {
            string full;
            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(configured.Trim().Trim('"'));
                full = System.IO.Path.GetFullPath(expanded);
            }
            catch (Exception)
            {
                yield break;
            }

            if (File.Exists(full))
            {
                yield return full;
                yield break;
            }

            foreach (string path in GetPathsInDirectory(full, names))
            {
                yield return path;
            }

            foreach (string path in GetPathsInDirectory(System.IO.Path.Combine(full, "bin"), names))
            {
                yield return path;
            }
        }

        private static IEnumerable<string> GetPathsInDirectory(string directory, string[] names)
        {
            if (!Directory.Exists(directory))
            {
                yield break;
            }

            foreach (string name in names)
            {
                string path = System.IO.Path.Combine(directory, name);
                if (File.Exists(path))
                {
                    yield return System.IO.Path.GetFullPath(path);
                }
            }
        }

        private static string[] GetExecutableNames(EncoderTool tool)
        {
            bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
            string extension = isWindows ? ".exe" : string.Empty;

            if (tool == EncoderTool.Nvcompress)
            {
                return new[] { "nvcompress" + extension };
            }

            // Fastest SIMD build first; CheckAsync falls through if the CPU can't run it.
            return new[]
            {
                "astcenc-avx2" + extension,
                "astcenc-sse4.1" + extension,
                "astcenc-neon" + extension,
                "astcenc-sse2" + extension,
                "astcenc" + extension,
            };
        }

        private static IEnumerable<string> GetDefaultInstallDirectories(EncoderTool tool)
        {
            if (tool == EncoderTool.Nvcompress)
            {
                foreach (string variable in new[] { "ProgramFiles", "ProgramW6432" })
                {
                    string root = Environment.GetEnvironmentVariable(variable);
                    if (!string.IsNullOrEmpty(root))
                    {
                        yield return System.IO.Path.Combine(root, "NVIDIA Corporation", "NVIDIA Texture Tools");
                    }
                }

                yield break;
            }

            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                yield return "/opt/homebrew/bin"; // Homebrew on Apple silicon
                yield return "/usr/local/bin";
            }
        }

        private static async Task<string> ProbeVersionAsync(
            EncoderTool tool,
            string path,
            CancellationToken cancellationToken)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ProbeTimeout);

            ToolResult result;
            try
            {
                // astcenc prints "astcenc vX.Y.Z, ..." for -version. nvcompress has no version flag; with no
                // arguments it prints "NVIDIA Texture Tools X.Y.Z - ..." and usage, then exits with 1.
                string arguments = tool == EncoderTool.Astcenc ? "-version" : string.Empty;
                result = await ToolProcess.RunAsync(path, arguments, timeout.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"No response within {ProbeTimeout.TotalSeconds:0} seconds.");
            }

            string version = FindVersionLine(tool, result.Output);
            if (version == null && result.ExitCode != 0 && tool == EncoderTool.Astcenc)
            {
                string message = $"exited with code {result.ExitCode}: {GetFirstLine(result.Output)}";
                throw new InvalidOperationException(message);
            }

            return version;
        }

        private static string FindVersionLine(EncoderTool tool, string output)
        {
            string marker = tool == EncoderTool.Astcenc ? "astcenc v" : "NVIDIA Texture Tools";
            foreach (string line in output.Split('\n'))
            {
                string trimmed = line.Trim();
                if (!trimmed.StartsWith(marker, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // nvcompress follows the version with " - Copyright ...".
                int copyright = trimmed.IndexOf(" - ", StringComparison.Ordinal);
                return tool == EncoderTool.Nvcompress && copyright > 0 ? trimmed.Substring(0, copyright) : trimmed;
            }

            return null;
        }

        private static string GetFirstLine(string text)
        {
            foreach (string line in text.Split('\n'))
            {
                if (line.Trim().Length > 0)
                {
                    return line.Trim();
                }
            }

            return "(no output)";
        }

        private readonly struct Candidate
        {
            public string Path { get; }
            public string Source { get; }

            public Candidate(string path, string source)
            {
                Path = path;
                Source = source;
            }
        }
    }

    internal readonly struct ToolResult
    {
        public int ExitCode { get; }
        public string Output { get; }

        public ToolResult(int exitCode, string output)
        {
            ExitCode = exitCode;
            Output = output;
        }
    }

    internal static class ToolProcess
    {
        /// <summary>Runs a tool and returns its combined stdout and stderr. Cancelling kills the process.</summary>
        public static async Task<ToolResult> RunAsync(
            string executablePath,
            string arguments,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var output = new StringBuilder();
            var exited = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

            using var process = CreateProcess(executablePath, arguments);

            // Read both streams as they arrive so a full pipe can't block the tool.
            process.OutputDataReceived += (_, eventArgs) => AppendLine(output, eventArgs.Data);
            process.ErrorDataReceived += (_, eventArgs) => AppendLine(output, eventArgs.Data);
            process.Exited += (_, __) => exited.TrySetResult(0);

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using (cancellationToken.Register(() => Kill(process, exited, cancellationToken)))
            {
                await exited.Task.ConfigureAwait(false);
            }

            // Waits for the async readers to drain the last lines.
            process.WaitForExit();

            string text;
            lock (output)
            {
                text = output.ToString();
            }

            return new ToolResult(process.ExitCode, text);
        }

        /// <summary>Wraps a path in double quotes for the command line.</summary>
        public static string Quote(string path) => "\"" + path + "\"";

        /// <summary>Creates the folder a file will be written to.</summary>
        public static void EnsureDirectoryFor(string filePath)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }

        private static Process CreateProcess(string executablePath, string arguments)
        {
            return new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = executablePath,
                    Arguments = arguments,
                    WorkingDirectory = Path.GetDirectoryName(executablePath) ?? string.Empty,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                },
                EnableRaisingEvents = true,
            };
        }

        private static void AppendLine(StringBuilder output, string line)
        {
            if (line == null)
            {
                return;
            }

            lock (output)
            {
                output.AppendLine(line);
            }
        }

        private static void Kill(Process process, TaskCompletionSource<int> exited, CancellationToken cancellationToken)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (InvalidOperationException)
            {
                // Already exited.
            }

            exited.TrySetCanceled(cancellationToken);
        }
    }
}
