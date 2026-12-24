using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace PreCompressedImageLoader
{
    /// <summary>Concurrent requests for the same URL share one download. Main thread only.</summary>
    public sealed class CompressedTextureLoader
    {
        private const string DefaultCacheFolder = "PreCompressedImageCache";

        private static CompressedTextureLoader _default;

        private readonly object _lock = new object();
        private readonly Dictionary<string, TaskCompletionSource<string>> _inFlight =
            new Dictionary<string, TaskCompletionSource<string>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Caches to <c>persistentDataPath/PreCompressedImageCache</c>.</summary>
        public static CompressedTextureLoader Default
        {
            get => _default ??= new CompressedTextureLoader(
                Path.Combine(Application.persistentDataPath, DefaultCacheFolder));
            set => _default = value;
        }

        public string CacheDirectory { get; }

        public string BaseUrl { get; set; }

        /// <summary>Maps a resolved URL to a relative cache path.</summary>
        public Func<string, string> CacheKeySelector { get; set; } = GetDefaultCacheKey;

        /// <summary>0 means no timeout.</summary>
        public int TimeoutSeconds { get; set; }

        public Action<UnityWebRequest> ConfigureRequest { get; set; }

        public CompressedTextureLoader(string cacheDirectory)
        {
            if (string.IsNullOrEmpty(cacheDirectory))
            {
                throw new ArgumentException("Cache directory is empty.", nameof(cacheDirectory));
            }

            CacheDirectory = Path.GetFullPath(cacheDirectory);
        }

        /// <summary>
        /// The caller must destroy the returned texture. Cancelling stops this call waiting; a shared download
        /// keeps running. A cached file that fails to parse is deleted.
        /// </summary>
        public async Task<Texture2D> LoadAsync(
            string url,
            TextureLoadOptions options = null,
            CancellationToken cancellationToken = default)
        {
            string path = await DownloadAsync(url, cancellationToken);
            options = (options ?? TextureLoadOptions.Default).CloneWithDefaultName(Path.GetFileName(path));

            try
            {
                return await CompressedFileReader.LoadAsync(path, options, cancellationToken);
            }
            catch (CompressedTextureException)
            {
                TryDeleteFile(path);
                throw;
            }
        }

        /// <summary>Returns the cached file path.</summary>
        public Task<string> DownloadAsync(string url, CancellationToken cancellationToken = default)
        {
            string resolvedUrl = ResolveUrl(url);
            string path = GetCachePath(resolvedUrl);

            if (File.Exists(path))
            {
                return Task.FromResult(path);
            }

            TaskCompletionSource<string> download;
            bool shouldStart = false;
            lock (_lock)
            {
                if (!_inFlight.TryGetValue(path, out download))
                {
                    download = new TaskCompletionSource<string>();
                    _inFlight[path] = download;
                    shouldStart = true;
                }
            }

            if (shouldStart)
            {
                TaskUtility.ObserveExceptions(download.Task);
                _ = RunDownloadAsync(resolvedUrl, path, download);
            }

            return TaskUtility.WaitOrCancelAsync(download.Task, cancellationToken);
        }

        /// <summary>Adds <see cref="BaseUrl"/> to relative URLs.</summary>
        public string ResolveUrl(string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                throw new ArgumentException("URL is empty.", nameof(url));
            }

            // Check for a scheme explicitly: on macOS/Linux, Uri treats "/path" as an absolute file URI.
            if (url.Contains("://") || string.IsNullOrEmpty(BaseUrl))
            {
                return url;
            }

            return BaseUrl.TrimEnd('/') + "/" + url.TrimStart('/');
        }

        /// <summary>Returns where the file for a URL is cached.</summary>
        public string GetCachePath(string url)
        {
            string key = (CacheKeySelector ?? GetDefaultCacheKey)(ResolveUrl(url));
            string path = Path.GetFullPath(Path.Combine(CacheDirectory, key));

            string root = CacheDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                string message = $"Cache key \"{key}\" resolves outside the cache directory.";
                throw new ArgumentException(message, nameof(url));
            }

            return path;
        }

        /// <summary>Checks whether the file for a URL is cached.</summary>
        public bool IsCached(string url) => File.Exists(GetCachePath(url));

        /// <summary>Deletes the cached file for a URL, if any.</summary>
        public void Evict(string url) => TryDeleteFile(GetCachePath(url));

        /// <summary>Deletes every cached file.</summary>
        public void ClearCache()
        {
            if (Directory.Exists(CacheDirectory))
            {
                Directory.Delete(CacheDirectory, true);
            }
        }

        /// <summary>Host + path without the query, e.g. "cdn.example.com/images/hat_icon.astc".</summary>
        public static string GetDefaultCacheKey(string url)
        {
            string path = url;
            int cut = path.IndexOfAny(new[] { '?', '#' });
            if (cut >= 0)
            {
                path = path.Substring(0, cut);
            }

            if (Uri.TryCreate(path, UriKind.Absolute, out var uri) && !uri.IsFile)
            {
                path = uri.Host + uri.AbsolutePath;
            }

            var invalid = Path.GetInvalidFileNameChars();
            var segments = new List<string>();
            foreach (string segment in path.Split('/', '\\'))
            {
                if (segment.Length == 0 || segment == "." || segment == "..")
                {
                    continue;
                }

                var chars = segment.ToCharArray();
                for (int i = 0; i < chars.Length; i++)
                {
                    if (Array.IndexOf(invalid, chars[i]) >= 0 || chars[i] == ':')
                    {
                        chars[i] = '_';
                    }
                }

                segments.Add(new string(chars));
            }

            if (segments.Count == 0)
            {
                throw new ArgumentException($"Can't build a cache key from \"{url}\".", nameof(url));
            }

            return string.Join(Path.DirectorySeparatorChar.ToString(), segments);
        }

        private async Task RunDownloadAsync(string url, string path, TaskCompletionSource<string> download)
        {
            try
            {
                await DownloadToFileAsync(url, path);
                Complete();
                download.TrySetResult(path);
            }
            catch (Exception ex)
            {
                Complete();
                download.TrySetException(ex);
            }

            void Complete()
            {
                lock (_lock)
                {
                    _inFlight.Remove(path);
                }
            }
        }

        private async Task DownloadToFileAsync(string url, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tempPath = path + ".download";
            TryDeleteFile(tempPath);

            long responseCode;
            string error;
            bool isSuccess;

            using (var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET))
            {
                request.downloadHandler = new DownloadHandlerFile(tempPath) { removeFileOnAbort = true };
                if (TimeoutSeconds > 0)
                {
                    request.timeout = TimeoutSeconds;
                }

                ConfigureRequest?.Invoke(request);

                var operation = request.SendWebRequest();
                if (!operation.isDone)
                {
                    var done = new TaskCompletionSource<bool>();
                    operation.completed += _ => done.TrySetResult(true);
                    await done.Task;
                }

                isSuccess = request.result == UnityWebRequest.Result.Success;
                responseCode = request.responseCode;
                error = request.error;
            }

            if (!isSuccess)
            {
                TryDeleteFile(tempPath);
                throw new CompressedTextureDownloadException(url, responseCode, error);
            }

            // Download to a temp file so the cache never holds a partial file.
            TryDeleteFile(path);
            File.Move(tempPath, path);
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                string message = $"Couldn't delete {path}: {ex.Message}";
                CompressedTextureLog.Logger?.LogWarning(CompressedTextureLog.Tag, message);
            }
        }
    }
}
