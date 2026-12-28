using System.Numerics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed partial class GpuMeshCacheTests
{
    private sealed class Resource : IDisposable
    {
        public int Disposals;
        public void Dispose() => Disposals++;
    }

    [TestMethod]
    public void ResidentCacheIsBoundedLruAndDisposesEveryOwnedResource()
    {
        var diagnostics = new GpuMeshUploadDiagnostics();
        var cache = new GpuMeshResourceCache<Resource>(GpuMeshResourceKind.Geometry, diagnostics, 20, 2);
        var a = cache.GetOrCreate(1, 10, () => new());
        var b = cache.GetOrCreate(2, 10, () => new());
        Assert.AreSame(a, cache.GetOrCreate(1, 10, () => throw new Exception("Must reuse")));
        var c = cache.GetOrCreate(3, 10, () => new());
        Assert.AreEqual(1, b.Disposals);
        Assert.AreEqual(0, a.Disposals);
        Assert.AreEqual(3L, diagnostics.GeometryUploads);
        Assert.AreEqual(1L, diagnostics.CacheHits);
        Assert.AreEqual(1L, diagnostics.Evictions);
        Assert.AreEqual(20L, diagnostics.ResidentBytes);
        cache.Dispose();
        cache.Dispose();
        Assert.AreEqual(1, a.Disposals);
        Assert.AreEqual(1, c.Disposals);
        Assert.AreEqual(0L, diagnostics.ResidentBytes);
        Assert.AreEqual(0, diagnostics.ResidentResources);
        Assert.ThrowsExactly<ObjectDisposedException>(() => cache.GetOrCreate(1, 10, () => new()));
    }

    [TestMethod]
    public void FailedUploadsDoNotPublishEntriesAndLostContextsAbandonNames()
    {
        var diagnostics = new GpuMeshUploadDiagnostics();
        using var cache = new GpuMeshResourceCache<Resource>(GpuMeshResourceKind.Texture, diagnostics, 10);
        Assert.ThrowsExactly<InvalidOperationException>(() => cache.GetOrCreate(1, 4, () => throw new InvalidOperationException()));
        Assert.AreEqual(0L, diagnostics.UploadedBytes);
        Assert.AreEqual(0, diagnostics.ResidentResources);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => cache.GetOrCreate(1, 11, () => new()));
        var old = cache.GetOrCreate(1, 4, () => new());
        cache.Clear(false);
        Assert.AreEqual(0, old.Disposals);
        Assert.AreEqual(0L, diagnostics.ResidentBytes);
        var fresh = cache.GetOrCreate(1, 4, () => new());
        Assert.AreNotSame(old, fresh);
        cache.Clear();
        Assert.AreEqual(1, fresh.Disposals);
    }
}
