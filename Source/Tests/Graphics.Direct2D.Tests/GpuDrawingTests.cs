using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct2D;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.WinForms.Rendering;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using System.Diagnostics;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class GpuDrawingTests
{
    [ClassInitialize]
    public static void ReportArchitecture(TestContext context)
    {
        var architecture=System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString();
        Console.WriteLine($"D2D runtime: {architecture}; pointer={IntPtr.Size*8}; {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}.");
        if(Environment.GetEnvironmentVariable("MXUI_EXPECTED_ARCHITECTURE") is { Length:>0 } expected)
            Assert.AreEqual(expected,architecture,"The GPU tests must run in the requested process architecture.");
    }
    public TestContext TestContext { get; set; } = null!;
    private sealed class Surface(Direct2DGpuDrawingBackend drawing, RenderSurfaceInfo info) : IRenderSurface
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => drawing as TFeature;
    }
    [TestMethod]
    public void NativeWindowResizeKeepsTextAndPointerCoordinatesInSync()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var window = new System.Windows.Forms.Form { ShowInTaskbar = false };
                using var host = WinFormsDirect2D.CreateHost();
                var control = (System.Windows.Forms.Control)host.PlatformView.View!;
                control.Dock = System.Windows.Forms.DockStyle.Fill; window.Controls.Add(control);
                using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
                using var button = new DrawingButton { Content = "Resize 中文" };
                var clicks = 0; button.Click += (_, _) => clicks++; scene.Children.Add(button); scene.OnLoaded();
                scene.SizeChanged += (_, _) => button.Arrange(new Rect(scene.LayoutRect.Width - 150, 20, 120, 40));
                using var input = host.GetFeature<IRenderSurfaceDirectInputFeature>()!.BindInput(scene, scene.OnGotFocus, scene.OnLostFocus);
                using var controller = new RenderSurfaceController(host) { Renderer = scene.CreateRenderer().UseGpu2DRender() };
                window.Show();
                foreach (var width in new[] { 400, 800, 320, 640 })
                {
                    window.ClientSize = new System.Drawing.Size(width, 240);
                    System.Windows.Forms.Application.DoEvents(); control.Invalidate(); control.Update();
                    Assert.IsNull(controller.LastError, controller.LastError?.ToString());
                    Assert.AreEqual(host.Info.LogicalSize.Width, scene.LayoutRect.Width);
                    Assert.IsTrue(button.DesiredSize.Width > 0);
                    var bounds = button.LayoutRect;
                    var pointer = new System.Windows.Forms.MouseEventArgs(System.Windows.Forms.MouseButtons.Left, 1,
                        (int)((bounds.X + bounds.Width / 2) * host.Info.ScaleX),
                        (int)((bounds.Y + bounds.Height / 2) * host.Info.ScaleY), 0);
                    var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                    typeof(System.Windows.Forms.Control).GetMethod("OnMouseDown", flags)!.Invoke(control, [pointer]);
                    typeof(System.Windows.Forms.Control).GetMethod("OnMouseUp", flags)!.Invoke(control, [pointer]);
                    Assert.AreEqual(Array.IndexOf(new[] { 400, 800, 320, 640 }, width) + 1, clicks);
                }
                window.Close(); Assert.IsFalse(host.IsAvailable);
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "Native GPU resize timed out.");
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [TestMethod]
    public void RetainedTextSurvivesExtentAndScaleChangesOnTheSameDevice()
    {
        using var device = new Direct3D11Device(); IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        TextLayout? layout = null;
        try
        {
            foreach (var width in new[] { 160, 320, 120, 240 })
            foreach (var scale in new[] { 1d, 1.5d, 2d })
            {
                var info = new RenderSurfaceInfo(new Size(width, 80), (int)(width * scale), (int)(80 * scale), scale, 1);
                using (var session = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
                {
                    var text = (ITextLayoutContext)session.Context;
                    layout ??= text.CreateTextLayout(new("Resize 中文"));
                    text.DrawTextLayout(layout, new Point(4, 4), Colors.White);
                    session.Context.FillRectangle(new Rect(width - 10, 70, 10, 10), Colors.Red);
                }
                var pixels = GpuPixelProbe.Read(device, output!);
                Assert.AreEqual(255, pixels[((info.PixelHeight - 2) * info.PixelWidth + info.PixelWidth - 2) * 4 + 2]);
                Assert.AreEqual(info.PixelWidth, output!.Descriptor.PixelWidth);
            }
        }
        finally { layout?.Dispose(); }
    }
    [TestMethod]
    public void TransparentDamageErasesOldInkWithoutErasingNeighbors()
    {
        using var device = new Direct3D11Device(); IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 1);
        using (var frame = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
            frame.Context.FillRectangle(new Rect(info.LogicalSize), Colors.Red);
        using (backend.BeginGpuDraw(info, new(2, TimeSpan.Zero, TimeSpan.Zero, new Rect(0, 0, 8, 8)))) { }
        var pixels = GpuPixelProbe.Read(device, output!);
        Assert.AreEqual(0, pixels[3], "Transparent damage must clear the retained root, not merely a transparent layer.");
        Assert.AreEqual(255, pixels[(16 * 32 + 16) * 4 + 3]);
        Assert.AreEqual(255, pixels[(16 * 32 + 16) * 4 + 2]);
    }
    [TestMethod]
    public void SameDeviceImportStaysGpuResidentAndRejectsAnotherDevice()
    {
        using var device = new Direct3D11Device(); using var other = new Direct3D11Device();
        using var source = device.CreateGpuSurface(8, 8);
        using var context = new Direct2DTextureContext(device);
        Assert.IsTrue(source.TryBeginWrite(out var write));
        using (write)
        using (var target = context.CreateTarget(write!))
        {
            using (var paint = context.BeginDraw(target, write!)) paint.Clear(new(0, 1, 0, 1));
            write!.Publish();
        }
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 1);
        using (var frame = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            Assert.IsTrue(((IGpuSurfaceDrawingContext)frame.Context).DrawGpuSurface(source, new Rect(8, 8, 16, 16)));
            Assert.IsFalse(source.TryBeginWrite(out _), "Read lease must remain active until EndDraw.");
            using var foreign = other.CreateGpuSurface(8, 8);
            Assert.ThrowsExactly<NotSupportedException>(() => ((IGpuSurfaceDrawingContext)frame.Context).DrawGpuSurface(foreign, new Rect(0, 0, 8, 8)));
        }
        var pixels = GpuPixelProbe.Read(device, output!);
        var center = (16 * 32 + 16) * 4;
        Assert.AreEqual(255, pixels[center + 1]); Assert.AreEqual(0, pixels[center + 2]);
        Assert.IsTrue(source.TryBeginWrite(out var after)); after!.Dispose();
    }
    [TestMethod]
    public void TransformsClipsGradientsAndImmutablePathsUseNativeGpuContext()
    {
        using var device = new Direct3D11Device(); IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(64, 64), 64, 64, 1, 1);
        for (var index = 0; index < 10; index++)
        using (var frame = backend.BeginGpuDraw(info, new(index + 1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            ((IBrushDrawingContext)frame.Context).FillRectangle(new Rect(0, 0, 64, 20), new LinearGradientBrush(Colors.Red, Colors.Blue));
            using (frame.Context.Save())
            {
                frame.Context.ConcatTransform(DrawingTransform.Translation(16, 32));
                frame.Context.ClipRectangle(new Rect(0, 0, 4, 4));
                // Deliberately construct an equivalent snapshot: template helpers do this too.
                frame.Context.FillPath(new DrawingPathBuilder().MoveTo(0, 0).LineTo(8, 0).LineTo(8, 8).Close().Build(), Colors.Green);
            }
        }
        Assert.AreEqual(1L, backend.PathBuildCount);
        var pixels = GpuPixelProbe.Read(device, output!);
        Assert.IsTrue(pixels[2] > pixels[0]);
        Assert.IsTrue(pixels[60 * 4] > pixels[60 * 4 + 2]);
        Assert.AreEqual(255, pixels[(33 * 64 + 18) * 4 + 3]);
        Assert.AreEqual(0, pixels[(33 * 64 + 22) * 4 + 3]);
    }
    [TestMethod]
    public void BoundedGpuEffectsUseLocalBudgetAndRetainNestedTransforms()
    {
        using var device = new Direct3D11Device(); IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(128, 128), 128, 128, 1, 1);
        using (var frame = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            var effects = (IBoundedRasterEffectLayerDrawingContext)frame.Context;
            Assert.ThrowsExactly<InvalidOperationException>(() => effects.PushBlur(2, 1, new Rect(0, 0, 16, 16)));
            using (frame.Context.Save())
            {
                frame.Context.ConcatTransform(DrawingTransform.Translation(32, 32));
                // 16x16 local effects fit this budget; a 128x128 capture does not.
                // The outer source includes the inner shadow's ink, not just the rectangle.
                using (effects.PushBlur(1, 16 * 1024, new Rect(0, 0, 22, 16)))
                using (effects.PushDropShadow(0, 6, 0, Colors.Red, 16 * 1024, new Rect(0, 0, 16, 16)))
                    frame.Context.FillRectangle(new Rect(0, 0, 16, 16), Colors.Blue);
            }
            frame.Context.FillRectangle(new Rect(0, 0, 8, 8), Colors.Green);
        }
        var pixels = GpuPixelProbe.Read(device, output!);
        Assert.AreEqual(0, pixels[(80 * 128 + 80) * 4 + 3]);
        Assert.IsTrue(pixels[(40 * 128 + 40) * 4] > 150, "Nested effects lost their source transform.");
        Assert.IsTrue(pixels[(40 * 128 + 51) * 4 + 2] > 80, "Shadow/blur output must extend outside the source bounds.");
        Assert.AreEqual(255, pixels[(4 * 128 + 4) * 4 + 3], "The parent context was not restored after effects.");
        Assert.AreEqual(0L, backend.Metrics.Read().ReadbackTicks);
    }
    [TestMethod]
    public void NativeRoundedRectanglesClampRadiusPreserveClipAndDeclineUnequalCorners()
    {
        using var device = new Direct3D11Device(); IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 1);
        using (var frame = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            var round = (IRoundedRectangleDrawingContext)frame.Context;
            Assert.IsFalse(round.TryFillRoundedRectangle(new Rect(0, 0, 32, 32), new CornerRadius(1, 2, 3, 4), new SolidColorBrush(Colors.Red)));
            using (frame.Context.Save())
            {
                frame.Context.ConcatTransform(DrawingTransform.Translation(4, 4));
                frame.Context.ClipRectangle(new Rect(0, 0, 12, 24));
                Assert.IsTrue(round.TryFillRoundedRectangle(new Rect(0, 0, 24, 24), new CornerRadius(100), new SolidColorBrush(Colors.Green)));
            }
        }
        Assert.AreEqual(0L, backend.PathBuildCount);
        var pixels = GpuPixelProbe.Read(device, output!);
        Assert.AreEqual(0, pixels[3], "An unsupported round rectangle must not draw before returning false.");
        Assert.AreEqual(0, pixels[(4 * 32 + 4) * 4 + 3], "The clamped circle must not fill its bounding-box corner.");
        Assert.AreEqual(255, pixels[(16 * 32 + 12) * 4 + 3]);
        Assert.AreEqual(0, pixels[(16 * 32 + 20) * 4 + 3], "Native rounds must honor the current transformed clip.");
    }
    [TestMethod]
    public void NativeBackendReusesItsPublishedTextureWithoutReadbackOrWinRtDependencies()
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? previous = null;var calls=0;
        using var backend = new Direct2DGpuDrawingBackend((target,info) =>
        {
            if(previous is not null)Assert.AreSame(previous,target);
            previous=target;calls++; Assert.AreEqual(32,target.Descriptor.PixelWidth);
        },device);
        var info=new RenderSurfaceInfo(new Size(32,32),32,32,1,1);
        for(var index=0;index<5;index++)
            using(var frame=backend.BeginGpuDraw(info,new(index+1,TimeSpan.Zero,TimeSpan.Zero)))
                frame.Context.FillRectangle(new Rect(info.LogicalSize),Colors.Blue);
        Assert.AreEqual(5,calls);Assert.AreEqual(1L,backend.FrameAllocationCount);
        Assert.AreEqual(0L,backend.Metrics.Read().ReadbackTicks);
        Assert.IsFalse(typeof(Direct2DGpuDrawingBackend).Assembly.GetReferencedAssemblies().Any(a=>a.Name!.Contains("WinRT")||a.Name.Contains("Win2D")||a.Name.Contains("WindowsAppSDK")));
    }
    [TestMethod]
    public void RealDataGridSceneUsesGpuWithoutRealizingTwentyThousandRows()
    {
        using var device = new Direct3D11Device(); IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 640, Height = 420 };
        var reads = 0;
        var accessor = new DrawingDataGridValueAccessor<int, string>(row => { reads++; return "Row " + row + " 中文"; });
        for (var column = 0; column < 32; column++)
            grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Column " + column, Width = GridLength.Pixels(120), Binding = accessor });
        grid.ItemsSource = Enumerable.Range(0, 20000).ToArray(); scene.Children.Add(grid);
        var info = new RenderSurfaceInfo(new Size(700, 500), 700, 500, 1, 1);
        var renderer = scene.CreateRenderer().UseGpu2DRender();
        renderer.Attach(new Surface(backend, info)); renderer.Resize(info);
        try
        {
            scene.OnLoaded(); scene.Arrange(new Rect(info.LogicalSize));
            grid.Arrange(new Rect(0, 0, 640, 420));
            for (var frame = 1; frame <= 4; frame++) renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.Zero));
            Assert.IsTrue(grid.RealizedRowCount is > 0 and < 30, $"Realized rows: {grid.RealizedRowCount}");
            Assert.IsTrue(grid.RealizedCellCount is > 0 and < 400, $"Realized cells: {grid.RealizedCellCount}");
            grid.ScrollTo(0, 180.4); renderer.Render(new(5, TimeSpan.Zero, TimeSpan.Zero));
            var before = reads;
            grid.ScrollTo(0, 181.4);
            renderer.Render(new(6, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(before, reads, "Sub-row scrolling must reuse cell values on the GPU path too.");
            Assert.AreEqual(1L, backend.FrameAllocationCount);
            Assert.IsTrue(GpuPixelProbe.Read(device, output!).Where((_, index) => index % 4 == 3).Any(alpha => alpha > 0));
            // Measure the GPU API submission path without staging readback inside the loop.
            // This is CPU submission latency/allocation, not monitor FPS or GPU completion time.
            var timings = new List<double>(); var allocations = new List<long>();
            var lastFrame = 6;
            for (var iteration = 0; iteration < 30; iteration++)
            {
                grid.ScrollTo(0, 181.4 + iteration);
                var bytes = GC.GetAllocatedBytesForCurrentThread(); var start = Stopwatch.GetTimestamp();
                renderer.Render(new(++lastFrame, TimeSpan.Zero, TimeSpan.Zero));
                timings.Add((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
                allocations.Add(GC.GetAllocatedBytesForCurrentThread() - bytes);
            }
            timings.Sort(); allocations.Sort();
            TestContext.WriteLine($"GPU 2D CPU-submit 700x500 / 20,000 rows / 32 columns / 30 warm fine-scroll frames: p50={timings[15]:F3}ms; p95={timings[28]:F3}ms; allocation p50={allocations[15]:N0}B; retained output allocations={backend.FrameAllocationCount}; native paths built={backend.PathBuildCount}.");
            Assert.AreEqual(1L, backend.FrameAllocationCount);
            Assert.IsTrue(grid.RealizedRowCount is > 0 and < 30);
            Assert.IsTrue(grid.RealizedCellCount is > 0 and < 400);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void FullSceneContextRetainsDamagePixelsAndDoesNotReallocateOutput()
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(128, 64), 128, 64, 1, 1);
        backend.ResizeGpuDrawing(info);
        using (var frame = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            Assert.IsInstanceOfType<IBrushDrawingContext>(frame.Context);
            Assert.IsInstanceOfType<ITextRangeGeometryContext>(frame.Context);
            Assert.IsInstanceOfType<IImageSamplingDrawingContext>(frame.Context);
            Assert.IsInstanceOfType<IPathClipDrawingContext>(frame.Context);
            Assert.IsInstanceOfType<IRasterEffectLayerDrawingContext>(frame.Context);
            frame.Context.FillRectangle(new Rect(0, 0, 128, 64), Colors.Blue);
            ((ITextDrawingContext)frame.Context).DrawText("Mxui 中文", new Point(40, 10), Colors.White);
        }
        var first = GpuPixelProbe.Read(device, output!);
        Assert.AreEqual(255, first[0]); Assert.AreEqual(0, first[2]);
        Assert.IsTrue(first.Where((_, index) => index >= 40 * 4 && index % 4 == 2).Any(value => value > 0), "DirectWrite rendered no text.");
        var damage = new Rect(0, 0, 16, 16);
        using (var frame = backend.BeginGpuDraw(info, new(2, TimeSpan.Zero, TimeSpan.Zero, damage)))
            frame.Context.FillRectangle(damage, Colors.Red);
        var next = GpuPixelProbe.Read(device, output!);
        Assert.AreEqual(255, next[2]); Assert.AreEqual(0, next[0]);
        var outside = (32 * 128 + 120) * 4;
        Assert.AreEqual(first[outside], next[outside]); Assert.AreEqual(first[outside + 3], next[outside + 3]);
        for (var i = 0; i < 20; i++)
            using (var frame = backend.BeginGpuDraw(info, new(i + 3, TimeSpan.Zero, TimeSpan.Zero, damage)))
                frame.Context.FillRectangle(damage, Colors.Green);
        Assert.AreEqual(1L, backend.FrameAllocationCount);
        Assert.AreEqual(128 * 64 * 4L, device.AllocatedSurfaceBytes);
        Assert.AreEqual(0L, backend.Metrics.Read().ReadbackTicks);
        backend.Dispose(); Assert.AreEqual(0L, device.AllocatedSurfaceBytes); Assert.IsFalse(device.IsDisposed);
    }
    [TestMethod]
    public void AbortInvalidatesRetainedFrameAndResizeReleasesOldTexture()
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 1);
        using (var frame = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
            frame.Context.FillRectangle(new Rect(info.LogicalSize), Colors.Red);
        var old = output!;
        var aborted = (IAbortableDrawingSession)backend.BeginGpuDraw(info, new(2, TimeSpan.Zero, TimeSpan.Zero));
        aborted.Abort(); Assert.IsFalse(backend.PreservesContents);
        Assert.IsFalse(old.TryAcquireRead(out _));
        info = new RenderSurfaceInfo(new Size(64, 32), 64, 32, 1, 2);
        backend.ResizeGpuDrawing(info); Assert.IsFalse(old.IsValid);
        using (var frame = backend.BeginGpuDraw(info, new(3, TimeSpan.Zero, TimeSpan.Zero)))
            frame.Context.FillRectangle(new Rect(info.LogicalSize), Colors.Blue);
        Assert.AreEqual(2L, backend.FrameAllocationCount);
        Assert.AreEqual(64 * 32 * 4L, device.AllocatedSurfaceBytes);
    }
    [TestMethod]
    public void ExplicitGpuHostPreservesInputAndDoesNotLoad3D()
    {
        using var device = new Direct3D11Device();
        using var host = WinFormsDirect2D.CreateHost(device);
        Assert.IsNotNull(host.GetFeature<IRenderSurfaceInputFeature>());
        Assert.IsNotNull(host.GetFeature<IRenderSurfaceTextInputFeature>());
        Assert.IsNotNull(host.GetFeature<IRenderSurfaceSemanticFeature>());
        Assert.AreSame(device, host.GetFeature<IRenderSurfaceGraphicsDeviceFeature>()!.GraphicsDevice);
        Assert.IsNotNull(host.GetFeature<IRenderSurfaceGpuDrawingFeature>());
        Assert.IsFalse(AppDomain.CurrentDomain.GetAssemblies().Any(assembly => assembly.GetName().Name!.StartsWith("Mxui.Render3D", StringComparison.Ordinal)));
        host.Dispose(); Assert.IsFalse(device.IsDisposed);
    }
    [TestMethod]
    public void DiagnosticCompositionProducerReusesStaticTextureAndBorrowsDevice()
    {
        using var device = new Direct3D11Device();
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { }, device);
        using var producer = new Direct2DGpuDiagnosticProducer();
        producer.Attach(backend);
        producer.Resize(new(new Size(32, 32), 32, 32, 1, 1));
        var frame = new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero);
        var first = producer.Render(frame);
        for (var iteration = 0; iteration < 100; iteration++) Assert.AreSame(first, producer.Render(frame));
        Assert.AreEqual(1L, producer.SubmittedFrames);
        var pixels = GpuPixelProbe.Read(device, first!);
        Assert.IsTrue(pixels[(8 * 32 + 8) * 4] > 200);
        Assert.IsTrue(pixels[(24 * 32 + 8) * 4 + 1] > 150);
        producer.Detach(); Assert.IsFalse(first!.IsValid); Assert.AreEqual(0L, device.AllocatedSurfaceBytes);
        Assert.IsFalse(device.IsDisposed);
    }
}
