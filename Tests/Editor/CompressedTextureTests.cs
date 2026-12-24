using System;
using System.Collections;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PreCompressedImageLoader.Tests
{
    public class AstcFileTests
    {
        internal static byte[] MakeAstc(int blockX, int blockY, int width, int height, int extraBytes = 0)
        {
            int blocks = ((width + blockX - 1) / blockX) * ((height + blockY - 1) / blockY);
            var data = new byte[AstcFile.HeaderSize + blocks * 16 + extraBytes];
            data[0] = 0x13; data[1] = 0xAB; data[2] = 0xA1; data[3] = 0x5C;
            data[4] = (byte)blockX; data[5] = (byte)blockY; data[6] = 1;
            data[7] = (byte)width; data[8] = (byte)(width >> 8); data[9] = (byte)(width >> 16);
            data[10] = (byte)height; data[11] = (byte)(height >> 8); data[12] = (byte)(height >> 16);
            data[13] = 1;
            return data;
        }

        [Test]
        public void ReadHeader_ParsesSizeAndBlockFormat()
        {
            var header = AstcFile.ReadHeader(MakeAstc(8, 8, 300, 70000));

            Assert.AreEqual(300, header.Width);
            Assert.AreEqual(70000, header.Height);
            Assert.AreEqual(TextureFormat.ASTC_8x8, header.Format);
            Assert.AreEqual(38 * 8750 * 16, header.DataSize);
        }

        [TestCase(4, TextureFormat.ASTC_4x4)]
        [TestCase(5, TextureFormat.ASTC_5x5)]
        [TestCase(6, TextureFormat.ASTC_6x6)]
        [TestCase(8, TextureFormat.ASTC_8x8)]
        [TestCase(10, TextureFormat.ASTC_10x10)]
        [TestCase(12, TextureFormat.ASTC_12x12)]
        public void ReadHeader_MapsEveryBlockSize(int block, TextureFormat expected)
        {
            Assert.AreEqual(expected, AstcFile.ReadHeader(MakeAstc(block, block, 64, 64)).Format);
        }

        [Test]
        public void IsValid_RejectsMissingMagic()
        {
            var data = MakeAstc(6, 6, 64, 64);
            data[0] = 0;
            Assert.IsFalse(AstcFile.IsValid(data));
            Assert.AreEqual(CompressedFileFormat.Unknown, CompressedTexture.Detect(data));
        }

        [Test]
        public void IsValid_RejectsTruncatedData()
        {
            var data = MakeAstc(6, 6, 64, 64);
            Array.Resize(ref data, data.Length - 1);
            Assert.IsFalse(AstcFile.IsValid(data));
        }

        [Test]
        public void IsValid_RejectsNullAndShortData()
        {
            Assert.IsFalse(AstcFile.IsValid(null));
            Assert.IsFalse(AstcFile.IsValid(new byte[8]));
        }

        [Test]
        public void IsValid_RejectsNonSquareAnd3DBlocks()
        {
            Assert.IsFalse(AstcFile.IsValid(MakeAstc(6, 5, 64, 64)));

            var data = MakeAstc(6, 6, 64, 64);
            data[6] = 3;
            Assert.IsFalse(AstcFile.IsValid(data));
        }

        [Test]
        public void Detect_FindsAstc()
        {
            Assert.AreEqual(CompressedFileFormat.Astc, CompressedTexture.Detect(MakeAstc(6, 6, 64, 64)));
        }
    }

    public class DdsFileTests
    {
        internal static byte[] MakeDds(string fourCC, int width, int height, int mipCount, int blockSize, byte fill = 0)
        {
            int dataSize = 0;
            for (int level = 0; level < mipCount; level++)
            {
                int levelWidth = Math.Max(1, width >> level);
                int levelHeight = Math.Max(1, height >> level);
                dataSize += Math.Max(1, (levelWidth + 3) / 4) * Math.Max(1, (levelHeight + 3) / 4) * blockSize;
            }

            var data = new byte[DdsFile.HeaderSize + dataSize];
            WriteUInt(data, 0, DdsFile.Magic);
            WriteUInt(data, 4, 124);
            WriteUInt(data, 8, 0x1 | 0x2 | 0x4 | 0x1000 | (mipCount > 1 ? 0x20000u : 0u));
            WriteUInt(data, 12, (uint)height);
            WriteUInt(data, 16, (uint)width);
            WriteUInt(data, 28, (uint)mipCount);
            WriteUInt(data, 76, 32);
            WriteUInt(data, 80, 0x4);
            for (int i = 0; i < 4; i++)
            {
                data[84 + i] = (byte)fourCC[i];
            }

            for (int i = DdsFile.HeaderSize; i < data.Length; i++)
            {
                data[i] = fill;
            }

            return data;
        }

        private static void WriteUInt(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)value;
            data[offset + 1] = (byte)(value >> 8);
            data[offset + 2] = (byte)(value >> 16);
            data[offset + 3] = (byte)(value >> 24);
        }

        [Test]
        public void ReadHeader_ParsesDxt1AndDxt5()
        {
            var dxt1 = DdsFile.ReadHeader(MakeDds("DXT1", 64, 32, 1, 8));
            Assert.AreEqual(64, dxt1.Width);
            Assert.AreEqual(32, dxt1.Height);
            Assert.AreEqual(TextureFormat.DXT1, dxt1.Format);
            Assert.AreEqual(8, dxt1.BlockSize);

            var dxt5 = DdsFile.ReadHeader(MakeDds("DXT5", 64, 32, 7, 16));
            Assert.AreEqual(TextureFormat.DXT5, dxt5.Format);
            Assert.AreEqual(7, dxt5.MipCount);
        }

        [Test]
        public void ReadHeader_ReadsDx10Bc7()
        {
            var basic = MakeDds("DX10", 16, 16, 1, 16);
            var data = new byte[basic.Length + DdsFile.Dx10HeaderSize];
            Buffer.BlockCopy(basic, 0, data, 0, DdsFile.HeaderSize);
            WriteUInt(data, 128, 98); // BC7_UNORM
            WriteUInt(data, 132, 3);  // TEXTURE2D
            WriteUInt(data, 140, 1);  // array size

            var header = DdsFile.ReadHeader(data);
            Assert.AreEqual(TextureFormat.BC7, header.Format);
            Assert.AreEqual(148, header.DataOffset);
        }

        [Test]
        public void IsValid_RejectsTruncatedMipChain()
        {
            var data = MakeDds("DXT5", 64, 64, 7, 16);
            Array.Resize(ref data, data.Length - 16);
            Assert.IsFalse(DdsFile.IsValid(data));
        }

        [Test]
        public void IsValid_RejectsDxt3()
        {
            Assert.IsFalse(DdsFile.IsValid(MakeDds("DXT3", 16, 16, 1, 16)));
        }

        [Test]
        public void CreateTexture_LoadsDx10Bc7()
        {
            if (!SystemInfo.SupportsTextureFormat(TextureFormat.BC7))
            {
                Assert.Ignore("BC7 not supported on this GPU.");
            }

            var basic = MakeDds("DX10", 16, 16, 1, 16);
            var data = new byte[basic.Length + DdsFile.Dx10HeaderSize];
            Buffer.BlockCopy(basic, 0, data, 0, DdsFile.HeaderSize);
            WriteUInt(data, 128, 98); // BC7_UNORM
            WriteUInt(data, 140, 1);

            var texture = DdsFile.CreateTexture(data);
            try
            {
                Assert.AreEqual(TextureFormat.BC7, texture.format);
                Assert.AreEqual(16, texture.width);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void CreateTexture_LoadsDxt5WithMips()
        {
            if (!SystemInfo.SupportsTextureFormat(TextureFormat.DXT5))
            {
                Assert.Ignore("DXT5 not supported on this GPU.");
            }

            var texture = DdsFile.CreateTexture(MakeDds("DXT5", 64, 32, 7, 16, 0x7F));
            try
            {
                Assert.AreEqual(64, texture.width);
                Assert.AreEqual(32, texture.height);
                Assert.AreEqual(TextureFormat.DXT5, texture.format);
                Assert.AreEqual(7, texture.mipmapCount);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void CreateTexture_LoadMipmapsFalseLoadsOneLevel()
        {
            if (!SystemInfo.SupportsTextureFormat(TextureFormat.DXT1))
            {
                Assert.Ignore("DXT1 not supported on this GPU.");
            }

            var options = new TextureLoadOptions { LoadMipmaps = false };
            var texture = DdsFile.CreateTexture(MakeDds("DXT1", 64, 64, 7, 8), options);
            try
            {
                Assert.AreEqual(1, texture.mipmapCount);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }
    }

    public class CompressedTextureLoaderTests
    {
        [Test]
        public void DefaultCacheKey_UsesHostAndPathWithoutQuery()
        {
            const string url = "https://cdn.example.com/images/astc/hat_icon.astc?v=2#x";
            string key = CompressedTextureLoader.GetDefaultCacheKey(url);
            Assert.AreEqual(Path.Combine("cdn.example.com", "images", "astc", "hat_icon.astc"), key);
        }

        [Test]
        public void DefaultCacheKey_DropsDotSegments()
        {
            Assert.AreEqual(Path.Combine("a", "b.dds"), CompressedTextureLoader.GetDefaultCacheKey("../a/./b.dds"));
        }

        [Test]
        public void ResolveUrl_PrefixesRelativeUrlsOnly()
        {
            var loader = new CompressedTextureLoader(Path.Combine(Path.GetTempPath(), "ct-tests"))
            {
                BaseUrl = "https://cdn.example.com/images/",
            };

            Assert.AreEqual("https://cdn.example.com/images/astc/a.astc", loader.ResolveUrl("/astc/a.astc"));
            Assert.AreEqual("https://other.example.com/a.dds", loader.ResolveUrl("https://other.example.com/a.dds"));
        }

        [Test]
        public void GetCachePath_StaysInsideCacheDirectory()
        {
            string root = Path.Combine(Path.GetTempPath(), "ct-tests");
            var loader = new CompressedTextureLoader(root) { CacheKeySelector = _ => "../escape.dds" };

            Assert.Throws<ArgumentException>(() => loader.GetCachePath("x.dds"));
        }
    }

    public class FileLoadTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            string name = "pcil-file-tests-" + Guid.NewGuid().ToString("N");
            _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), name)).FullName;
        }

        [TearDown]
        public void TearDown() => Directory.Delete(_root, true);

        private string Write(string name, byte[] data)
        {
            string path = Path.Combine(_root, name);
            File.WriteAllBytes(path, data);
            return path;
        }

        private static IEnumerator WaitUntilDone(Task task)
        {
            while (!task.IsCompleted)
            {
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator LoadFileAsync_ReadsBlockDataIntoTexture()
        {
            if (!SystemInfo.SupportsTextureFormat(TextureFormat.DXT5))
            {
                Assert.Ignore("DXT5 not supported on this GPU.");
            }

            var data = DdsFileTests.MakeDds("DXT5", 64, 32, 7, 16);
            for (int i = DdsFile.HeaderSize; i < data.Length; i++)
            {
                data[i] = (byte)(i * 31);
            }

            var options = new TextureLoadOptions { MakeNoLongerReadable = false };
            var load = CompressedTexture.LoadFileAsync(Write("pattern.dds", data), options);
            yield return EncoderToolsTests.Wait(load);

            var texture = load.Result;
            try
            {
                Assert.AreEqual("pattern.dds", texture.name);
                Assert.AreEqual(7, texture.mipmapCount);
                var raw = texture.GetRawTextureData<byte>().ToArray();
                CollectionAssert.AreEqual(new ArraySegment<byte>(data, DdsFile.HeaderSize, raw.Length).ToArray(), raw);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [UnityTest]
        public IEnumerator LoadFileAsync_TruncatedFileThrows()
        {
            var data = DdsFileTests.MakeDds("DXT1", 64, 64, 1, 8);
            Array.Resize(ref data, data.Length - 8);

            var load = CompressedTexture.LoadFileAsync(Write("short.dds", data));
            yield return WaitUntilDone(load);

            Assert.IsInstanceOf<CompressedTextureException>(load.Exception?.GetBaseException());
        }

        [UnityTest]
        public IEnumerator LoadFileAsync_UnknownFormatThrows()
        {
            var load = CompressedTexture.LoadFileAsync(Write("x.png", new byte[64]));
            yield return WaitUntilDone(load);

            Assert.IsInstanceOf<CompressedTextureException>(load.Exception?.GetBaseException());
        }

        [UnityTest]
        public IEnumerator LoadFileAsync_CancelledTokenThrows()
        {
            var cancelled = new CancellationTokenSource();
            cancelled.Cancel();

            string path = Write("a.dds", DdsFileTests.MakeDds("DXT1", 16, 16, 1, 8));
            var load = CompressedTexture.LoadFileAsync(path, cancellationToken: cancelled.Token);
            yield return WaitUntilDone(load);

            Assert.IsTrue(load.IsCanceled || load.Exception?.GetBaseException() is OperationCanceledException);
        }
    }
}
