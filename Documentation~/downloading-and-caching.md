# Downloading and caching

`CompressedTextureLoader` downloads `.astc` and `.dds` files, stores them on disk and creates textures from them. When a file is already in the cache, it loads from disk without a network request.

## Basic use

```csharp
using PreCompressedImageLoader;

var loader = new CompressedTextureLoader(Path.Combine(Application.persistentDataPath, "Images"))
{
    BaseUrl = "https://cdn.example.com/images",
    TimeoutSeconds = 30,
};

Texture2D icon = await loader.LoadAsync("astc/hat_icon.astc", cancellationToken: token);
```

`BaseUrl` is added in front of relative URLs. Absolute URLs (anything containing `://`) are used as-is.

If you don't need your own settings, use `CompressedTextureLoader.Default`, which caches to `persistentDataPath/PreCompressedImageCache`. You can also assign a configured loader to `Default` at startup.

## How the cache works

* **Cache paths.** Each file is stored at `CacheDirectory/<host>/<path>`, with the query string and fragment removed. For example, `https://cdn.example.com/images/astc/hat_icon.astc?v=2` is stored at `cdn.example.com/images/astc/hat_icon.astc`. To use different paths, set `CacheKeySelector`. A key that would point outside the cache directory is rejected.
* **No partial files.** Each download is written to `<file>.download` and moved into place when it finishes, so an interrupted download never leaves a broken file in the cache.
* **Shared downloads.** Concurrent requests for the same file wait on the same download.
* **Cancellation.** Cancelling a token only stops that caller waiting. The download keeps going so other callers still get it, and the file is still cached for next time.
* **Bad files.** If a cached file fails to parse, it is deleted and the exception is thrown. The next request downloads the file again.
* **Freshness.** A cached file is used as long as it exists. To force a fresh copy, call `Evict(url)`, call `ClearCache()`, or put a version in the URL path.

## Requests

To add headers or other settings to each request, set `ConfigureRequest`:

```csharp
loader.ConfigureRequest = request => request.SetRequestHeader("Authorization", token);
```

A failed download throws `CompressedTextureDownloadException`, which includes the `Url` and the HTTP `ResponseCode`.

## Other methods

| **Method** | **Description** |
|---|---|
| **DownloadAsync(url)** | Makes sure the file is cached and returns its local path, without creating a texture. Use it to prefetch. |
| **IsCached(url)** | Whether the file is in the cache. |
| **GetCachePath(url)** | The local path the file is cached at. |
| **Evict(url)** | Deletes one cached file. |
| **ClearCache()** | Deletes the whole cache directory. |
