#if MXUI_TEST_GTK4
using SoftwareSession = MicroSugar.Mxui.GTK4.Rendering.Gtk4DrawingSession;
using CairoTextContext = MicroSugar.Mxui.GTK4.Rendering.GtkCairoTextContext;
#else
using SoftwareSession = MicroSugar.Mxui.GTK.Rendering.GtkDrawingSession;
using CairoTextContext = MicroSugar.Mxui.GTK.Rendering.GtkCairoTextContext;
#endif
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;
#if !MXUI_TEST_GTK4

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;
#endif

[TestClass, DoNotParallelize]
public class CairoTextReplayTests
{
#if MXUI_TEST_GTK4
    [ClassInitialize]
    public static void Initialize(TestContext _) => Cairo.Module.Initialize();
#endif
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void TextContextTracksShapingInputsWithoutRetainingFrameState()
    {
        using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, 800, 480);
        using var native = new Cairo.Context(surface); native.Scale(2, 2);
#if MXUI_TEST_GTK4
        var cairo = native.Handle.DangerousGetHandle();
#else
        var cairo = native.Handle;
#endif
        using var state = new CairoTextContext();
        Assert.IsTrue(state.NeedsUpdate(cairo)); Assert.IsFalse(state.NeedsUpdate(cairo));
        native.Save(); native.Translate(12.25, 9.5);
        Assert.IsFalse(state.NeedsUpdate(cairo), "Position does not change Pango shaping inputs.");
        native.Scale(1.5, .8);
        Assert.IsTrue(state.NeedsUpdate(cairo)); Assert.IsFalse(state.NeedsUpdate(cairo));
        native.Restore(); Assert.IsTrue(state.NeedsUpdate(cairo));
#if MXUI_TEST_GTK4
        var options = new Cairo.FontOptions();
        try { native.GetFontOptions(options); options.HintMetrics = Cairo.HintMetrics.Off; native.SetFontOptions(options); }
        finally { options.Handle.Dispose(); }
#else
        using (var options = native.FontOptions) { options.HintMetrics = Cairo.HintMetrics.Off; native.FontOptions = options; }
#endif
        Assert.IsTrue(state.NeedsUpdate(cairo), "Font options must be compared by value, not a hash or pointer.");
        Assert.IsFalse(state.NeedsUpdate(cairo));
#if MXUI_TEST_GTK4
        surface.DeviceScale = (1.25, 1.5);
#else
        surface.DeviceScale = new Cairo.PointD(1.25, 1.5);
#endif
        Assert.IsTrue(state.NeedsUpdate(cairo)); Assert.IsFalse(state.NeedsUpdate(cairo));
        state.Invalidate(); Assert.IsTrue(state.NeedsUpdate(cairo)); Assert.IsFalse(state.NeedsUpdate(cairo));
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) Assert.IsFalse(state.NeedsUpdate(cairo));
        Assert.IsTrue(GC.GetAllocatedBytesForCurrentThread() - bytes <= 1024, "Stable native option comparisons must not allocate each frame.");
        state.Dispose(); var rejected = false;
        try { state.NeedsUpdate(cairo); } catch (ObjectDisposedException) { rejected = true; }
        Assert.IsTrue(rejected);
    }

    [TestMethod]
    public void TransparentTextAndChromePreserveBackdropAndMeasuredLayout()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 800, 480);
        using var native = new Cairo.Context(target); native.Scale(2, 2);
        using var session = new SoftwareSession(native,
            new RenderSurfaceInfo(new Size(400, 240), 800, 480, 2, 2, 1), () => { });
        session.FillRectangle(new Rect(0, 0, 400, 240), Colors.Gold);
        byte[] Pixels()
        {
            target.Flush();
#if MXUI_TEST_GTK4
            return target.GetData().ToArray();
#else
            return target.Data;
#endif
        }
        var backdrop = Pixels();
        using var block = new DrawingTextBlock { Text = "Transparent 中文 שלום abc", Width = 300, Height = 100,
            Foreground = Brushes.Transparent, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent,
            BorderThickness = 1, CornerRadius = new CornerRadius(6), IsSelectable = true };
        block.Arrange(new Rect(0, 0, 300, 100)); block.Draw(session);
        CollectionAssert.AreEqual(backdrop, Pixels(), "Zero-alpha source-over ink must leave every backdrop pixel intact.");
        block.Measure(300, 100);
        Assert.IsTrue(block.DesiredSize.Width > 0 && block.DesiredSize.Height > 0,
            "Transparent text still needs real backend measurement.");
        block.Foreground = Brushes.Blue; block.Draw(session);
        Assert.IsFalse(backdrop.SequenceEqual(Pixels()), "Visible ink must return after an appearance change.");
    }

    [TestMethod, TestCategory("Performance")]
    public void StableTextReplayAllocationAtNormalHighDpiSurface()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 2200, 2800);
        using var native = new Cairo.Context(target); native.Scale(2, 2);
        using var session = new SoftwareSession(native,
            new RenderSurfaceInfo(new Size(1100, 1400), 2200, 2800, 2, 2, 1), () => { });
        var context = (ITextLayoutContext)session;
        using var layout = context.CreateTextLayout(new TextLayoutRequest("Reusable 中文 abc שלום 123",
            new FontDescriptor(fontSize: 16), new Size(350, 40)));
        for (var i = 0; i < 50; i++) context.DrawTextLayout(layout, new Point(20, 20), Colors.Blue);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 2000; i++) context.DrawTextLayout(layout, new Point(20, 20), Colors.Blue);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        TestContext.WriteLine($"Stable text primitive, 2x Cairo, 1100x1400 DIP: {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds / 2000:F4}ms/draw, {allocated / 2000d:F1} managed B/draw. This is a primitive benchmark, not full-frame/presentation latency.");
        Assert.IsTrue(allocated <= 16L * 2000, "Stable line replay must stay within 16 managed bytes per draw after warmup.");
        Assert.AreEqual(Cairo.Status.Success, native.Status);
    }

    [TestMethod]
    [DataRow(TextLayoutAlignment.Start), DataRow(TextLayoutAlignment.Center), DataRow(TextLayoutAlignment.End)]
    public void ReusedLayoutMatchesFreshLayoutAcrossTransformsTargetsAndOpacity(TextLayoutAlignment alignment)
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 800, 480);
        using var native = new Cairo.Context(target);
        native.Scale(2, 2);
        var info = new RenderSurfaceInfo(new Size(400, 240), 800, 480, 2, 2, 1);
        var owner = new object();
        var request = new TextLayoutRequest("Cairo 中文 e\u0301 fi 😀\nשלום مرحبا abc 123 long line for wrapping",
            new FontDescriptor(fontSize: 16), new Size(150, 150), TextLayoutWrapping.Wrap, alignment,
            maxLines: 3, trimming: TextLayoutTrimming.CharacterEllipsis, lineHeight: 24);
        TextLayout reused;
        using (var session = new SoftwareSession(native, info, owner, () => { }))
            reused = ((ITextLayoutContext)session).CreateTextLayout(request);
        using (reused)
        {
            foreach (var transform in new[] { DrawingTransform.Identity,
                new DrawingTransform(1.25, .1, .15, .9, 7.25, 3.75), DrawingTransform.Identity,
                new DrawingTransform(.8, 0, 0, 1.3, 1.5, 2.5) })
            {
                using var alternate = new Cairo.ImageSurface(Cairo.Format.Argb32, 800, 480);
                using var alternateNative = new Cairo.Context(alternate); alternateNative.Scale(2, 2);
                // Reusing the layout on another target must still refresh Pango's context.
                foreach (var entry in new[] { (Native: native, Pixels: target), (Native: alternateNative, Pixels: alternate) })
                {
                    byte[] Paint(bool fresh, TextLayout? referenceLayout = null)
                    {
                        entry.Native.Save(); entry.Native.Operator = Cairo.Operator.Clear; entry.Native.Paint(); entry.Native.Restore();
                        using var session = new SoftwareSession(entry.Native, info, owner, () => { });
                        var text = (ITextLayoutContext)session;
                        using var reference = fresh ? text.CreateTextLayout(request) : null;
                        using (session.Save())
                        {
                            session.ConcatTransform(transform);
                            session.ClipRectangle(new Rect(8, 4, 180, 170));
                            using (((IOpacityLayerDrawingContext)session).PushOpacity(.7))
                                text.DrawTextLayout(referenceLayout ?? reference ?? reused, new Point(12.25, 9.5), Colors.Blue);
                        }
                        entry.Pixels.Flush();
#if MXUI_TEST_GTK4
                        return entry.Pixels.GetData().ToArray();
#else
                        return entry.Pixels.Data;
#endif
                    }
                    var first = Paint(false);
                    CollectionAssert.AreEqual(first, Paint(false), "Repeated replay must preserve shaped pixels.");
                    CollectionAssert.AreEqual(first, Paint(true), "A stale line must never survive a Pango context change.");
                    Assert.IsTrue(first.Any(value => value != 0), "The comparison must paint visible text.");
                    using var referenceSession = new SoftwareSession(entry.Native, info, owner, () => { });
                    // Both layouts must start with identical measured metrics. Changing hint
                    // metrics before creation would deliberately produce different geometry.
                    using var referenceBeforeOptions = ((ITextLayoutContext)referenceSession).CreateTextLayout(request);
                    entry.Native.Save();
                    try
                    {
#if MXUI_TEST_GTK4
                        var options = new Cairo.FontOptions();
                        try { entry.Native.GetFontOptions(options); options.HintMetrics = Cairo.HintMetrics.Off; entry.Native.SetFontOptions(options); }
                        finally { options.Handle.Dispose(); }
#else
                        using (var options = entry.Native.FontOptions)
                        { options.HintMetrics = Cairo.HintMetrics.Off; entry.Native.FontOptions = options; }
#endif
                        CollectionAssert.AreEqual(Paint(false), Paint(false, referenceBeforeOptions),
                            "Changed font options must match the first update of an equally measured layout.");
                    }
                    finally { entry.Native.Restore(); }
                    CollectionAssert.AreEqual(Paint(false), Paint(true), "Restored font options must match fresh shaping.");
                }
            }
        }
    }
}
