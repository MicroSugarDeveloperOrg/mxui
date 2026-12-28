using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

[TestClass]
public class DrawingSessionTests
{
    [TestMethod]
    public void CachedImageOwnsPixelsBeyondManagedBufferAndWrapperLifetime()
    {
        var data = new byte[16 * 16 * 4];
        for (var i = 0; i < data.Length; i += 4) { data[i + 2] = 255; data[i + 3] = 255; }
        using var cached = new GtkDrawingSession.CachedImage(data, 16, 16);
        var pin = System.Runtime.InteropServices.GCHandle.Alloc(data, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            Assert.AreNotEqual(pin.AddrOfPinnedObject(), cached.Surface.DataPtr,
                "Cairo must own its pixels; keeping a movable byte[] alive does not keep its native address valid.");
        }
        finally { pin.Free(); }
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 16, 16);
        using var native = new Cairo.Context(target);
        native.SetSourceSurface(cached.Surface, 0, 0);
        cached.Dispose(); // The Cairo source still holds a native surface reference.
        Array.Clear(data);
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        native.Paint();
        Assert.AreEqual(unchecked((int)0xffff0000), Pixel(target, 8, 8));
        GC.KeepAlive(data);
    }

    [TestMethod]
    public void ActiveEffectAndSnapshotSurviveCompactingCollection()
    {
        var backend = new GtkDrawingSnapshotBackend();
        var info = new RenderSurfaceInfo(new Size(80, 80), 80, 80, 1, 1);
        var image = backend.Capture(info, context =>
        {
            using (((IBoundedRasterEffectLayerDrawingContext)context).PushDropShadow(1, 2, 1, Colors.Blue,
                       1_000_000, new Rect(10, 10, 24, 24)))
            {
                context.FillRectangle(new Rect(12, 12, 16, 16), Colors.Red);
                GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                context.FillRectangle(new Rect(16, 16, 4, 4), Colors.Green);
            }
        });
        var rgba = image.CopyRgba32Pixels();
        Assert.AreEqual((byte)255, rgba[(13 * 80 + 13) * 4]);
        Assert.AreEqual((byte)128, rgba[(17 * 80 + 17) * 4 + 1]);
    }

    [TestMethod]
    public void MagnifierReplaysHighDpiRichTextAndSurvivesLayoutRelease()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 600, 240); using var native = new Cairo.Context(target);
        using var session = new GtkDrawingSession(native, new RenderSurfaceInfo(new Size(300, 120), 600, 240, 2, 2, 1), () => { });
        DrawingContextAssertions.AssertTextMagnifierReplay((IMultilineTextGeometryContext)session.Context);
        DrawingContextAssertions.AssertTextBoxMagnifierReplay((IMultilineTextGeometryContext)session.Context);
    }
    [TestMethod]
    public void SelectableRichAndTrimmedTextDoesNotFaultNativePainting()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 600, 240); using var native = new Cairo.Context(target);
        using var session = new GtkDrawingSession(native, new RenderSurfaceInfo(new Size(300, 120), 600, 240, 2, 2, 1), () => { });
        using var block = new DrawingTextBlock { IsSelectable = true, Width = 280, Height = 100,
            Foreground = Brushes.Black, SelectionBrush = Brushes.Blue, Wrapping = TextLayoutWrapping.Wrap,
            RichText = new RichTextDocument(new[] { new RichTextRun("中文 e\u0301 😀\n"), new RichTextRun("שלום abc مرحبا") }) };
        block.Arrange(new Rect(0, 0, 280, 100)); block.OnGotFocus(EventArgs.Empty); block.SelectAll(); block.Draw(session.Context);
        block.MaxLines = 1; block.Trimming = TextLayoutTrimming.CharacterEllipsis; block.Width = 80;
        block.Arrange(new Rect(0, 0, 80, 100)); block.Draw(session.Context);
        Assert.AreEqual(block.RichText.Text, block.SelectedText);
    }
    [TestMethod]
    public void NativeMultilineGeometryMatchesParagraphsAndSoftWraps()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 400, 240);
        using var native = new Cairo.Context(target);
        using var session = new GtkDrawingSession(native,
            new RenderSurfaceInfo(new Size(400, 240), 400, 240, 1, 1), () => { });
        DrawingContextAssertions.AssertMultilineTextGeometry((IMultilineTextGeometryContext)session.Context);
    }

    [TestMethod]
    public void FrameClearRemovesOldPixelsOnlyInsideDamageClip()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 20, 20);
        using var cr = new Cairo.Context(target);
        cr.SetSourceRGBA(1, 0, 0, 1);
        cr.Paint();
        cr.Rectangle(0, 0, 10, 10);
        cr.Clip();

        GtkRenderSurfaceHost.ClearFrame(cr);

        Assert.AreEqual(0, Pixel(target, 5, 5));
        Assert.AreEqual(unchecked((int)0xffff0000), Pixel(target, 15, 15));
        Assert.AreEqual(Cairo.Operator.Over, cr.Operator);
        cr.SetSourceRGBA(0, 0, 1, 1);
        cr.Paint();
        Assert.AreEqual(unchecked((int)0xff0000ff), Pixel(target, 5, 5));
        Assert.AreEqual(unchecked((int)0xffff0000), Pixel(target, 15, 15));
    }

    [TestMethod]
    public void RasterEffectsBlurAndShadowComposeInPhysicalPixels()
    {
        using (var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 40, 60))
        {
            using var native = new Cairo.Context(target);
            native.Scale(2, 3);
            using var session = new GtkDrawingSession(native, Info(), () => { });
            using (var effect = ((IRasterEffectLayerDrawingContext)session).PushBlur(1, 1_000_000))
                session.Context.FillRectangle(new Rect(5, 5, 5, 5), Colors.Red);
            session.Dispose();
            Assert.IsTrue(((Pixel(target, 9, 20) >> 16) & 255) > 0,
                "Blur must extend beyond the source rectangle.");
        }
        using (var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 40, 60))
        {
            using var native = new Cairo.Context(target);
            native.Scale(2, 3);
            using var session = new GtkDrawingSession(native, Info(), () => { });
            using (var effect = ((IRasterEffectLayerDrawingContext)session).PushDropShadow(
                       0, 2, 0, Colors.Blue, 1_000_000))
                session.Context.FillRectangle(new Rect(5, 5, 5, 5), Colors.Red);
            session.Dispose();
            Assert.IsTrue((Pixel(target, 22, 20) & 255) > 0,
                "Shadow must appear behind the source at the physical-pixel offset.");
        }
    }
    [TestMethod]
    public void LogicalBlurRemainsAvailableAtTwoHundredPercentDpi()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 200, 200);
        using var native = new Cairo.Context(target);
        native.Scale(2, 2);
        using var session = new GtkDrawingSession(native,
            new RenderSurfaceInfo(new Size(100, 100), 200, 200, 2, 2), () => { });
        using (((IBoundedRasterEffectLayerDrawingContext)session).PushBlur(
                   40, 64L * 1024 * 1024, new Rect(20, 20, 40, 40)))
            session.Context.FillRectangle(new Rect(20, 20, 40, 40), Colors.Red);
        Assert.IsTrue((Pixel(target, 80, 80) >> 24) != 0);
        Assert.IsTrue((Pixel(target, 25, 80) >> 24) != 0);
    }
    [TestMethod]
    public void BoundedEffectUsesTranslatedSmallLayerAndPreservesPixelPosition()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        var cache = new DrawingRasterEffectCache();
        using var session = new GtkDrawingSession(native,
            new RenderSurfaceInfo(new Size(80, 80), 80, 80, 1, 1), new object(), () => { }, cache);
        using (session.Save())
        {
            session.ConcatTransform(DrawingTransform.Translation(10, 6));
            using (((IBoundedRasterEffectLayerDrawingContext)session).PushBlur(0, 10_000,
                       new Rect(0, 0, 5, 5)))
                session.Context.FillRectangle(new Rect(0, 0, 5, 5), Colors.Red);
        }
        Assert.AreEqual(unchecked((int)0xffff0000), Pixel(target, 12, 8));
        Assert.AreEqual(0, Pixel(target, 2, 2));
        Assert.IsLessThan(6400L, cache.Statistics.CapturedPixels);
        Assert.AreEqual(1L, cache.Statistics.Captures);
    }
    [TestMethod]
    public void NestedBoundedEffectsMatchFullSurfacePixels()
    {
        using var full = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var bounded = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        foreach (var entry in new[] { (Surface: full, Bounded: false), (Surface: bounded, Bounded: true) })
        {
            using var native = new Cairo.Context(entry.Surface);
            using var session = new GtkDrawingSession(native,
                new RenderSurfaceInfo(new Size(80, 80), 80, 80, 1, 1), () => { });
            using (session.Save())
            {
                session.ConcatTransform(DrawingTransform.Translation(20, 15));
                var raster = (IRasterEffectLayerDrawingContext)session;
                using var shadow = entry.Bounded
                    ? ((IBoundedRasterEffectLayerDrawingContext)session).PushDropShadow(1, 3, 2,
                        Colors.Blue, 1_000_000, new Rect(-5, -5, 15, 15))
                    : raster.PushDropShadow(1, 3, 2, Colors.Blue, 1_000_000);
                using var blur = entry.Bounded
                    ? ((IBoundedRasterEffectLayerDrawingContext)session).PushBlur(1, 1_000_000,
                        new Rect(0, 0, 5, 5))
                    : raster.PushBlur(1, 1_000_000);
                session.Context.FillRectangle(new Rect(0, 0, 5, 5), Colors.Red);
            }
        }
        for (var y = 0; y < 80; y++)
        for (var x = 0; x < 80; x++)
            Assert.AreEqual(Pixel(full, x, y), Pixel(bounded, x, y), $"Pixel {x},{y}");
    }
    [TestMethod]
    public void RasterEffectBudgetFailureRestoresCairoTarget()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 40, 60);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            ((IRasterEffectLayerDrawingContext)session).PushBlur(1, 128));
        var effect = ((IRasterEffectLayerDrawingContext)session).PushBlur(10, 20_000);
        session.Context.FillRectangle(new Rect(5, 5, 5, 5), Colors.Red);
        Assert.ThrowsExactly<InvalidOperationException>(() => effect.Dispose());
        session.Context.FillRectangle(new Rect(0, 0, 2, 2), Colors.Blue);
        session.Dispose();
        Assert.IsTrue((Pixel(target, 1, 1) & 255) > 0);
    }
    [TestMethod]
    public void NestedRasterEffectsRespectParentClipAndRestoreTarget()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 40, 60);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        using (session.Save())
        {
            session.ClipRectangle(new Rect(0, 0, 10, 20));
            using (((IRasterEffectLayerDrawingContext)session).PushDropShadow(0, 2, 0, Colors.Blue, 1_000_000))
            using (((IRasterEffectLayerDrawingContext)session).PushBlur(0, 1_000_000))
                session.Context.FillRectangle(new Rect(5, 5, 3, 3), Colors.Red);
        }
        session.Context.FillRectangle(new Rect(11, 5, 2, 2), Colors.Green);
        session.Dispose();
        Assert.IsTrue((Pixel(target, 19, 18) & 255) > 0, "Nested shadow should survive inside the clip.");
        Assert.AreEqual(0, Pixel(target, 21, 18), "The parent clip must trim the shadow.");
        Assert.IsTrue(((Pixel(target, 23, 18) >> 8) & 255) > 0, "Drawing must return to the root target.");
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ComplexDashCurveAndClosedSeam(bool curve)
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawComplexDashScene(session.Context, curve);
        session.Dispose();
        DrawingContextAssertions.VerifyComplexDashPixels((x, y) => Pixel(target, x, y), curve);
    }
    [TestMethod]
    [DataRow(0d, 2d)]
    [DataRow(2d, 2d)]
    [DataRow(-2d, 2d)]
    [DataRow(2d, 4d)]
    public void DashLengthsPhaseAndReset(double offset, double width)
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawDashScene(session.Context, offset, width);
        session.Dispose();
        DrawingContextAssertions.VerifyDashPixels((x, y) => Pixel(target, x, y), offset);
    }
    [TestMethod]
    [DataRow(DrawingLineJoin.Round)]
    [DataRow(DrawingLineJoin.Bevel)]
    public void StyledStrokeJoinPixels(DrawingLineJoin join)
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        session.Context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Black);
        var path = new DrawingPathBuilder().MoveTo(2, 10).LineTo(10, 10).LineTo(10, 2).Build();
        ((IStyledStrokeDrawingContext)session).StrokePath(path, Colors.Red, new DrawingStrokeStyle(8, join: join));
        session.Dispose();
        // The small corner wedge is antialiased differently by GDI+ and Cairo.
        // Assert coverage separation, not identical edge samples across rasterizers.
        var red = (Pixel(target, 24, 37) >> 16) & 255;
        Assert.IsTrue(join == DrawingLineJoin.Round ? red >= 220 : red <= 32, $"Unexpected corner coverage: {red}");
    }
    [TestMethod]
    [DataRow(DrawingLineCap.Flat)]
    [DataRow(DrawingLineCap.Round)]
    [DataRow(DrawingLineCap.Square)]
    public void StyledStrokeCapsDoNotLeak(DrawingLineCap cap)
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawStrokeStyleScene(session.Context, cap);
        session.Dispose();
        DrawingContextAssertions.VerifyStrokeStylePixels((x, y) => Pixel(target, x, y), cap);
        Assert.ThrowsExactly<ObjectDisposedException>(() => ((IStyledStrokeDrawingContext)session).StrokePath(
            new DrawingPathBuilder().Build(), Colors.Red, new DrawingStrokeStyle()));
    }
    [TestMethod]
    [DataRow(DrawingFillRule.NonZero)]
    [DataRow(DrawingFillRule.EvenOdd)]
    public void PathClipIntersectsAndRestores(DrawingFillRule rule)
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawPathClipScene(session.Context, rule);
        session.Dispose();
        DrawingContextAssertions.VerifyPathClipPixels((x, y) => Pixel(target, x, y), rule);
    }
    [TestMethod]
    [DataRow(DrawingFillRule.NonZero)]
    [DataRow(DrawingFillRule.EvenOdd)]
    public void PathFillStrokeAndCurvePixels(DrawingFillRule rule)
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawPathScene(session.Context, rule);
        session.Dispose();
        DrawingContextAssertions.VerifyPathPixels((x, y) => Pixel(target, x, y), rule);
    }
    [TestMethod]
    public void BooleanPathResultsRenderPixels()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawBooleanPathScene(session.Context);
        session.Dispose();
        DrawingContextAssertions.VerifyBooleanPathPixels((x, y) => Pixel(target, x, y));
    }
    [TestMethod]
    public void StrokeOutlinePathResultsRenderPixels()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawStrokeOutlinePathScene(session.Context);
        session.Dispose();
        DrawingContextAssertions.VerifyStrokeOutlinePathPixels((x, y) => Pixel(target, x, y));
    }
    [TestMethod]
    public void ConveniencePathResultsRenderPixels()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawConveniencePathScene(session.Context);
        session.Dispose();
        DrawingContextAssertions.VerifyConveniencePathPixels((x, y) => Pixel(target, x, y));
    }
    [TestMethod]
    public void TransformClipAndRestorePixels()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawStateScene(session.Context);
        session.Dispose();
        DrawingContextAssertions.VerifyStatePixels((x, y) => Pixel(target, x, y));
    }
    [TestMethod]
    public void StateScopesEnforceLifetimeAndLifo()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.VerifyScopes(session);
    }
    [TestMethod]
    public void SharedGeometryContract()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.VerifyGeometry(session.Context);
    }

    private static RenderSurfaceInfo Info() => new(new Size(20, 20), 40, 60, 2, 3, 1);
    private static int Pixel(Cairo.ImageSurface image, int x, int y)
    {
        image.Flush();
        return BitConverter.ToInt32(image.Data, y * image.Stride + x * 4);
    }

    [TestMethod]
    public void UsesExistingTransformAndClipWithoutMultiplyingScaleAgain()
    {
        using var image = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var cr = new Cairo.Context(image);
        cr.Scale(2, 3); // GTK-provided logical transform.
        cr.Rectangle(0, 0, 15, 15);
        cr.Clip();
        using (var session = new GtkDrawingSession(cr, Info(), () => { }))
            session.FillRectangle(new Rect(5, 5, 15, 15), Colors.Red);
        Assert.AreEqual(unchecked((int)0xffff0000), Pixel(image, 12, 18));
        Assert.AreEqual(0, Pixel(image, 5, 18));
        Assert.AreEqual(0, Pixel(image, 35, 18));
        Assert.AreEqual(0, Pixel(image, 12, 55));
    }

    [TestMethod]
    public void RestoresPathAndStateAndInvalidatesSession()
    {
        using var image = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var cr = new Cairo.Context(image);
        cr.Rectangle(3, 4, 5, 6);
        var before = cr.PathExtents();
        cr.Operator = Cairo.Operator.Source;
        cr.LineWidth = 7;
        var releases = 0;
        var session = new GtkDrawingSession(cr, Info(), () => releases++);
        session.FillEllipse(new Rect(1, 1, 8, 6), Colors.Red);
        session.DrawLine(new Point(1, 1), new Point(8, 8), Colors.White, 2);
        session.Dispose();
        session.Dispose();
        Assert.AreEqual(before, cr.PathExtents());
        Assert.AreEqual(Cairo.Operator.Source, cr.Operator);
        Assert.AreEqual(7d, cr.LineWidth);
        Assert.AreEqual(1, releases);
        Assert.ThrowsExactly<ObjectDisposedException>(() => session.FillRectangle(Rect.Zero, Colors.Red));
        Assert.AreEqual(Cairo.Status.Success, cr.Status);
    }

    [TestMethod]
    public void DrawsEllipseLineAndSourceOverAlpha()
    {
        using var image = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var cr = new Cairo.Context(image);
        using (var session = new GtkDrawingSession(cr, Info(), () => { }))
        {
            session.FillRectangle(new Rect(0, 0, 20, 20), Colors.Blue);
            session.FillEllipse(new Rect(2, 2, 8, 8), Colors.Red);
            session.DrawLine(new Point(12, 2), new Point(12, 16), Colors.White, 2);
            session.FillRectangle(new Rect(15, 2, 4, 4), Color.FromArgb(128, 255, 0, 0));
        }
        Assert.AreEqual(unchecked((int)0xffff0000), Pixel(image, 6, 6));
        Assert.AreEqual(unchecked((int)0xffffffff), Pixel(image, 12, 8));
        Assert.AreEqual(unchecked((int)0xff80007f), Pixel(image, 16, 3));
    }

    [TestMethod]
    public void ImageDrawingUsesPixelSourceLogicalDestinationAndSessionLifetime()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        var image = DrawingImage.FromRgba32(2, 1, new byte[]
        {
            255, 0, 0, 255,
            0, 255, 0, 255,
        });
        var session = new GtkDrawingSession(native, Info(), () => { });
        var context = session.Context;
        Assert.IsInstanceOfType<IImageDrawingContext>(context);
        var images = (IImageDrawingContext)context;
        Assert.IsInstanceOfType<IImageSamplingDrawingContext>(context);
        var sampledImages = (IImageSamplingDrawingContext)context;
        var imageError = Assert.ThrowsExactly<ArgumentNullException>(() =>
            images.DrawImage(null!, Rect.Zero, Rect.Zero));
        Assert.AreEqual("image", imageError.ParamName);
        var sourceError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.DrawImage(image, new Rect(double.NaN, 0, 1, 1), new Rect(0, 0, 1, 1)));
        Assert.AreEqual("source", sourceError.ParamName);
        var destinationError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.DrawImage(image, new Rect(0, 0, 1, 1), new Rect(double.NaN, 0, 1, 1)));
        Assert.AreEqual("destination", destinationError.ParamName);
        var samplingError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            sampledImages.DrawImage(image, Rect.Zero, Rect.Zero, (ImageSampling)99));
        Assert.AreEqual("sampling", samplingError.ParamName);
        var transformError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.DrawImage(image,
                new Rect(0, 0, double.Epsilon, 1),
                new Rect(0, 0, double.MaxValue, 1)));
        Assert.AreEqual("destination", transformError.ParamName);
        var offsetError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.DrawImage(image,
                new Rect(1, 0, 1, 1),
                new Rect(-double.MaxValue, 0, double.MaxValue, 1)));
        Assert.AreEqual("destination", offsetError.ParamName);
        Assert.AreEqual(0, session.CachedImageCount);
        images.DrawImage(image, Rect.Zero, new Rect(0, 0, 1, 1));
        images.DrawImage(image, new Rect(0, 0, 1, 1), Rect.Zero);
        Assert.AreEqual(0, session.CachedImageCount);
        images.DrawImage(image, new Rect(1, 0, 1, 1), new Rect(2, 2, 4, 4));
        sampledImages.DrawImage(image, new Rect(0, 0, 2, 1), new Rect(8, 2, 8, 4), ImageSampling.Nearest);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => images.DrawImage(image, new Rect(0, 0, 3, 1), new Rect(0, 0, 1, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sampledImages.DrawImage(image, Rect.Zero, Rect.Zero, (ImageSampling)99));
        session.Dispose();
        Assert.AreEqual(unchecked((int)0xff00ff00), Pixel(target, 8, 12));
        Assert.AreEqual(unchecked((int)0xffff0000), Pixel(target, 18, 12));
        Assert.AreEqual(unchecked((int)0xff00ff00), Pixel(target, 26, 12));
        Assert.ThrowsExactly<ObjectDisposedException>(() => images.DrawImage(image, Rect.Zero, Rect.Zero));
    }

    [TestMethod]
    public void RepeatedImageDrawingReusesAndReleasesSessionCache()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        var first = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 0, 0, 255 });
        var second = DrawingImage.FromRgba32(1, 1, new byte[] { 0, 0, 255, 255 });
        var session = new GtkDrawingSession(native, Info(), () => { });
        var direct = (IImageDrawingContext)session.Context;
        var brushes = (IImageBrushDrawingContext)session.Context;
        var brush = new DrawingImageBrush(first, ImageStretch.Fill);

        for (var iteration = 0; iteration < 128; iteration++)
        {
            direct.DrawImage(first, new Rect(0, 0, 1, 1), new Rect(0, 0, 1, 1));
            brushes.FillRectangle(new Rect(1, 0, 1, 1), brush);
        }

        Assert.AreEqual(1, session.CachedImageCount);
        direct.DrawImage(second, new Rect(0, 0, 1, 1), new Rect(2, 0, 1, 1));
        Assert.AreEqual(2, session.CachedImageCount);
        session.Dispose();
        Assert.AreEqual(0, session.CachedImageCount);
    }

    [TestMethod]
    public void ImageBrushTransformFailurePrecedesNativeStateAndCache()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 8, 8);
        using var native = new Cairo.Context(target);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        var images = (IImageBrushDrawingContext)session.Context;
        var image = DrawingImage.FromRgba32(2, 1, new byte[]
        {
            255, 0, 0, 255, 0, 0, 255, 255
        });
        var scaleBrush = new DrawingImageBrush(
            image, new Rect(0, 0, double.Epsilon, 1), ImageStretch.Fill);
        var offsetBrush = new DrawingImageBrush(
            image, new Rect(1, 0, 1, 1), ImageStretch.Fill);
        var path = new DrawingPathBuilder().AddRectangle(new Rect(0, 0, 1, 1)).Build();

        var boundsError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.FillRectangle(new Rect(0, 0, double.MaxValue, 1), scaleBrush));
        Assert.AreEqual("bounds", boundsError.ParamName);
        var brushBoundsError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.FillPath(path,
                new Rect(-double.MaxValue, 0, double.MaxValue, 1), offsetBrush));
        Assert.AreEqual("brushBounds", brushBoundsError.ParamName);
        Assert.AreEqual(0, session.CachedImageCount);

        session.Context.FillRectangle(new Rect(1, 1, 2, 2), Colors.White);
        target.Flush();
        Assert.AreEqual(unchecked((int)0xffffffff), Pixel(target, 1, 1),
            "Image-brush prevalidation failures must leave the Cairo session usable.");
    }

    [TestMethod]
    public void ImagePixelsPreserveSourceCropFractionalScaleAndTransparentEdges()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawImagePixelScene(session.Context);
        session.Dispose();
        DrawingContextAssertions.VerifyImagePixelScene((x, y) => Pixel(target, x, y));
    }

    [TestMethod]
    public void ImageBrushTilesRemainSeamlessUnderTransformAndPathClip()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawImageBrushTransformClipScene(session.Context);
        session.Dispose();
        DrawingContextAssertions.VerifyImageBrushTransformClipPixels((x, y) => Pixel(target, x, y));
    }

    [TestMethod]
    public void ImageBrushMirrorsTilesClipsPathsAndRestoresState()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.SetSourceRGB(0, 0, 0); native.Paint(); native.Scale(2, 3);
        using var session = new GtkDrawingSession(native, Info(), () => { });
        Assert.IsInstanceOfType<IImageBrushDrawingContext>(session.Context);
        var images = (IImageBrushDrawingContext)session.Context;
        var image = DrawingImage.FromRgba32(4, 1, new byte[]
        {
            255, 0, 0, 255, 255, 0, 0, 255,
            0, 0, 255, 255, 0, 0, 255, 255
        });
        var tiled = new DrawingImageBrush(image, ImageStretch.None,
            DrawingImageTileMode.Mirror, DrawingImageTileMode.Repeat, ImageSampling.Nearest);

        images.FillRectangle(new Rect(1, 1, 12, 2), tiled);
        var path = new DrawingPathBuilder()
            .MoveTo(2, 4).LineTo(10, 4).LineTo(2, 8).Close().Build();
        images.FillPath(path, new Rect(2, 4, 8, 4),
            new DrawingImageBrush(image, ImageStretch.Fill));
        session.Context.FillRectangle(new Rect(1, 10, 2, 1), Colors.White);
        target.Flush();

        Assert.IsTrue((Pixel(target, 4, 5) & 255) > ((Pixel(target, 4, 5) >> 16) & 255));
        Assert.IsTrue(((Pixel(target, 12, 5) >> 16) & 255) > (Pixel(target, 12, 5) & 255));
        Assert.IsTrue((Pixel(target, 20, 5) & 255) > ((Pixel(target, 20, 5) >> 16) & 255));
        Assert.AreNotEqual(unchecked((int)0xff000000), Pixel(target, 6, 15));
        Assert.AreEqual(unchecked((int)0xff000000), Pixel(target, 18, 21));
        Assert.AreEqual(unchecked((int)0xffffffff), Pixel(target, 3, 31));
    }

    [TestMethod]
    public void TextDrawingUsesPangoLayoutAndLogicalTopLeftOrigin()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.SetSourceRGB(0, 0, 0); native.Paint();
        using var session = new GtkDrawingSession(native, Info(), () => { });
        Assert.IsInstanceOfType<ITextDrawingContext>(session.Context);
        var text = (ITextDrawingContext)session.Context;
        text.DrawText("I", new Point(2, 2), Colors.White, new FontDescriptor(fontSize: 12));
        text.DrawText(string.Empty, Point.Zero, Colors.White);
        Assert.ThrowsExactly<ArgumentNullException>(() => text.DrawText(null!, Point.Zero, Colors.White));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.DrawText("x", new Point(double.NaN, 0), Colors.White));
        target.Flush();
        var hasInk = false;
        for (var y = 2; y < 34 && !hasInk; y++)
            for (var x = 2; x < 34; x++)
                if (Pixel(target, x, y) != unchecked((int)0xff000000)) { hasInk = true; break; }
        Assert.IsTrue(hasInk);
    }

    [TestMethod]
    public void TextLayoutUsesPangoMetricsAndPreservesUtf16Ranges()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 320, 160);
        using var native = new Cairo.Context(target);
        native.SetSourceRGB(0, 0, 0); native.Paint();
        using var session = new GtkDrawingSession(native,
            new RenderSurfaceInfo(new Size(320, 160), 320, 160, 1, 1, 5), () => { });
        Assert.IsInstanceOfType<ITextLayoutContext>(session.Context);
        var context = (ITextLayoutContext)session.Context;
        const string value = "🙂 Pango shapes Unicode text and wraps it across several lines.";
        using var layout = context.CreateTextLayout(new TextLayoutRequest(value,
            new FontDescriptor(fontSize: 14), new Size(120, 42), TextLayoutWrapping.Wrap,
            TextLayoutAlignment.Center, TextLayoutTrimming.CharacterEllipsis,
            maxLines: 2, lineHeight: 21, language: "en"));

        Assert.AreEqual(120d, layout.Metrics.Size.Width, 0.01);
        Assert.IsTrue(layout.Metrics.LineCount is > 0 and <= 2);
        Assert.IsTrue(layout.Metrics.HasOverflow);
        Assert.IsTrue(layout.Metrics.Lines[^1].IsTrimmed);
        Assert.IsTrue(layout.Metrics.Lines.All(line => line.TextStart + line.TextLength <= value.Length));
        Assert.IsFalse(layout.Metrics.Lines.Any(line => line.TextStart == 1));
        context.DrawTextLayout(layout, new Point(3, 3), Colors.White);
    }

    [TestMethod]
    public void SingleLineGeometryUsesPangoUtf8OffsetsAndTextElementBoundaries()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 240, 50);
        using var native = new Cairo.Context(target);
        using var session = new GtkDrawingSession(native,
            new RenderSurfaceInfo(new Size(240, 50), 240, 50, 1, 1, 5), () => { });
        if (OperatingSystem.IsLinux())
        {
            var coverage = session.Context.GetFontCoverage()!;
            var system = FontDescriptor.ForFamily(FontFamily.System);
            Assert.AreEqual(FontLookupStatus.Found, coverage.GetGlyph(system, 'A', out var glyph));
            Assert.IsTrue(glyph > 0);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => coverage.GetGlyph(system, 0xd800, out _));
            var missing = system.WithFamily(FontFamily.Installed("Mxui-Absent-132"));
            Assert.AreEqual(FontLookupStatus.Missing, coverage.GetGlyph(missing, 'A', out _));
            Assert.AreEqual(FontLookupStatus.Found, coverage.MatchCharacter(missing, 'A', out var fallback));
            Assert.AreEqual(FontMatchSource.PlatformFallback, fallback!.Source);
            foreach (var scalar in new[] { 0x1f680, 0x2705, 0x26a0, 0xfe0f })
            {
                var result = coverage.MatchCharacter(system, scalar, out var match);
                Assert.AreNotEqual(FontLookupStatus.Unavailable, result);
                Assert.AreEqual(result == FontLookupStatus.Found, match?.GlyphIndex > 0);
                Console.WriteLine($"U+{scalar:X} {result} {match?.Source} {match?.GlyphIndex}");
            }
        }
        var geometry = (ITextRangeGeometryContext)session.Context;
        using var layout = geometry.CreateTextLayout(new TextLayoutRequest("A😀B",
            new FontDescriptor(fontSize: 20)));
        var first = geometry.GetCaretBounds(layout, 1);
        Assert.IsTrue(layout.TryGetGeometry(out var detached));
        Assert.AreEqual(first, detached!.HitTestTextPosition(new TextCaretPosition(1)));
        Assert.AreEqual(1, detached.HitTestPoint(new Point(first.X, 5)).Position.TextPosition);
        CollectionAssert.AreEqual(geometry.GetTextRangeBounds(layout, 1, 2).ToArray(), detached.HitTestTextRange(1, 2).ToArray());
        var emoji = geometry.GetCaretBounds(layout, 3);
        Assert.IsTrue(first.X > 0 && emoji.X > first.X);
        Assert.AreEqual(1, geometry.HitTestTextPosition(layout, new Point(first.X, 5)));
        Assert.AreEqual(3, geometry.HitTestTextPosition(layout, new Point(emoji.X, 5)));
        var range = geometry.GetTextRangeBounds(layout, 1, 2);
        Assert.IsTrue(range.Count > 0 && range.All(rect => rect.Width > 0 && rect.Height > 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => geometry.GetCaretBounds(layout, 2));
    }

    [TestMethod]
    public void SingleLineTextLayoutPaintsInsideItsOwnClippedHeight()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 120, 36);
        using var native = new Cairo.Context(target);
        native.SetSourceRGB(0, 0, 0); native.Paint();
        using var session = new GtkDrawingSession(native,
            new RenderSurfaceInfo(new Size(120, 36), 120, 36, 1, 1, 5), () => { });
        var context = (ITextLayoutContext)session.Context;
        using var layout = context.CreateTextLayout(new TextLayoutRequest("Visible",
            new FontDescriptor(fontSize: 14), new Size(120, 36)));
        context.DrawTextLayout(layout, Point.Zero, Colors.White);
        target.Flush();
        Assert.IsTrue(Enumerable.Range(0, (int)Math.Ceiling(layout.Metrics.Size.Height))
            .Any(y => Enumerable.Range(0, 120)
                .Any(x => Pixel(target, x, y) != unchecked((int)0xff000000))));
    }

    [TestMethod]
    public void CommittedDrawingTextBoxInputAppearsInGtk3Pixels()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox
        {
            Background = Brushes.White, Foreground = Brushes.Black,
            Template = new DrawingControlTemplate(_ => new DrawingTextBoxPresenter())
        };
        scene.Children.Add(box);
        scene.Arrange(new Rect(0, 0, 120, 36));
        box.Arrange(new Rect(0, 0, 120, 36));
        var before = Render(box);
        scene.OnGotFocus(EventArgs.Empty);
        scene.OnTextInput(new TextInputEventArgs("输入"));
        Assert.AreEqual("输入", box.Text);
        scene.OnLostFocus(EventArgs.Empty);
        var after = Render(box);
        Assert.IsTrue(Enumerable.Range(0, 36).Any(y =>
            Enumerable.Range(6, 100).Any(x => before[y * 120 + x] != after[y * 120 + x])));

        static int[] Render(DrawingTextBox element)
        {
            using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 120, 36);
            using var native = new Cairo.Context(target);
            native.SetSourceRGB(1, 1, 1); native.Paint();
            using var session = new GtkDrawingSession(native,
                new RenderSurfaceInfo(new Size(120, 36), 120, 36, 1, 1, 5), () => { });
            element.TemplateRoot!.Arrange(new Rect(0, 0, 120, 36));
            element.TemplateRoot.Draw(session.Context);
            target.Flush();
            return Enumerable.Range(0, 120 * 36)
                .Select(index => Pixel(target, index % 120, index / 120)).ToArray();
        }
    }

    [TestMethod]
    public void TextLayoutResolvesParagraphDirectionAndRtlStartEnd()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 320, 180);
        using var native = new Cairo.Context(target);
        using var session = new GtkDrawingSession(native,
            new RenderSurfaceInfo(new Size(320, 180), 320, 180, 1, 1, 5), () => { });
        var context = (ITextLayoutContext)session.Context;
        using var mixed = (GtkTextLayout)context.CreateTextLayout(new TextLayoutRequest(
            "123 English\n123 مرحبا", new FontDescriptor(fontSize: 16), new Size(220, 60),
            TextLayoutWrapping.Wrap, direction: TextLayoutDirection.Auto, lineHeight: 22));
        using var adlam = (GtkTextLayout)context.CreateTextLayout(new TextLayoutRequest(
            char.ConvertFromUtf32(0x1e900) + " adlam", new FontDescriptor(fontSize: 16),
            new Size(220, 30), direction: TextLayoutDirection.Auto));
        using var start = (GtkTextLayout)context.CreateTextLayout(new TextLayoutRequest(
            "مرحبا", new FontDescriptor(fontSize: 16), new Size(220, 30), TextLayoutWrapping.Wrap,
            TextLayoutAlignment.Start, direction: TextLayoutDirection.RightToLeft));
        using var end = (GtkTextLayout)context.CreateTextLayout(new TextLayoutRequest(
            "مرحبا", new FontDescriptor(fontSize: 16), new Size(220, 30), TextLayoutWrapping.Wrap,
            TextLayoutAlignment.End, direction: TextLayoutDirection.RightToLeft));
        using var trimmed = (GtkTextLayout)context.CreateTextLayout(new TextLayoutRequest(
            "مرحبا بالعالم الطويل جدا", new FontDescriptor(fontSize: 16), new Size(72, 24),
            TextLayoutWrapping.NoWrap, TextLayoutAlignment.Start, TextLayoutTrimming.CharacterEllipsis,
            TextLayoutDirection.RightToLeft, maxLines: 1, lineHeight: 22));

        CollectionAssert.AreEqual(new[] { false, true }, mixed.ResolvedRightToLeft.ToArray());
        Assert.IsTrue(adlam.ResolvedRightToLeft.Single());
        Assert.IsTrue(start.Metrics.Lines.Single().Left > end.Metrics.Lines.Single().Left);
        Assert.IsTrue(trimmed.ResolvedRightToLeft.Single());
        Assert.IsTrue(trimmed.Metrics.Lines.Single().IsTrimmed);
    }

    [TestMethod]
    public void TextLayoutRejectsForeignStaleAndDisposedResources()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 240, 80);
        using var native = new Cairo.Context(target);
        var owner = new object();
        var info = new RenderSurfaceInfo(new Size(240, 80), 240, 80, 1, 1, 7);
        TextLayout layout;
        using (var first = new GtkDrawingSession(native, info, owner, () => { }))
            layout = ((ITextLayoutContext)first.Context).CreateTextLayout(
                new TextLayoutRequest("Reusable layout", constraint: new Size(160, 30)));

        using (var second = new GtkDrawingSession(native, info, owner, () => { }))
            ((ITextLayoutContext)second.Context).DrawTextLayout(layout, Point.Zero, Colors.White);
        using (var foreign = new GtkDrawingSession(native, info, new object(), () => { }))
            Assert.ThrowsExactly<ArgumentException>(() =>
                ((ITextLayoutContext)foreign.Context).DrawTextLayout(layout, Point.Zero, Colors.White));
        using (var stale = new GtkDrawingSession(native,
            new RenderSurfaceInfo(info.LogicalSize, info.PixelWidth, info.PixelHeight,
                info.ScaleX, info.ScaleY, info.Generation + 1), owner, () => { }))
            Assert.ThrowsExactly<InvalidOperationException>(() =>
                ((ITextLayoutContext)stale.Context).DrawTextLayout(layout, Point.Zero, Colors.White));

        layout.Dispose();
        using var final = new GtkDrawingSession(native, info, owner, () => { });
        Assert.ThrowsExactly<ObjectDisposedException>(() =>
            ((ITextLayoutContext)final.Context).DrawTextLayout(layout, Point.Zero, Colors.White));
        Assert.ThrowsExactly<ArgumentNullException>(() =>
            ((ITextLayoutContext)final.Context).CreateTextLayout(null!));
    }

    [TestMethod]
    public void GradientBrushesUseLocalBoundsAndDoNotLeakSourcePattern()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var native = new Cairo.Context(target);
        native.Scale(2, 3);
        // Both gradient rectangles must be inside the session's logical clip.
        using var session = new GtkDrawingSession(native,
            new RenderSurfaceInfo(new Size(40, 80d / 3), 80, 80, 2, 3, 1), () => { });
        Assert.IsInstanceOfType<IBrushDrawingContext>(session.Context);
        var brushes = (IBrushDrawingContext)session.Context;
        brushes.FillRectangle(new Rect(2, 2, 10, 4), new LinearGradientBrush(
            new Point(0, 0.5), new Point(1, 0.5),
            new GradientStop(0, Colors.Red),
            new GradientStop(1, Colors.Blue)));
        session.Context.FillRectangle(new Rect(2, 8, 2, 2), Colors.White);
        Assert.IsTrue(((Pixel(target, 5, 10) >> 16) & 255) > (Pixel(target, 5, 10) & 255));
        Assert.IsTrue((Pixel(target, 21, 10) & 255) > ((Pixel(target, 21, 10) >> 16) & 255));
        Assert.AreEqual(unchecked((int)0xffffffff), Pixel(target, 5, 25));
        brushes.FillRectangle(new Rect(20, 2, 10, 4), new RadialGradientBrush(Colors.Red, Colors.Blue));
        session.Context.FillRectangle(new Rect(20, 8, 2, 2), Colors.White);
        target.Flush();
        Assert.IsTrue(((Pixel(target, 50, 12) >> 16) & 255) > (Pixel(target, 50, 12) & 255));
        Assert.IsTrue((Pixel(target, 59, 12) & 255) > ((Pixel(target, 59, 12) >> 16) & 255));
        Assert.AreEqual(unchecked((int)0xffffffff), Pixel(target, 41, 25));
        brushes.FillRectangle(new Rect(0, 0, 2, 2),
            new RadialGradientBrush(new Point(0.5, 0.5), 0.5, 0.5, new Point(0.2, 0.5),
                new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue)));
        Assert.AreEqual(255, (Pixel(target, 1, 2) >> 24) & 255, "Focal gradients are supported by the current Cairo backend.");
        session.Context.FillRectangle(new Rect(0, 4, 1, 1), Colors.White);
        Assert.AreEqual(unchecked((int)0xffffffff), Pixel(target, 1, 13));
    }

    [TestMethod]
    public void RejectsInvalidGeometryBeforePoisoningCairo()
    {
        using var image = new Cairo.ImageSurface(Cairo.Format.Argb32, 80, 80);
        using var cr = new Cairo.Context(image);
        using var session = new GtkDrawingSession(cr, Info(), () => { });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => session.FillEllipse(new Rect(0, 0, -1, 2), Colors.Red));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => session.DrawLine(new Point(double.NaN, 0), new Point(1, 1), Colors.Red));
        session.FillEllipse(Rect.Zero, Colors.Red);
        Assert.AreEqual(Cairo.Status.Success, cr.Status);
    }
}
