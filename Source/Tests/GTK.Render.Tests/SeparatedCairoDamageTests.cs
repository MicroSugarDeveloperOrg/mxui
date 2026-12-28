using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.GTK.Rendering;

namespace MicroSugar.Mxui.ContractTests;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

[TestClass, DoNotParallelize]
public sealed class SeparatedCairoDamageTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(5), DataRow(57)]
    public void SharedDamageRegionsComparedAtSameAnimationTime(int category)
    {
        foreach (var separate in new[] { false, true })
            Measure(category, separate);
    }

    private void Measure(int pageNumber, bool separate)
    {
        var info = new RenderSurfaceInfo(new Size(1100, 1400), 2200, 2800, 2, 2, 1);
        var viewportBounds = new Rect(info.LogicalSize);
        using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, info.PixelWidth, info.PixelHeight);
        using var cairo = new Cairo.Context(pixels);
        cairo.Scale(2, 2);
        using var scene = new DrawingScene(new RenderSampleApp()) { Background = Brushes.White };
        using var scroll = new DrawingScrollViewer();
        using var page = new RenderSampleGalleryPage(pageNumber, _ => { }) { MinHeight = 1400 };
        page.MinWidth = page.MinimumPageWidth;
        scene.Children.Add(scroll);
        scroll.Content = page;
        var surface = new Surface(info, cairo, separate);
        var renderer = scene.CreateRenderer();
        renderer.Attach(surface);
        renderer.Resize(info);
        scene.OnLoaded();
        scroll.Arrange(viewportBounds);
        scene.OnGotFocus(EventArgs.Empty);

        var frame = 0L;
        var clock = TimeSpan.Zero;
        var step = TimeSpan.FromMilliseconds(16);
        void Paint(Rect? damage = null, bool warm = false, Rect[]? clips = null)
        {
            var elapsed = warm ? step : TimeSpan.Zero;
            clock += elapsed;
            renderer.Render(new RenderFrame(++frame, clock, elapsed, damage) { DamageRegions = clips });
        }
        var prior = RenderPerformanceDiagnostics.Sink;
        try
        {
            for (var i = 0; i < 30; i++) Paint(warm: true);
            var button = pageNumber == 57 ? Descendants(page).OfType<DrawingButton>().First(b => b.IsVisible && b.LayoutRect.Width > 0) : null;
            if (pageNumber == 5)
            {
                Assert.IsTrue(Descendants(page).OfType<DrawingRadioGroup>().Single(g => g.AutomationName == "普通单选").Focus());
                for (var i = 0; i < 20; i++) Paint(warm: true);
            }
            var times = new double[40];
            var paintMs = 0d;
            var contentDraws = 0;
            var texts = 0;
            var totalArea = 0d;
            var rectangles = 0;
            var full = 0;
            RenderPerformanceDiagnostics.Sink = (stage, _, duration) =>
            {
                if (stage == "Scene.PaintAndSubmit") paintMs += duration.TotalMilliseconds;
                if (stage == "Scene.Draw.Content") contentDraws++;
                if (stage == "Gtk.Software.TextDraw") texts++;
            };
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < times.Length; i++)
            {
                if (button is not null) button.Background = i % 2 == 0 ? Brushes.Gold : Brushes.Green;
                else
                {
                    var key = i % 2 == 0 ? Key.Right : Key.Left;
                    scene.OnKeyDown(new(key));
                    scene.OnKeyUp(new(key));
                }
                var union = scene.PendingDamage is { } current ? Clip(Snap(current), viewportBounds) : (Rect?)null;
                var tracked = (scene as IDrawingRegionDamageSource).PendingDamageRegions;
                var regions = separate && tracked is not null
                    ? tracked.Select(dirty => Clip(Snap(dirty), viewportBounds)).ToArray()
                    : union is { } bound ? new[] { bound } : Array.Empty<Rect>();
                rectangles += regions.Length;
                if (union is null) full++;
                totalArea += union is null ? viewportBounds.Width * viewportBounds.Height : regions.Sum(rect => rect.Width * rect.Height);
                var start = Stopwatch.GetTimestamp();
                cairo.Save();
                try
                {
                    if (regions.Length > 0)
                    {
                        foreach (var region in regions) cairo.Rectangle(region.X, region.Y, region.Width, region.Height);
                        cairo.Clip();
                    }
                    Paint(union, clips: regions.Length > 1 ? regions : null);
                }
                finally
                {
                    cairo.Restore();
                }
                times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            RenderPerformanceDiagnostics.Sink = prior;
            Array.Sort(times);
            TestContext.WriteLine($"page={pageNumber} disjoint={separate} viewport=1100x1400 scale=2 frames={times.Length} area={totalArea / times.Length / (1100d * 1400):P2} rects={(double)rectangles / times.Length:F2} full={full} mean_ms={times.Average():F3} p95_ms={times[37]:F3} paint_ms={paintMs / times.Length:F3} content={(double)contentDraws / times.Length:F2} text={(double)texts / times.Length:F2} bytes={bytes / times.Length}");
            pixels.Flush();
            var actual = pixels.Data;
            Paint(); // Exact same timestamp and 0 delta for the reference frame.
            pixels.Flush();
            var reference = pixels.Data;
            var different = 0;
            var first = -1;
            for (var i = 0; i < reference.Length; i += 4)
            {
                if (reference.AsSpan(i, 4).SequenceEqual(actual.AsSpan(i, 4))) continue;
                if (first < 0) first = i / 4;
                different++;
            }
            TestContext.WriteLine($"different_pixels={different} first_x={first % 2200} first_y={first / 2200}");
            Assert.AreEqual(0, different);
        }
        finally
        {
            RenderPerformanceDiagnostics.Sink = prior;
            renderer.Detach();
            scroll.Content = null;
        }
    }

    private static Rect Snap(Rect rect)
    {
        var left = Math.Floor(rect.Left * 2) / 2;
        var top = Math.Floor(rect.Top * 2) / 2;
        return new Rect(left, top, Math.Ceiling(rect.Right * 2) / 2 - left, Math.Ceiling(rect.Bottom * 2) / 2 - top);
    }

    private static Rect Clip(Rect a, Rect b)
    {
        var left = Math.Max(a.Left, b.Left);
        var top = Math.Max(a.Top, b.Top);
        return new Rect(left, top, Math.Max(0, Math.Min(a.Right, b.Right) - left), Math.Max(0, Math.Min(a.Bottom, b.Bottom) - top));
    }

    private static IEnumerable<IDrawingElement> Descendants(IDrawingElement root)
    {
        yield return root;
        if (root is IDrawingContainer container)
            foreach (var child in container.Children)
                foreach (var value in Descendants(child)) yield return value;
    }

    private sealed class Surface(RenderSurfaceInfo info, Cairo.Context cairo, bool separate) : IRenderSurface, IDrawingSurfaceFeature, IRenderSurfaceRegionDamageFeature
    {
        private readonly object _owner = new();
        public RenderSurfaceInfo Info => info;
        public bool IsAvailable => true;
        public void SetDamageRegions(IReadOnlyList<Rect>? regions) { }
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature =>
            !separate && typeof(TFeature) == typeof(IRenderSurfaceRegionDamageFeature) ? null : this as TFeature;
        public IDrawingSession BeginDraw() => new GtkDrawingSession(cairo, info, _owner, static () => { });
    }
}
