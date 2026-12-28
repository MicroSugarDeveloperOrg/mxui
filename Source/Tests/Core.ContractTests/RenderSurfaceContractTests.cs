using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.DrawControls;
using System.Collections.Concurrent;

using DrawingColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class RenderSurfaceContractTests
{
    [TestMethod]
    public void BoundedStarGridDoesNotSubscribeDrawingContentToNaturalSizing()
    {
        TestAppContext.EnsureInitialized();
        using var content = new SizingContent { Width = 40, Height = 20 };
        using var view = new DrawingContentView(content);
        using var grid = new Grid { ColumnDefinitions = new ColumnDefinitionCollection { new(GridLength.Star(1)) } };
        grid.Children.Add(view);

        grid.Measure(480, 360);
        Assert.AreEqual(new Size(480, 360), grid.DesiredSize);
        var initialMeasures = content.Measures;
        content.Width = 80;
        Assert.AreEqual(initialMeasures, content.Measures,
            "A fixed viewport should never probe or subscribe to the scene's natural size.");

        grid.Measure(double.PositiveInfinity, 360);
        Assert.AreEqual(new Size(80, 360), grid.DesiredSize,
            "A star track still measures its content when its dimension is unbounded.");

        grid.ColumnDefinitions[0].Width = GridLength.Auto;
        grid.Measure(480, 360);
        Assert.AreEqual(new Size(80, 360), grid.DesiredSize,
            "Auto tracks still measure their content under finite constraints.");
    }

    [TestMethod, DoNotParallelize]
    public void DrawingContentDefersUnboundedRemeasureAcrossSurfaces()
    {
        var previousApplication = MxuiApplication.SharedApplication;
        using var dispatcher = new QueuedDispatcher();
        try
        {
            MxuiApplication.SharedApplication = null!;
            TestAppContext.EnsureInitialized().AttachDispatcherProvider(dispatcher);
            using var content = new SizingContent { Width = 40, Height = 20 };
            using var owner = new RenderSurfaceController(new Host());
            using var view = new DrawingContentView(content);
            view.RecoveryController = owner;
            view.Measure(double.PositiveInfinity, double.PositiveInfinity);
            Assert.AreEqual(new Size(40, 20), view.DesiredSize);

            var popupHost = new Host();
            using var popup = new RenderSurfaceController(popupHost)
            {
                Renderer = new Renderer
                {
                    OnRender = () =>
                    {
                        content.Width = 60;
                        content.Width = 80;
                    }
                }
            };
            var before = content.Measures;
            popup.InvalidateVisual();
            popupHost.Tick();

            Assert.IsNull(popup.LastError);
            Assert.AreEqual(before, content.Measures, "A popup frame must not remeasure its owner.");
            dispatcher.RunNext();
            Assert.IsGreaterThan(before, content.Measures);
            view.Measure(double.PositiveInfinity, double.PositiveInfinity);
            Assert.AreEqual(new Size(80, 20), view.DesiredSize);
        }
        finally { MxuiApplication.SharedApplication = previousApplication; }
    }

    [TestMethod]
    public void SizeToContentPreservesTheViewportUntilTheNativeTextCanBeMeasured()
    {
        TestAppContext.EnsureInitialized();
        var host = new Host();
        using var controller = new RenderSurfaceController(host) { Renderer = new Renderer() };
        using var label = new DrawingTextBlock { Text = "Measure on the native surface" };
        using var stack = new DrawingStack { Margin = new Thickness(28) };
        stack.Children.Add(label);
        using var scene = new DrawingScene(null) { Content = stack };
        using var view = new DrawingContentView(scene) { RecoveryController = controller };
        using var window = new Window
        {
            Width = 630, Height = 240, Content = view, SizeToContent = SizeToContent.WidthAndHeight
        };

        window.Measure(630, 240);
        Assert.AreEqual(Size.Zero, label.DesiredSize);
        Assert.AreEqual(new Size(56, 56), scene.DesiredSize);
        Assert.AreEqual(630d, window.Width);
        Assert.AreEqual(240d, window.Height);

        host.Tick();
        Assert.IsTrue(controller.HasStartedRendering);
        label.Width = 124;
        label.Height = 20;
        view.RefreshStartupWindowMeasure();
        window.Measure(630, 240);
        Assert.AreEqual(180d, window.Width);
        Assert.AreEqual(76d, window.Height);
    }

    [TestMethod, DoNotParallelize]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void ContentSizedWindowCanMeasureTextBeforeItsFirstFrame(bool sizeFirst, bool transient)
    {
        var previousApplication = MxuiApplication.SharedApplication;
        using var dispatcher = new QueuedDispatcher();
        try
        {
            MxuiApplication.SharedApplication = null!;
            TestAppContext.EnsureInitialized().AttachDispatcherProvider(dispatcher);
            var text = transient ? new TransientPreShowText() : new PreShowText();
            var host = new Host { IsVisible = false, IsAvailable = !transient, Feature = text };
            using var controller = new RenderSurfaceController(host) { Renderer = new Renderer() };
            using var label = new DrawingTextBlock { Text = "Measure before show" };
            using var scene = new DrawingScene(null) { Content = label };
            using var view = new DrawingContentView(scene) { RecoveryController = controller };
            using var window = new Window { Width = 630, Height = 240, Padding = new Thickness(12) };
            if (sizeFirst) window.SizeToContent = SizeToContent.WidthAndHeight;
            window.Content = view;
            if (!sizeFirst) window.SizeToContent = SizeToContent.WidthAndHeight;
            ((IDrawingLayoutSurfaceContent)scene).SetLayoutSurface(host);
            scene.OnLoaded();

            Assert.AreEqual(630d, window.Width);
            Assert.AreEqual(240d, window.Height);
            WindowLayout.PrepareFirstShow(window);

            Assert.AreEqual(new Size(label.Text.Length * 8, 18), label.DesiredSize);
            Assert.AreEqual((double)label.Text.Length * 8 + 24, window.Width);
            Assert.AreEqual(42d, window.Height);
            Assert.AreEqual(0, host.Requests);
            Assert.IsFalse(controller.HasStartedRendering);
            Assert.IsNotEmpty(text.Layouts);
            Assert.AreEqual(transient, text.Layouts.All(layout => layout.IsDisposed),
                "Layouts from a different native device or generation must retire before the first frame.");
            dispatcher.RunNext();
        }
        finally { MxuiApplication.SharedApplication = previousApplication; }
    }

    [TestMethod, DoNotParallelize]
    [DataRow(false)] [DataRow(true)]
    public void AViewInAnUnboundedLayoutMeasuresItsTextBeforeItsFirstFrame(bool transient)
    {
        TestAppContext.EnsureInitialized();
        var text = transient ? new TransientPreShowText() : new PreShowText();
        var host = new Host { IsAvailable = !transient, Feature = text };
        using var controller = new RenderSurfaceController(host) { Renderer = new Renderer() };
        using var label = new DrawingTextBlock { Text = "Measured inside a scrolling page" };
        using var scene = new DrawingScene(null) { Content = label };
        using var view = new DrawingContentView(scene) { RecoveryController = controller };
        using var page = new StackPanel(); page.Children.Add(view);
        ((IDrawingLayoutSurfaceContent)scene).SetLayoutSurface(host);
        scene.OnLoaded();

        page.Measure(400, double.PositiveInfinity);

        Assert.IsFalse(controller.HasStartedRendering);
        Assert.AreEqual(18d, view.DesiredSize.Height, "Without a height the view would get no surface and no first frame.");
        var layouts = text.Layouts.Count;
        page.Measure(400, double.PositiveInfinity);
        Assert.AreEqual(layouts, text.Layouts.Count, "A repeated measure does not shape the text again.");
        label.Text = "Changed"; page.Measure(400, double.PositiveInfinity);
        Assert.AreEqual(18d, view.DesiredSize.Height);
        view.Height = 60; page.Measure(400, double.PositiveInfinity);
        Assert.AreEqual(60d, view.DesiredSize.Height);
    }

    private sealed class TransientPreShowText : PreShowText, IRenderSurfaceTransientPreShowTextLayoutFeature { }

    private class PreShowText : IRenderSurfacePreShowTextLayoutFeature
    {
        public List<TextLayout> Layouts { get; } = [];
        public TextLayout CreateTextLayout(TextLayoutRequest request)
        {
            var layout = new Layout(request);
            Layouts.Add(layout);
            return layout;
        }

        private sealed class Layout(TextLayoutRequest request) : TextLayout(request,
            new TextLayoutMetrics(new Size(request.Text.Length * 8, 18), Array.Empty<TextLineMetrics>()))
        {
            protected override void DisposeCore() { }
        }
    }

    [TestMethod]
    public void SizeToContentWithoutControllerUsesOnlyKnownDimensions()
    {
        TestAppContext.EnsureInitialized();
        using var content = new SizingContent { Width = 124 };
        using var view = new DrawingContentView(content);
        using var window = new Window
        {
            Width = 630, Height = 240, Content = view, SizeToContent = SizeToContent.WidthAndHeight
        };

        window.Measure(630, 240);
        Assert.AreEqual(124d, window.Width);
        Assert.AreEqual(240d, window.Height, "An unmeasurable height must retain its declared size.");
    }

    [TestMethod, DoNotParallelize]
    [DataRow(false)]
    [DataRow(true)]
    public void SizeToContentUsesProvisionalMetricsDuringHiddenOrFailedStartupAndRefreshesAfterRendering(bool visible)
    {
        var previousApplication = MxuiApplication.SharedApplication;
        using var dispatcher = new QueuedDispatcher();
        try
        {
            MxuiApplication.SharedApplication = null!;
            TestAppContext.EnsureInitialized().AttachDispatcherProvider(dispatcher);
            var host = new Host { IsVisible = visible };
            var renderer = new Renderer { Throw = visible };
            using var controller = new RenderSurfaceController(host) { Renderer = renderer };
            using var content = new SizingContent { Width = 124, Height = 20 };
            using var view = new DrawingContentView(content) { RecoveryController = controller };
            using var window = new Window
            {
                Width = 630, Height = 240, Content = view, SizeToContent = SizeToContent.WidthAndHeight
            };
            controller.Failed += (_, _) => view.RefreshFailedStartupWindowMeasure();

            window.Measure(630, 240);
            Assert.AreEqual(630d, window.Width);
            host.Tick();
            Assert.AreEqual(visible, controller.LastError is not null);
            dispatcher.RunNext();
            window.Measure(630, 240);
            Assert.AreEqual(124d, window.Width);
            Assert.AreEqual(20d, window.Height);

            renderer.Throw = false;
            if (visible) controller.Retry();
            else { host.IsVisible = true; host.Change(); }
            host.Tick();
            Assert.IsNull(controller.LastError);
            Assert.IsTrue(controller.HasStartedRendering);
            view.RefreshStartupWindowMeasure();
            dispatcher.RunNext();
            Assert.AreEqual(WindowContentMeasure.Ready, ((IWindowProvisionalContentMeasure)view).GetSizeToContentMeasure());
        }
        finally { MxuiApplication.SharedApplication = previousApplication; }
    }

    private sealed class QueuedDispatcher : MxuiDispatcherBase, IDisposable
    {
        private readonly int _uiThread = Environment.CurrentManagedThreadId;
        private readonly BlockingCollection<Action> _callbacks = new();
        public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _uiThread;
        protected override void Post(Action action) => _callbacks.Add(action);
        public void RunNext()
        {
            Assert.IsTrue(_callbacks.TryTake(out var callback, TimeSpan.FromSeconds(3)));
            callback!();
        }
        public void Dispose() => _callbacks.Dispose();
    }

    private sealed class SizingContent : DrawingElement, IDrawingContent
    {
        public int Measures { get; private set; }
        public IRenderSurfaceRenderer CreateRenderer() => throw new NotSupportedException();
        public IDisposable AcquirePresentation() => throw new NotSupportedException();
        protected override Size MeasureOverride(Size constraint)
        {
            Measures++;
            return base.MeasureOverride(constraint);
        }
    }

    [TestMethod]
    public void NativeFrameTimeDrivesDeltaAndResetsOnClockChangesRestoresAndIdle()
    {
        var host = new Host(); var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer, RenderMode = RenderMode.Continuous };
        RenderSurfaceFrameEventArgs At(double milliseconds, string source = "display") => new(TimeSpan.FromMilliseconds(milliseconds), source);
        host.Tick(At(1000)); host.Tick(At(1008));
        Assert.AreEqual(TimeSpan.FromMilliseconds(8), renderer.RenderedFrames[^1].Delta);
        var otherClock = At(10, "different-display-domain"); host.Tick(otherClock);
        Assert.AreEqual(TimeSpan.Zero, renderer.RenderedFrames[^1].Delta);
        Assert.AreSame(otherClock, renderer.RenderedFrames[^1].DisplayTiming);
        host.Tick(At(9, "different-display-domain"));
        Assert.AreEqual(TimeSpan.Zero, renderer.RenderedFrames[^1].Delta, "A clock rewind must not produce negative animation time.");
        host.Change(); host.Tick(At(10000));
        Assert.AreEqual(TimeSpan.Zero, renderer.RenderedFrames[^1].Delta, "State/DPI/visibility changes invalidate the previous clock baseline.");
        controller.RenderMode = RenderMode.OnDemand; host.Tick(At(10008));
        controller.InvalidateVisual(); host.Tick(At(90000));
        Assert.AreEqual(TimeSpan.Zero, renderer.RenderedFrames[^1].Delta, "Idle time must not finish a newly started transition.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RenderSurfaceFrameEventArgs(TimeSpan.FromTicks(-1), "display"));
    }
    [TestMethod]
    public void CallbackClockKeepsNativeTimingWithoutAdvancingThroughAStaleDisplaySample()
    {
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer, RenderMode = RenderMode.Continuous };
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        host.Tick(new RenderSurfaceFrameEventArgs(TimeSpan.FromSeconds(1), "display", null, useCallbackTimeForAnimation: true));
        var lateSample = new RenderSurfaceFrameEventArgs(TimeSpan.FromMinutes(1), "display", TimeSpan.FromMinutes(1.01),
            useCallbackTimeForAnimation: true);
        host.Tick(lateSample);
        var frame = renderer.RenderedFrames[^1];
        Assert.AreSame(lateSample, frame.DisplayTiming);
        Assert.IsTrue(frame.Delta > TimeSpan.Zero && frame.Delta <= elapsed.Elapsed);
        host.Tick(new RenderSurfaceFrameEventArgs(TimeSpan.FromMinutes(2), "display"));
        Assert.AreEqual(TimeSpan.Zero, renderer.RenderedFrames[^1].Delta);
    }

    [TestMethod, DoNotParallelize]
    public void FailureDiagnosticsKeepTheErrorAndDoNotInterruptFailureNotification()
    {
        var previous = RenderPerformanceDiagnostics.Sink;
        string? details = null;
        RenderPerformanceDiagnostics.Sink = (stage, subject, _) =>
        {
            if (stage != "Surface.Failed") return;
            details = subject;
            throw new InvalidOperationException("Diagnostic sink failed.");
        };
        try
        {
            var host = new Host();
            using var controller = new RenderSurfaceController(host) { Renderer = new Renderer { Throw = true } };
            var failed = 0; controller.Failed += (_, _) => failed++;
            host.Tick();
            Assert.AreEqual(1, failed);
            Assert.IsNotNull(controller.LastError);
            Assert.IsNotNull(details);
            StringAssert.Contains(details, controller.LastError.GetType().FullName!);
            StringAssert.Contains(details, controller.LastError.Message);
            controller.InvalidateVisual(); host.Tick();
            Assert.AreEqual(1, failed, "Diagnostics must not change the renderer's failure/retry contract.");
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; }
    }

    sealed class TransferControl : IGpuTriangleTransferControlFeature
    {
        public event EventHandler? TriangleTransferStateChanged { add { } remove { } }
        public GpuTriangleTransferStatus TriangleTransferStatus { get; } = new(GpuTriangleTransferState.Failed, true, GpuTriangleTransferFailure.Worker, canRetry:true);
        public GpuTriangleTransferDiagnostics TriangleTransferDiagnostics { get; } = new();
        public bool IsTransferProfilingEnabled { get; set; }
        public Action? Retrying;
        public Task<GpuTriangleTransferStatus> ProbeTriangleTransferAsync() => Task.FromResult(TriangleTransferStatus);
        public void RetryTriangleTransfer() => Retrying?.Invoke();
    }
    [TestMethod]
    public void ExplicitRetryRecoversTransportBeforeReattachingAndReportsRecoveryFailure()
    {
        var renderer = new Renderer { Throw = true };
        var control = new TransferControl();
        var host = new Host { Feature = control };
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick(); Assert.IsNotNull(controller.LastError);
        control.Retrying = () => { renderer.Calls.Add("transport retry"); renderer.Throw = false; };
        controller.Retry(); host.Tick(); Assert.IsNull(controller.LastError);
        var retry = renderer.Calls.IndexOf("transport retry");
        Assert.AreEqual("attach", renderer.Calls[retry + 1]);
        control.Retrying = () => throw new InvalidOperationException("retry failed");
        controller.Retry(); Assert.AreEqual("retry failed", controller.LastError!.Message);
        var frames = renderer.RenderedFrames.Count; host.Tick(); Assert.AreEqual(frames, renderer.RenderedFrames.Count);
    }
    sealed class Host : IRenderSurfaceHost, IRenderSurface, IRenderSurfaceDamageHost, IRenderSurfaceExposeHost
    {
        public IRenderSurface Surface => this;
        public IPlatformView PlatformView { get; } = new PlatformView<object>(new object(), 0, () => { });
        public bool IsAvailable { get; set; } = true;
        public bool IsVisible { get; set; } = true;
        public RenderSurfaceInfo Info { get; set; } = new(new Size(100, 100), 200, 200, 2, 1);
        public IRenderSurfaceFeature? Feature { get; set; }
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => Feature as TFeature;
        public int Requests;
        public bool FailRequest;
        public Rect? LastDamage;
        public void SetDamage(Rect? logicalBounds) => LastDamage = logicalBounds;
        public List<Rect> Frames { get; } = new();
        public event EventHandler? StateChanged;
        public event EventHandler? Frame;
        public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
        public void Expose(Rect? bounds = null, Rect? visibleBounds = null)
        { Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs(bounds, visibleBounds)); Tick(); }
        public void ExposeRegion(Rect bounds, params Rect[] regions)
        { Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs(bounds, null, regions)); Tick(); }
        public void RequestFrame()
        {
            Requests++;
            if (FailRequest) throw new InvalidOperationException("Frame clock rejected request.");
        }
        public void CancelFrame() { }
        public void SetFrame(Rect rect) => Frames.Add(rect);
        public void Dispose() { }
        public void Change() => StateChanged?.Invoke(this, EventArgs.Empty);
        public void Tick(EventArgs? timing = null) => Frame?.Invoke(this, timing ?? EventArgs.Empty);
    }
    sealed class ImageFeature : IDrawingSurfaceFeature
    {
        public List<ImageSession> Sessions { get; } = new();
        public IDrawingSession BeginDraw()
        {
            var session = new ImageSession();
            Sessions.Add(session);
            return session;
        }
    }
    sealed class ImageSession : IDrawingSession, IDrawingContext, IImageDrawingContext
    {
        private readonly HashSet<DrawingImage> _images = new();
        private bool _disposed;
        public int CachedImageCount => _images.Count;
        public int PeakCachedImageCount { get; private set; }
        public bool IsDisposed => _disposed;
        public IDrawingContext Context { get { CheckAccess(); return this; } }
        public void DrawImage(DrawingImage image, Rect source, Rect destination)
        {
            CheckAccess();
            _images.Add(image);
            PeakCachedImageCount = Math.Max(PeakCachedImageCount, _images.Count);
        }
        public IDrawingState Save() => throw new NotSupportedException();
        public void ConcatTransform(DrawingTransform transform) => CheckAccess();
        public void ClipRectangle(Rect bounds) => CheckAccess();
        public void FillRectangle(Rect bounds, DrawingColor color) => CheckAccess();
        public void FillEllipse(Rect bounds, DrawingColor color) => CheckAccess();
        public void DrawLine(Point start, Point end, DrawingColor color, double width = 1) => CheckAccess();
        public void FillPath(IDrawingPath path, DrawingColor color, DrawingFillRule fillRule = DrawingFillRule.NonZero) => CheckAccess();
        public void StrokePath(IDrawingPath path, DrawingColor color, double width = 1) => CheckAccess();
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _images.Clear();
        }
        private void CheckAccess()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ImageSession));
        }
    }
    sealed class Renderer : IRenderSurfaceRenderer
    {
        public List<string> Calls { get; } = new();
        public bool Throw;
        public bool ThrowDetach;
        public Action? OnRender;
        public RenderSurfaceInfo? LastInfo;
        public List<RenderFrame> RenderedFrames { get; } = new();
        public void Attach(IRenderSurface surface) => Calls.Add("attach");
        public void Resize(RenderSurfaceInfo info) { LastInfo = info; Calls.Add("resize"); }
        public void Render(RenderFrame frame)
        {
            Calls.Add("render");
            RenderedFrames.Add(frame);
            OnRender?.Invoke();
            if (Throw) throw new InvalidOperationException("render failed");
        }
        public void Detach()
        {
            Calls.Add("detach");
            if (ThrowDetach) throw new InvalidOperationException("detach failed");
        }
    }

    [TestMethod]
    public void LifecycleAndCoalescing()
    {
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        controller.InvalidateVisual();
        controller.InvalidateVisual();
        Assert.AreEqual(1, host.Requests);
        host.Tick();
        host.Tick();
        CollectionAssert.AreEqual(new[] { "attach", "resize", "render" }, renderer.Calls);
        controller.Dispose();
        Assert.AreEqual("detach", renderer.Calls.Last());
    }

    [TestMethod]
    public void DamageRequestsUnionWhilePendingAndFullInvalidationWins()
    {
        var host = new Host();
        using var controller = new RenderSurfaceController(host) { Renderer = new Renderer() };
        host.Tick(); // Initial full frame.
        controller.InvalidateVisual(new Rect(1, 2, 10, 10));
        Assert.AreEqual(new Rect(1, 2, 10, 10), host.LastDamage);
        controller.InvalidateVisual(new Rect(8, 4, 10, 10));
        Assert.AreEqual(new Rect(1, 2, 17, 12), host.LastDamage);
        controller.InvalidateVisual();
        Assert.IsNull(host.LastDamage);
        host.Tick();
        controller.InvalidateVisual(new Rect(30, 30, 5, 5));
        Assert.AreEqual(new Rect(30, 30, 5, 5), host.LastDamage);
    }

    [TestMethod]
    public void NativeExposeRendersImmediatelyAndRetainsDamageOutsideItsClip()
    {
        var host = new Host(); var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick();
        var requests = host.Requests;
        host.Expose(new Rect(2, 3, 5, 6));
        Assert.AreEqual(requests, host.Requests);
        Assert.AreEqual(new Rect(2, 3, 5, 6), renderer.RenderedFrames.Last().Damage);
        Assert.AreEqual(1, renderer.Calls.Count(call => call == "resize"));
        controller.InvalidateVisual(new Rect(1, 1, 4, 4));
        requests = host.Requests;
        host.Expose(new Rect(10, 10, 2, 2));
        Assert.AreEqual(requests + 1, host.Requests);
        Assert.AreEqual(new Rect(1, 1, 11, 11), renderer.RenderedFrames.Last().Damage);
        Assert.AreEqual(new Rect(1, 1, 11, 11), host.LastDamage);
        host.Expose();
        Assert.IsNull(renderer.RenderedFrames.Last().Damage);
        controller.Dispose();
        var count = renderer.RenderedFrames.Count;
        host.Expose(); Assert.AreEqual(count, renderer.RenderedFrames.Count);
    }

    private sealed class RegionFeature : IRenderSurfaceRegionDamageFeature
    {
        public IReadOnlyList<Rect>? Pending { get; private set; }
        public void SetDamageRegions(IReadOnlyList<Rect>? regions) => Pending = regions;
    }

    [TestMethod]
    public void RegionExposeWithAHoleRequeuesUnpaintedPixels()
    {
        var feature = new RegionFeature();
        var host = new Host { Feature = feature };
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick();
        var left = new Rect(10, 10, 10, 10);
        var right = new Rect(70, 10, 10, 10);
        var spanning = new Rect(10, 10, 70, 10);
        controller.InvalidateRegions(spanning, [left, right]);
        CollectionAssert.AreEquivalent(new[] { left, right }, feature.Pending!.ToArray());

        var requests = host.Requests;
        host.ExposeRegion(spanning, new Rect(10, 10, 10, 4), right);
        Assert.AreEqual(requests + 1, host.Requests);
        Assert.AreEqual(2, renderer.RenderedFrames.Last().DamageRegions!.Count);

        host.ExposeRegion(spanning, new Rect(10, 10, 10, 4), new Rect(10, 14, 10, 6), right);
        Assert.AreEqual(requests + 1, host.Requests);
    }

    [TestMethod]
    public void RegionDamageFallsBackToBoundsOnLegacySurface()
    {
        var host = new Host();
        using var controller = new RenderSurfaceController(host) { Renderer = new Renderer() };
        host.Tick();
        var left = new Rect(5, 5, 10, 10);
        var right = new Rect(40, 40, 10, 10);
        var bounds = new Rect(5, 5, 45, 45);
        controller.InvalidateRegions(bounds, [left, right]);
        Assert.AreEqual(bounds, host.LastDamage);
    }

    [TestMethod]
    public void RegionDamageRoundsOutAndIncludesAntialiasingAtFractionalScale()
    {
        var info = new RenderSurfaceInfo(new Size(100, 100), 150, 200, 1.5, 2.0, 1);
        var clip = RenderDamageRegion.AlignToDevicePixels(new Rect(10.4, 20.2, 11.3, 8.6), info);

        Assert.AreEqual(14d, clip.Left * info.ScaleX, 1e-9);
        Assert.AreEqual(39d, clip.Top * info.ScaleY, 1e-9);
        Assert.AreEqual(34d, clip.Right * info.ScaleX, 1e-9);
        Assert.AreEqual(59d, clip.Bottom * info.ScaleY, 1e-9);
        Assert.AreEqual(new Rect(98, 98.5, 2, 1.5),
            RenderDamageRegion.AlignToDevicePixels(new Rect(99.2, 99.2, 1, 1), info));
        Assert.AreEqual(Rect.Zero, RenderDamageRegion.AlignToDevicePixels(new Rect(-10, -9, 2, 2), info));
    }

    [TestMethod]
    public void RegionDamageCoalescesWhenFragmentationExceedsTheBudget()
    {
        var region = new RenderDamageRegion(new Rect(0, 0, 1, 1));
        for (var i = 1; i <= RenderDamageRegion.MaximumRectangles + 1; i++)
            region = region.Add(new Rect(i * 3, 0, 1, 1));
        Assert.AreEqual(1, region.Count);
        Assert.AreEqual(new Rect(0, 0, (RenderDamageRegion.MaximumRectangles + 1) * 3 + 1, 1), region.Bounds);
    }

    [TestMethod]
    public void ThinNativeExposeDoesNotConsumePendingFullRepaint()
    {
        var host = new Host(); var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick();
        controller.InvalidateVisual(); // Theme or page replacement.
        var requests = host.Requests;
        host.Expose(new Rect(0, 0, 100, .5)); // Native theme paint arrives first.
        Assert.AreEqual(requests + 1, host.Requests, "The unpainted scene must retain a scheduled full repaint.");
        Assert.IsNull(host.LastDamage);
        host.Expose(new Rect(0, 0, 100, 100));
        Assert.AreEqual(requests + 1, host.Requests);
        var count = renderer.RenderedFrames.Count;
        host.Tick(); Assert.AreEqual(count, renderer.RenderedFrames.Count);
    }

    [TestMethod]
    public void ParentClippingDoesNotKeepRequestingInvisiblePixelsAndRevealRepaints()
    {
        var host = new Host(); var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick(); controller.InvalidateVisual();
        var requested = host.Requests;
        var visible = new Rect(0, 0, 100, 80);
        host.Expose(new Rect(0, 0, 100, 1), visible);
        Assert.AreEqual(requested + 1, host.Requests, "A thin paint must still queue the unpainted visible area.");
        host.Expose(visible, visible);
        Assert.AreEqual(requested + 1, host.Requests, "The clipped 20 pixels cannot be filled by another timer tick.");
        var frames = renderer.RenderedFrames.Count;
        host.Tick(); Assert.AreEqual(frames, renderer.RenderedFrames.Count);
        host.Expose(new Rect(0, 80, 100, 20), new Rect(0, 0, 100, 100));
        Assert.AreEqual(frames + 1, renderer.RenderedFrames.Count, "Revealing native pixels must paint them without an application invalidation.");
        Assert.AreEqual(requested + 1, host.Requests);
        controller.InvalidateVisual(new Rect(0, 85, 100, 10));
        host.Expose(visible, visible);
        requested = host.Requests;
        host.Tick(); Assert.AreEqual(requested, host.Requests, "Entirely clipped damage must not spin the frame clock.");
        Assert.IsNull(controller.LastError);
    }

    [TestMethod]
    public void NativeExposeClipsCoverageToViewportAndPreservesReentrantInvalidations()
    {
        var host = new Host(); var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick();
        controller.InvalidateVisual(new Rect(-10, -10, 30, 30));
        var requests = host.Requests;
        host.Expose(new Rect(0, 0, 20, 20));
        Assert.AreEqual(requests, host.Requests, "Offscreen effect ink must not keep requesting frames.");
        controller.InvalidateVisual(new Rect(10, 10, 10, 10));
        renderer.OnRender = () => controller.InvalidateVisual(new Rect(60, 60, 5, 5));
        host.Expose(new Rect(0, 0, 5, 5));
        Assert.AreEqual(new Rect(0, 0, 65, 65), host.LastDamage);
        renderer.OnRender = null;
        host.Expose(new Rect(0, 0, 100, 100));
        requests = host.Requests;
        host.Tick(); Assert.AreEqual(requests, host.Requests);
        Assert.IsNull(controller.LastError);
    }

    [TestMethod]
    public void PartialExposeFailureDoesNotKeepSchedulingAndRetryUsesFreshClip()
    {
        var host = new Host(); var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick(); controller.InvalidateVisual();
        renderer.Throw = true; var requests = host.Requests;
        host.Expose(new Rect(0, 0, 100, 1));
        Assert.IsNotNull(controller.LastError); Assert.AreEqual(requests, host.Requests);
        renderer.Throw = false; controller.Retry(); host.Tick();
        Assert.IsNull(controller.LastError); Assert.AreEqual(requests + 1, host.Requests);
    }

    [TestMethod]
    public void SurfaceLossAndGenerationRebuild()
    {
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.IsAvailable = false;
        host.Change();
        host.Tick();
        CollectionAssert.AreEqual(new[] { "attach", "resize", "detach" }, renderer.Calls);
        host.Info = new(new Size(50, 50), 100, 100, 2, 2);
        host.IsAvailable = true;
        host.Change();
        host.Tick();
        CollectionAssert.AreEqual(new[] { "attach", "resize", "detach", "attach", "resize", "render" }, renderer.Calls);
    }

    [TestMethod]
    public void HiddenAndZeroSizeDoNotRender()
    {
        var host = new Host { IsVisible = false };
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        Assert.AreEqual(0, renderer.Calls.Count);
        host.IsVisible = true;
        host.Info = new(Size.Zero, 0, 0, 1, 1);
        host.Change();
        Assert.AreEqual(0, host.Requests);
        host.Info = new(new Size(20, 20), 20, 20, 1, 1);
        host.Change();
        host.Tick();
        Assert.AreEqual("render", renderer.Calls.Last());
    }

    [TestMethod]
    public void ReplacementStopsOldRendererAndPreventsSharing()
    {
        var host = new Host();
        var old = new Renderer();
        var replacement = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = old };
        using var other = new RenderSurfaceController(new Host());
        Assert.ThrowsExactly<InvalidOperationException>(() => other.Renderer = old);
        controller.Renderer = replacement;
        host.Tick();
        Assert.AreEqual("detach", old.Calls.Last());
        Assert.AreEqual("render", replacement.Calls.Last());
    }

    [TestMethod]
    public void FailureStopsContinuousFramesUntilRetry()
    {
        var host = new Host();
        var renderer = new Renderer { Throw = true };
        using var controller = new RenderSurfaceController(host) { RenderMode = RenderMode.Continuous, Renderer = renderer };
        host.Tick();
        Assert.IsNotNull(controller.LastError);
        var count = host.Requests;
        controller.InvalidateVisual();
        host.Tick();
        Assert.AreEqual(count, host.Requests);
        renderer.Throw = false;
        controller.Retry();
        host.Tick();
        Assert.IsNull(controller.LastError);
        Assert.AreEqual(count + 2, host.Requests);
    }

    [TestMethod]
    public void FailedReplacementReleasesNewRendererAndKeepsOldAssignment()
    {
        var old = new Renderer { ThrowDetach = true };
        var next = new Renderer();
        using var controller = new RenderSurfaceController(new Host()) { Renderer = old };
        Assert.ThrowsExactly<InvalidOperationException>(() => controller.Renderer = next);
        Assert.AreSame(old, controller.Renderer);
        using var other = new RenderSurfaceController(new Host()) { Renderer = next };
        Assert.AreSame(next, other.Renderer);
        old.ThrowDetach = false;
        controller.Retry();
    }

    [TestMethod]
    public void LegacyScaleSetsBothAxes()
    {
        var info = new RenderSurfaceInfo(new Size(100, 100), 150, 150, 1.5, 1);
        Assert.AreEqual(1.5, info.Scale);
        Assert.AreEqual(info.Scale, info.ScaleX);
        Assert.AreEqual(info.Scale, info.ScaleY);
    }

    [TestMethod]
    public void IndependentScaleChangeResizesWithoutReattaching()
    {
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick();
        host.Info = new(new Size(100, 100), 150, 200, 1.5, 2, 1);
        host.Change();
        host.Tick();
        Assert.AreSame(host.Info, renderer.LastInfo);
        Assert.AreEqual(1.5, renderer.LastInfo!.ScaleX);
        Assert.AreEqual(2d, renderer.LastInfo.ScaleY);
        CollectionAssert.AreEqual(new[] { "attach", "resize", "render", "resize", "render" }, renderer.Calls);
    }

    [TestMethod]
    public void InvalidScaleOnEitherAxisIsRejected()
    {
        foreach (var invalid in new[] { 0d, -1d, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RenderSurfaceInfo(Size.Zero, 0, 0, invalid, 1, 0));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RenderSurfaceInfo(Size.Zero, 0, 0, 1, invalid, 0));
        }
    }

    [TestMethod]
    public void VisibilityRecoveryRetainsResourcesAndRequestsOneFrame()
    {
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick();
        host.IsVisible = false;
        host.Change();
        controller.InvalidateVisual();
        host.Tick();
        Assert.AreEqual(1, host.Requests);
        host.IsVisible = true;
        host.Change();
        host.Tick();
        Assert.AreEqual(2, host.Requests);
        CollectionAssert.AreEqual(new[] { "attach", "resize", "render", "render" }, renderer.Calls);
    }

    [TestMethod]
    public void InvalidationDuringRenderSchedulesOnlyOneFollowingFrame()
    {
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        renderer.OnRender = () => { controller.InvalidateVisual(); controller.InvalidateVisual(); };
        host.Tick();
        Assert.AreEqual(2, host.Requests);
        renderer.OnRender = null;
        host.Tick();
        Assert.AreEqual(2, host.Requests);
        Assert.AreEqual(2, renderer.Calls.Count(call => call == "render"));
    }

    [TestMethod]
    public void GenerationChangeWhileHiddenDetachesBeforeShowingAgain()
    {
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick();
        host.IsVisible = false;
        host.Info = new(new Size(100, 100), 200, 200, 2, 2);
        host.Change();
        Assert.AreEqual("detach", renderer.Calls.Last());
        host.IsVisible = true;
        host.Change();
        host.Tick();
        Assert.AreEqual(2, renderer.Calls.Count(call => call == "attach"));
        Assert.AreEqual("render", renderer.Calls.Last());
    }

    [TestMethod]
    public void ImageSessionsDoNotSurviveHiddenRecoveryOrGenerationChange()
    {
        var firstFeature = new ImageFeature();
        var secondFeature = new ImageFeature();
        var host = new Host { Feature = firstFeature };
        var image = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 0, 0, 255 });
        var renderer = new DrawingRenderer((context, _, _) =>
            ((IImageDrawingContext)context).DrawImage(image, new Rect(0, 0, 1, 1), new Rect(0, 0, 1, 1)));
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };

        host.Tick();
        Assert.AreEqual(1, firstFeature.Sessions.Count);
        AssertSessionReleased(firstFeature.Sessions[0]);

        host.IsVisible = false;
        host.Change();
        Assert.AreEqual(1, firstFeature.Sessions.Count);
        host.IsVisible = true;
        host.Change();
        host.Tick();
        Assert.AreEqual(2, firstFeature.Sessions.Count);
        AssertSessionReleased(firstFeature.Sessions[1]);

        host.IsVisible = false;
        host.Info = new(new Size(100, 100), 200, 200, 2, 2);
        host.Feature = secondFeature;
        host.Change();
        Assert.AreEqual(0, secondFeature.Sessions.Count);
        host.IsVisible = true;
        host.Change();
        host.Tick();

        Assert.AreEqual(2, firstFeature.Sessions.Count);
        Assert.AreEqual(1, secondFeature.Sessions.Count);
        AssertSessionReleased(secondFeature.Sessions[0]);
    }

    private static void AssertSessionReleased(ImageSession session)
    {
        Assert.IsTrue(session.IsDisposed);
        Assert.AreEqual(1, session.PeakCachedImageCount);
        Assert.AreEqual(0, session.CachedImageCount);
        Assert.ThrowsExactly<ObjectDisposedException>(() => session.DrawImage(
            DrawingImage.FromRgba32(1, 1, new byte[4]), Rect.Zero, Rect.Zero));
    }

    [TestMethod]
    public void CreatedSurfaceWaitsForAuthoritativeBufferSize()
    {
        var host = new Host { Info = new(new Size(100, 50), 0, 0, 2, 1) };
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Change();
        Assert.AreEqual(0, renderer.Calls.Count);
        host.Info = new(new Size(100, 50), 200, 100, 2, 1);
        host.Change();
        host.Tick();
        CollectionAssert.AreEqual(new[] { "attach", "resize", "render" }, renderer.Calls);
    }

    [TestMethod]
    public void SurfaceDestructionDetachesSynchronouslyAndIgnoresLateFrame()
    {
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.IsAvailable = false;
        host.Change();
        // SurfaceDestroyed cannot return while the renderer is still attached.
        Assert.AreEqual("detach", renderer.Calls.Last());
        host.Tick();
        Assert.IsFalse(renderer.Calls.Contains("render"));
    }

    [TestMethod]
    public void NativeRedrawConsumesPendingFrameWithoutDuplicateOnDemandRender()
    {
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        // Model Callback2's StateChanged + immediate Frame while a vsync request exists.
        host.Change();
        host.Tick();
        host.Tick();
        Assert.AreEqual(1, host.Requests);
        Assert.AreEqual(1, renderer.Calls.Count(call => call == "render"));
        host.Change();
        host.Tick();
        Assert.AreEqual(2, renderer.Calls.Count(call => call == "render"));
    }

    [TestMethod]
    public void HandlerForwardsLogicalFrameWithoutApplyingSurfaceScale()
    {
        var host = new Host(); // Surface scale is 2; layout must remain in logical units.
        var handler = new RenderSurfaceHandler(host);
        var frame = new Rect(-3.5, 12.25, 100, 50);
        try
        {
            Assert.IsTrue(handler.Invoke(LayoutCommands.SetFrame, frame));
            Assert.AreEqual(frame, host.Frames.Single());
        }
        finally { handler.DisconnectHandler(); }
    }

    [TestMethod]
    public void HandlerForwardsRepeatedFrameSoHostCanReapplyChangedInsets()
    {
        var host = new Host();
        var handler = new RenderSurfaceHandler(host);
        var frame = new Rect(0, 0, 100, 50);
        handler.Invoke(LayoutCommands.SetFrame, frame);
        handler.Invoke(LayoutCommands.SetFrame, frame);
        Assert.AreEqual(2, host.Frames.Count);
        handler.DisconnectHandler();
        Assert.IsFalse(handler.Invoke(LayoutCommands.SetFrame, frame));
        Assert.AreEqual(2, host.Frames.Count);
    }

    private sealed class SurfaceViewStub : RenderSurfaceView { }

    private sealed class SingleHandlerProvider(Type viewType, IViewHandler handler) : ViewHandlerProviderBase
    {
        protected override IViewHandler? OnCreateViewHandler(Type type) => type == viewType ? handler : null;
    }

    private sealed class DrawingGuardHost : IRenderSurfaceHost, IRenderSurface
    {
        private bool _drawing;
        public IRenderSurface Surface => this;
        public IPlatformView PlatformView { get; } = new PlatformView<object>(new object(), 0, () => { });
        public bool IsAvailable { get; set; } = true;
        public bool IsVisible { get; set; } = true;
        public RenderSurfaceInfo Info { get; set; } = new(new Size(100, 100), 200, 200, 2, 1);
        public List<Rect> Frames { get; } = new();
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => null;
        public event EventHandler? StateChanged { add { } remove { } }
        public event EventHandler? Frame;
        public void RequestFrame() { }
        public void CancelFrame() { }
        public void SetFrame(Rect rect)
        {
            if (_drawing) throw new InvalidOperationException("Cannot change layout during drawing.");
            Frames.Add(rect);
        }
        public void EmitFrame()
        {
            _drawing = true;
            try { Frame?.Invoke(this, EventArgs.Empty); }
            finally { _drawing = false; }
        }
        public void Dispose() { }
    }

    [TestMethod, DoNotParallelize]
    public void HandlerDefersSetFrameRequestedDuringNativeFrameAndFailureCallback()
    {
        var previousApplication = MxuiApplication.SharedApplication;
        using var dispatcher = new QueuedDispatcher();
        try
        {
            MxuiApplication.SharedApplication = null!;
            TestAppContext.EnsureInitialized().AttachDispatcherProvider(dispatcher);

            var host = new DrawingGuardHost();
            var renderer = new Renderer();
            var handler = new RenderSurfaceHandler(host);
            using var providers = TestAppContext.OverrideProvider(_ => new SingleHandlerProvider(typeof(SurfaceViewStub), handler));
            using var view = new SurfaceViewStub { Renderer = renderer };
            try
            {
                // Outside drawing, SetFrame is synchronous.
                Assert.IsTrue(handler.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 120, 40)));
                CollectionAssert.AreEqual(new[] { new Rect(0, 0, 120, 40) }, host.Frames);

                // Inside Render(), multiple SetFrame calls coalesce and apply once after the native callback exits.
                renderer.OnRender = () =>
                {
                    Assert.IsTrue(handler.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 160, 60)));
                    Assert.IsTrue(handler.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 200, 80)));
                };
                handler.Invoke(RenderSurfaceCommands.InvalidateVisual);
                host.EmitFrame();
                Assert.IsNull(view.LastRenderError, "Deferring SetFrame inside Render must not fail the surface.");
                Assert.AreEqual(1, host.Frames.Count, "Host SetFrame must not run while drawing.");
                dispatcher.RunNext();
                CollectionAssert.AreEqual(new[] { new Rect(0, 0, 120, 40), new Rect(0, 0, 200, 80) }, host.Frames);

                // Inside RenderFailed (e.g. a status button text update triggering parent Window layout during native draw),
                // SetFrame must also defer instead of throwing "Cannot change layout during drawing."
                renderer.OnRender = null;
                renderer.Throw = true;
                EventHandler onFailed = (_, _) => Assert.IsTrue(handler.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 240, 90)));
                view.RenderFailed += onFailed;
                handler.Invoke(RenderSurfaceCommands.InvalidateVisual);
                host.EmitFrame();
                Assert.IsNotNull(view.LastRenderError);
                Assert.AreEqual("render failed", view.LastRenderError!.Message);
                Assert.AreEqual(2, host.Frames.Count, "Host SetFrame inside failure callback must still defer.");
                dispatcher.RunNext();
                CollectionAssert.AreEqual(
                    new[] { new Rect(0, 0, 120, 40), new Rect(0, 0, 200, 80), new Rect(0, 0, 240, 90) },
                    host.Frames);

                // A newer synchronous SetFrame supersedes a queued deferred frame, and DisconnectHandler drops pending work.
                view.RenderFailed -= onFailed;
                renderer.Throw = false;
                handler.Invoke(RenderSurfaceCommands.Retry);
                renderer.OnRender = () => handler.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 300, 100));
                handler.Invoke(RenderSurfaceCommands.InvalidateVisual);
                host.EmitFrame();
                renderer.OnRender = null;
                handler.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 320, 110));
                dispatcher.RunNext();
                Assert.AreEqual(new Rect(0, 0, 320, 110), host.Frames[^1]);
                Assert.AreEqual(4, host.Frames.Count);

                renderer.OnRender = () => handler.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 400, 120));
                handler.Invoke(RenderSurfaceCommands.InvalidateVisual);
                host.EmitFrame();
                handler.DisconnectHandler();
                dispatcher.RunNext();
                Assert.AreEqual(4, host.Frames.Count, "Disconnected handler must drop any queued deferred frame.");
            }
            finally { handler.DisconnectHandler(); }
        }
        finally { MxuiApplication.SharedApplication = previousApplication; }
    }

    [TestMethod]
    public void ResumeAfterInactivityResetsFrameDeltaAndKeepsAttachment()
    {
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer, RenderMode = RenderMode.Continuous };
        host.Tick();
        host.IsVisible = false;
        host.Change();
        var requests = host.Requests;
        host.Tick();
        Assert.AreEqual(1, renderer.RenderedFrames.Count);
        Assert.AreEqual(requests, host.Requests);
        host.IsVisible = true;
        host.Change();
        host.Tick();
        Assert.AreEqual(TimeSpan.Zero, renderer.RenderedFrames.Last().Delta);
        Assert.AreEqual(1, renderer.Calls.Count(call => call == "attach"));
    }

    [TestMethod]
    public void OnDemandIdleDoesNotCountTowardsANewAnimation()
    {
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick();
        controller.InvalidateVisual(); host.Tick();
        Assert.AreEqual(TimeSpan.Zero, renderer.RenderedFrames.Last().Delta,
            "A new on-demand sequence starts its clock when painted, excluding idle time.");
        renderer.OnRender = controller.InvalidateVisual;
        controller.InvalidateVisual(); host.Tick(); host.Tick();
        Assert.IsTrue(renderer.RenderedFrames.Last().Delta > TimeSpan.Zero,
            "Self-invalidating animation frames must retain elapsed time.");
        renderer.OnRender = null; host.Tick();
        controller.InvalidateVisual(); host.Tick();
        Assert.AreEqual(TimeSpan.Zero, renderer.RenderedFrames.Last().Delta);
        Assert.AreEqual(1, renderer.Calls.Count(call => call == "attach"));
    }

    [TestMethod]
    public void WindowReattachmentAtSameSizeStillRebuildsResources()
    {
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick();
        host.IsAvailable = false;
        host.Change();
        Assert.AreEqual("detach", renderer.Calls.Last());
        host.Info = new(new Size(100, 100), 200, 200, 2, 2);
        host.IsAvailable = true;
        host.Change();
        host.Tick();
        CollectionAssert.AreEqual(new[] { "attach", "resize", "render", "detach", "attach", "resize", "render" }, renderer.Calls);
    }

    [TestMethod]
    public void FrameRequestFailureDetachesAndRequiresExplicitRetry()
    {
        var host = new Host { FailRequest = true };
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        Assert.IsNotNull(controller.LastError);
        CollectionAssert.AreEqual(new[] { "attach", "resize", "detach" }, renderer.Calls);
        host.FailRequest = false;
        controller.InvalidateVisual();
        host.Tick();
        Assert.AreEqual(1, host.Requests);
        controller.Retry();
        host.Tick();
        Assert.IsNull(controller.LastError);
        Assert.AreEqual("render", renderer.Calls.Last());
    }

    [TestMethod]
    public void DisposedControllerIgnoresQueuedFrame()
    {
        var host = new Host();
        var renderer = new Renderer();
        var controller = new RenderSurfaceController(host) { Renderer = renderer };
        controller.Dispose();
        host.Tick();
        Assert.IsFalse(renderer.Calls.Contains("render"));
    }

    /// <summary>
    /// 与 <see cref="Host"/> 同形，但<b>不实现</b> <see cref="IRenderSurfaceDamageHost"/> ——
    /// 对应 iOS / macOS / GTK / GTK4 / WinUI / Wasm 那六个"每帧整幅重画"的宿主。
    /// </summary>
    sealed class PlainHost : IRenderSurfaceHost, IRenderSurface, IRenderSurfaceExposeHost
    {
        public IRenderSurface Surface => this;
        public IPlatformView PlatformView { get; } = new PlatformView<object>(new object(), 0, () => { });
        public bool IsAvailable { get; set; } = true;
        public bool IsVisible { get; set; } = true;
        public RenderSurfaceInfo Info { get; set; } = new(new Size(100, 100), 200, 200, 2, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => null;
        public event EventHandler? StateChanged;
        public event EventHandler? Frame;
        public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
        public int Requests;
        public void Expose(Rect bounds) { Exposed?.Invoke(this, new(bounds)); Tick(); }
        public void RequestFrame() { Requests++; }
        public void CancelFrame() { }
        public void SetFrame(Rect rect) { }
        public void Dispose() { }
        public void Change() => StateChanged?.Invoke(this, EventArgs.Empty);
        public void Tick() => Frame?.Invoke(this, EventArgs.Empty);
    }

    [TestMethod]
    public void NonRetainedSoftwareHostPreservesFullInvalidationAcrossPartialNativeExpose()
    {
        var host = new PlainHost(); var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick(); controller.InvalidateVisual();
        var requests = host.Requests;
        host.Expose(new Rect(0, 0, 100, .5));
        Assert.AreEqual(requests + 1, host.Requests);
        Assert.IsNull(renderer.RenderedFrames.Last().Damage);
        host.Expose(new Rect(0, 0, 100, 100));
        Assert.AreEqual(requests + 1, host.Requests);
    }

    [TestMethod]
    public void HostsWithoutDamageSupportAlwaysRenderFullFrames()
    {
        // 契约来自 IRenderSurfaceDamageHost 自己的注释：
        // "Hosts without this interface continue to repaint the full surface."
        //
        // 为什么这条必须由控制器保证：脏区会同时喂给两条路 —— 宿主的原生 paint 区域
        // （SetDamage，本来就按接口判过）与**场景剔除**（RenderFrame.Damage → SceneCuller，
        // 这条以前是无条件下发的）。未声明该接口的宿主既不裁剪也不保留旧像素：
        // iOS / macOS 每帧新建一张透明位图再整幅替换 layer.Contents，
        // GTK / GTK4 / WinUI / Wasm 整幅重画。于是"场景剔除了脏区外的元素"就等于
        // "把它们擦成透明" —— 实机表现是点一下自绘按钮，下方色板 / 网格 / 输入框全消失。
        var host = new PlainHost();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick();
        controller.InvalidateVisual(new Rect(1, 2, 10, 10));
        host.Tick();
        Assert.IsNull(renderer.RenderedFrames.Last().Damage,
            "未声明 IRenderSurfaceDamageHost 的宿主必须收到全失效帧；否则场景剔除会擦掉脏区外的内容。");
    }

    [TestMethod]
    public void DamageSupportingHostStillReceivesFrameDamage()
    {
        // 反向守卫：修好上面那条时不能把有能力部分重绘的宿主一起关掉。
        var host = new Host();
        var renderer = new Renderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick();
        controller.InvalidateVisual(new Rect(1, 2, 10, 10));
        host.Tick();
        Assert.AreEqual(new Rect(1, 2, 10, 10), renderer.RenderedFrames.Last().Damage,
            "IRenderSurfaceDamageHost 宿主必须继续拿到脏区 —— 它是部分重绘的前提。");
    }
}
