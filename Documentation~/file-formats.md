# File formats and orientation

## ASTC (.astc)

An `.astc` file is a 16-byte header followed by 128-bit blocks:

| **Offset** | **Size** | **Field** |
|---|---|---|
| 0 | 4 | Magic `13 AB A1 5C` |
| 4 | 3 | Block width, height and depth |
| 7 | 3 | Image width (24-bit, little-endian) |
| 10 | 3 | Image height |
| 13 | 3 | Image depth |
| 16 | ... | Blocks, row by row |

The loader requires the magic number, a square 2D block size that Unity supports (4x4, 5x5, 6x6, 8x8, 10x10 or 12x12) and enough data for every block. The texture format comes from the block size in the header.

## DDS (.dds)

A `.dds` file is a 128-byte header (the `"DDS "` magic plus `DDS_HEADER`), optionally a 20-byte `DDS_HEADER_DXT10`, then each mip level from largest to smallest.

| **Identifier in the file** | **Unity format** | **Bytes per 4x4 block** |
|---|---|---|
| `DXT1` / DXGI 70-72 | `DXT1` | 8 |
| `DXT5` / DXGI 76-78 | `DXT5` | 16 |
| `ATI1`, `BC4U` / DXGI 79-80 | `BC4` | 8 |
| `ATI2`, `BC5U` / DXGI 82-83 | `BC5` | 16 |
| DXGI 94-95 | `BC6H` | 16 |
| DXGI 97-99 | `BC7` | 16 |

The mip count comes from the header, but never exceeds a full mip chain for the image size. Set `LoadMipmaps = false` to load only the top level.

<a name="Orientation"></a>

## Orientation

Unity uploads texture data starting from the bottom row of pixels, on every platform. Most image tools write the top row first.

**The rule: files are stored bottom row first, and the loader never flips.** Orientation is handled once, when the file is encoded, so loading is a straight copy for every format:

| **Format** | **How it's flipped** |
|---|---|
| ASTC | `AstcEncoder` passes `-yflip` to astcenc. |
| DDS (all BC formats, including BC7) | `DdsEncoder` flips the source PNG before running nvcompress, which can't flip images itself. The flip is lossless: it reverses the pixel rows without changing any pixel values. |

Flipping before compression is the only approach that works for every format. ASTC and BC6H/BC7 blocks can't be flipped after compression without decoding and re-encoding them.

DDS files made by other tools, such as standard nvcompress or texconv output, store the top row first and load upside down. Re-encode them with `DdsEncoder`, or flip the source image first.

## Picking a format per platform

| **Platform** | **Format** |
|---|---|
| iOS, Android, Apple silicon Macs | ASTC |
| Windows, Linux, Intel Macs | DDS (BC7 for color with alpha, BC1/BC3 for smaller files) |
| Xbox, PlayStation | DDS. Consoles don't support ASTC; BC7 is the usual choice. |
| Nintendo Switch | ASTC or DDS |

Use `SystemInfo.SupportsTextureFormat` to decide which file to request:

```csharp
string ext = SystemInfo.SupportsTextureFormat(TextureFormat.ASTC_6x6) ? "astc" : "dds";
Texture2D icon = await loader.LoadAsync($"{ext}/hat_icon.{ext}");
```
