using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using PreCompressedImageLoader.Encoding;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PreCompressedImageLoader.Tests
{
    public class EncoderToolsTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "ct-encoder-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        private static string Exe(string name)
        {
            return Application.platform == RuntimePlatform.WindowsEditor ? name + ".exe" : name;
        }

        [Test]
        public void Find_ConfiguredFolderSearchesBinSubfolder()
        {
            string bin = Directory.CreateDirectory(Path.Combine(_root, "bin")).FullName;
            string exe = Path.Combine(bin, Exe("astcenc-sse2"));
            File.WriteAllText(exe, string.Empty);

            Assert.AreEqual(Path.GetFullPath(exe), EncoderTools.Find(EncoderTool.Astcenc, _root));
        }

        [Test]
        public void Find_ConfiguredFolderPrefersFastestBuild()
        {
            File.WriteAllText(Path.Combine(_root, Exe("astcenc-sse2")), string.Empty);
            File.WriteAllText(Path.Combine(_root, Exe("astcenc-avx2")), string.Empty);

            StringAssert.EndsWith(Exe("astcenc-avx2"), EncoderTools.Find(EncoderTool.Astcenc, _root));
        }

        [Test]
        public void Find_ConfiguredFileIsUsedAsIs()
        {
            string exe = Path.Combine(_root, "my-astcenc-build");
            File.WriteAllText(exe, string.Empty);

            Assert.AreEqual(Path.GetFullPath(exe), EncoderTools.Find(EncoderTool.Astcenc, exe));
        }

        [UnityTest]
        public IEnumerator CheckAsync_MissingConfiguredPathIsNotAvailable()
        {
            string missing = Path.Combine(_root, "nothing-here");
            var task = EncoderTools.CheckAsync(EncoderTool.Astcenc, missing);
            yield return Wait(task);

            Assert.IsFalse(task.Result.IsAvailable);
            StringAssert.Contains(missing, task.Result.Problem);
        }

        [UnityTest]
        public IEnumerator CheckAsync_FileThatIsNotTheToolIsNotAvailable()
        {
            string fake = Path.Combine(_root, Exe("astcenc"));
            File.WriteAllText(fake, "not a program");

            var task = EncoderTools.CheckAsync(EncoderTool.Astcenc, fake);
            yield return Wait(task);

            Assert.IsFalse(task.Result.IsAvailable);
            Assert.IsNotNull(task.Result.Problem);
        }

        internal static IEnumerator Wait(Task task)
        {
            while (!task.IsCompleted)
            {
                yield return null;
            }

            if (task.IsFaulted)
            {
                throw task.Exception.GetBaseException();
            }
        }
    }

    /// <summary>Round trips through the real tools. Skipped when a tool isn't installed.</summary>
    public class EncoderIntegrationTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "ct-encoder-it-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        /// <summary>64x64 PNG: red top-left quadrant, everything else blue.</summary>
        private string WriteTestPng()
        {
            var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            try
            {
                var pixels = new Color32[64 * 64];
                for (int y = 0; y < 64; y++)
                {
                    for (int x = 0; x < 64; x++)
                    {
                        bool isTopLeft = x < 32 && y >= 32;
                        pixels[y * 64 + x] = isTopLeft ? new Color32(255, 0, 0, 255) : new Color32(0, 0, 255, 255);
                    }
                }

                texture.SetPixels32(pixels);
                texture.Apply();

                string path = Path.Combine(_root, "source.png");
                File.WriteAllBytes(path, texture.EncodeToPNG());
                return path;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [UnityTest]
        public IEnumerator Astcenc_EncodesValidAstc()
        {
            var check = EncoderTools.CheckAsync(EncoderTool.Astcenc);
            yield return EncoderToolsTests.Wait(check);
            if (!check.Result.IsAvailable)
            {
                Assert.Ignore(check.Result.Problem);
            }

            string output = Path.Combine(_root, "out", "icon.astc");
            var encode = new AstcEncoder(check.Result.Path).EncodeAsync(WriteTestPng(), output,
                new AstcEncodeOptions { BlockSize = AstcBlockSize.Block4x4, Quality = AstcQuality.Fastest });
            yield return EncoderToolsTests.Wait(encode);

            var header = AstcFile.ReadHeader(File.ReadAllBytes(output));
            Assert.AreEqual(64, header.Width);
            Assert.AreEqual(64, header.Height);
            Assert.AreEqual(TextureFormat.ASTC_4x4, header.Format);
        }

        [UnityTest]
        public IEnumerator Nvcompress_EncodesValidDds()
        {
            var check = EncoderTools.CheckAsync(EncoderTool.Nvcompress);
            yield return EncoderToolsTests.Wait(check);
            if (!check.Result.IsAvailable)
            {
                Assert.Ignore(check.Result.Problem);
            }

            string output = Path.Combine(_root, "out", "icon.dds");
            var encode = new DdsEncoder(check.Result.Path).EncodeAsync(WriteTestPng(), output,
                new DdsEncodeOptions { Format = DdsFormat.Bc3, Quality = DdsQuality.Fast });
            yield return EncoderToolsTests.Wait(encode);

            var header = DdsFile.ReadHeader(File.ReadAllBytes(output));
            Assert.AreEqual(64, header.Width);
            Assert.AreEqual(TextureFormat.DXT5, header.Format);
            Assert.AreEqual(7, header.MipCount);
        }

        [UnityTest]
        public IEnumerator Nvcompress_LoadsUpright([Values(DdsFormat.Bc3, DdsFormat.Bc7)] DdsFormat format)
        {
            var check = EncoderTools.CheckAsync(EncoderTool.Nvcompress);
            yield return EncoderToolsTests.Wait(check);
            if (!check.Result.IsAvailable)
            {
                Assert.Ignore(check.Result.Problem);
            }

            var textureFormat = format == DdsFormat.Bc7 ? TextureFormat.BC7 : TextureFormat.DXT5;
            if (!SystemInfo.SupportsTextureFormat(textureFormat))
            {
                Assert.Ignore($"{textureFormat} not supported on this GPU.");
            }

            string output = Path.Combine(_root, $"upright-{format}.dds");
            var encode = new DdsEncoder(check.Result.Path).EncodeAsync(WriteTestPng(), output,
                new DdsEncodeOptions { Format = format, GenerateMipmaps = false, Quality = DdsQuality.Fast });
            yield return EncoderToolsTests.Wait(encode);

            AssertUpright(DdsFile.CreateTexture(File.ReadAllBytes(output)));
        }

        [UnityTest]
        public IEnumerator Astcenc_LoadsUpright()
        {
            var check = EncoderTools.CheckAsync(EncoderTool.Astcenc);
            yield return EncoderToolsTests.Wait(check);
            if (!check.Result.IsAvailable)
            {
                Assert.Ignore(check.Result.Problem);
            }

            if (!SystemInfo.SupportsTextureFormat(TextureFormat.ASTC_4x4))
            {
                Assert.Ignore("ASTC not supported on this GPU.");
            }

            string output = Path.Combine(_root, "upright.astc");
            var encode = new AstcEncoder(check.Result.Path).EncodeAsync(WriteTestPng(), output,
                new AstcEncodeOptions { BlockSize = AstcBlockSize.Block4x4, Quality = AstcQuality.Fastest });
            yield return EncoderToolsTests.Wait(encode);

            AssertUpright(AstcFile.CreateTexture(File.ReadAllBytes(output)));
        }

        /// <summary>Blits and reads back so any GPU format works. The red quadrant is top-left, i.e. high y.</summary>
        private static void AssertUpright(Texture2D texture)
        {
            var target = RenderTexture.GetTemporary(
                texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var readback = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(texture, target);
                RenderTexture.active = target;
                readback.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                readback.Apply();

                Color topLeft = readback.GetPixel(8, texture.height - 8);
                Color bottomLeft = readback.GetPixel(8, 8);
                string message = $"Top-left should be red; got {topLeft}. The image is probably upside down.";
                Assert.Greater(topLeft.r, 0.8f, message);
                Assert.Greater(bottomLeft.b, 0.8f, $"Bottom-left should be blue; got {bottomLeft}.");
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(readback);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }
    }

    public class PngFlipTests
    {
        private static byte[] MakePng(TextureFormat format, int width, int height)
        {
            var texture = new Texture2D(width, height, format, false);
            try
            {
                var pixels = new Color32[width * height];
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        byte red = (byte)(x * 7);
                        byte green = (byte)(y * 11);
                        byte blue = (byte)((x + y) * 3);
                        pixels[y * width + x] = new Color32(red, green, blue, (byte)(255 - y));
                    }
                }

                texture.SetPixels32(pixels);
                texture.Apply();
                return texture.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static Color32[] Decode(byte[] png)
        {
            var texture = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(texture.LoadImage(png), "Unity couldn't decode the PNG.");
                return texture.GetPixels32();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [TestCase(TextureFormat.RGBA32, 37, 23)]
        [TestCase(TextureFormat.RGB24, 64, 64)]
        [TestCase(TextureFormat.RGBA32, 1, 5)]
        public void Flip_ReversesRows(TextureFormat format, int width, int height)
        {
            byte[] png = MakePng(format, width, height);
            var original = Decode(png);
            var flipped = Decode(PngFlip.Flip(png));

            Assert.AreEqual(original.Length, flipped.Length);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    var expected = original[y * width + x];
                    Assert.AreEqual(expected, flipped[(height - 1 - y) * width + x], $"Pixel ({x}, {y})");
                }
            }
        }

        [Test]
        public void Flip_TwiceGivesOriginalPixels()
        {
            byte[] png = MakePng(TextureFormat.RGBA32, 40, 30);
            CollectionAssert.AreEqual(Decode(png), Decode(PngFlip.Flip(PngFlip.Flip(png))));
        }

        [Test]
        public void Flip_RejectsNonPng()
        {
            Assert.Throws<InvalidDataException>(() => PngFlip.Flip(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }));
        }
    }
}
