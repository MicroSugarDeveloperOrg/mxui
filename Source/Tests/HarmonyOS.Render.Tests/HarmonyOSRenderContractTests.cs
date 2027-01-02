using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS.Render.Tests;

[TestClass]
public sealed unsafe class HarmonyOSRenderContractTests
{
    private sealed class FakeEglOps : IOhosEglOps
    {
        public int ContextCreates;
        public int ContextDestroys;
        public int SurfaceCreates;
        public int SurfaceDestroys;
        public int Swaps;
        public int UnbindCalls;
        public nint LastSurfaceWindow;
        public nint CurrentContext;
        public nint CurrentDraw;
        public nint CurrentRead;
        public readonly HashSet<nint> DeadSurfaces = [];
        public readonly HashSet<nint> LostContexts = [];
        public readonly List<nint> DestroyedContexts = [];
        private int _error = 0x3000;
        private nint _nextContext = 0x1100;
        private nint _nextSurface = 0x2000;

        public nint GetDisplay(nint displayId) => 0x1000;
        public bool Initialize(nint display, out int major, out int minor) { major = 1; minor = 5; return true; }
        public bool ChooseConfig(nint display, ReadOnlySpan<int> attribs, out nint config) { config = 0x1010; return true; }
        public nint CreateContext(nint display, nint config, ReadOnlySpan<int> attribs) { ContextCreates++; return _nextContext++; }
        public bool DestroyContext(nint display, nint context) { ContextDestroys++; DestroyedContexts.Add(context); return true; }
        public nint CreateWindowSurface(nint display, nint config, nint nativeWindow, ReadOnlySpan<int> attribs)
        {
            SurfaceCreates++;
            LastSurfaceWindow = nativeWindow;
            return _nextSurface++;
        }
        public bool DestroySurface(nint display, nint surface) { SurfaceDestroys++; return true; }
        public bool MakeCurrent(nint display, nint draw, nint read, nint context)
        {
            if (LostContexts.Contains(context)) { _error = 0x300E; return false; }
            if (DeadSurfaces.Contains(draw)) { _error = 0x300D; return false; }
            if (context == 0) UnbindCalls++;
            CurrentContext = context;
            CurrentDraw = draw;
            CurrentRead = read;
            return true;
        }
        public bool SwapBuffers(nint display, nint surface)
        {
            if (LostContexts.Contains(CurrentContext)) { _error = 0x300E; return false; }
            Swaps++;
            return true;
        }
        public int GetError() { int error = _error; _error = 0x3000; return error; }
        public nint GetCurrentDisplay() => CurrentContext == 0 ? 0 : 0x1000;
        public nint GetCurrentContext() => CurrentContext;
        public nint GetCurrentSurface(int readdraw) => readdraw == 0x305A ? CurrentRead : CurrentDraw;
    }

    private sealed class TrackingDisposable(Action onDispose) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            onDispose();
        }
    }

    [TestMethod]
    public void EglContextRebuildsWindowSurfaceOnSameNativeWindowWhenSizeChanges()
    {
        // Foldable locked invariant: same OHNativeWindow* with changed pixel size
        // must destroy old EGLSurface and recreate it WITHOUT recreating EGLContext.
        var egl = new FakeEglOps();
        nint sameWindow = 0xCAFE;
        using var ctx = new OhosEglContext(sameWindow, (1080, 2400), egl);

        Assert.AreEqual(1, egl.ContextCreates);
        Assert.AreEqual(1, egl.SurfaceCreates);
        Assert.AreEqual(0, egl.SurfaceDestroys);
        nint initialSurface = ctx.Surface;

        // Same dimensions -> reuse existing surface.
        ctx.ResizeWindowSurfaceIfNeeded(sameWindow, (1080, 2400));
        Assert.AreEqual(1, egl.SurfaceCreates);
        Assert.AreEqual(0, egl.SurfaceDestroys);
        Assert.AreEqual(initialSurface, ctx.Surface);

        // Unfold to inner display: SAME native window handle, NEW pixel dimensions.
        ctx.ResizeWindowSurfaceIfNeeded(sameWindow, (2200, 2480));
        Assert.AreEqual(1, egl.ContextCreates, "EGLContext must be preserved across foldable resize.");
        Assert.AreEqual(2, egl.SurfaceCreates);
        Assert.AreEqual(1, egl.SurfaceDestroys);
        Assert.AreNotEqual(initialSurface, ctx.Surface);
        Assert.AreEqual((2200, 2480), ctx.SurfaceSize);
        Assert.AreEqual(sameWindow, egl.LastSurfaceWindow);

        ctx.Dispose();
        Assert.AreEqual(1, egl.ContextDestroys);
        Assert.AreEqual(2, egl.SurfaceDestroys);
        Assert.IsNull(ctx.SurfaceSize);
    }

    [TestMethod]
    public void SurfaceHostNotifiesUnavailableBeforeReleasingWindowAndBlocksSetFrameDuringDraw()
    {
        var events = new List<string>();
        var pendingFrames = new List<Action>();

        using var host = new OhosRenderSurfaceHost(
            platformElementHandle: 0,
            retainWindow: _ => new TrackingDisposable(() => events.Add("window-unref")),
            scheduleFrame: action => pendingFrames.Add(action),
            cancelScheduledFrame: () => events.Add("frame-cancelled"));

        Assert.AreEqual("OH_NativeVSync", host.FrameClock);
        Assert.IsTrue(host.IsDisplaySynchronized);

        host.StateChanged += (_, _) => events.Add(host.IsAvailable ? "state-available" : "state-unavailable");
        host.Frame += (_, _) =>
        {
            events.Add("frame");
            Assert.ThrowsExactly<InvalidOperationException>(() => host.SetFrame(new Rect(0, 0, 200, 200)));
        };

        host.OnSurfaceCreated(0xABCD, 1080, 2400, 3.0);
        Assert.IsTrue(host.IsAvailable);

        // Coalesce multiple frame requests.
        host.RequestFrame();
        host.RequestFrame();
        Assert.AreEqual(1, pendingFrames.Count);
        pendingFrames[0].Invoke();
        CollectionAssert.Contains(events, "frame");

        // Cancel invalidates stale scheduled callback.
        host.RequestFrame();
        var staleCallback = pendingFrames[1];
        host.CancelFrame();
        staleCallback.Invoke();
        Assert.AreEqual(1, events.Count(e => e == "frame"));

        // Destruction MUST signal state-unavailable BEFORE releasing OHNativeWindow.
        events.Clear();
        host.OnSurfaceDestroyed();
        Assert.AreEqual("state-unavailable", events[0]);
        Assert.AreEqual("window-unref", events[1]);
    }

    [TestMethod]
    public void BackgroundStopsPresentationAndForegroundResumesOnlyAttachedSurfaces()
    {
        var life = new ApplicationLifeCycle();
        life.AttachStage(1, 10, 1080, 2400, 3);
        try
        {
            var frames = new List<Action>();
            using var host = new OhosRenderSurfaceHost(0, _ => new TrackingDisposable(() => { }), frames.Add, () => { });
            int count = 0;
            host.Frame += (_, _) => count++;
            host.OnSurfaceCreated(10, 1080, 2400, 3);
            host.RequestFrame();
            life.NotifyBackground();
            Assert.IsFalse(host.IsVisible);
            life.NotifyForeground();
            Assert.IsTrue(host.IsVisible);
            frames[0]();
            Assert.AreEqual(0, count);
            frames[1]();
            Assert.AreEqual(1, count);
            life.DetachStage(1);
            life.NotifyForeground();
            Assert.IsFalse(host.IsVisible);
        }
        finally { life.NotifyDestroyed(); }
    }

    private sealed class FakeLayout(TextLayoutRequest request, TextLayoutMetrics metrics, object owner, long generation)
        : TextLayout(request, metrics)
    {
        internal void Validate(object currentOwner, long currentGeneration)
        {
            ThrowIfDisposed();
            if (owner != currentOwner || generation != currentGeneration) throw new InvalidOperationException();
        }

        protected override void DisposeCore() { }
    }

    private sealed class FakeGlyphOps(Func<Color, int> pixelForInk) : IOhosGlyphRasterOps
    {
        public int RasterCalls;
        public TextLayout CreateLayout(TextLayoutRequest request, object owner, long generation)
        {
            var metrics = new TextLayoutMetrics(new Size(10, 10), [new TextLineMetrics(0, request.Text.Length, 0, 0, 10, 10, 8, false)]);
            return new FakeLayout(request, metrics, owner, generation);
        }
        public void Validate(TextLayout layout, object owner, long generation)
            => ((FakeLayout)layout).Validate(owner, generation);
        public int StrokeCalls;
        public bool RasterizeToArgb(TextLayout layout, Rect region, double scaleX, double scaleY, int width, int height, Color ink, Span<int> argbOut)
        {
            RasterCalls++;
            argbOut.Fill(pixelForInk(ink));
            return true;
        }
        public bool RasterizeStrokeToArgb(TextLayout layout, Rect region, double scaleX, double scaleY, int width, int height, DrawingStrokeStyle style, Span<int> argbOut)
        {
            StrokeCalls++;
            argbOut.Fill(pixelForInk(Colors.White));
            return true;
        }
    }

    [TestMethod]
    public void OpenGlesOwnsLayoutAndFailureFeaturesBeforeWindowCreation()
    {
        using var host = new OhosOpenGlesRenderSurfaceHost();
        Assert.AreSame(host, host.GetFeature<IRenderSurfaceTextLayoutFeature>());
        Assert.AreSame(host, host.GetFeature<IRenderSurfaceFailureFeature>());
        Assert.IsNull(host.CreateTextLayout(new TextLayoutRequest("Hi")));
        Assert.AreEqual(0L, host.SubmittedFrames);
    }

    [TestMethod]
    public void GlyphTilesConvertPremultipliedCoverageAndRejectStaleSurfaces()
    {
        var owner = new OhosTextCache();
        owner.SetGeneration(2);
        var native = new OhosGlyphRasterizer();
        var request = new TextLayoutRequest("Hi");
        Assert.ThrowsExactly<InvalidOperationException>(() => native.Create(request, owner, 1));
        owner.Clear();
        Assert.ThrowsExactly<InvalidOperationException>(() => native.Create(request, owner, 2));

        var mono = new OhosGlyphRasterizer(new FakeGlyphOps(ink =>
            ink == Colors.White ? unchecked((int)0x80808080u) : unchecked((int)0x80000000u)));
        using var layout = mono.Create(request, owner, 1);
        var mask = mono.RasterizeTile(layout, new Rect(0, 0, 1, 1), 1, 1, owner, 1, Colors.Red, out var color);
        Assert.IsFalse(color);
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 128 }, mask.CopyRgba32Pixels());
        var strokeOps = new FakeGlyphOps(_ => unchecked((int)0xc0c0c0c0u));
        var strokeRaster = new OhosGlyphRasterizer(strokeOps);
        using var strokeLayout = strokeRaster.Create(request, owner, 1);
        var strokeMask = strokeRaster.RasterizeStroke(strokeLayout, new Rect(0, 0, 2, 1), 1, 1, new DrawingStrokeStyle(2), owner, 1);
        Assert.AreEqual(1, strokeOps.StrokeCalls);
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 192, 255, 255, 255, 192 }, strokeMask.CopyRgba32Pixels());
        var emoji = new OhosGlyphRasterizer(new FakeGlyphOps(_ => unchecked((int)0x80804000u)));
        using var emojiLayout = emoji.Create(request, owner, 1);
        var tile = emoji.RasterizeTile(emojiLayout, new Rect(0, 0, 1, 1), 1, 1, owner, 1, Colors.White, out color);
        Assert.IsTrue(color);
        CollectionAssert.AreEqual(new byte[] { 255, 128, 0, 128 }, tile.CopyRgba32Pixels());
    }

    [TestMethod]
    public void GlyphRasterizerEnforcesTileBoundsAndClassifiesMonochromeVsColorInk()
    {
        var owner = new object();
        var request = new TextLayoutRequest("Hi");

        // Monochrome glyph: white probe draws white, black probe draws black -> hasColorInk = false.
        var monoOps = new FakeGlyphOps(ink => ink == Colors.White ? unchecked((int)0xFFFFFFFFu) : unchecked((int)0xFF000000u));
        var mono = new OhosGlyphRasterizer(monoOps);
        using var monoLayout = mono.Create(request, owner, 1);
        var monoTile = mono.RasterizeTile(monoLayout, new Rect(0, 0, 4, 4), 1, 1, owner, 1, Colors.Red, out bool monoColor);
        Assert.IsFalse(monoColor);
        Assert.AreEqual(2, monoOps.RasterCalls);
        Assert.AreEqual(4, monoTile.PixelWidth);

        // Intrinsic color glyph (emoji): white probe still contains orange RGB -> hasColorInk = true.
        var emojiOps = new FakeGlyphOps(_ => unchecked((int)0xFFFF8800u));
        var emoji = new OhosGlyphRasterizer(emojiOps);
        using var emojiLayout = emoji.Create(request, owner, 1);
        var emojiTile = emoji.RasterizeTile(emojiLayout, new Rect(0, 0, 4, 4), 1, 1, owner, 1, Colors.White, out bool emojiColor);
        Assert.IsTrue(emojiColor);
        Assert.AreEqual(1, emojiOps.RasterCalls);

        // Enforce 1024x1024 cap.
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            mono.Rasterize(monoLayout, new Rect(0, 0, 2000, 16), 1, 1, owner, 1));

        // Reject obsolete generation.
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            mono.GetCaretBounds(monoLayout, 1, owner, 999));
    }

    [TestMethod]
    public void LineInkBottomPreservesUnroundedDescenderAcrossScales()
    {
        // HarmonyOS Sans @ 14pt: OH_Drawing rounds 12.992 + 3.416 = 16.408 down to line.Height = 16.0.
        const double roundedLineHeight = 16.0;
        const double ascent = 12.992;
        const double descent = 3.416;
        double unrounded = OhosSoftwareTextLayout.LineInkBottom(0, roundedLineHeight, ascent, descent);
        Assert.AreEqual(16.408, unrounded, 1e-6);

        // Multi-line preserves line spacing while keeping last-line descender height (zero cumulative drift across 200 lines).
        Assert.AreEqual(32.408, OhosSoftwareTextLayout.LineInkBottom(16.0, roundedLineHeight, ascent, descent), 1e-6);
        double top = 0, inkHeight = 0;
        var lines = new TextLineMetrics[200];
        for (int i = 0; i < 200; i++)
        {
            lines[i] = OhosSoftwareTextLayout.MeasureLine("L Agjpy 居中", 0, 10, 0, top, 80, roundedLineHeight, ascent, false, false, 0);
            inkHeight = Math.Max(inkHeight, OhosSoftwareTextLayout.LineInkBottom(top, roundedLineHeight, ascent, descent));
            top += roundedLineHeight;
        }
        double totalHeight = Math.Max(top, inkHeight);
        var multiMetrics = new TextLayoutMetrics(new Size(80, totalHeight), lines);
        Assert.AreEqual(0.0, multiMetrics.Lines[0].Top, 1e-6);
        Assert.AreEqual(1584.0, multiMetrics.Lines[99].Top, 1e-6);
        Assert.AreEqual(2384.0, multiMetrics.Lines[149].Top, 1e-6);
        Assert.AreEqual(2544.0, multiMetrics.Lines[159].Top, 1e-6);
        Assert.AreEqual(3184.0, multiMetrics.Lines[199].Top, 1e-6);
        Assert.AreEqual(3200.408, multiMetrics.Size.Height, 1e-6);

        // When OH_Drawing already rounded upward (e.g. 16.6 -> 17.0), keep the larger lineHeight.
        Assert.AreEqual(17.0, OhosSoftwareTextLayout.LineInkBottom(0, 17.0, 13.0, 3.6), 1e-6);

        // Compare unclipped software ink bottom vs OhosGlyphRasterizer tile ink bottom at 1.0, 1.46, 1.9, 2.0.
        var owner = new object();
        var ops = new DescenderRowGlyphOps(ascent + descent);
        var rasterizer = new OhosGlyphRasterizer(ops);
        using var layout = rasterizer.Create(new TextLayoutRequest("Agjpy 居中"), owner, 1);

        foreach (double scale in new[] { 1.0, 1.46, 1.9, 2.0 })
        {
            int swMaxInkY = (int)Math.Floor((ascent + descent) * scale);
            var tile = rasterizer.RasterizeTile(layout, new Rect(0, 0, 80, unrounded), scale, scale, owner, 1, Colors.Black, out _);
            var pixels = tile.CopyRgba32Pixels();
            int gpuMaxInkY = -1;
            for (int y = 0; y < tile.PixelHeight; y++)
                for (int x = 0; x < tile.PixelWidth; x++)
                    if (pixels[(y * tile.PixelWidth + x) * 4 + 3] > 20)
                    {
                        gpuMaxInkY = y;
                        break;
                    }

            Assert.IsTrue(Math.Abs(gpuMaxInkY - swMaxInkY) <= 1,
                $"Scale {scale:F2}: GPU tile max ink row ({gpuMaxInkY}) diverged from SW ({swMaxInkY}) by > 1 physical pixel.");
            Assert.AreEqual(swMaxInkY, gpuMaxInkY,
                $"Scale {scale:F2}: expected bottom descender row {swMaxInkY} inside rasterized tile (height={tile.PixelHeight}).");
        }
    }

    private sealed class DescenderRowGlyphOps(double descenderBottomDp) : IOhosGlyphRasterOps
    {
        public TextLayout CreateLayout(TextLayoutRequest request, object owner, long generation)
            => new FakeLayout(request);

        public void Validate(TextLayout layout, object owner, long generation) { }

        public bool RasterizeToArgb(TextLayout layout, Rect region, double scaleX, double scaleY, int width, int height, Color ink, Span<int> argbOut)
        {
            int inkRow = (int)Math.Floor(descenderBottomDp * scaleY);
            int argb = unchecked((int)(((uint)ink.A << 24) | ((uint)ink.R << 16) | ((uint)ink.G << 8) | ink.B));
            for (int y = Math.Min(1, height - 1); y <= Math.Min(inkRow, height - 1); y++)
                for (int x = 0; x < width; x++)
                    argbOut[y * width + x] = argb;
            return true;
        }

        public bool RasterizeStrokeToArgb(TextLayout layout, Rect region, double scaleX, double scaleY, int width, int height, DrawingStrokeStyle style, Span<int> argbOut)
            => true;

        private sealed class FakeLayout(TextLayoutRequest request)
            : TextLayout(request, new TextLayoutMetrics(new Size(80, 16.408), []))
        {
            protected override void DisposeCore() { }
        }
    }

    private sealed class RecordingCanvasOps : IOhosDrawingCanvasOps
    {
        public readonly List<string> Calls = new();
        public void Clear(uint argb) => Calls.Add($"clear:{argb:X8}");
        public void Save() => Calls.Add("save");
        public void Restore() => Calls.Add("restore");
        public void Translate(float dx, float dy) => Calls.Add($"translate:{dx},{dy}");
        public void Scale(float sx, float sy) => Calls.Add($"scale:{sx},{sy}");
        public void ClipRect(Rect rect, bool antiAlias) => Calls.Add($"clip:{rect.Width}x{rect.Height}:{antiAlias}");
        public void FillRect(Rect rect, uint argb) => Calls.Add($"fill:{argb:X8}");
        public void StrokeRect(Rect rect, uint argb, float width) => Calls.Add($"stroke:{argb:X8}:{width}");
    }

    [TestMethod]
    public void DrawingSessionBalancesSaveRestoreAndDispatchesPrimitives()
    {
        var ops = new RecordingCanvasOps();
        using (var session = new OhosDrawingSession(ops))
        {
            session.Clear(Colors.White);
            using (session.PushState())
            {
                Assert.AreEqual(1, session.SaveDepth);
                session.Translate(10, 20);
                session.Scale(2, 2);
                session.ClipRect(new Rect(0, 0, 100, 50));
                session.FillRect(new Rect(0, 0, 40, 20), Colors.Red);
                session.StrokeRect(new Rect(0, 0, 40, 20), Colors.Black, 2);
                // Intentionally leak an inner PushState to verify Dispose unwinds it.
                _ = session.PushState();
                Assert.AreEqual(2, session.SaveDepth);
            }
            Assert.AreEqual(1, session.SaveDepth);
        }

        Assert.AreEqual(2, ops.Calls.Count(c => c == "save"));
        Assert.AreEqual(2, ops.Calls.Count(c => c == "restore"));
        CollectionAssert.Contains(ops.Calls, "clear:FFFFFFFF");
        CollectionAssert.Contains(ops.Calls, "fill:FFFF0000");
        CollectionAssert.Contains(ops.Calls, "stroke:FF000000:2");
    }

    private sealed class FakeBackend(FakeEglOps egl, List<string> log) : IDeferredGlDrawingBackend
    {
        public string BackendName => "Fake";
        public string Renderer => "Fake";
        public long TextureBytes => 0;
        public IAbortableDrawingSession BeginDraw(RenderSurfaceInfo info, IDrawingGlyphRasterizer text, object layoutOwner) => new Session();
        public void CompleteFrame(bool publish) { }
        public void Dispose() => log.Add($"delete {egl.CurrentContext:x} {egl.CurrentDraw:x}");
        public void Abandon() => log.Add("abandon");

        private sealed class Session : IAbortableDrawingSession
        {
            public IDrawingContext Context => null!;
            public void Abort() { }
            public void Dispose() { }
        }
    }

    /// <summary>A surface that has drawn its first frame. Its EGL surfaces count up from 0x2000, contexts from 0x1100.</summary>
    private static (OhosOpenGlesRenderSurfaceHost Host, OhosRenderSurfaceHost Native, Action Draw) GlesSurface(FakeEglOps egl, List<string> log, nint window)
    {
        Action? tick = null;
        var native = new OhosRenderSurfaceHost(0, _ => new TrackingDisposable(() => { }), action => tick = action, () => tick = null);
        native.OnSurfaceCreated(window, 100, 100, 1);
        var host = new OhosOpenGlesRenderSurfaceHost(native, _ => new FakeBackend(egl, log), new OhosGlyphRasterizer(new FakeGlyphOps(static _ => 0)), egl: egl);
        host.Frame += (_, _) => host.BeginGpuDraw(host.Info, default!).Dispose();
        void Draw() { native.RequestFrame(); var run = tick; tick = null; run?.Invoke(); }
        Draw();
        Assert.IsNull(host.LastError);
        return (host, native, Draw);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ANewSurfaceStartsWithANewContextAfterALossWhileOthersStillHoldTheOldOne(bool lostWhileBound)
    {
        var egl = new FakeEglOps();
        var log = new List<string>();
        var first = GlesSurface(egl, log, 0xAA01);
        var second = GlesSurface(egl, log, 0xAA02);
        Assert.AreEqual(1, egl.ContextCreates);

        egl.LostContexts.Add(0x1100);
        if (!lostWhileBound) egl.MakeCurrent(0x1000, 0, 0, 0);
        second.Draw();
        Assert.IsNotNull(second.Host.LastError);
        CollectionAssert.AreEqual(new[] { "abandon" }, log, "Nothing can be deleted in a lost context.");
        Assert.AreEqual(0, egl.ContextDestroys, "The first surface still holds the lost context.");

        var retry = GlesSurface(egl, log, 0xAA02);
        Assert.AreEqual(2, egl.ContextCreates);
        Assert.AreEqual((nint)0x1101, egl.CurrentContext);

        first.Host.Dispose();
        CollectionAssert.AreEqual(new nint[] { 0x1100 }, egl.DestroyedContexts, "The last owner destroys the lost context only.");
        var joined = GlesSurface(egl, log, 0xAA03);
        Assert.AreEqual(2, egl.ContextCreates, "Later surfaces share the new context.");
        joined.Host.Dispose(); retry.Host.Dispose(); second.Host.Dispose();
        CollectionAssert.AreEqual(new nint[] { 0x1100, 0x1101 }, egl.DestroyedContexts);
    }

    [TestMethod]
    public void TexturesAreDeletedThroughAnotherSurfaceWhenTheWindowWentFirst()
    {
        var egl = new FakeEglOps();
        var log = new List<string>();
        var first = GlesSurface(egl, log, 0xAA01);
        var second = GlesSurface(egl, log, 0xAA02);
        first.Draw();

        egl.DeadSurfaces.Add(0x2001);
        second.Native.OnSurfaceDestroyed();
        CollectionAssert.AreEqual(new[] { "delete 1100 2000" }, log);
        Assert.AreEqual((nint)0x2000, egl.CurrentDraw, "The first surface stays current.");
        Assert.AreEqual(0, egl.ContextDestroys);

        // The window comes back. Losing it was no failure of the renderer.
        Assert.IsNull(second.Host.LastError);
        second.Native.OnSurfaceCreated(0xAA02, 100, 100, 1);
        int swaps = egl.Swaps;
        second.Draw();
        Assert.AreEqual(swaps + 1, egl.Swaps);

        // No surface is left to borrow: the last owner takes the context and all it holds with it.
        egl.MakeCurrent(0x1000, 0, 0, 0);
        egl.DeadSurfaces.Add(0x2000); egl.DeadSurfaces.Add(0x2002);
        second.Native.OnSurfaceDestroyed();
        first.Native.OnSurfaceDestroyed();
        CollectionAssert.AreEqual(new[] { "delete 1100 2000", "abandon", "abandon" }, log);
        CollectionAssert.AreEqual(new nint[] { 0x1100 }, egl.DestroyedContexts);
        Assert.IsNull(first.Host.LastError ?? second.Host.LastError);
        second.Host.Dispose(); first.Host.Dispose();
    }

    [TestMethod]
    public void SharedEglContextReusesContextAcrossSurfacesAndUnbindsOnlyOwningSurface()
    {
        var egl = new FakeEglOps();
        var first = new OhosEglContext(0xAA01, (1080, 2400), egl, shareContext: true);
        var second = new OhosEglContext(0xAA02, (600, 400), egl, shareContext: true);

        try
        {
            Assert.AreEqual(1, egl.ContextCreates, "Second surface must reuse thread-local shared EGLContext.");
            Assert.AreEqual(first.Context, second.Context);
            Assert.AreEqual(2, egl.SurfaceCreates);
            Assert.AreNotEqual(first.Surface, second.Surface);

            // Bind the first surface as current, then dispose the second surface.
            // Disposing the second surface must NOT destroy the shared context or unbind the first surface.
            using (first.MakeCurrent())
            {
                second.Dispose();
                Assert.AreEqual(0, egl.ContextDestroys);
                Assert.AreEqual(1, egl.SurfaceDestroys);
                Assert.AreEqual(0, egl.UnbindCalls);
                Assert.AreEqual(first.Surface, egl.CurrentDraw);
            }

            // Now dispose the last owner -> shared context is destroyed and unbound cleanly.
            first.Dispose();
            Assert.AreEqual(1, egl.ContextDestroys);
            Assert.AreEqual(2, egl.SurfaceDestroys);
        }
        finally
        {
            second.Dispose();
            first.Dispose();
        }
    }
}
