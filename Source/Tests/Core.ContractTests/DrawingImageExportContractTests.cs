using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed partial class DrawingImageExportContractTests
{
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
