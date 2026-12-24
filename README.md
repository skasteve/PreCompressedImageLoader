# PreCompressedImageLoader

Load GPU-compressed `.astc` and `.dds` files straight into a `Texture2D` at runtime, without decoding them on the CPU. The package also includes a download cache, a uGUI `Image` component, and wrappers for the `astcenc` and `nvcompress` encoders.

Requires Unity 2021.3 or later.

## Install

Add the package to `Packages/manifest.json` by git URL or local path:

```json
"precompressed-image-loader": "https://github.com/skasteve/PreCompressedImageLoader.git"
```

```json
"precompressed-image-loader": "file:../../PreCompressedImageLoader"
```

## Assemblies

| Assembly | Contents | Platforms |
| --- | --- | --- |
| `PreCompressedImageLoader` | `AstcFile`, `DdsFile`, `CompressedTexture`, `CompressedTextureLoader`, and `CompressedImage` (namespace `PreCompressedImageLoader.UI`, uses `com.unity.ugui`) | All |
| `PreCompressedImageLoader.Encoding` | `AstcEncoder` (runs astcenc), `DdsEncoder` (runs nvcompress), `EncoderTools`. No UnityEngine references. | Editor, Windows, macOS, Linux |
| `PreCompressedImageLoader.Editor` | Encoder Setup window, `EncoderToolSettings` | Editor |

## Supported formats

| File | Formats | Notes |
| --- | --- | --- |
| `.astc` | ASTC 4x4, 5x5, 6x6, 8x8, 10x10, 12x12 (2D) | One mip level. The block size comes from the header. |
| `.dds` | DXT1/BC1, DXT5/BC3, BC4, BC5, plus BC6H and BC7 when the file has a DX10 header | Mip chains are supported. Cube maps, arrays, volumes, DXT3 and uncompressed DDS files are not. |

Formats your GPU doesn't support log a warning. In practice, ship ASTC to mobile and DDS to desktop and consoles.

## Orientation

Unity expects the bottom row of pixels first. **Files are stored that way, and the loader never flips anything.** The encoders handle orientation:

- `AstcEncoder` passes `-yflip` to astcenc.
- `DdsEncoder` flips the source PNG (losslessly) before nvcompress runs. This works for every BC format, including BC7.

DDS files from other tools are usually stored top row first and will load upside down. Re-encode them with `DdsEncoder`.

## Usage

### From bytes or a file

```csharp
using PreCompressedImageLoader;

byte[] data = File.ReadAllBytes(path);
Texture2D texture = CompressedTexture.Create(data);      // detects ASTC or DDS
// or: AstcFile.CreateTexture(data) / DdsFile.CreateTexture(data)

Texture2D texture2 = await CompressedTexture.LoadFileAsync(path);
```

Prefer `LoadFileAsync` for files: it reads the block data straight into the texture, without a managed copy. You own the returned texture: call `Destroy` on it when you're done. Invalid, truncated or unsupported data throws a `CompressedTextureException`. To check data without creating a texture, use `IsValid` or `TryReadHeader`.

### Download and cache

```csharp
var loader = new CompressedTextureLoader(Path.Combine(Application.persistentDataPath, "Images"))
{
    BaseUrl = "https://cdn.example.com/images",   // used for relative URLs
    TimeoutSeconds = 30,
};

Texture2D icon = await loader.LoadAsync("astc/hat_icon.astc", cancellationToken: token);
```

- Files are cached at `CacheDirectory/<host>/<path>`. To change this, replace `CacheKeySelector`.
- Downloads are written to a temporary file and moved into place, so the cache never holds a partial file.
- Concurrent requests for the same URL share one download. Cancelling a request only stops that caller waiting; the download continues and is still cached.
- A cached file that fails to parse is deleted, so the next request downloads it again.
- To add headers, set `ConfigureRequest`. `CompressedTextureLoader.Default` caches to `persistentDataPath/PreCompressedImageCache`.

### uGUI Image

```csharp
using PreCompressedImageLoader.UI;

var image = gameObject.AddComponent<CompressedImage>();   // requires an Image
image.Loader = loader;                                    // optional
image.LoadCompleted += status => Debug.Log(status);
ImageLoadStatus result = await image.LoadAsync("astc/hat_icon.astc");
```

`CompressedImage` owns its texture and sprite. It destroys them when a new image loads, when you call `Clear()` and when it is destroyed. If a newer load starts first, the older load's result is thrown away. DDS mip levels are skipped by default, since UI images are usually drawn near their native size.

### Encode ASTC and DDS (Editor/desktop)

The package wraps two third-party tools, which you install yourself:

* **astcenc** (ASTC): https://github.com/ARM-software/astc-encoder/releases
* **nvcompress** (DDS) from NVIDIA Texture Tools 3: https://developer.nvidia.com/gpu-accelerated-texture-compression

To check both installs, open **Tools > PreCompressed Image Loader > Encoder Setup**. The window shows each tool's version and path, and lets you set a path for this machine.

```csharp
using PreCompressedImageLoader.Editor;
using PreCompressedImageLoader.Encoding;

var astc = await EncoderToolSettings.CreateAstcEncoderAsync();
await astc.EncodeAsync("icon.png", "astc/icon.astc", new AstcEncodeOptions { BlockSize = AstcBlockSize.Block6x6 });

var dds = await EncoderToolSettings.CreateDdsEncoderAsync();
await dds.EncodeAsync("icon.png", "dds/icon.dds", new DdsEncodeOptions { Format = DdsFormat.Bc3 });
```

Outside the Editor, use `AstcEncoder.CreateAsync()` / `DdsEncoder.CreateAsync()`. They search `ASTCENC_PATH`/`NVCOMPRESS_PATH`, then `PATH`, then the default install locations. The Encoding assembly has no UnityEngine references. If a tool fails, it throws an `EncoderToolException` that includes the tool's output.

## Logging

The package logs only when something needs attention: a texture format the GPU doesn't support (once per format), a cached file it couldn't delete, and load failures in `CompressedImage`. Logging goes through `CompressedTextureLog.Logger`, which defaults to `Debug.unityLogger`. Set it to your own `ILogger`, or to `null` to silence it.

## Tests

The tests are Edit Mode tests in `Tests/Editor`. To run them, add the package to `testables` in the project manifest:

```json
"testables": [ "precompressed-image-loader" ]
```

## Documentation

Full documentation is in [`Documentation~`](Documentation~/index.md). Unity's import skips that folder, but it's included in the package.

## License

MIT. See [LICENSE.md](LICENSE.md).
