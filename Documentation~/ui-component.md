# Showing images in uGUI

`CompressedImage` (in the `PreCompressedImageLoader.UI` namespace) loads a file through `CompressedTextureLoader` and shows it in the `Image` component on the same GameObject.

## Setup

1. Add an **Image** to a GameObject.
2. Add **Compressed Image**.
3. Optionally, set **Url** in the Inspector. The file loads on `Start`.

Or set it up from code:

```csharp
using PreCompressedImageLoader.UI;

var image = gameObject.AddComponent<CompressedImage>();
image.Loader = myLoader;                  // optional; defaults to CompressedTextureLoader.Default
image.LoadCompleted += status => Debug.Log($"Image load: {status}");

ImageLoadStatus result = await image.LoadAsync("astc/hat_icon.astc");
```

## Behaviour

* `LoadAsync` returns, and `LoadCompleted` reports, one of `Succeeded`, `Failed` or `Canceled`. Errors are logged, not thrown.
* If you start a new load while one is running, the first load is cancelled. Only the newest load updates the image and raises `LoadCompleted`.
* `Cancel()` stops the current load and keeps the image already shown. `Clear()` stops loading and removes the image.
* The component owns the texture and sprite it creates. It destroys them when a new image loads, when you call `Clear()` and when it is destroyed.
* DDS mip levels are skipped by default, since UI images are usually drawn near their native size. That saves about a quarter of the texture memory. To keep them, set `Options = new TextureLoadOptions()`.

## Inspector properties

| **Property** | **Description** |
|---|---|
| **Url** | File to load on `Start`. Relative URLs use the loader's `BaseUrl`. |
| **Pixels Per Unit** | Pixels per unit of the sprite created for the texture. |
