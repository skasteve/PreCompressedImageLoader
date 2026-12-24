# API reference

All runtime types are in the `PreCompressedImageLoader` namespace. `CompressedImage` is in `PreCompressedImageLoader.UI`, and the encoder types are in `PreCompressedImageLoader.Encoding`.

## CompressedTexture

| **Member** | **Description** |
|---|---|
| **Detect(byte[])** | Returns `Astc`, `Dds` or `Unknown`, based on the magic number. |
| **IsValid(byte[])** | Whether the data is a complete, supported file. |
| **Create(byte[], TextureLoadOptions)** | Creates a texture from ASTC or DDS data. |
| **LoadFileAsync(path, options, token)** | Reads a file and creates a texture. |

## AstcFile / DdsFile

| **Member** | **Description** |
|---|---|
| **HasMagic(byte[])** | Whether the data starts with the format's magic number. |
| **IsValid(byte[])** | Whether the data is a complete, supported file. |
| **TryReadHeader(byte[], out header)** | Reads the header without throwing. |
| **ReadHeader(byte[])** | Reads the header. Throws `CompressedTextureException` if the data is invalid. |
| **CreateTexture(byte[], TextureLoadOptions)** | Creates a texture. |
| **AstcFile.TryGetTextureFormat(x, y, out format)** | Maps an ASTC block size to a `TextureFormat`. |

**AstcHeader:** `BlockWidth`, `BlockHeight`, `Width`, `Height`, `Format`, `BlocksX`, `BlocksY`, `DataSize`.

**DdsHeader:** `Width`, `Height`, `MipCount`, `Format`, `BlockSize`, `DataOffset`, `FourCC`, `DxgiFormat`, `GetLevelWidth/Height/Size(level)`, `GetDataSize(mipCount)`.

<a name="TextureLoadOptions"></a>

## TextureLoadOptions

| **Property** | **Default** | **Description** |
|---|---|---|
| **IsLinear** | `false` | Creates the texture with linear sampling instead of sRGB. |
| **MakeNoLongerReadable** | `true` | Frees the CPU copy after upload. |
| **LoadMipmaps** | `true` | DDS: loads the stored mip chain. |
| **WrapMode** | `Clamp` | Texture wrap mode. |
| **FilterMode** | `Bilinear` | Texture filter mode. |
| **Name** | file name | Texture name. |

## CompressedTextureLoader

| **Member** | **Description** |
|---|---|
| **Default** | Shared loader. You can replace it. |
| **CacheDirectory** | Folder files are cached in. |
| **BaseUrl** | Added in front of relative URLs. |
| **CacheKeySelector** | Maps a URL to a relative cache path. |
| **TimeoutSeconds** | Request timeout. 0 means none. |
| **ConfigureRequest** | Called for each request before it is sent. |
| **LoadAsync(url, options, token)** | Downloads the file if needed and creates a texture. |
| **DownloadAsync(url, token)** | Downloads the file if needed and returns its local path. |
| **ResolveUrl / GetCachePath / IsCached / Evict / ClearCache** | Cache helpers. |
| **GetDefaultCacheKey(url)** | The default `CacheKeySelector`. |

## CompressedImage

| **Member** | **Description** |
|---|---|
| **Loader** | Loader to use. Null means `CompressedTextureLoader.Default`. |
| **Options** | Texture options. |
| **Url / Texture / IsLoading** | Current state. |
| **LoadAsync(url, token)** | Loads and shows a file. Returns an `ImageLoadStatus`. |
| **Cancel()** | Stops the current load. |
| **Clear()** | Stops loading and removes the image. |
| **LoadCompleted** | Raised when the newest load finishes. |

## EncoderTools (PreCompressedImageLoader.Encoding)

| **Member** | **Description** |
|---|---|
| **CheckAsync(tool, configuredPath, token)** | Finds the tool, runs it and returns an `EncoderToolStatus`: `IsAvailable`, `Path`, `Source`, `Version` and `Problem`. |
| **RequireAsync(tool, configuredPath, token)** | Like `CheckAsync`, but returns the path, or throws `EncoderToolException`. |
| **Find(tool, configuredPath)** | Returns the first candidate path that exists, without running it. |
| **GetDownloadUrl(tool) / GetToolName(tool)** | The download page and executable name. |
| **AstcencPathVariable / NvcompressPathVariable** | `ASTCENC_PATH` and `NVCOMPRESS_PATH`. |

## AstcEncoder

| **Member** | **Description** |
|---|---|
| **AstcEncoder(executablePath)** | Creates an encoder that runs the given astcenc executable. |
| **CreateAsync(configuredPath, token)** | Finds and checks astcenc, then creates an encoder. |
| **EncodeAsync(source, destination, options, token)** | Encodes an image to `.astc`. |
| **DecodeAsync(astc, destination, options, token)** | Decodes `.astc` to an image. `AstcDecodeOptions` has `FlipVertically` (default `true`) and `IsLinear`. |

## DdsEncoder

| **Member** | **Description** |
|---|---|
| **DdsEncoder(executablePath)** | Creates an encoder that runs the given nvcompress executable. |
| **CreateAsync(configuredPath, token)** | Finds and checks nvcompress, then creates an encoder. |
| **EncodeAsync(source, destination, options, token)** | Encodes an image to `.dds`. |

## EncoderToolSettings (PreCompressedImageLoader.Editor)

| **Member** | **Description** |
|---|---|
| **AstcencPath / NvcompressPath** | Paths configured for this machine (EditorPrefs). Empty means search. |
| **CheckAsync(tool, token)** | Checks a tool using the configured path. |
| **CreateAstcEncoderAsync / CreateDdsEncoderAsync** | Creates an encoder from the configured path. If the tool is missing, the exception points to the setup window. |

The **Encoder Setup** window is at **Tools > PreCompressed Image Loader > Encoder Setup**. **Log Encoder Status** prints the same check to the Console.

## Exceptions and logging

| **Type** | **Description** |
|---|---|
| **CompressedTextureException** | The data is invalid, truncated or unsupported. |
| **CompressedTextureDownloadException** | The download failed. Has `Url` and `ResponseCode`. |
| **EncoderToolException** | An encoder tool is missing or failed. Has `Tool` and `ExitCode`. |
| **CompressedTextureLog.Logger** | `ILogger` used by the package. Defaults to `Debug.unityLogger`; set it to null to silence logging. |
