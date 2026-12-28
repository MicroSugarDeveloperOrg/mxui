using System.Diagnostics;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public partial class DrawingCacheDiagnosticsContractTests
{
    [TestMethod]
    public void CacheInvalidationsIdentifySelfAndDescendantWithoutChangingEpochs()
    {
        using var scene = new DrawingScene(); using var owner = new DrawingPanel { CacheMode = new BitmapCache(), StyleId = "cached-owner" };
        using var child = new DrawingBorder { StyleId = "animated-child" }; owner.Children.Add(child); scene.Children.Add(owner);
        var tracker = new DrawingDamageTracker(); var before = ((IDrawingRenderRevision)owner).EffectEpoch;
        var samples = new List<RenderPerformanceSample>(); using var listener = RenderPerformanceDiagnostics.Subscribe(s => { if (s.Stage.StartsWith("Scene.Cache.Invalidate.", StringComparison.Ordinal)) samples.Add(s); });
        tracker.Record(scene, owner); tracker.Record(scene, child);
        Assert.AreEqual(before + 2, ((IDrawingRenderRevision)owner).EffectEpoch);
        CollectionAssert.AreEqual(new[] { "Scene.Cache.Invalidate.Self", "Scene.Cache.Invalidate.Descendant" }, samples.Select(s => s.Stage).ToArray());
        StringAssert.Contains(samples[1].Subject, "#cached-owner <-"); StringAssert.Contains(samples[1].Subject, "#animated-child");
    }

    [TestMethod]
    public void ReplayMissReasonsPreserveLookupAndLifetimeSemantics()
    {
        using var owner = new DrawingPanel { CacheMode = new BitmapCache(), StyleId = "miss-owner" }; owner.OnLoaded();
        var store = new DrawingCachedLayerStore<object>(); var context = new Context();
        var samples = new List<RenderPerformanceSample>(); using var listener = RenderPerformanceDiagnostics.Subscribe(s => { if (s.Stage.StartsWith("Scene.Cache.Miss.", StringComparison.Ordinal)) samples.Add(s); });
        EffectLayerKey Key(uint epoch = 7, int slot = 1) => new(owner, epoch, slot);
        Assert.IsFalse(store.TryGetForReplay(Key(), 1, out _, context));
        var resource = new object(); store.Set(Key(), 1, resource);
        Assert.IsFalse(store.TryGetForReplay(Key(8), 1, out _, context));
        Assert.IsFalse(store.TryGetForReplay(Key(slot: 2), 1, out _, context));
        Assert.IsFalse(store.TryGetForReplay(Key(), 2, out _, context));
        Assert.IsTrue(store.TryGetForReplay(Key(), 1, out var retained, context)); Assert.AreSame(resource, retained);
        Assert.IsFalse(store.TryGet(Key(8), 1, out _), "Publication checks must not emit replay miss events.");
        store.Remove(owner); Assert.IsFalse(store.TryGetForReplay(Key(), 1, out _, context));
        var stale = Key(); owner.ReleaseDrawingResources(); Assert.IsFalse(store.TryGetForReplay(stale, 1, out _, context));
        owner.Dispose(); Assert.IsFalse(store.TryGetForReplay(Key(), 1, out _, context));
        CollectionAssert.AreEqual(new[] { "NotRecorded", "ContentEpoch", "Slot", "RasterScale", "Released", "StaleKey", "InvalidOwner" }, samples.Select(s => s.Stage["Scene.Cache.Miss.".Length..]).ToArray());
        Assert.IsTrue(samples.All(s => s.IsCounter && s.Subject.Contains("#miss-owner", StringComparison.Ordinal)));
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void DisabledReplayLookupsDoNotAllocateOnHitsOrMisses()
    {
        Assert.IsFalse(RenderPerformanceDiagnostics.IsEnabled);
        using var owner = new DrawingPanel(); var store = new DrawingCachedLayerStore<object>(); var context = new Context();
        var key = new EffectLayerKey(owner, 1, 1); store.Set(key, 1, new object());
        ReplayLookups(store, key, context, 1);
        var watch = new Stopwatch(); var before = GC.GetAllocatedBytesForCurrentThread(); watch.Start();
        ReplayLookups(store, key, context, 100000);
        watch.Stop(); var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"200000 disabled replay lookups (hit/miss): {watch.Elapsed.TotalMilliseconds:F3}ms, {bytes} bytes.");
        Assert.AreEqual(0L, bytes);
    }

    // Compile the measurement loop on the warmup call so its own OSR cannot affect the allocation sample.
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    private static void ReplayLookups(DrawingCachedLayerStore<object> store, EffectLayerKey key, Context context, int iterations)
    {
        for (var i = 0; i < iterations; i++)
        {
            store.TryGetForReplay(key, 1, out _, context);
            store.TryGetForReplay(key, 2, out _, context);
        }
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void DisabledCountsDoNotAllocateOrReadMeasurementCounters()
    {
        var sink = RenderPerformanceDiagnostics.Sink; var allocation = RenderPerformanceDiagnostics.AllocationCounter;
        try
        {
            RenderPerformanceDiagnostics.Sink = null;
            var reads = 0; RenderPerformanceDiagnostics.AllocationCounter = () => { reads++; return 0; };
            Assert.IsFalse(RenderPerformanceDiagnostics.IsEnabled);
            RenderPerformanceDiagnostics.Count("Scene.Cache.Hit", "disabled");
            var watch = new Stopwatch(); var before = GC.GetAllocatedBytesForCurrentThread(); watch.Start();
            for (var i = 0; i < 200000; i++) RenderPerformanceDiagnostics.Count("Scene.Cache.Hit", "disabled");
            watch.Stop(); var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine($"200000 disabled cache counts: {watch.Elapsed.TotalMilliseconds:F3}ms, {bytes} bytes.");
            Assert.AreEqual(0L, bytes); Assert.AreEqual(0, reads);
        }
        finally { RenderPerformanceDiagnostics.Sink = sink; RenderPerformanceDiagnostics.AllocationCounter = allocation; }
    }

    [TestMethod]
    public void SceneReportsRecordingAndHitsWithBackendAndControlIdentity()
    {
        var context = new CacheContext(); var samples = Draw(context, move: true);
        Assert.AreEqual(1, samples.Count(s => s.Stage == "Scene.Cache.RecordStarted"));
        Assert.AreEqual(1, samples.Count(s => s.Stage == "Scene.Cache.Hit"));
        Assert.IsTrue(samples.All(s => s.IsCounter && s.Subject.Contains(nameof(CacheContext), StringComparison.Ordinal) && s.Subject.Contains("#cache-test", StringComparison.Ordinal)));
        Assert.AreEqual(1, context.Records); Assert.AreEqual(0, context.Depth);
    }

    [TestMethod]
    public void UnsupportedBackendStillPaintsAndExplainsTheBypass()
    {
        var context = new Context(); var samples = Draw(context);
        Assert.AreEqual("Scene.Cache.Bypass.UnsupportedBackend", samples.Single().Stage);
        Assert.IsTrue(context.Fills > 0); Assert.AreEqual(0, context.Depth);
    }

    [TestMethod]
    public void NativePresentationAndVisualBrushHaveDistinctBypassReasons()
    {
        Assert.AreEqual("Scene.Cache.Bypass.NativePresentation", Draw(new NativeContext()).Single().Stage);
        var samples = Draw(new CacheContext(), mirror: true);
        Assert.IsTrue(samples.Any(s => s.Stage == "Scene.Cache.Bypass.Snapshot"));
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void BackendFailuresAreReportedAndPropagateWithoutBeingCalledFallback(bool replay)
    {
        var samples = new List<RenderPerformanceSample>(); using var listener = RenderPerformanceDiagnostics.Subscribe(s => { if (s.IsCounter && !s.Stage.StartsWith("Scene.Cache.Invalidate.", StringComparison.Ordinal)) samples.Add(s); });
        var context = new CacheContext { FailReplay = replay, FailRecord = !replay };
        var error = Assert.Throws<InvalidOperationException>(() => Draw(context));
        Assert.AreEqual("backend failure", error.Message);
        Assert.AreEqual(replay ? "Scene.Cache.Error.Replay" : "Scene.Cache.Error.RecordStart", samples.Single().Stage);
        Assert.AreEqual(0, context.Depth);
    }

    private static List<RenderPerformanceSample> Draw(Context context, bool move = false, bool mirror = false)
    {
        var samples = new List<RenderPerformanceSample>(); using var listener = RenderPerformanceDiagnostics.Subscribe(s => { if (s.IsCounter && !s.Stage.StartsWith("Scene.Cache.Invalidate.", StringComparison.Ordinal)) samples.Add(s); });
        using var scene = new DrawingScene();
        using var card = new DrawingBorder { CacheMode = new BitmapCache(), Width = 80, Height = 40, StyleId = "cache-test", Background = new SolidColorBrush(Colors.Red) };
        scene.Arrange(new Rect(0, 0, 400, 200)); scene.Children.Add(card); scene.OnLoaded();
        if (mirror) scene.Children.Add(new DrawingBorder { Width = 80, Height = 40, Background = new DrawingVisualBrush(card) });
        var surface = new Surface(context); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        card.Arrange(new Rect(0, 0, 80, 40));
        if (mirror) ((DrawingElement)scene.Children[1]).Arrange(new Rect(100, 0, 80, 40));
        try
        {
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            if (move) { card.RenderTransform = DrawingTransform.Translation(1, 0); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); }
            return samples;
        }
        finally { renderer.Detach(); scene.OnUnloaded(); }
    }
    private sealed class Surface(Context context) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(400, 200), 400, 200, 1, 0);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new Session(context);
        private sealed class Session(Context context) : IDrawingSession { public IDrawingContext Context => context; public void Dispose() { } }
    }
    private class Context : IDrawingContext
    {
        internal int Depth, Fills;
        public IDrawingState Save() { Depth++; return new State(this); }
        private sealed class State(Context owner) : IDrawingState { public void Dispose() => owner.Depth--; }
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void FillRectangle(Rect bounds, Color color) => Fills++;
        public void FillEllipse(Rect bounds, Color color) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
    }
    private sealed class NativeContext : Context, IDrawingNativeControlPresentationContext
    {
        public IDisposable? BeginNativeControl(IDrawingElement element) => element is DrawingBorder { CacheMode: not null } ? Save() : null;
    }
    private sealed class CacheContext : Context, ICachedLayerDrawingContext
    {
        internal bool FailReplay, FailRecord; internal int Records; private EffectLayerKey _key;
        public bool TryDrawCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale)
        { if (FailReplay) throw new InvalidOperationException("backend failure"); return key.Element == _key.Element && key.Epoch == _key.Epoch; }
        public IDrawingState PushCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale, long budgetBytes)
        { if (FailRecord) throw new InvalidOperationException("backend failure"); _key = key; Records++; return Save(); }
    }
}
