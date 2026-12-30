using System.Buffers.Binary;
using System.IO.Compression;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed partial class DrawingImageExportContractTests
{
    [TestMethod]
    public void PngCompressionPreservesStraightRgbaAndBypassesPlatformEncoder()
    {
        var pixels = Enumerable.Range(0, 64 * 64)
            .SelectMany(i => new byte[] { (byte)i, 44, 211, (byte)(i % 5 == 0 ? 0 : 255) }).ToArray();
        var image = DrawingImage.FromRgba32(64, 64, pixels);
        var original = image.EncodePng();
        Assert.AreEqual(CompressionLevel.Optimal, new DrawingImageEncodeOptions().PngCompression);
        CollectionAssert.AreEqual(original, image.Encode());
        foreach (var level in Enum.GetValues<CompressionLevel>())
        {
            var png = image.Encode(new DrawingImageEncodeOptions { PngCompression = level }, new UnexpectedEncoder());
            if (level == CompressionLevel.Optimal) CollectionAssert.AreEqual(original, png);
            if (level == CompressionLevel.NoCompression) Assert.IsTrue(png.Length > original.Length);

            using var payload = new MemoryStream();
            for (int start = 8, length; start < png.Length; start += length + 12)
            {
                length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(start));
                if (png.AsSpan(start + 4, 4).SequenceEqual("IDAT"u8))
                    payload.Write(png, start + 8, length);
            }
            payload.Position = 0;
            using var inflate = new ZLibStream(payload, CompressionMode.Decompress);
            var decoded = new byte[pixels.Length];
            for (var y = 0; y < 64; y++)
            {
                Assert.AreEqual(0, inflate.ReadByte());
                inflate.ReadExactly(decoded.AsSpan(y * 256, 256));
            }
            Assert.AreEqual(-1, inflate.ReadByte());
            CollectionAssert.AreEqual(pixels, decoded, level.ToString());
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new DrawingImageEncodeOptions { PngCompression = (CompressionLevel)4 });
    }

    private sealed class UnexpectedEncoder : IDrawingImageEncoder
    {
        public void Save(DrawingImage image, Stream destination, DrawingImageEncodeOptions options)
            => Assert.Fail("PNG must ignore the platform encoder.");
    }

    [TestMethod]
    public void ExportLeavesTheStreamOpenAndPropagatesWriteFailures()
    {
        var image = DrawingImage.FromRgba32(1, 1, new byte[] { 1, 2, 3, 255 });
        using var stream = new MemoryStream(); stream.WriteByte(42); image.Save(stream);
        Assert.IsTrue(stream.CanWrite); Assert.AreEqual(42, stream.ToArray()[0]);
        using var failing = new FailingStream();
        Assert.ThrowsExactly<IOException>(() => image.Save(failing));
        Assert.IsFalse(failing.Closed);
    }
    [TestMethod]
    public void InvalidExportOptionsAreRejectedBeforeEncoding()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingImageEncodeOptions((DrawingImageEncoding)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingImageEncodeOptions(quality: 0));
        Assert.ThrowsExactly<ArgumentException>(() => new DrawingImageEncodeOptions(DrawingImageEncoding.Jpeg, background: Colors.Transparent));
        using var readOnly = new MemoryStream(new byte[1], false);
        Assert.ThrowsExactly<ArgumentException>(() => DrawingImage.FromRgba32(1, 1, new byte[4]).Save(readOnly));
    }
    private sealed class FailingStream : Stream
    {
        public bool Closed;
        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => 0; public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("destination failed");
        protected override void Dispose(bool disposing) { Closed = true; base.Dispose(disposing); }
    }
}
