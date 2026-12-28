using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingSceneContractTests
{
    [TestMethod]
    public void AnimationFrameRootChangeAndCancellationReleaseTargets()
    {
        using var scene = Scene();
        scene.OnLoaded();
        var renderer = scene.CreateRenderer();
        var surface = new Surface();
        renderer.Attach(surface);
        try
        {
            renderer.Resize(surface.Info);
            var (cancelled, a) = Enqueue(scene);
            var (abandoned, b) = Enqueue(scene);
            cancelled.Dispose();
            DrawingTree.SetRootMounted(scene, false);
            Assert.IsNull(scene.VisualRoot);
            DrawingTree.SetRootMounted(scene, true);
            Assert.AreSame(scene, scene.VisualRoot);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.IsFalse(a.IsAlive);
            Assert.IsFalse(b.IsAlive);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            GC.KeepAlive(cancelled);
            GC.KeepAlive(abandoned);
        }
        finally { renderer.Detach(); }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static (IDisposable, WeakReference) Enqueue(DrawingScene owner)
        {
            var target = new object();
            return (owner.RequestAnimationFrame(_ => { GC.KeepAlive(target); Assert.Fail(); }), new WeakReference(target));
        }
    }

    [TestMethod]
    public void AnimationFrameNeedsUiThreadAndALoadedAttachedScene()
    {
        var scene = Scene();
        Assert.ThrowsExactly<ArgumentNullException>(() => scene.RequestAnimationFrame(null!));
        var renderer = scene.CreateRenderer();
        renderer.Attach(new Surface());
        try
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { scene.RequestAnimationFrame(_ => { }); }
                catch (Exception e) { failure = e; }
            });
            thread.Start();
            thread.Join();
            Assert.IsInstanceOfType<InvalidOperationException>(failure);
            scene.OnUnloaded();
            Assert.ThrowsExactly<InvalidOperationException>(() => scene.RequestAnimationFrame(_ => { }));
        }
        finally { renderer.Detach(); scene.Dispose(); }
        Assert.ThrowsExactly<ObjectDisposedException>(() => scene.RequestAnimationFrame(_ => { }));
    }

    /// <summary>Window.Shown comes before the surface on WinUI, GTK4, Android and in browsers.</summary>
    [TestMethod]
    public void RequestsBeforeAttachmentRunInOrderBeforeTheFirstPaint()
    {
        using var scene = Scene(); var renderer = scene.CreateRenderer(); var surface = new Surface(); var calls = new List<string>();
        scene.RequestAnimationFrame(_ => { calls.Add("first " + surface.Begins); scene.RequestAnimationFrame(_ => calls.Add("later")); });
        using (var cancelled = scene.RequestAnimationFrame(_ => calls.Add("cancelled"))) { }
        scene.RequestAnimationFrame(_ => calls.Add("second " + surface.Begins));
        var frames = 0; scene.Invalidated += (_, _) => frames++;
        renderer.Attach(surface);
        try
        {
            Assert.IsTrue(frames > 0, "Waiting requests ask for a frame by themselves."); Assert.IsEmpty(calls);
            renderer.Resize(surface.Info); scene.RequestAnimationFrame(_ => calls.Add("attached " + surface.Begins));
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            CollectionAssert.AreEqual(new[] { "first 0", "second 0", "attached 0" }, calls); Assert.AreEqual(1, surface.Begins);
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual("later", calls[^1]); Assert.HasCount(4, calls);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void AnUnattachedRequestStillNeedsTheUiThread()
    {
        // No application: another test may have left one whose dispatcher accepts every thread.
        using var scene = new DrawingScene(null); Exception? failure = null;
        var thread = new Thread(() => { try { scene.RequestAnimationFrame(_ => { }); } catch (Exception e) { failure = e; } });
        thread.Start(); thread.Join(); Assert.IsInstanceOfType<InvalidOperationException>(failure);
    }

    [TestMethod]
    public void AFailedAttachmentKeepsWaitingRequestsAndDetachingCancelsServedScenes()
    {
        using var scene = Scene(); var renderer = scene.CreateRenderer(); var surface = new Surface(); var runs = 0;
        scene.RequestAnimationFrame(_ => runs++);
        void Refuse(object? sender, EventArgs args) => throw new FormatException();
        scene.RenderSurfaceAttached += Refuse;
        Assert.ThrowsExactly<FormatException>(() => renderer.Attach(surface)); scene.RenderSurfaceAttached -= Refuse;
        // Lost again before any frame.
        renderer.Attach(surface); renderer.Detach(); Assert.AreEqual(0, runs);
        renderer.Attach(surface); renderer.Resize(surface.Info); renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(1, runs);
        scene.RequestAnimationFrame(_ => runs += 100); renderer.Detach(); // As before: detaching cancels.
        scene.RequestAnimationFrame(_ => runs++); // Belongs to the next attachment.
        renderer.Attach(surface); renderer.Resize(surface.Info); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(2, runs);
        renderer.Detach(); scene.RequestAnimationFrame(_ => runs += 100); scene.OnLoaded(); scene.OnUnloaded();
        renderer.Attach(surface); renderer.Resize(surface.Info); renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(2, runs);
        renderer.Detach();
    }

    [TestMethod]
    public void AFailingRequestBeforeAttachmentLeavesItsPeersRunnable()
    {
        using var scene = Scene(); var renderer = scene.CreateRenderer(); var surface = new Surface(); var runs = 0;
        scene.RequestAnimationFrame(_ => throw new FormatException()); scene.RequestAnimationFrame(_ => runs++);
        renderer.Attach(surface);
        try
        {
            renderer.Resize(surface.Info);
            Assert.ThrowsExactly<FormatException>(() => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero))); Assert.AreEqual(1, runs);
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(1, surface.Begins); Assert.AreEqual(1, runs);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod, DataRow(true), DataRow(false)]
    public void WaitingRequestsAreDroppedOnDisposalAndNeverKeepASceneAlive(bool dispose)
    {
        var (scene, target, handle) = Create(dispose);
        for (var i = 0; i < 3 && (scene.IsAlive || target.IsAlive); i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        Assert.IsFalse(target.IsAlive); if (!dispose) Assert.IsFalse(scene.IsAlive); handle.Dispose();

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static (WeakReference, WeakReference, IDisposable) Create(bool dispose)
        {
            var scene = Scene(); var target = new object(); IDisposable handle = scene.RequestAnimationFrame(_ => { GC.KeepAlive(target); Assert.Fail(); });
            if (dispose) { scene.Dispose(); return (new(scene), new(target), handle); }
            return (new(scene), new(target), new Nothing());
        }
    }
    private sealed class Nothing : IDisposable { public void Dispose() { } }

    [TestMethod]
    public void AnimationFrameSharesTimestampSkipsCleanPaintAndRequeuesOnce()
    {
        using var scene = Scene();
        var renderer = scene.CreateRenderer();
        var surface = new Surface();
        renderer.Attach(surface);
        try
        {
            renderer.Resize(surface.Info);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            var paints = surface.Begins;
            var notifications = 0;
            scene.Invalidated += (_, _) => notifications++;
            var calls = new List<int>();
            var thread = Environment.CurrentManagedThreadId;
            var time = TimeSpan.FromSeconds(3);
            IDisposable? peer = null;
            using var first = scene.RequestAnimationFrame(stamp =>
            {
                Assert.AreEqual(time, stamp);
                Assert.AreEqual(thread, Environment.CurrentManagedThreadId);
                calls.Add(1);
                peer!.Dispose();
                scene.RequestAnimationFrame(next =>
                {
                    Assert.AreEqual(time + time, next);
                    Assert.AreEqual(paints, surface.Begins);
                    calls.Add(4);
                    scene.InvalidateVisual();
                });
            });
            peer = scene.RequestAnimationFrame(_ => calls.Add(2));
            using var third = scene.RequestAnimationFrame(stamp => { Assert.AreEqual(time, stamp); calls.Add(3); });
            Assert.AreEqual(1, notifications);
            Assert.IsFalse(scene.HasPendingDamage);
            Assert.IsEmpty(scene.Children);
            Assert.IsEmpty(calls);
            renderer.Render(new RenderFrame(2, time, TimeSpan.Zero) { AllowsSkippingPaint = true });
            CollectionAssert.AreEqual(new[] { 1, 3 }, calls);
            Assert.AreEqual(paints, surface.Begins);
            Assert.AreEqual(2, notifications);
            renderer.Render(new RenderFrame(3, time + time, TimeSpan.Zero) { AllowsSkippingPaint = true });
            Assert.AreEqual(paints + 1, surface.Begins);
            renderer.Render(new(4, time + time, TimeSpan.Zero));
            CollectionAssert.AreEqual(new[] { 1, 3, 4 }, calls);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void AnimationFrameCancellationAndFailureLeavePeersRunnable()
    {
        using var scene = Scene();
        var renderer = scene.CreateRenderer();
        var surface = new Surface();
        renderer.Attach(surface);
        try
        {
            renderer.Resize(surface.Info);
            var runs = 0;
            var cancelled = scene.RequestAnimationFrame(_ => runs += 100);
            var worker = new Thread(cancelled.Dispose);
            worker.Start();
            worker.Join();
            cancelled.Dispose();
            Assert.AreEqual(0, runs);
            scene.RequestAnimationFrame(_ => throw new FormatException());
            scene.RequestAnimationFrame(_ => runs++);
            scene.OnGotFocus(EventArgs.Empty);
            scene.OnLostFocus(EventArgs.Empty);
            Assert.ThrowsExactly<FormatException>(() => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)));
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1, runs);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod, DataRow(true), DataRow(false)]
    public void AnimationFrameTeardownCancelsCurrentAndNextBatch(bool detach)
    {
        using var scene = Scene();
        var renderer = scene.CreateRenderer();
        var surface = new Surface();
        renderer.Attach(surface);
        try
        {
            renderer.Resize(surface.Info);
            var runs = 0;
            scene.RequestAnimationFrame(_ =>
            {
                runs++;
                scene.RequestAnimationFrame(_ => runs++);
                if (detach) renderer.Detach(); else scene.OnUnloaded();
            });
            scene.RequestAnimationFrame(_ => runs++);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            if (detach) { renderer.Attach(surface); renderer.Resize(surface.Info); }
            else scene.OnLoaded();
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1, runs);
        }
        finally { renderer.Detach(); }
    }
}
