# Changelog
All notable changes to this package will be documented in this file.

The format is based on [Keep a Changelog](http://keepachangelog.com/en/1.0.0/)
and this project adheres to [Semantic Versioning](http://semver.org/spec/v2.0.0.html).

## [0.1.0] - 2026-12-24

### This is the first release of *PreCompressedImageLoader*.

Load GPU-compressed `.astc` and `.dds` files into a `Texture2D` at runtime.

### Added
- `AstcFile`: reads ASTC headers and creates a `Texture2D` for block sizes 4x4 to 12x12.
- `DdsFile`: reads DDS and DX10 headers and creates a `Texture2D` for DXT1/DXT5/BC4/BC5/BC6H/BC7, with mip chains.
- `CompressedTexture`: detects the format and creates textures from bytes or files. Files are read with `AsyncReadManager` straight into the texture's buffer, without a managed copy.
- `CompressedTextureLoader`: downloads files to a disk cache, sharing one download between concurrent requests.
- `CompressedImage`: uGUI component that shows a downloaded texture. DDS mip levels are skipped by default.
- `AstcEncoder`: wraps Arm astcenc to encode and decode ASTC files.
- `DdsEncoder`: wraps nvcompress (NVIDIA Texture Tools 3) to encode BC1/BC3/BC4/BC5/BC7 DDS files.
- `EncoderTools`: finds and checks the tools via the configured path, `ASTCENC_PATH`/`NVCOMPRESS_PATH`, `PATH` and default install locations. The Encoding assembly has no UnityEngine references.
- Encoder Setup window (**Tools > PreCompressed Image Loader > Encoder Setup**) and `EncoderToolSettings` for per-machine tool paths.
- Files are stored bottom row first, so the loader never flips them. The encoders handle this: astcenc with `-yflip`, and nvcompress with a lossless flip of the source PNG.
- Edit Mode tests for header parsing, file loading, PNG flipping, cache paths and finding tools, plus round-trip encoder tests (including upright checks for ASTC, BC3 and BC7) that are skipped when a tool isn't installed.
