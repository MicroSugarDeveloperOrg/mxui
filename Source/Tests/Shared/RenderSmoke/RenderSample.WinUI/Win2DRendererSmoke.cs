using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinUI.Rendering;
using System.Diagnostics;

namespace MicroSugar.Mxui.RenderSurface.WinUI;

/// <summary>Opt-in, window-free pixel gate for the Win2D renderer's optional capabilities.</summary>
internal static class Win2DRendererSmoke
{
    public static void Run()
    {
        VerifyHostDefaultSelection();
        var host = new Host();
        var renderer = new DrawingRenderer((context, _, _) =>
        {
            var brushes = Require<IBrushDrawingContext>(context);
            var images = Require<IImageSamplingDrawingContext>(context);
            var strokes = Require<IStyledStrokeDrawingContext>(context);
            var clips = Require<IPathClipDrawingContext>(context);
            var effects = Require<IRasterEffectLayerDrawingContext>(context);

            brushes.FillRectangle(new Rect(2, 2, 14, 14),
                new LinearGradientBrush(Colors.Red, Colors.Blue));
            brushes.FillRectangle(new Rect(20, 2, 14, 14),
                new RadialGradientBrush(Colors.White, Colors.Red));
            var image = DrawingImage.FromRgba32(2, 1,
                [255, 0, 0, 255, 0, 0, 255, 128]);
            images.DrawImage(image, new Rect(0, 0, 2, 1), new Rect(40, 2, 16, 14),
                ImageSampling.Nearest);

            var path = new DrawingPathBuilder().MoveTo(2, 22).LineTo(16, 22)
                .LineTo(16, 38).LineTo(2, 38).Close().Build();
            strokes.StrokePath(path, Colors.Blue, new DrawingStrokeStyle(2, dashPattern: [4, 3]));
            using (context.Save())
            {
                clips.ClipPath(path);
                context.FillRectangle(new Rect(2, 23, 14, 14), Colors.Green);
            }
            using (effects.PushBlur(2, 64 * 64 * 16))
                context.FillRectangle(new Rect(25, 27, 7, 7), Colors.Red);
            using (effects.PushDropShadow(1, 4, 0, Colors.Blue, 64 * 64 * 16))
                context.FillRectangle(new Rect(42, 26, 7, 7), Colors.White);
            var imageBrush = Require<IImageBrushDrawingContext>(context);
            imageBrush.FillRectangle(new Rect(2, 44, 16, 14),
                new DrawingImageBrush(image, ImageStretch.None,
                    DrawingImageTileMode.Mirror, DrawingImageTileMode.Repeat,
                    ImageSampling.Nearest));
            var imagePath = new DrawingPathBuilder().MoveTo(20, 44).LineTo(36, 44)
                .LineTo(28, 58).Close().Build();
            imageBrush.FillPath(imagePath, new Rect(20, 44, 16, 14),
                new DrawingImageBrush(image, ImageStretch.Fill));
            Require<ITextDrawingContext>(context).DrawText("OK", new Point(42, 44),
                Colors.White, new FontDescriptor(fontSize: 12));
        }).UseWin2DRender();

        try
        {
            renderer.Attach(host);
            renderer.Resize(host.Info);
            renderer.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero));
            var pixels = host.Image?.CopyRgba32Pixels()
                ?? throw new InvalidOperationException("Win2D did not submit a frame.");
            if (host.Submissions != 1 || pixels.Length != 64 * 64 * 4)
                throw new InvalidOperationException("Win2D submitted an invalid image.");
            if (Channel(pixels, 3, 8, 0) <= Channel(pixels, 14, 8, 0) ||
                Channel(pixels, 14, 8, 2) <= Channel(pixels, 3, 8, 2))
                throw new InvalidOperationException("Win2D linear gradient did not vary across its axis.");
            if (Channel(pixels, 41, 8, 0) <= Channel(pixels, 54, 8, 0) ||
                Channel(pixels, 54, 8, 2) <= Channel(pixels, 41, 8, 2) ||
                Channel(pixels, 54, 8, 3) is < 110 or > 145)
                throw new InvalidOperationException("Win2D nearest-neighbor image sampling failed.");
            if (Channel(pixels, 27, 9, 1) <= Channel(pixels, 21, 9, 1))
                throw new InvalidOperationException("Win2D radial gradient did not vary from center to edge.");
            if (Channel(pixels, 8, 30, 1) == 0 || Channel(pixels, 18, 24, 3) != 0)
                throw new InvalidOperationException("Win2D styled path or path clip failed.");
            if (Channel(pixels, 8, 50, 3) == 0 || Channel(pixels, 28, 50, 3) == 0 ||
                Channel(pixels, 39, 50, 3) != 0 ||
                !Enumerable.Range(44, 16).Any(y => Enumerable.Range(42, 20).Any(x => Channel(pixels, x, y, 3) != 0)))
                throw new InvalidOperationException("Win2D image brush or text drawing failed.");
            if (Channel(pixels, 24, 30, 3) == 0 || Channel(pixels, 52, 29, 3) == 0)
                throw new InvalidOperationException("Win2D blur or drop shadow did not expand the drawn bounds.");
        }
        finally { renderer.Detach(); }
        VerifyNonUniformDpi();
        VerifySceneReattachment();
        VerifyFailedFrameDoesNotSubmitPartialPixels();
        VerifyRepeatedResizeAndEffects();
        System.IO.File.WriteAllText(
            System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxui-win2d-smoke.log"),
            "PASS: host default selection, gradients, images, styled path/clip, text, blur, shadow, nonuniform-DPI pixels, " +
            "scene reattachment, failed-frame recovery, and 40 resize/effect frames across 10 attachments");
    }

    private static void VerifyHostDefaultSelection()
    {
        using var drawingHost = new WinUIRenderSurfaceHost(enableDrawing: true);
        var feature = drawingHost.Surface.GetFeature<IRenderSurfaceDefaultRendererFeature>()
            ?? throw new InvalidOperationException("WinUI drawing host did not expose its default renderer feature.");
        var renderer = feature.DecorateRenderer(new DrawingRenderer((_, _, _) => { }));
        if (renderer is not Win2DRasterRenderer)
            throw new InvalidOperationException("WinUI drawing host did not select native Win2D.");
        using var swapChainHost = new WinUIRenderSurfaceHost();
        if (swapChainHost.Surface.GetFeature<IRenderSurfaceDefaultRendererFeature>() is not null)
            throw new InvalidOperationException("WinUI swap-chain host unexpectedly exposed a drawing default.");
    }

    private static void VerifyNonUniformDpi()
    {
        var host = new Host(new RenderSurfaceInfo(new Size(32, 32), 64, 48, 2, 1.5, 2));
        var renderer = new DrawingRenderer((context, _, _) =>
        {
            var effects = Require<IRasterEffectLayerDrawingContext>(context);
            using (effects.PushDropShadow(1, 3, 0, Colors.Blue, 64 * 48 * 16))
                context.FillRectangle(new Rect(4, 4, 8, 8), Colors.White);
        }).UseWin2DRender();
        try
        {
            renderer.Attach(host);
            renderer.Resize(host.Info);
            renderer.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero));
            var pixels = host.Image?.CopyRgba32Pixels()
                ?? throw new InvalidOperationException("Win2D did not submit the DPI frame.");
            if (pixels.Length != 64 * 48 * 4 || Channel(pixels, 12, 10, 3) == 0 ||
                Channel(pixels, 27, 10, 2) == 0 || Channel(pixels, 4, 4, 3) != 0)
                throw new InvalidOperationException("Win2D nonuniform DPI or physical shadow offset failed.");
        }
        finally { renderer.Detach(); }
    }

    private static void VerifySceneReattachment()
    {
        using var scene = new DrawingScene();
        using var appearance = AntDesignStyles.Attach(scene);
        using var button = new DrawingButton { Content = "Reuse layout", Width = 48, Height = 28 };
        button.Arrange(new Rect(4, 4, 48, 28));
        scene.Children.Add(button);
        var host = new Host();
        var renderer = scene.CreateRenderer().UseWin2DRender();
        for (var generation = 1; generation <= 2; generation++)
        {
            renderer.Attach(host);
            try
            {
                renderer.Resize(host.Info);
                renderer.Render(new RenderFrame(generation, TimeSpan.Zero, TimeSpan.Zero));
                if (host.Image is null || host.Image.CopyRgba32Pixels().All(value => value == 0))
                    throw new InvalidOperationException("Win2D scene reattachment produced an empty frame.");
            }
            finally { renderer.Detach(); }
        }
        if (host.Submissions != 2)
            throw new InvalidOperationException("Win2D scene reattachment lost a frame.");
    }

    private static void VerifyRepeatedResizeAndEffects()
    {
        using var scene = new DrawingScene();
        using var appearance = AntDesignStyles.Attach(scene);
        // Specify opaque ink and size: the current default theme is transparent/outlined, 32 DIP.
        using var first = new DrawingButton { Content = "Resize", Width = 220, Height = 40, Background = Brushes.White, ClipToBounds = false };
        using var second = new DrawingButton { Content = "Effects", Width = 220, Height = 40, Background = Brushes.White, ClipToBounds = false };
        first.Arrange(new Rect(20, 20, 220, 40));
        second.Arrange(new Rect(260, 20, 220, 40));
        scene.Children.Add(first);
        scene.Children.Add(second);
        var host = new Host(new RenderSurfaceInfo(new Size(510, 150), 510, 150, 1, 1));
        var renderer = scene.CreateRenderer().UseWin2DRender();
        var scales = new[] { 1d, 1.5d, 2d, 1.25d };
        var frames = 0;
        for (var attachment = 0; attachment < 10; attachment++)
        {
            renderer.Attach(host);
            try
            {
                foreach (var scale in scales)
                {
                    var width = (int)Math.Round(510 * scale);
                    var height = (int)Math.Round(150 * scale);
                    renderer.Resize(new RenderSurfaceInfo(new Size(510, 150), width, height,
                        scale, attachment + 1));
                    first.Effects = frames % 2 == 0
                        ? new DrawingEffectChain(new DrawingDropShadowEffect(1.5, 3, 4,
                            Color.FromArgb(160, 35, 45, 70))) : DrawingEffectChain.Empty;
                    second.Effects = frames % 2 == 0
                        ? new DrawingEffectChain(new DrawingBlurEffect(1.25)) : DrawingEffectChain.Empty;
                    second.Opacity = frames % 3 == 0 ? 0.55 : 1;
                    renderer.Render(new RenderFrame(++frames, TimeSpan.Zero,
                        TimeSpan.FromMilliseconds(16)));
                    var pixels = host.Image?.CopyRgba32Pixels()
                        ?? throw new InvalidOperationException("Win2D resize did not submit an image.");
                    var center = ((int)(40 * scale) * width + (int)(60 * scale)) * 4 + 3;
                    var shadow = ((int)(64 * scale) * width + (int)(60 * scale)) * 4 + 3;
                    var secondCenter = ((int)(40 * scale) * width + (int)(300 * scale)) * 4 + 3;
                    if (pixels.Length != width * height * 4 || pixels[center] == 0 || pixels[3] != 0 ||
                        (frames % 2 == 1 ? pixels[shadow] == 0 : pixels[shadow] != 0) ||
                        (frames % 3 == 1 ? pixels[secondCenter] > 180 : pixels[secondCenter] < 220))
                        throw new InvalidOperationException(
                            $"Win2D resize/effect frame {frames} has invalid pixels at {scale:0.##}x: " +
                            $"bytes={pixels.Length}/{width * height * 4}, center={pixels[center]}, corner={pixels[3]}, " +
                            $"shadow={pixels[shadow]}, second={pixels[secondCenter]}, firstBounds={first.LayoutRect}, secondBounds={second.LayoutRect}.");
                }
            }
            finally { renderer.Detach(); }
        }
        if (host.Submissions != frames || frames != 40)
            throw new InvalidOperationException("Win2D repeated resize/attachment lost a frame.");
        scene.Arrange(new Rect(0, 0, 510, 150));
        if (!ReferenceEquals(scene.HitTest(new Point(60, 40)), first) ||
            ReferenceEquals(scene.HitTest(new Point(60, 65)), first))
            throw new InvalidOperationException("Win2D effect pixels changed logical button hit bounds.");
    }

    private static void VerifyFailedFrameDoesNotSubmitPartialPixels()
    {
        var firstHost = new Host();
        var fail = true;
        var renderer = new DrawingRenderer((context, _, _) =>
        {
            context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Red);
            if (fail) throw new InvalidOperationException("Intentional drawing failure.");
        }).UseWin2DRender();
        renderer.Attach(firstHost);
        try
        {
            renderer.Resize(firstHost.Info);
            var failedAsExpected = false;
            try { renderer.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero)); }
            catch (InvalidOperationException error) when (error.Message == "Intentional drawing failure.")
            { failedAsExpected = true; }
            if (!failedAsExpected || firstHost.Submissions != 0 || firstHost.Image is not null)
                throw new InvalidOperationException("Win2D submitted a partial failed frame.");
            fail = false;
            renderer.Render(new RenderFrame(2, TimeSpan.Zero, TimeSpan.Zero));
            if (firstHost.Submissions != 1 || firstHost.Image is null)
                throw new InvalidOperationException("Win2D did not recover after a failed frame.");
        }
        finally { renderer.Detach(); }

        var secondHost = new Host();
        renderer.Attach(secondHost);
        try
        {
            renderer.Resize(secondHost.Info);
            renderer.Render(new RenderFrame(3, TimeSpan.Zero, TimeSpan.Zero));
            if (secondHost.Submissions != 1 || secondHost.Image is null)
                throw new InvalidOperationException("Win2D failed after reattachment.");
        }
        finally { renderer.Detach(); }
    }

    public static void Benchmark()
    {
        using var scene = new DrawingScene();
        using var appearance = AntDesignStyles.Attach(scene);
        using var first = new DrawingButton
        {
            Content = "Drawn button",
            Width = 220, Height = 40, Background = Brushes.White,
            ClipToBounds = false,
            Effects = new DrawingEffectChain(new DrawingDropShadowEffect(1.5, 3, 4,
                Color.FromArgb(160, 35, 45, 70)))
        };
        using var second = new DrawingButton
        {
            Content = "Blurred button",
            Width = 220, Height = 40, Background = Brushes.White,
            ClipToBounds = false,
            Effects = new DrawingEffectChain(new DrawingBlurEffect(1.25))
        };
        first.Arrange(new Rect(20, 20, 220, 40));
        second.Arrange(new Rect(216, 20, 220, 40));
        scene.Children.Add(first); scene.Children.Add(second);
        var host = new Host(new RenderSurfaceInfo(new Size(510, 150), 765, 225, 1.5, 1.5, 1));
        var renderer = new Win2DRasterRenderer(scene.CreateRenderer());
        try
        {
            renderer.Attach(host);
            renderer.Resize(host.Info);
            for (var i = 0; i < 3; i++)
                renderer.Render(new RenderFrame(i + 1, TimeSpan.Zero, TimeSpan.FromMilliseconds(16)));
            var baseline = renderer.Metrics.Read();
            var timings = new double[30];
            for (var i = 0; i < timings.Length; i++)
            {
                var start = Stopwatch.GetTimestamp();
                renderer.Render(new RenderFrame(i + 4, TimeSpan.Zero, TimeSpan.FromMilliseconds(16)));
                timings[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            Array.Sort(timings);
            var average = timings.Average();
            var p95 = timings[(int)Math.Ceiling(timings.Length * 0.95) - 1];
            var measured = renderer.Metrics.Read();
            if (measured.CompletedRenders - baseline.CompletedRenders != timings.Length ||
                measured.Submissions - baseline.Submissions != timings.Length)
                throw new InvalidOperationException("Win2D benchmark did not submit every measured frame.");
            static double AverageMs(long after, long before, int frames)
                => (after - before) * 1000.0 / Stopwatch.Frequency / frames;
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxui-win2d-bench.log"),
                $"PASS: 765x225 pixels at 150%, 2 effect buttons, {timings.Length} frames; " +
                $"render avg {average:F2} ms, p95 {p95:F2} ms, max {timings[^1]:F2} ms; " +
                $"effect setup avg {AverageMs(measured.EffectSetupTicks, baseline.EffectSetupTicks, timings.Length):F2} ms, " +
                $"snapshot avg {AverageMs(measured.SnapshotTicks, baseline.SnapshotTicks, timings.Length):F2} ms " +
                $"(readback {AverageMs(measured.ReadbackTicks, baseline.ReadbackTicks, timings.Length):F2} ms, " +
                $"BGRA conversion {AverageMs(measured.PixelConversionTicks, baseline.PixelConversionTicks, timings.Length):F2} ms), " +
                $"host submission avg {AverageMs(measured.SubmissionTicks, baseline.SubmissionTicks, timings.Length):F2} ms. " +
                "Native filters may execute during readback; this offscreen host excludes XAML composition and input.");
        }
        finally { renderer.Detach(); }
    }

    private static T Require<T>(IDrawingContext context) where T : class
        => context as T ?? throw new NotSupportedException($"Win2D does not provide {typeof(T).Name}.");

    private static byte Channel(byte[] pixels, int x, int y, int channel)
        => pixels[(y * 64 + x) * 4 + channel];

    private sealed class Host : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; }
        public Host(RenderSurfaceInfo? info = null)
        { Info = info ?? new RenderSurfaceInfo(new Size(64, 64), 64, 64, 1, 1); }
        public DrawingImage? Image { get; private set; }
        public int Submissions { get; private set; }
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
            => this as TFeature;
        public IDrawingSession BeginDraw() { Submissions++; return new Session(this); }

        private sealed class Session(Host owner) : IDrawingSession, IDrawingContext, IImageDrawingContext
        {
            public IDrawingContext Context => this;
            public void DrawImage(DrawingImage image, Rect source, Rect destination) => owner.Image = image;
            public IDrawingState Save() => throw new NotSupportedException();
            public void ConcatTransform(DrawingTransform transform) => throw new NotSupportedException();
            public void ClipRectangle(Rect bounds) => throw new NotSupportedException();
            public void FillRectangle(Rect bounds, Color color) => throw new NotSupportedException();
            public void FillEllipse(Rect bounds, Color color) => throw new NotSupportedException();
            public void DrawLine(Point start, Point end, Color color, double width = 1)
                => throw new NotSupportedException();
            public void FillPath(IDrawingPath path, Color color,
                DrawingFillRule fillRule = DrawingFillRule.NonZero) => throw new NotSupportedException();
            public void StrokePath(IDrawingPath path, Color color, double width = 1)
                => throw new NotSupportedException();
            public void Dispose() { }
        }
    }
}
