# About PreCompressedImageLoader

Use the PreCompressedImageLoader package to load GPU-compressed `.astc` and `.dds` files into a `Texture2D` at runtime. The compressed blocks go straight to the GPU without being decoded on the CPU. That makes it a good fit for remote content, such as icons, thumbnails and backgrounds downloaded from a CDN, that is too big or changes too often to ship in a build.

The package also includes:

* A download cache that shares one download between concurrent requests for the same file.
* A uGUI component that shows a downloaded file in an `Image`.
* Wrappers for the astcenc and nvcompress command-line tools, for creating `.astc` and `.dds` files, plus an Editor window that checks they're installed.

<a name="Installation"></a>

## Installation

To install this package, follow the instructions in the [Package Manager documentation](https://docs.unity3d.com/Manual/upm-ui-install.html). To add it from disk or a git URL, use **Add package from disk** or **Add package from git URL**, or add a line to `Packages/manifest.json`:

```json
"precompressed-image-loader": "https://github.com/skasteve/PreCompressedImageLoader.git"
```

## Package contents

The following table describes the package folder structure:

|**Location**|**Description**|
|---|---|
|*Runtime*|The `PreCompressedImageLoader` assembly: file parsing (`AstcFile`, `DdsFile`), format detection (`CompressedTexture`) and the download cache (`CompressedTextureLoader`).|
|*Runtime/UI*|The `CompressedImage` component, in the `PreCompressedImageLoader.UI` namespace of the runtime assembly.|
|*Encoding*|The `PreCompressedImageLoader.Encoding` assembly: `AstcEncoder`, `DdsEncoder` and `EncoderTools`, which wrap astcenc and nvcompress. It has no UnityEngine references and compiles for the Editor and desktop players only.|
|*Editor*|The `PreCompressedImageLoader.Editor` assembly: the **Encoder Setup** window and `EncoderToolSettings`.|
|*Tests/Editor*|Edit Mode tests.|

## Requirements

This version of PreCompressedImageLoader is compatible with the following versions of the Unity Editor:

* 2021.3 and later

The package depends on `com.unity.ugui` for the `CompressedImage` component.

Encoding needs third-party tools, which are not included in the package:

* **astcenc** from Arm for ASTC: [github.com/ARM-software/astc-encoder](https://github.com/ARM-software/astc-encoder/releases).
* **nvcompress** from NVIDIA Texture Tools 3 for DDS: [developer.nvidia.com](https://developer.nvidia.com/gpu-accelerated-texture-compression). It is available for Windows and Linux only.

To check them, use **Tools > PreCompressed Image Loader > Encoder Setup**.

## Known limitations

* The GPU must support the texture format. ASTC is supported on most mobile GPUs and Apple silicon. DXT/BC formats are supported on desktop GPUs. Loading an unsupported format logs a warning (once per format), and the texture may not render.
* ASTC: only 2D textures with square blocks (4x4 to 12x12) are supported. `.astc` files hold one mip level.
* DDS: cube maps, texture arrays, volume textures, DXT3 and uncompressed DDS files are not supported.
* Files must be stored bottom row first; the loader doesn't flip them. Files from this package's encoders already are. See [File formats and orientation](file-formats.md#Orientation).
* `DdsEncoder` needs PNG source images, because it flips them before encoding.
* Consoles (Xbox, PlayStation) are a target but haven't been tested yet. In particular, check that raw texture uploads work there, and set the download cache folder to a writable location for each platform.
* `CompressedTextureLoader` and `CompressedImage` use Unity APIs and must be called from the main thread.

## Helpful links

* [astcenc documentation](https://github.com/ARM-software/astc-encoder/tree/main/Docs)
* [DDS file format (Microsoft)](https://learn.microsoft.com/windows/win32/direct3ddds/dx-graphics-dds-pguide)
* [Unity texture formats by platform](https://docs.unity3d.com/Manual/class-TextureImporterOverride.html)
