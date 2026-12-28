using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingCachedLayerLifetimeContractTests
{
    private sealed class Resource : IDisposable
    {
        internal int Releases;
        public void Dispose() => Releases++;
    }
    private static EffectLayerKey Key(DrawingElement owner) => new(owner, ((IDrawingRenderRevision)owner).EffectEpoch, 1);
    private static DrawingPanel Owner() { var owner = new DrawingPanel { CacheMode = new BitmapCache() }; owner.OnLoaded(); return owner; }
    [TestMethod]
    public void CallerSuppliedEpochRemainsIndependentOfTheOwnerRevision()
    {
        using var owner = Owner(); var store = new DrawingCachedLayerStore<Resource>();
        var key = new EffectLayerKey(owner, 42, 1); var value = new Resource();
        store.Set(key, 1, value);
        Assert.IsTrue(store.TryGet(new EffectLayerKey(owner, 42, 1), 1, out var retained)); Assert.AreSame(value, retained);
        Assert.IsFalse(store.TryGet(new EffectLayerKey(owner, 43, 1), 1, out _));
        owner.ReleaseDrawingResources(); Assert.AreEqual(1, value.Releases);
    }

    [TestMethod]
    public void UnloadReleasesWithoutDisposingAndRemountRecordsAgain()
    {
        using var owner = Owner(); var store = new DrawingCachedLayerStore<Resource>();
        var first = new Resource(); store.Set(Key(owner), 1, first);
        owner.OnUnloaded(); Assert.AreEqual(1, first.Releases); Assert.IsFalse(owner.IsDisposed);
        Assert.IsFalse(store.TryGet(Key(owner), 1, out _));
        owner.OnLoaded(); var second = new Resource(); store.Set(Key(owner), 1, second);
        Assert.IsTrue(store.TryGet(Key(owner), 1, out var retained)); Assert.AreSame(second, retained);
        owner.OnUnloaded(); owner.OnUnloaded(); Assert.AreEqual(1, second.Releases);
    }

    [TestMethod]
    public void ClearingOrReplacingCacheModeRetiresAllBackendStores()
    {
        using var owner = Owner();
        var firstStore = new DrawingCachedLayerStore<Resource>(); var secondStore = new DrawingCachedLayerStore<Resource>();
        var first = new Resource(); var second = new Resource();
        firstStore.Set(Key(owner), 1, first); secondStore.Set(Key(owner), 1, second);
        owner.CacheMode = new BitmapCache { RenderAtScale = 2 };
        Assert.AreEqual(1, first.Releases); Assert.AreEqual(1, second.Releases);
        var replacement = new Resource(); firstStore.Set(Key(owner), 2, replacement);
        owner.CacheMode = null; Assert.AreEqual(1, replacement.Releases);
        owner.Dispose(); Assert.AreEqual(1, first.Releases); Assert.AreEqual(1, replacement.Releases);
    }

    [TestMethod]
    public void ResourceGenerationRetirementRejectsAnInFlightOldRecording()
    {
        using var owner = Owner(); var store = new DrawingCachedLayerStore<Resource>();
        var staleKey = Key(owner); var first = new Resource(); store.Set(staleKey, 1, first);
        owner.ReleaseDrawingResources(); Assert.AreEqual(1, first.Releases);
        var staleRecording = new Resource(); store.Set(staleKey, 1, staleRecording);
        Assert.AreEqual(1, staleRecording.Releases); Assert.IsFalse(store.TryGet(Key(owner), 1, out _));
        var fresh = new Resource(); store.Set(Key(owner), 1, fresh);
        Assert.IsTrue(store.TryGet(Key(owner), 1, out _));
        store.Remove(owner); store.Remove(owner); owner.OnUnloaded(); Assert.AreEqual(1, fresh.Releases);
    }

    [TestMethod]
    public void ThrowingReleaseCannotStrandOtherStoresOrPreventANewGeneration()
    {
        using var owner = Owner();
        var bad = new DrawingCachedLayerStore<Resource>(value => { value.Dispose(); throw new InvalidOperationException("release"); });
        var good = new DrawingCachedLayerStore<Resource>(); var first = new Resource(); var second = new Resource();
        bad.Set(Key(owner), 1, first); good.Set(Key(owner), 1, second);
        Assert.Throws<AggregateException>(owner.ReleaseDrawingResources);
        Assert.AreEqual(1, first.Releases); Assert.AreEqual(1, second.Releases);
        Assert.IsFalse(bad.TryGet(Key(owner), 1, out _)); Assert.IsFalse(good.TryGet(Key(owner), 1, out _));
        var fresh = new Resource(); good.Set(Key(owner), 1, fresh);
        owner.OnUnloaded(); Assert.AreEqual(1, fresh.Releases);
    }

    [TestMethod]
    public void RemovingAParentRetiresDescendantCacheWithoutExplicitDisposal()
    {
        using var scene = new DrawingScene(); using var parent = new DrawingPanel(); using var child = Owner();
        scene.Children.Add(parent); parent.Children.Add(child); scene.OnLoaded();
        var store = new DrawingCachedLayerStore<Resource>(); var value = new Resource(); store.Set(Key(child), 1, value);
        scene.Children.Remove(parent);
        Assert.AreEqual(1, value.Releases); Assert.IsFalse(parent.IsDisposed); Assert.IsFalse(child.IsDisposed);
        scene.Children.Add(parent); var remounted = new Resource(); store.Set(Key(child), 1, remounted);
        Assert.IsTrue(store.TryGet(Key(child), 1, out _));
        scene.OnUnloaded(); Assert.AreEqual(1, remounted.Releases);
    }

    [TestMethod]
    public void DetachedElementsCanBeCollectedWhileTheBackendStoreLives()
    {
        var store = new DrawingCachedLayerStore<Resource>(); var value = new Resource();
        var weak = DetachWithoutDispose(store, value);
        Assert.AreEqual(1, value.Releases);
        for (var i = 0; i < 3 && weak.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(weak.IsAlive, "Backend cache bookkeeping must not retain a removed element.");
        GC.KeepAlive(store);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference DetachWithoutDispose(DrawingCachedLayerStore<Resource> store, Resource value)
    {
        using var scene = new DrawingScene(); var owner = Owner();
        scene.Children.Add(owner); scene.OnLoaded(); store.Set(Key(owner), 1, value);
        scene.Children.Remove(owner); return new WeakReference(owner);
    }

    [TestMethod]
    public void CleanupCallbacksCanRegisterTheNextResourceGeneration()
    {
        using var owner = Owner(); var first = new Resource(); var next = new Resource();
        DrawingCachedLayerStore<Resource>? store = null;
        store = new DrawingCachedLayerStore<Resource>(value =>
        {
            value.Dispose();
            if (ReferenceEquals(value, first)) store!.Set(Key(owner), 1, next);
        });
        store.Set(Key(owner), 1, first);
        owner.ReleaseDrawingResources();
        Assert.AreEqual(1, first.Releases); Assert.AreEqual(0, next.Releases);
        Assert.IsTrue(store.TryGet(Key(owner), 1, out var current)); Assert.AreSame(next, current);
        owner.OnUnloaded(); Assert.AreEqual(1, next.Releases);
    }
}
