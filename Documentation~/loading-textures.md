# Loading textures

You can create a texture from bytes you already have, or from a file on disk. `CompressedTexture` detects the format from the file's magic number, so the same call handles both ASTC and DDS.

## From bytes

```csharp
using PreCompressedImageLoader;

byte[] data = GetBytesFromSomewhere();
Texture2D texture = CompressedTexture.Create(data);
```

If you know the format, call `AstcFile.CreateTexture(data)` or `DdsFile.CreateTexture(data)` directly.

## From a file

```csharp
Texture2D texture = await CompressedTexture.LoadFileAsync(path);
```

Prefer this to reading the file into a `byte[]` yourself. Only the header is read into managed memory; the block data is read in the background by `AsyncReadManager`, straight into the texture's own buffer. That avoids a managed copy of every file, which matters on mobile because Unity's managed heap doesn't shrink once it grows.

Call `LoadFileAsync` from the main thread. If no name is set in the options, the texture is named after the file. `CompressedTextureLoader.LoadAsync` reads cached files the same way.

## Checking data first

To check data without creating a texture, use these methods:

```csharp
CompressedFileFormat format = CompressedTexture.Detect(data);   // Astc, Dds or Unknown
bool ok = CompressedTexture.IsValid(data);                      // complete and supported

if (AstcFile.TryReadHeader(data, out AstcHeader astc))
    Debug.Log($"{astc.Width}x{astc.Height} {astc.Format}");

if (DdsFile.TryReadHeader(data, out DdsHeader dds))
    Debug.Log($"{dds.Width}x{dds.Height} {dds.Format}, {dds.MipCount} mips");
```

## Options

Pass a `TextureLoadOptions` object to control how the texture is created:

```csharp
var options = new TextureLoadOptions
{
    IsLinear = true,                 // normal maps and other data textures
    MakeNoLongerReadable = false,  // keep the CPU copy
    LoadMipmaps = false,           // DDS: only load the top level
    WrapMode = TextureWrapMode.Repeat,
};

Texture2D texture = CompressedTexture.Create(data, options);
```

See the [API reference](api-reference.md#TextureLoadOptions) for every option.

## Ownership and errors

* You own the returned texture. Call `Destroy` on it when you no longer need it.
* Invalid, truncated or unsupported data throws a `CompressedTextureException`. Its message names the problem, such as a missing magic number, a truncated mip chain or an unsupported block size.
