using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class NativeImageCacheContractTests
{
    private sealed class Resource : IDisposable
    {
        public int Releases;
        public void Dispose() => Releases++;
    }
    private static DrawingImage Image() => DrawingImage.FromRgba32(1, 1, new byte[4]);
    [TestMethod]
    public void UploadsAreReusedAndEvictionCannotReleaseAnActiveFrameLease()
    {
        using var cache = new DrawingNativeImageCache<Resource>(4);
        var source = Image(); var uploads = 0;
        Resource Create(DrawingImage _) { uploads++; return new Resource(); }
        using var first = cache.Acquire(source, Create);
        var resource = first.Value;
        using var second = cache.Acquire(source, Create);
        Assert.AreEqual(1, uploads); Assert.AreSame(resource, second.Value);
        using var replacement = cache.Acquire(Image(), Create);
        Assert.AreEqual(0, resource.Releases);
        first.Dispose(); Assert.AreEqual(0, resource.Releases);
        second.Dispose(); Assert.AreEqual(1, resource.Releases);
        var retained = replacement.Value;
        cache.Clear(); Assert.AreEqual(0, retained.Releases);
        replacement.Dispose(); Assert.AreEqual(1, retained.Releases);
    }
    [TestMethod]
    public void OversizedUploadsBelongOnlyToTheirFrameAndDisposeIsIdempotent()
    {
        using var cache = new DrawingNativeImageCache<Resource>(1);
        var source = Image();
        using var first = cache.Acquire(source, _ => new Resource());
        using var second = cache.Acquire(source, _ => new Resource());
        Assert.AreNotSame(first.Value, second.Value);
        var resource = first.Value;
        cache.Dispose(); Assert.AreEqual(0, resource.Releases);
        first.Dispose(); first.Dispose(); Assert.AreEqual(1, resource.Releases);
        Assert.ThrowsExactly<ObjectDisposedException>(() => cache.Acquire(source, _ => new Resource()));
    }

    [TestMethod]
    public void PresentationSnapshotsBypassPersistentUploadCache()
    {
        using var cache = new DrawingNativeImageCache<Resource>();
        var source = DrawingImage.FromOwnedRgba32(1, 1, new byte[4], isTransient: true);
        var first = cache.Acquire(source, _ => new Resource()); var resource = first.Value;
        first.Dispose(); Assert.AreEqual(1, resource.Releases);
        using var next = cache.Acquire(source, _ => new Resource());
        Assert.AreNotSame(resource, next.Value);
    }
}
