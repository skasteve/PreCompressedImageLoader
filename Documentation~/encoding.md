# Encoding ASTC and DDS

The `PreCompressedImageLoader.Encoding` assembly wraps two third-party command-line encoders:

| **Wrapper** | **Tool** | **Output** |
|---|---|---|
| `AstcEncoder` | Arm **astcenc** | `.astc` |
| `DdsEncoder` | **nvcompress** from NVIDIA Texture Tools 3 | `.dds` (BC1/BC3/BC4/BC5/BC7) |

Neither tool is included in this package. Install them on each machine that encodes.

The assembly has no UnityEngine references (`noEngineReferences`) and compiles for the Editor and desktop players. The code only uses `System.Diagnostics.Process`, so it can move to a plain .NET project, such as a server-side encoder, unchanged.

## Installing the tools

* **astcenc**: download a release zip from [github.com/ARM-software/astc-encoder/releases](https://github.com/ARM-software/astc-encoder/releases) and extract it anywhere. On macOS, `brew install astc-encoder` also works.
* **nvcompress**: install [NVIDIA Texture Tools 3](https://developer.nvidia.com/gpu-accelerated-texture-compression). The Windows installer puts it in `C:\Program Files\NVIDIA Corporation\NVIDIA Texture Tools`. It runs on the CPU when there's no NVIDIA GPU. It is not available for macOS.

## Checking the installs

Open **Tools > PreCompressed Image Loader > Encoder Setup**. For each tool, the window shows:

* Whether it was found and runs, with its version and path.
* Where it was found: your configured path, an environment variable, `PATH` or the default install location.
* A **Path** field with **Browse** and **Clear**, and a link to the download page.

Leave **Path** empty to search automatically. If you set it, use the executable itself or its folder; for astcenc, the extracted release folder works, since its `bin` subfolder is searched. Paths are stored in EditorPrefs, so each machine has its own.

**Tools > PreCompressed Image Loader > Log Encoder Status** prints the same check to the Console.

### Search order

1. The configured path, if set. Nothing else is searched, so a wrong path is reported instead of silently using a different install.
2. The `ASTCENC_PATH` or `NVCOMPRESS_PATH` environment variable.
3. Folders on `PATH`.
4. Default install locations: NVIDIA's Program Files folder for nvcompress, and Homebrew's `/opt/homebrew/bin` and `/usr/local/bin` for astcenc.

For astcenc, each folder is searched for `astcenc-avx2`, `astcenc-sse4.1`, `astcenc-neon`, `astcenc-sse2` and `astcenc`, in that order. The check runs each one, so if your CPU can't run the AVX2 build, the next build is used.

## Using the encoders in Editor tools

`EncoderToolSettings` creates encoders from the configured paths. If a tool is missing, the exception tells the user to open the setup window.

```csharp
using PreCompressedImageLoader.Editor;
using PreCompressedImageLoader.Encoding;

var astc = await EncoderToolSettings.CreateAstcEncoderAsync();
await astc.EncodeAsync("Exports/icon.png", "Exports/astc/icon.astc");

var dds = await EncoderToolSettings.CreateDdsEncoderAsync();
await dds.EncodeAsync("Exports/icon.png", "Exports/dds/icon.dds");
```

## Using the encoders without the Editor

Outside the Editor, use `EncoderTools` directly:

```csharp
var astc = await AstcEncoder.CreateAsync();              // search
var dds  = await DdsEncoder.CreateAsync(@"D:\tools\nvtt"); // or a specific path

EncoderToolStatus status = await EncoderTools.CheckAsync(EncoderTool.Astcenc);
if (!status.IsAvailable)
    Console.WriteLine(status.Problem);
```

You can also skip the lookup with `new AstcEncoder(path)` and `new DdsEncoder(path)`.

## ASTC options

| **Option** | **Default** | **Description** |
|---|---|---|
| **BlockSize** | `Block6x6` | ASTC block size. |
| **Quality** | `Medium` | astcenc quality preset, from `-fastest` to `-exhaustive`. |
| **FlipVertically** | `true` | Passes `-yflip` so the file loads upright in Unity. |
| **IsLinear** | `false` | Encodes linear data (`-cl`) instead of sRGB color (`-cs`). |
| **ExtraArguments** | none | Added to the end of the command line. |

Every ASTC block takes 128 bits, so larger blocks give smaller files and lower quality:

| **Block size** | **Bits per pixel** | **Typical use** |
|---|---|---|
| 4x4 | 8.00 | Highest quality, for UI art with sharp edges |
| 6x6 | 3.56 | A good default for icons and photos |
| 8x8 | 2.00 | Large backgrounds, low-priority thumbnails |
| 12x12 | 0.89 | Smallest; visible artifacts |

`DecodeAsync` turns a `.astc` file back into an image. With the default `AstcDecodeOptions`, it flips the image back, so the PNG comes out upright.

## DDS options

| **Option** | **Default** | **Description** |
|---|---|---|
| **Format** | `Bc3` | `Bc1`, `Bc1Alpha`, `Bc3`, `Bc4`, `Bc5` or `Bc7`. |
| **Quality** | `Normal` | `Fast`, `Normal`, `Production` or `Highest`. |
| **FlipVertically** | `true` | Flips the source PNG before encoding, so the file loads upright. Needs a non-interlaced PNG. Turn it off only for sources that are already flipped. |
| **GenerateMipmaps** | `true` | Writes a full mip chain. Turn it off for UI images that are always drawn at full size. |
| **HasAlpha** | `true` | Passes `-alpha` (or `-noalpha`) for BC1a, BC3 and BC7. |
| **IsNormalMap** | `false` | Passes `-normal`. |
| **UseCuda** | `true` | Set to `false` to force the CPU encoder (`-nocuda`). |
| **ExtraArguments** | none | Added to the command line before the file names. |

nvcompress can't flip images, so `DdsEncoder` writes a vertically flipped copy of the source PNG to a temporary file and passes that to nvcompress. The temporary file is deleted afterwards. The flip only reverses the rows: no pixel values change, and other PNG data (palette, transparency, color profile) is kept. The resulting `.dds` is stored bottom row first, like the `.astc` files, so the loader copies it without flipping. See [Orientation](file-formats.md#Orientation).

**Choosing a format:** BC7 is the best quality for color images, with or without alpha, at 8 bits per pixel. It's the usual choice on desktop and consoles. BC3 is the same size with lower quality; BC1 is half the size, without smooth alpha.

## Errors

* A tool that is missing or doesn't run throws `EncoderToolException`, with a message saying what was checked.
* A non-zero exit code, or nvcompress writing no file, throws `EncoderToolException` with the `ExitCode` and the tool's output.
* A missing source image throws `FileNotFoundException`.
* With `FlipVertically` on, a source that isn't a PNG throws `ArgumentException`. An interlaced PNG throws `NotSupportedException`.
* Cancelling the token kills the tool's process.
