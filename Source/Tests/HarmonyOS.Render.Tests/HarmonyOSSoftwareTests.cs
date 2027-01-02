using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS.Render.Tests;

[TestClass]
public sealed class HarmonyOSSoftwareTests
{
    [TestMethod]
    public void OpaqueBitmapPathRequiresAllPixelsToBeOpaque()
    {
        var bytes = new byte[] { 0, 0, 0, 255, 123, 45, 67, 255 };
        var opaque = DrawingImage.FromRgba32(2, 1, bytes);
        bytes[^1] = 254;
        var translucent = DrawingImage.FromRgba32(2, 1, bytes);
        Assert.IsTrue(OhosDrawingSnapshotBackend.OhosDrawingContext.IsOpaque(opaque));
        Assert.IsFalse(OhosDrawingSnapshotBackend.OhosDrawingContext.IsOpaque(translucent));
    }

    [TestMethod]
    public void ShadowStorageBoundsIdleBytesAndDoesNotAliasNestedLayers()
    {
        var released = new List<nint>();
        var pool = new OhosShadowPool(released.Add);
        pool.Return(1, 32, 64);
        Assert.AreEqual((nint)0, pool.Take(64, 32));
        Assert.AreEqual((nint)1, pool.Take(32, 64));
        Assert.AreEqual((nint)0, pool.Take(32, 64));
        for (int i = 1; i <= 5; ++i) pool.Return(i, 32, 64);
        CollectionAssert.AreEqual(new nint[] { 1 }, released);
        pool.Return(6, 1024, 1024);
        Assert.AreEqual(5, released.Count);
        pool.Return(7, 1025, 1024);
        Assert.AreEqual((nint)7, released[^1]);
        pool.Clear();
        pool.Clear();
        CollectionAssert.AreEqual(new nint[] { 1, 2, 3, 4, 5, 7, 6 }, released);
    }

    [TestMethod]
    public void CursorNotificationsCoalesceOnlyWithinTheSamePixelGeometryAndSession()
    {
        var ime = new HarmonyOSInputContractTests.FakeImeOps();
        double scale = 2;
        using var client = new OhosInputMethodClient(new OhosSurfaceInput(), getDensity: () => scale, ops: ime);
        Assert.IsTrue(client.Attach());
        var caret = new Rect(10, 20, 1, 10);
        for (int i = 0; i < 10000; ++i) client.NotifyCursorUpdate(caret);
        Assert.AreEqual(1, ime.Log.Count(x => x == "cursor"));
        scale = 3;
        client.NotifyCursorUpdate(caret);
        Assert.AreEqual((30d, 60d, 3d, 30d), ime.LastCursor!.Value);
        client.Detach();
        Assert.IsTrue(client.Attach());
        client.NotifyCursorUpdate(caret);
        Assert.AreEqual(3, ime.Log.Count(x => x == "cursor"));
    }

    private sealed class Queue : IOhosWindowBuffer, IDisposable
    {
        public uint Sequence => 1;
        internal int Configurations, Acquires, Submits, Aborts, Unrefs;
        internal bool Fail, FailSubmit;
        internal (nint Window, int Width, int Height) Last;
        internal Action? Tick;

        internal OhosRenderSurfaceHost Create()
        {
            var host = new OhosRenderSurfaceHost(0, _ => this, tick => Tick = tick, () => Tick = null);
            Assert.IsNull(host.GetFeature<IDrawingSurfaceFeature>());
            host.EnableSoftware(this);
            host.OnSurfaceCreated(42, 1280, 2832, 3.5);
            return host;
        }

        public void Configure(nint window, int width, int height)
        {
            Last = (window, width, height);
            Configurations++;
        }

        public nint Acquire(nint window, int width, int height)
        {
            Acquires++;
            if (Fail) throw new InvalidOperationException("map");
            return 1;
        }

        internal Rect? LastRepair;
        public void Release(bool submit, Rect? pixelRepair = null)
        {
            LastRepair = pixelRepair;
            if (submit && FailSubmit)
            {
                Aborts++;
                throw new InvalidOperationException("flush");
            }
            if (submit) Submits++;
            else Aborts++;
        }

        public void Dispose()
        {
            Assert.AreEqual(Acquires, Submits + Aborts);
            Unrefs++;
        }

        internal void Draw(OhosRenderSurfaceHost host)
        {
            host.RequestFrame();
            var tick = Tick!;
            Tick = null;
            tick();
        }
    }

    [TestMethod]
    public void DrawingOnlyDuringFrameAndSubmitOnceAfterSuccess()
    {
        var queue = new Queue();
        using var host = queue.Create();
        var drawing = host.GetFeature<IDrawingSurfaceFeature>()!;
        Assert.IsNotNull(host.GetFeature<IRenderSurfaceTextLayoutFeature>());
        Assert.IsFalse(((OhosSoftwareSurface)drawing).TryPresentRasterFrame(host.Info, 0, 0));
        Assert.ThrowsExactly<InvalidOperationException>(() => drawing.BeginDraw());
        host.Frame += (_, _) =>
        {
            var session = drawing.BeginDraw();
            Assert.ThrowsExactly<InvalidOperationException>(() => drawing.BeginDraw());
            Assert.ThrowsExactly<InvalidOperationException>(() => host.SetFrame(default));
            session.Dispose();
            session.Dispose();
            Assert.ThrowsExactly<ObjectDisposedException>(() => _ = session.Context);
            Assert.AreEqual(0, queue.Submits);
        };
        queue.Draw(host);
        Assert.AreEqual(1, queue.Submits);
        Assert.AreEqual(0, queue.Aborts);
    }

    [TestMethod]
    public void AbortUnclosedFailedAndObsoleteFramesCannotReachCompositor()
    {
        var queue = new Queue();
        using var host = queue.Create();
        var drawing = host.GetFeature<IDrawingSurfaceFeature>()!;
        int phase = 0;
        host.Frame += (_, _) =>
        {
            var session = (IAbortableDrawingSession)drawing.BeginDraw();
            switch (phase++)
            {
                case 0: session.Abort(); session.Dispose(); break;
                case 1: break;
                case 2: session.Dispose(); throw new InvalidOperationException("paint");
                case 3: session.Dispose(); host.OnSurfaceChanged(800, 600, 2); break;
                case 4: host.OnSurfaceDestroyed(); session.Dispose(); break;
                default: session.Dispose(); break;
            }
        };
        queue.Fail = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => queue.Draw(host));
        queue.Fail = false;
        queue.Draw(host);
        queue.Draw(host);
        Assert.ThrowsExactly<InvalidOperationException>(() => queue.Draw(host));
        queue.Draw(host);
        queue.Draw(host);
        Assert.AreEqual(6, queue.Aborts);
        Assert.AreEqual(1, queue.Unrefs);
        Assert.AreEqual(0, queue.Submits);
        host.OnSurfaceCreated(43, 800, 600, 2);
        queue.Draw(host);
        Assert.AreEqual(((nint)43, 800, 600), queue.Last);
        Assert.AreEqual(3, queue.Configurations);
        Assert.AreEqual(1, queue.Submits);
    }

    [TestMethod]
    public void EditorSwitchesDuringOneSoftwareFrameAttachOnlyTheFinalEditor()
    {
        var queue = new Queue();
        var ime = new HarmonyOSInputContractTests.FakeImeOps();
        var posted = new System.Collections.Generic.Queue<Action>();
        using var host = new OhosRenderSurfaceHost(0, _ => queue, tick => queue.Tick = tick, () => queue.Tick = null,
            imeOps: ime, postIme: posted.Enqueue).EnableSoftware(queue);
        host.OnSurfaceCreated(42, 1280, 2832, 2);
        void Focus(string text, int x)
        {
            host.Input.SetEditingState(new TextEditingState(text, new(1, 0), 1, editorToken: new object()));
            host.Input.SetCaretBounds(new Rect(x, 10, 1, 12));
        }
        Focus("initial", 4);
        Assert.IsTrue(host.InputMethod.IsAttached);
        host.Frame += (_, _) =>
        {
            using var session = host.GetFeature<IDrawingSurfaceFeature>()!.BeginDraw();
            Focus("intermediate", 10);
            Focus("final", 42);
            Assert.IsFalse(host.InputMethod.IsAttached);
        };
        queue.Draw(host);
        Assert.AreEqual(1, ime.Log.Count(x => x == "attach:True"));
        Assert.AreEqual(1, posted.Count);
        posted.Dequeue()();
        Assert.AreEqual(2, ime.Log.Count(x => x == "attach:True"));
        Assert.AreEqual(("final", 1, 1), ime.Selection);
        Assert.AreEqual((84d, 20d, 2d, 24d), ime.LastCursor!.Value);
        queue.Draw(host);
        host.Input.SetEditingState(null);
        posted.Dequeue()();
        Assert.IsFalse(host.InputMethod.IsAttached);
        Assert.AreEqual(2, ime.Log.Count(x => x == "attach:True"));
    }

    [TestMethod]
    public void KeyboardAttachmentRunsAfterSubmissionAndIsCancelledOnSurfaceLoss()
    {
        var queue = new Queue();
        var ime = new HarmonyOSInputContractTests.FakeImeOps();
        Action? posted = null;
        using var host = new OhosRenderSurfaceHost(0, _ => queue, tick => queue.Tick = tick, () => queue.Tick = null,
            imeOps: ime, postIme: action => posted = action).EnableSoftware(queue);
        host.OnSurfaceCreated(42, 1280, 2832, 2);
        host.Frame += (_, _) =>
        {
            using var session = host.GetFeature<IDrawingSurfaceFeature>()!.BeginDraw();
            host.Input.SetCaretBounds(new Rect(10, 20, 1, 10));
            host.Input.SetCaretBounds(new Rect(12, 24, 1, 10));
            Assert.IsFalse(host.InputMethod.IsAttached);
        };
        queue.Draw(host);
        Assert.AreEqual(1, queue.Submits);
        posted!();
        Assert.IsTrue(host.InputMethod.IsAttached);
        Assert.AreEqual((24d, 48d, 2d, 20d), ime.LastCursor!.Value);
        host.InputMethod.NotifySystemKeyboardVisibility(false);
        host.Input.SetCaretBounds(new Rect(14, 24, 1, 10));
        Assert.IsFalse(ime.Log.Contains("show"));
        host.InputMethod.ShowKeyboard();
        Assert.IsTrue(ime.Log.Contains("show"));
        host.Input.SetCaretBounds(null);
        queue.Draw(host);
        host.OnSurfaceDestroyed();
        posted!();
        Assert.IsFalse(host.InputMethod.IsAttached);
    }

    [TestMethod]
    public void BackHidesTheKeyboardBeforeReachingTheApplicationAndKeepsTheEditor()
    {
        HarmonyOSContext.ResetForTests();
        try
        {
            var window = new HarmonyOSWindow(1, 10, 1280, 2832, 3.5);
            HarmonyOSContext.Windows.Register(window);
            int routed = 0;
            window.BackHandler = () => { routed++; return false; };
            var queue = new Queue();
            var ime = new HarmonyOSInputContractTests.FakeImeOps();
            var host = new OhosRenderSurfaceHost(0, _ => queue, tick => queue.Tick = tick, () => queue.Tick = null, imeOps: ime).EnableSoftware(queue);
            using (host)
            {
                host.OnSurfaceCreated(42, 1280, 2832, 3.5);
                Assert.IsFalse(window.RequestBack());
                Assert.AreEqual(1, routed);

                host.Input.SetCaretBounds(new Rect(10, 20, 1, 10));
                Assert.IsTrue(host.InputMethod.IsKeyboardVisible);
                Assert.IsTrue(window.RequestBack());
                Assert.AreEqual(1, routed);
                Assert.AreEqual(1, ime.Log.Count(x => x == "hide"));
                Assert.IsTrue(host.InputMethod.IsAttached);

                // A caret repaint must not bring it back, and the next Back belongs to the application.
                host.Input.SetCaretBounds(new Rect(12, 20, 1, 10));
                Assert.IsFalse(window.RequestBack());
                Assert.AreEqual(2, routed);
                Assert.AreEqual(1, ime.Log.Count(x => x == "hide"));

                // The keyboard's own close button reports through the system, not through Back.
                host.InputMethod.ShowKeyboard();
                host.InputMethod.NotifySystemKeyboardVisibility(false);
                Assert.IsFalse(window.RequestBack());
                Assert.AreEqual(3, routed);
                host.InputMethod.ShowKeyboard();
                Assert.IsTrue(window.RequestBack());
                Assert.AreEqual(3, routed);
                host.InputMethod.ShowKeyboard();
            }
            Assert.IsFalse(window.RequestBack());
            Assert.AreEqual(4, routed);
        }
        finally { HarmonyOSContext.ResetForTests(); }
    }

    [TestMethod]
    public void EmptyNativeTextRunsNeverExposeInvalidAdvances()
    {
        Assert.AreEqual(0d, OhosSoftwareTextLayout.Advance(-float.MaxValue));
        Assert.AreEqual(0d, OhosSoftwareTextLayout.Advance(double.NaN));
        Assert.AreEqual(0d, OhosSoftwareTextLayout.Advance(double.PositiveInfinity));
        Assert.AreEqual(3.125, OhosSoftwareTextLayout.Advance(3.125));
    }

    [TestMethod]
    public void DuplicateGeometryKeepsTheBufferHistoryAndDoesNotScheduleAnotherPaint()
    {
        var queue = new Queue();
        using var host = queue.Create();
        var drawing = host.GetFeature<IDrawingSurfaceFeature>()!;
        var damage = host.GetFeature<IRenderSurfaceDamageFeature>()!;
        int changes = 0;
        host.StateChanged += (_, _) => changes++;
        host.Frame += (_, _) => drawing.BeginDraw().Dispose();
        long generation = host.Info.Generation;
        queue.Draw(host);
        Assert.IsNull(queue.LastRepair);
        for (int i = 0; i < 100; i++)
        {
            host.SetFrame(new Rect(i, 0, host.Info.LogicalSize.Width, host.Info.LogicalSize.Height));
            host.OnSurfaceChanged(1280, 2832, 3.5);
        }
        Assert.AreEqual(0, changes);
        Assert.IsNull(queue.Tick);
        Assert.AreEqual(1, queue.Acquires);
        damage.SetDamage(new Rect(1, 2, 3, 4));
        queue.Draw(host);
        Assert.AreEqual(new Rect(2, 6, 13, 16), queue.LastRepair);
        host.OnSurfaceChanged(1200, 2700, 3.5);
        Assert.AreEqual(1, changes);
        Assert.AreEqual(generation, host.Info.Generation);
        Assert.IsNotNull(queue.Tick);
        damage.SetDamage(new Rect(1, 2, 3, 4));
        queue.Draw(host);
        Assert.IsNull(queue.LastRepair);
        host.OnSurfaceChanged(1200, 2700, 2);
        Assert.AreEqual(generation + 1, host.Info.Generation);
        host.OnSurfaceChanged(1200, 2700, 2);
        Assert.AreEqual(2, changes);
        host.SetVisible(false);
        host.SetVisible(true);
        damage.SetDamage(new Rect(1, 2, 3, 4));
        queue.Draw(host);
        Assert.IsNull(queue.LastRepair);
    }

    // On a phone: a page scrolled below a header of 205 pixels, and the 205 pixels at the bottom stayed old.
    [TestMethod]
    [DataRow(205, 2335, 0)]
    [DataRow(0, 205, 2335)]
    [DataRow(2530, 10, 0)]
    [DataRow(0, 2540, 0)]
    public void TheSystemCountsBufferDamageFromTheBottom(int top, int height, int expected)
    {
        Assert.AreEqual((16, expected, 1200u, (uint)height), OhosWindowBuffer.Damage(new Rect(16, top, 1200, height), 2540));
    }

    [TestMethod]
    public void PixelRepairClipsBeforeUnionAndFallsBackForUnknownOrInvalidDamage()
    {
        var history = new OhosBufferDamage();
        var info = new RenderSurfaceInfo(new Size(100, 100), 350, 200, 3.5, 2, 1);
        history.Acquire(1, null, info);
        history.Acquire(2, new Rect(-300, 2, 1, 2), info);
        Assert.IsNull(history.PixelRepair);
        var repair = history.Acquire(1, new Rect(98, 96, 10, 20), info);
        Assert.AreEqual(new Rect(342, 191, 8, 9), history.PixelRepair);
        Assert.AreEqual(342 / 3.5, repair!.Value.Left, 1e-6);
        history.Acquire(2, new Rect(90, 90, 1, 1), info);
        Assert.AreEqual(new Rect(314, 179, 36, 21), history.PixelRepair);
        history.Acquire(2, new Rect(double.NaN, 0, 2, 2), info);
        Assert.IsNull(history.PixelRepair);
        Assert.IsNull(history.Acquire(1, new Rect(2, 2, 2, 2), info));
        Assert.IsNull(history.PixelRepair);
    }

    [TestMethod]
    public void FailedPartialFlushForcesOneFullRepairAndRetiresTheWindowOnce()
    {
        var queue = new Queue();
        using var host = queue.Create();
        var drawing = host.GetFeature<IDrawingSurfaceFeature>()!;
        var damage = host.GetFeature<IRenderSurfaceDamageFeature>()!;
        host.Frame += (_, _) => drawing.BeginDraw().Dispose();
        void Draw()
        {
            damage.SetDamage(new Rect(2, 4, 2, 4));
            queue.Draw(host);
        }

        Draw();
        queue.FailSubmit = true;
        Assert.ThrowsExactly<InvalidOperationException>(Draw);
        Assert.IsNotNull(queue.LastRepair);
        queue.FailSubmit = false;
        Draw();
        Assert.IsNull(queue.LastRepair);
        Draw();
        Assert.IsNotNull(queue.LastRepair);
        host.OnSurfaceDestroyed();
        host.OnSurfaceDestroyed();
        Assert.AreEqual(1, queue.Unrefs);
        Assert.AreEqual(4, queue.Acquires);
        Assert.AreEqual(3, queue.Submits);
        Assert.AreEqual(1, queue.Aborts);
    }

    [TestMethod]
    public void FourBufferRotationDoesNotAllocateOrWidenStationaryDamageOverTime()
    {
        var history = new OhosBufferDamage();
        var info = new RenderSurfaceInfo(new Size(342, 634), 1196, 2220, 3.5, 1);
        var damage = new Rect(25, 109, 291.7, 100);
        for (uint i = 0; i < 32; i++) history.Acquire(i % 4, damage, info);
        var expected = new Rect(86, 380, 1024, 353);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        int partial = 0;
        for (uint i = 0; i < 100000; i++)
            if (history.Acquire(i % 4, damage, info) != null && history.PixelRepair == expected)
                partial++;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"100000 rotating damage updates: {timer.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.AreEqual(100000, partial);
        Assert.AreEqual(0L, bytes);
    }

    [TestMethod]
    public void RotatingWindowBuffersRepairAllMissedDamageAndResetOnFullPaint()
    {
        var history = new OhosBufferDamage();
        var info = new RenderSurfaceInfo(new Size(640, 1416), 1280, 2832, 2, 1);
        Assert.IsNull(history.Acquire(42, null, info));
        Assert.IsNull(history.Acquire(43, new Rect(7, 10, 4, 4), info));
        Assert.IsNull(history.Acquire(44, new Rect(5, 6, 3, 3), info));
        Assert.AreEqual(new Rect(4.5, 5.5, 16, 19), history.Acquire(42, new Rect(15, 20, 5, 4), info));
        Assert.AreEqual(new Rect(4.5, 5.5, 16, 19), history.Acquire(43, new Rect(12, 13, 3, 2), info));
        Assert.AreEqual(new Rect(0, 0, 2.5, 2.5), history.Acquire(43, new Rect(0, 0, 2, 2), info));
        Assert.IsNull(history.Acquire(42, null, info));
        Assert.IsNull(history.Acquire(43, new Rect(1, 1, 1, 1), info));
        history.Clear();
        Assert.IsNull(history.Acquire(42, new Rect(1, 1, 1, 1), info));
    }

    [TestMethod]
    public void BoundedLayerBudgetIncludesDensityAndBlurHalo()
    {
        var bounds = new Rect(10, 30, 101, 51);
        var scale = new Point(2, 3);
        const int bytes = (202 + 24) * (153 + 36) * 4;
        Assert.AreEqual((202, 153), OhosDrawingSnapshotBackend.OhosDrawingContext.Measure(bounds, 2, scale, bytes));
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            OhosDrawingSnapshotBackend.OhosDrawingContext.Measure(bounds, 2, scale, bytes - 1));
        Assert.AreEqual(3, OhosDrawingSnapshotBackend.OhosDrawingContext.Blend(DrawingBlendMode.SourceOver));
        Assert.AreEqual(6, OhosDrawingSnapshotBackend.OhosDrawingContext.Blend(DrawingBlendMode.DestinationIn));
        Assert.AreEqual(14, OhosDrawingSnapshotBackend.OhosDrawingContext.Blend(DrawingBlendMode.Screen));
    }

    [TestMethod]
    public void FrameCapabilitiesAreSharedWithSnapshotsAndExpireOnDispose()
    {
        var context = new OhosDrawingSnapshotBackend.OhosDrawingContext(1, new OhosTextCache());
        Assert.IsInstanceOfType<IImageSamplingDrawingContext>(context);
        Assert.IsInstanceOfType<IStyledStrokeDrawingContext>(context);
        Assert.IsInstanceOfType<IMultilineTextGeometryContext>(context);
        Assert.IsInstanceOfType<IBoundedOpacityLayerDrawingContext>(context);
        Assert.IsInstanceOfType<IBoundedRasterEffectLayerDrawingContext>(context);
        Assert.IsInstanceOfType<IRoundedRectangleClipDrawingContext>(context);
        Assert.IsInstanceOfType<ITextMaskDrawingContext>(context);
        Assert.IsInstanceOfType<IImageBrushDrawingContext>(context);
        Assert.IsInstanceOfType<IColorFilterLayerDrawingContext>(context);
        Assert.IsInstanceOfType<IPixelEffectLayerDrawingContext>(context);
        context.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => context.Save());
        Assert.ThrowsExactly<ObjectDisposedException>(() => context.PushOpacity(0.5));
        Assert.ThrowsExactly<ObjectDisposedException>(() => context.DrawText("test", default, default));
    }

    [TestMethod]
    public void ImageBrushValidatesArgumentsTileBudgetEmptyTargetsAndDisposedState()
    {
        var context = new OhosDrawingSnapshotBackend.OhosDrawingContext(1, new OhosTextCache());
        var images = (object)context as IImageBrushDrawingContext;
        Assert.IsNotNull(images, "HarmonyOS software drawing context must implement IImageBrushDrawingContext.");
        var pixel = DrawingImage.FromRgba32(2, 2, new byte[16]);
        var brush = new DrawingImageBrush(pixel, ImageStretch.Fill);
        var tiled = new DrawingImageBrush(pixel, ImageStretch.None, DrawingImageTileMode.Repeat, DrawingImageTileMode.Repeat);
        var path = new DrawingPathBuilder().MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).Close().Build();
        var emptyPath = new DrawingPathBuilder().Build();

        // Valid empty bounds / empty path return without touching native handles.
        images.FillRectangle(new Rect(5, 5, 0, 10), brush);
        images.FillPath(emptyPath, new Rect(0, 0, 10, 10), brush);
        images.FillPath(path, new Rect(0, 0, 10, 0), brush);

        Assert.ThrowsExactly<ArgumentNullException>(() => images.FillRectangle(new Rect(0, 0, 10, 10), null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => images.FillRectangle(new Rect(double.NaN, 0, 10, 10), brush));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => images.FillRectangle(new Rect(0, 0, -1, 10), brush));
        Assert.ThrowsExactly<InvalidOperationException>(() => images.FillRectangle(new Rect(0, 0, 1000, 1000), tiled));

        Assert.ThrowsExactly<ArgumentNullException>(() => images.FillPath(null!, new Rect(0, 0, 10, 10), brush));
        Assert.ThrowsExactly<ArgumentNullException>(() => images.FillPath(path, new Rect(0, 0, 10, 10), null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => images.FillPath(path, new Rect(0, 0, 10, 10), brush, (DrawingFillRule)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => images.FillPath(path, new Rect(0, double.PositiveInfinity, 10, 10), brush));
        Assert.ThrowsExactly<InvalidOperationException>(() => images.FillPath(path, new Rect(0, 0, 1000, 1000), tiled));

        context.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => images.FillRectangle(new Rect(0, 0, 10, 10), brush));
        Assert.ThrowsExactly<ObjectDisposedException>(() => images.FillPath(path, new Rect(0, 0, 10, 10), brush));
    }

    private sealed class InvertPixelEffect : DrawingPixelEffect
    {
        protected override void Process(DrawingPixelEffectContext context)
        {
            var src = context.Source;
            var dst = context.Destination;
            for (int i = 0; i < src.Length; i += 4)
            {
                byte a = src[i + 3];
                dst[i] = (byte)(a - src[i]);
                dst[i + 1] = (byte)(a - src[i + 1]);
                dst[i + 2] = (byte)(a - src[i + 2]);
                dst[i + 3] = a;
            }
        }
    }

    [TestMethod]
    public void ColorFilterAndPixelEffectsValidateArgumentsAndAvoidNotSupportedExceptions()
    {
        var context = new OhosDrawingSnapshotBackend.OhosDrawingContext(1, new OhosTextCache());
        var colorFilters = (object)context as IColorFilterLayerDrawingContext;
        var pixelEffects = (object)context as IPixelEffectLayerDrawingContext;
        Assert.IsNotNull(colorFilters, "HarmonyOS software drawing context must implement IColorFilterLayerDrawingContext so color filter effects do not throw NotSupportedException.");
        Assert.IsNotNull(pixelEffects, "HarmonyOS software drawing context must implement IPixelEffectLayerDrawingContext so pixel effects do not throw NotSupportedException.");

        var grayscale = DrawingColorMatrix.Grayscale(1);
        var transfer = new DrawingComponentTransfer(DrawingTransferFunction.Linear(1, 0), DrawingTransferFunction.Identity, DrawingTransferFunction.Identity, DrawingTransferFunction.Identity);
        var pixelEffect = new InvertPixelEffect();
        var bounds = new Rect(0, 0, 32, 32);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushColorMatrix(grayscale, (DrawingColorInterpolation)99, bounds, 1024 * 1024));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushColorMatrix(grayscale, DrawingColorInterpolation.Srgb, bounds, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushColorMatrix(grayscale, DrawingColorInterpolation.Srgb, new Rect(0, 0, -1, 10), 1024 * 1024));

        Assert.ThrowsExactly<ArgumentNullException>(() => colorFilters.PushComponentTransfer(null!, DrawingColorInterpolation.Srgb, bounds, 1024 * 1024));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushComponentTransfer(transfer, (DrawingColorInterpolation)99, bounds, 1024 * 1024));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => colorFilters.PushComponentTransfer(transfer, DrawingColorInterpolation.Srgb, bounds, -5));

        Assert.ThrowsExactly<ArgumentNullException>(() => pixelEffects.PushPixelEffect(null!, bounds, 1024 * 1024));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => pixelEffects.PushPixelEffect(pixelEffect, bounds, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => pixelEffects.PushPixelEffect(pixelEffect, new Rect(double.NaN, 0, 10, 10), 1024 * 1024));

        context.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => colorFilters.PushColorMatrix(grayscale, DrawingColorInterpolation.Srgb, bounds, 1024 * 1024));
        Assert.ThrowsExactly<ObjectDisposedException>(() => colorFilters.PushComponentTransfer(transfer, DrawingColorInterpolation.Srgb, bounds, 1024 * 1024));
        Assert.ThrowsExactly<ObjectDisposedException>(() => pixelEffects.PushPixelEffect(pixelEffect, bounds, 1024 * 1024));

        // Verify premultiplied RGBA round-trip through ApplyColorFilterPremul (opaque red -> grayscale; 50% alpha inverted).
        byte[] premul = [255, 0, 0, 255, 128, 0, 0, 128];
        byte[] gray = OhosDrawingSnapshotBackend.OhosDrawingContext.ApplyColorMatrixPremul(
            premul, 2, 1, DrawingColorMatrix.Grayscale(1), DrawingColorInterpolation.Srgb);
        Assert.AreEqual(gray[0], gray[1]);
        Assert.AreEqual(gray[1], gray[2]);
        Assert.AreEqual((byte)255, gray[3]);
        Assert.IsTrue(gray[0] is >= 50 and <= 58, $"Expected ~54 gray for pure red, got {gray[0]}.");
        Assert.AreEqual(gray[4], gray[5]);
        Assert.AreEqual(gray[5], gray[6]);
        Assert.AreEqual((byte)128, gray[7]);
        Assert.IsTrue(gray[4] is >= 25 and <= 30, $"Expected ~27 premul gray for 50% red, got {gray[4]}.");
    }

    [TestMethod]
    public void CompositionCommandListRecordsHarmonyOSSoftwareContext()
    {
        using var context = new OhosDrawingSnapshotBackend.OhosDrawingContext(1, new OhosTextCache());
        Assert.IsTrue(MicroSugar.Mxui.Rendering.Composition.CompositionCommandList.CanRecord(context),
            "HarmonyOS software context implements ITextStrokeDrawingContext and must be recordable by CompositionCommandList.");

        bool executed = false;
        bool sawEdgeMode = false, sawTextOptions = false, sawTextStroke = false;
        var recorded = MicroSugar.Mxui.Rendering.Composition.CompositionCommandList.Record(context, ctx =>
        {
            executed = true;
            sawEdgeMode = ctx is IEdgeModeDrawingContext;
            sawTextOptions = ctx is ITextOptionsDrawingContext;
            sawTextStroke = ctx is ITextStrokeDrawingContext;
        });
        Assert.IsNotNull(recorded, "Record must return a frozen command list for HarmonyOS software context.");
        Assert.IsTrue(executed, "Original painter must still execute.");
        Assert.IsTrue(sawEdgeMode, "Recorded context must expose IEdgeModeDrawingContext.");
        Assert.IsTrue(sawTextOptions, "Recorded context must expose ITextOptionsDrawingContext.");
        Assert.IsTrue(sawTextStroke, "Recorded context must expose ITextStrokeDrawingContext.");
    }

    [TestMethod]
    public void EdgeModeTextOptionsAndTextStrokeValidateArgumentsAndState()
    {
        var context = new OhosDrawingSnapshotBackend.OhosDrawingContext(1, new OhosTextCache());
        var edges = (object)context as IEdgeModeDrawingContext;
        var textOptions = (object)context as ITextOptionsDrawingContext;
        var textStroke = (object)context as ITextStrokeDrawingContext;

        Assert.IsNotNull(edges, "HarmonyOS software drawing context must implement IEdgeModeDrawingContext.");
        Assert.IsNotNull(textOptions, "HarmonyOS software drawing context must implement ITextOptionsDrawingContext.");
        Assert.IsNotNull(textStroke, "HarmonyOS software drawing context must implement ITextStrokeDrawingContext.");

        // EdgeMode validation and state retention
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => edges.SetEdgeMode((EdgeMode)99));
        edges.SetEdgeMode(EdgeMode.Aliased);
        Assert.AreEqual(EdgeMode.Aliased, context.CurrentEdgeMode);
        edges.SetEdgeMode(EdgeMode.Unspecified);
        Assert.AreEqual(EdgeMode.Unspecified, context.CurrentEdgeMode);

        // TextOptions validation and state retention
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => textOptions.SetTextOptions(new DrawingTextOptions((TextRenderingMode)99, TextHintingMode.Unspecified, BaselinePixelAlignment.Unspecified)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => textOptions.SetTextOptions(new DrawingTextOptions(TextRenderingMode.Unspecified, (TextHintingMode)99, BaselinePixelAlignment.Unspecified)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => textOptions.SetTextOptions(new DrawingTextOptions(TextRenderingMode.Unspecified, TextHintingMode.Unspecified, (BaselinePixelAlignment)99)));
        var custom = new DrawingTextOptions(TextRenderingMode.Alias, TextHintingMode.None, BaselinePixelAlignment.Aligned);
        textOptions.SetTextOptions(custom);
        Assert.AreEqual(custom, context.CurrentTextOptions);

        // TextStroke argument validation and foreign layout rejection
        var foreign = new ForeignTextLayout();
        var strokeStyle = new DrawingStrokeStyle(2);
        Assert.ThrowsExactly<ArgumentNullException>(() => textStroke.StrokeTextLayout(null!, default, Colors.Black, strokeStyle));
        Assert.ThrowsExactly<ArgumentNullException>(() => textStroke.StrokeTextLayout(foreign, default, Colors.Black, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => textStroke.StrokeTextLayout(foreign, new Point(double.NaN, 0), Colors.Black, strokeStyle));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => textStroke.StrokeTextLayout(foreign, default, Colors.Black, new DrawingStrokeStyle(5000)));
        Assert.ThrowsExactly<ArgumentException>(() => textStroke.StrokeTextLayout(foreign, default, Colors.Black, strokeStyle));

        // Disposed checks
        context.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => edges.SetEdgeMode(EdgeMode.Aliased));
        Assert.ThrowsExactly<ObjectDisposedException>(() => textOptions.SetTextOptions(custom));
        Assert.ThrowsExactly<ObjectDisposedException>(() => textStroke.StrokeTextLayout(foreign, default, Colors.Black, strokeStyle));
    }

    private sealed class ForeignTextLayout()
        : TextLayout(new TextLayoutRequest("gradient", MicroSugar.Mxui.Typography.FontDescriptor.Default),
            new TextLayoutMetrics(new Size(64, 20), [], false))
    {
        protected override void DisposeCore() { }
    }

    [TestMethod]
    public void TextMaskValidatesArgumentsLayoutOwnershipAndDisposedState()
    {
        var context = new OhosDrawingSnapshotBackend.OhosDrawingContext(1, new OhosTextCache());
        var masks = (object)context as ITextMaskDrawingContext;
        Assert.IsNotNull(masks, "HarmonyOS software drawing context must implement ITextMaskDrawingContext for gradient text.");
        var foreign = new ForeignTextLayout();
        var bounds = new Rect(0, 0, 64, 20);
        Assert.ThrowsExactly<ArgumentNullException>(() => masks.PushTextMask(null!, default, bounds));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => masks.PushTextMask(foreign, new Point(double.NaN, 0), bounds));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => masks.PushTextMask(foreign, default, new Rect(0, 0, double.PositiveInfinity, 20)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => masks.PushTextMask(foreign, default, new Rect(0, 0, -1, 20)));
        Assert.ThrowsExactly<ArgumentException>(() => masks.PushTextMask(foreign, default, bounds));
        context.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => masks.PushTextMask(foreign, default, bounds));
    }

    [TestMethod]
    public void ValidatesPixelFormatAndPaddedRows()
    {
        OhosWindowBuffer.Validate(101, 52, 101, 52, 12, 448);
        Assert.ThrowsExactly<InvalidOperationException>(() => OhosWindowBuffer.Validate(101, 52, 101, 52, 12, 403));
        Assert.ThrowsExactly<InvalidOperationException>(() => OhosWindowBuffer.Validate(101, 52, 101, 52, 11, 448));
        Assert.ThrowsExactly<InvalidOperationException>(() => OhosWindowBuffer.Validate(101, 52, 52, 101, 12, 448));
        Assert.ThrowsExactly<InvalidOperationException>(() => OhosWindowBuffer.Validate(0, 0, 0, 0, 12, 0));
    }

    [TestMethod]
    public void StableFrameDoesNotReconfigureOrAllocatePixelStorage()
    {
        var queue = new Queue();
        using var host = queue.Create();
        var drawing = host.GetFeature<IDrawingSurfaceFeature>()!;
        host.Frame += (_, _) => drawing.BeginDraw().Dispose();
        for (int i = 0; i < 100; i++) queue.Draw(host);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) queue.Draw(host);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"10000 software frame callbacks (fake queue): {timer.Elapsed.TotalMilliseconds:F3} ms, {allocated / 10000d:F1} B/frame");
        Assert.AreEqual(10100, queue.Submits);
        Assert.AreEqual(1, queue.Configurations);
        Assert.IsTrue(allocated < 10000L * 1024);
        host.SetVisible(false);
        host.RequestFrame();
        Assert.IsNull(queue.Tick);
        host.SetVisible(true);
        queue.Draw(host);
        Assert.AreEqual(10101, queue.Submits);
    }
}
