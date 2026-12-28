using Brushes = MicroSugar.Mxui.Media.Brushes;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

internal static class MountedTextSnapshot
{
    // A live host retains one native context across both frames. The capture
    // backend owns another context, even when both use the same text engine.
    internal static void Verify(IDrawingSnapshotFeature host, IDrawingSnapshotFeature capture)
    {
        var options = new DrawingSnapshotOptions(new Size(152, 112));
        var info = options.SurfaceInfo;
        var rect = new Rect(info.LogicalSize);
        static DrawingScene Create() => new(null)
        {
            Background = Brushes.White,
            Content = new DrawingTextBlock
            {
                Foreground = Brushes.Black,
                Wrapping = TextLayoutWrapping.Wrap,
                RichText = new RichTextDocument(new[] {
                    new RichTextRun("Snapshot", new(new FontDescriptor(fontSize: 20), Colors.Red)),
                    new RichTextRun(" 中文 😀\nsecond line with wrapped content") })
            }
        };
        using var detached = Create();
        var expected = detached.RenderToImage(capture, options).CopyRgba32Pixels();
        Assert.IsTrue(expected.Any(b => b != 255));
        using var scene = Create();
        var surface = new Surface(info);
        var renderer = scene.CreateRenderer();
        var pair = host.Capture(new DrawingSnapshotOptions(new Size(304, 112)).SurfaceInfo, context =>
        {
            surface.Context = context;
            renderer.Attach(surface);
            try
            {
                renderer.Resize(info);
                scene.Measure(152, 112);
                scene.Arrange(rect);
                using (context.Save())
                {
                    context.ClipRectangle(rect);
                    renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
                }
                var image = scene.CaptureToImage(capture, rect);
                CollectionAssert.AreEqual(expected, image.CopyRgba32Pixels());
                using (context.Save())
                {
                    context.ConcatTransform(DrawingTransform.Translation(152, 0));
                    context.ClipRectangle(rect);
                    renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
                }
            }
            finally { renderer.Detach(); }
        }).CopyRgba32Pixels();
        for (int y = 0; y < 112; y++)
        {
            int offset = 304 * 4 * y;
            Assert.IsTrue(pair.AsSpan(offset, 608).SequenceEqual(pair.AsSpan(offset + 608, 608)), $"Frame changed at y={y}");
        }
    }

    private sealed class Surface(RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        internal IDrawingContext Context = null!;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature =>
            this as TFeature;
        public IDrawingSession BeginDraw() => new Session(Context);
        private sealed class Session(IDrawingContext context) : IDrawingSession
        {
            public IDrawingContext Context => context;
            public void Dispose() { }
        }
    }
}
