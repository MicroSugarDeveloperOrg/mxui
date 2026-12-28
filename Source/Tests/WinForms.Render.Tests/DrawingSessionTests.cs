using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;
using System.Drawing;
using System.Drawing.Drawing2D;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Colors = MicroSugar.Mxui.Media.Colors;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingSessionTests
{
    [TestMethod]
    public void MagnifierReplaysHighDpiRichTextAndSurvivesLayoutRelease()
    {
        using var target = new Bitmap(600, 240); using var graphics = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(300, 120), 600, 240, 2, 2, 1), () => { });
        DrawingContextAssertions.AssertTextMagnifierReplay((IMultilineTextGeometryContext)session.Context);
        DrawingContextAssertions.AssertTextBoxMagnifierReplay((IMultilineTextGeometryContext)session.Context);
    }
    [TestMethod]
    public void SelectableRichAndTrimmedTextDoesNotFaultNativePainting()
    {
        using var target = new Bitmap(600, 240); using var graphics = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(300, 120), 600, 240, 2, 2, 1), () => { });
        using var block = new MicroSugar.Mxui.DrawControls.DrawingTextBlock
        {
            IsSelectable = true, Width = 280, Height = 100, Foreground = MicroSugar.Mxui.Media.Brushes.Black,
            SelectionBrush = MicroSugar.Mxui.Media.Brushes.Blue, Wrapping = TextLayoutWrapping.Wrap,
            RichText = new RichTextDocument(new[] { new RichTextRun("中文 e\u0301 😀\n"), new RichTextRun("שלום abc مرحبا") })
        };
        block.Arrange(new Rect(0, 0, 280, 100)); block.OnGotFocus(EventArgs.Empty); block.SelectAll(); block.Draw(session.Context);
        block.MaxLines = 1; block.Trimming = TextLayoutTrimming.CharacterEllipsis; block.Width = 80;
        block.Arrange(new Rect(0, 0, 80, 100)); block.Draw(session.Context);
        Assert.AreEqual(block.RichText.Text, block.SelectedText);
    }
    [TestMethod]
    public void RichEllipsisDrawsAtHighDpiAndRejectsEditingGeometryWithoutBreakingNextDraw()
    {
        using var target = new Bitmap(320, 200);
        using var graphics = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(160, 100), 320, 200, 2, 2, 1), () => { });
        var context = (IMultilineTextGeometryContext)session.Context;
        var document = new RichTextDocument(new[] {
            new RichTextRun("שלום ", new(new FontDescriptor("Arial", 24), Colors.Blue)),
            new RichTextRun("\u2066abc 123\u2069 עוד מילים e\u0301😀", new(new FontDescriptor("Arial", 18), Colors.Red)),
            new RichTextRun("\r\nnext paragraph") });
        foreach (var trimming in new[] { TextLayoutTrimming.CharacterEllipsis, TextLayoutTrimming.WordEllipsis })
        {
            using var layout = context.CreateTextLayout(new(document.Text, new FontDescriptor("Arial", 18),
                new Size(100, 40), trimming: trimming, maxLines: 1, richText: document));
            Assert.AreEqual(1, layout.Metrics.LineCount);
            Assert.IsTrue(layout.Metrics.HasOverflow && layout.Metrics.Lines[0].IsTrimmed);
            Assert.IsTrue(layout.Metrics.Lines[0].Width <= 100);
            context.DrawTextLayout(layout, new Point(5, 5), Colors.Black);
            Assert.ThrowsExactly<NotSupportedException>(() => context.GetCaretBounds(layout, 0));
            Assert.ThrowsExactly<NotSupportedException>(() => context.HitTestText(layout, new Point(10, 10)));
            Assert.ThrowsExactly<NotSupportedException>(() => context.GetTextRangeBounds(layout, 0, 0));
        }
        Assert.IsTrue(Enumerable.Range(10, 80).Any(y => Enumerable.Range(10, 200).Any(x => target.GetPixel(x, y).A > 0)));
        Assert.AreEqual(0, target.GetPixel(215, 35).A, "Layout clipping must use logical coordinates exactly once at high DPI.");
        context.FillRectangle(new Rect(120, 60, 10, 10), Colors.Blue);
        Assert.AreEqual(System.Drawing.Color.Blue.ToArgb(), target.GetPixel(250, 130).ToArgb(), "Text clipping must be restored for subsequent drawing.");
    }

    [TestMethod]
    public void FocalRadialPreservesExplicitBrushBoundsHolesDpiAndState()
    {
        using var target = new Bitmap(40, 24);
        using var graphics = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(20, 8), 40, 24, 2, 3, 1), () => { });
        var path = new DrawingPathBuilder().AddRectangle(new Rect(2, 2, 12, 4)).AddRectangle(new Rect(6, 3, 4, 2)).Build();
        var gradient = new MicroSugar.Mxui.Media.RadialGradientBrush(new Point(.5, .5), .5, .5, new Point(.25, .5),
            new MicroSugar.Mxui.Media.GradientStop(0, MicroSugar.Mxui.Media.Color.FromArgb(128, 255, 0, 0)),
            new MicroSugar.Mxui.Media.GradientStop(1, Colors.Blue));
        ((IBrushDrawingContext)session.Context).FillPath(path, new Rect(0, 0, 16, 8), gradient, DrawingFillRule.EvenOdd);
        var focal = target.GetPixel(8, 12);
        Assert.IsTrue(focal.R > focal.B, $"Focal pixel: {focal}; neighbors: {target.GetPixel(7, 11)}, {target.GetPixel(9, 13)}");
        Assert.IsTrue(focal.A is >= 125 and <= 145);
        Assert.AreEqual(0, target.GetPixel(16, 12).A, "The EvenOdd hole must remain transparent.");
        session.Context.FillRectangle(new Rect(16, 6, 3, 2), Colors.White);
        Assert.AreEqual(System.Drawing.Color.White.ToArgb(), target.GetPixel(34, 20).ToArgb(), "Temporary gradient clipping must be restored.");
    }
    [TestMethod]
    public void RichNativeRunsKeepFontMetricsColorGeometryAndDisposal()
    {
        using var target = new Bitmap(400, 200);
        using var graphics = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(400, 200), 400, 200, 1, 1), () => { });
        var text = (IMultilineTextGeometryContext)session.Context;
        var document = new RichTextDocument(new[] {
            new RichTextRun("Hello ", new(new FontDescriptor("Arial", 18), Colors.Red)),
            new RichTextRun("World", new(new FontDescriptor("Arial", 30), Colors.Blue)),
            new RichTextRun("\nשלום 123") });
        using var layout = text.CreateTextLayout(new(document.Text, new FontDescriptor("Arial", 18),
            constraint: new Size(380, double.PositiveInfinity), richText: document));
        Assert.IsInstanceOfType<AdvancedTextLayout>(layout);
        Assert.AreEqual(2, layout.Metrics.LineCount);
        Assert.IsTrue(layout.Metrics.Lines[0].Height > layout.Metrics.Lines[1].Height);
        text.DrawTextLayout(layout, Point.Zero, Colors.Black);
        Assert.IsTrue(text.GetTextRangeBounds(layout, 6, 5).Sum(rect => rect.Width) > 30);
        Assert.IsTrue(text.GetCaretBounds(layout, new TextCaretPosition(12)).X > 100);
        layout.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => text.GetCaretBounds(layout, 0));
    }
    [TestMethod]
    public void ExtendedDashCapsAreFilledOnceWithoutAlphaDoubling()
    {
        using var target = new Bitmap(100, 100);
        using var graphics = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(100, 100), 100, 100, 1, 1), () => { });
        var path = new DrawingPathBuilder().MoveTo(20, 40).LineTo(50, 40).LineTo(50, 70).Build();
        ((IStyledStrokeDrawingContext)session.Context).StrokePath(path, MicroSugar.Mxui.Media.Color.FromArgb(128, 255, 0, 0), new DrawingStrokeStyle(10, DrawingLineCap.Round,
            DrawingLineJoin.Miter, new[] { 80d, 20d }, miterLimit: 4));
        Assert.IsTrue(target.GetPixel(17, 40).A > 100);
        Assert.IsTrue(target.GetPixel(51, 40).A is >= 120 and <= 135, "Overlapping join primitives must remain one translucent fill.");
    }
    [TestMethod]
    public void BoundedEffectUsesTranslatedSmallLayerAndPreservesPixelPosition()
    {
        using var target = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(target);
        var cache = new DrawingRasterEffectCache();
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(80, 80), 80, 80, 1, 1), new object(), () => { }, cache);
        using (session.Save())
        {
            session.ConcatTransform(DrawingTransform.Translation(10, 6));
            using (((IBoundedRasterEffectLayerDrawingContext)session).PushBlur(0, 10_000,
                       new Rect(0, 0, 5, 5)))
                session.Context.FillRectangle(new Rect(0, 0, 5, 5), Colors.Red);
        }
        Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), target.GetPixel(12, 8).ToArgb());
        Assert.AreEqual(0, target.GetPixel(2, 2).A);
        Assert.IsLessThan(6400L, cache.Statistics.CapturedPixels);
        Assert.AreEqual(1L, cache.Statistics.Captures);
    }
    [TestMethod]
    public void NestedBoundedEffectsMatchFullSurfacePixels()
    {
        using var full = new Bitmap(80, 80);
        using var bounded = new Bitmap(80, 80);
        foreach (var entry in new[] { (Target: full, Bounded: false), (Target: bounded, Bounded: true) })
        {
            using var graphics = Graphics.FromImage(entry.Target);
            using var session = new WinFormsDrawingSession(graphics,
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
            Assert.AreEqual(full.GetPixel(x, y).ToArgb(), bounded.GetPixel(x, y).ToArgb(), $"Pixel {x},{y}");
    }

    [TestMethod]
    public void LogicalBlurRemainsAvailableAtTwoHundredPercentDpi()
    {
        using var target = new Bitmap(200, 200);
        using var graphics = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(100, 100), 200, 200, 2, 2), () => { });
        var raster = (IBoundedRasterEffectLayerDrawingContext)session;
        using (raster.PushBlur(40, 64L * 1024 * 1024, new Rect(20, 20, 40, 40)))
            session.Context.FillRectangle(new Rect(20, 20, 40, 40), Colors.Red);
        Assert.IsGreaterThan((byte)0, target.GetPixel(80, 80).A);
        Assert.IsGreaterThan((byte)0, target.GetPixel(25, 80).A);
    }
    private sealed class ExternalPath : IDrawingPath
    {
        public IReadOnlyList<DrawingPathCommand> Commands { get; } = new[]
        {
            new DrawingPathCommand(DrawingPathCommandKind.MoveTo, new Point(2, 2)),
            new DrawingPathCommand(DrawingPathCommandKind.LineTo, new Point(18, 2)),
            new DrawingPathCommand(DrawingPathCommandKind.LineTo, new Point(18, 18)),
            new DrawingPathCommand(DrawingPathCommandKind.LineTo, new Point(2, 18)),
            new DrawingPathCommand(DrawingPathCommandKind.Close)
        };
    }

    [TestMethod]
    public void CoreOnlyPathContractCanBeFilledAndStroked()
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, new RenderSurfaceInfo(new Size(80, 80), 80, 80, 1, 1, 1), () => { });
        var context = session.Context;
        context.FillPath(new ExternalPath(), Colors.Red);
        context.StrokePath(new ExternalPath(), Colors.Blue, 2);
        Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), target.GetPixel(10, 10).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Blue.ToArgb(), target.GetPixel(2, 10).ToArgb());
        session.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => context.FillPath(new ExternalPath(), Colors.Red));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ComplexDashCurveAndClosedSeam(bool curve)
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawComplexDashScene(session.Context, curve);
        session.Dispose();
        DrawingContextAssertions.VerifyComplexDashPixels((x, y) => target.GetPixel(x, y).ToArgb(), curve);
    }
    [TestMethod]
    [DataRow(0d, 2d)]
    [DataRow(2d, 2d)]
    [DataRow(-2d, 2d)]
    [DataRow(2d, 4d)]
    public void DashLengthsPhaseAndReset(double offset, double width)
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawDashScene(session.Context, offset, width);
        session.Dispose();
        DrawingContextAssertions.VerifyDashPixels((x, y) => target.GetPixel(x, y).ToArgb(), offset);
    }
    [TestMethod]
    [DataRow(DrawingLineJoin.Round)]
    [DataRow(DrawingLineJoin.Bevel)]
    public void StyledStrokeJoinPixels(DrawingLineJoin join)
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, Info(), () => { });
        session.Context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Black);
        var path = new DrawingPathBuilder().MoveTo(2, 10).LineTo(10, 10).LineTo(10, 2).Build();
        ((IStyledStrokeDrawingContext)session).StrokePath(path, Colors.Red, new DrawingStrokeStyle(8, join: join));
        session.Dispose();
        // The small corner wedge is antialiased differently by GDI+ and Cairo.
        // Assert coverage separation, not identical edge samples across rasterizers.
        var red = (target.GetPixel(24, 37).ToArgb() >> 16) & 255;
        Assert.IsTrue(join == DrawingLineJoin.Round ? red >= 220 : red <= 32, $"Unexpected corner coverage: {red}");
    }
    [TestMethod]
    [DataRow(DrawingLineCap.Flat)]
    [DataRow(DrawingLineCap.Round)]
    [DataRow(DrawingLineCap.Square)]
    public void StyledStrokeCapsDoNotLeak(DrawingLineCap cap)
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawStrokeStyleScene(session.Context, cap);
        session.Dispose();
        DrawingContextAssertions.VerifyStrokeStylePixels((x, y) => target.GetPixel(x, y).ToArgb(), cap);
        Assert.ThrowsExactly<ObjectDisposedException>(() => ((IStyledStrokeDrawingContext)session).StrokePath(
            new DrawingPathBuilder().Build(), Colors.Red, new DrawingStrokeStyle()));
    }
    [TestMethod]
    [DataRow(DrawingFillRule.NonZero)]
    [DataRow(DrawingFillRule.EvenOdd)]
    public void PathClipIntersectsAndRestores(DrawingFillRule rule)
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawPathClipScene(session.Context, rule);
        session.Dispose();
        DrawingContextAssertions.VerifyPathClipPixels((x, y) => target.GetPixel(x, y).ToArgb(), rule);
    }
    [TestMethod]
    [DataRow(DrawingFillRule.NonZero)]
    [DataRow(DrawingFillRule.EvenOdd)]
    public void PathFillStrokeAndCurvePixels(DrawingFillRule rule)
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawPathScene(session.Context, rule);
        session.Dispose();
        DrawingContextAssertions.VerifyPathPixels((x, y) => target.GetPixel(x, y).ToArgb(), rule);
    }
    [TestMethod]
    public void BooleanPathResultsRenderPixels()
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawBooleanPathScene(session.Context);
        session.Dispose();
        DrawingContextAssertions.VerifyBooleanPathPixels((x, y) => target.GetPixel(x, y).ToArgb());
    }
    [TestMethod]
    public void StrokeOutlinePathResultsRenderPixels()
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawStrokeOutlinePathScene(session.Context);
        session.Dispose();
        DrawingContextAssertions.VerifyStrokeOutlinePathPixels(
            (x, y) => target.GetPixel(x, y).ToArgb());
    }
    [TestMethod]
    public void ConveniencePathResultsRenderPixels()
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawConveniencePathScene(session.Context);
        session.Dispose();
        DrawingContextAssertions.VerifyConveniencePathPixels(
            (x, y) => target.GetPixel(x, y).ToArgb());
    }
    [TestMethod]
    public void TransformClipAndRestorePixels()
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.DrawStateScene(session.Context);
        session.Dispose();
        DrawingContextAssertions.VerifyStatePixels((x, y) => target.GetPixel(x, y).ToArgb());
    }
    [TestMethod]
    public void StateScopesEnforceLifetimeAndLifo()
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.VerifyScopes(session);
    }
    [TestMethod]
    public void SharedGeometryContract()
    {
        using var target = new Bitmap(80, 80);
        using var native = Graphics.FromImage(target);
        using var session = new WinFormsDrawingSession(native, Info(), () => { });
        DrawingContextAssertions.VerifyGeometry(session.Context);
    }

    private static RenderSurfaceInfo Info() => new(new Size(20, 20), 40, 60, 2, 3, 1);

    [TestMethod]
    public void UnrepresentableScaleIsRejectedWithoutChangingGraphics()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.TranslateTransform(3, 4);
        using var before = graphics.Transform;
        var huge = new RenderSurfaceInfo(new Size(20, 20), 40, 60, double.MaxValue, 1);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WinFormsDrawingSession(graphics, huge, () => { }));
        var tiny = new RenderSurfaceInfo(new Size(20, 20), 40, 60, double.Epsilon, 1);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WinFormsDrawingSession(graphics, tiny, () => { }));
        using var after = graphics.Transform;
        CollectionAssert.AreEqual(before.Elements, after.Elements);
    }

    [TestMethod]
    public void LogicalCoordinatesUseBothScaleAxesAndPreserveDirtyClip()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        graphics.SetClip(new Rectangle(0, 0, 30, 50));
        using (var session = new WinFormsDrawingSession(graphics, Info(), () => { }))
            session.Context.FillRectangle(new Rect(5, 5, 15, 15), Colors.Red);
        Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel(12, 18).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(5, 18).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(12, 8).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(35, 18).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(12, 55).ToArgb());
    }

    [TestMethod]
    public void EllipseAndLineDrawIntoNativeTarget()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using (var session = new WinFormsDrawingSession(graphics, Info(), () => { }))
        {
            session.FillEllipse(new Rect(2, 2, 8, 8), Colors.Red);
            session.DrawLine(new Point(12, 2), new Point(12, 16), Colors.White, 2);
        }
        Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel(12, 18).ToArgb());
        Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(24, 24).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(35, 24).ToArgb());
    }

    [TestMethod]
    public void ImageDrawingUsesPixelSourceLogicalDestinationAndSessionLifetime()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        var image = DrawingImage.FromRgba32(2, 1, new byte[]
        {
            255, 0, 0, 255,
            0, 255, 0, 255,
        });
        var session = new WinFormsDrawingSession(graphics, Info(), () => { });
        var context = session.Context;
        Assert.IsInstanceOfType<IImageDrawingContext>(context);
        var images = (IImageDrawingContext)context;
        Assert.IsInstanceOfType<IImageSamplingDrawingContext>(context);
        var sampledImages = (IImageSamplingDrawingContext)context;
        images.DrawImage(image, new Rect(1, 0, 1, 1), new Rect(2, 2, 4, 4));
        sampledImages.DrawImage(image, new Rect(0, 0, 2, 1), new Rect(8, 2, 8, 4), ImageSampling.Nearest);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => images.DrawImage(image, new Rect(0, 0, 3, 1), new Rect(0, 0, 1, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sampledImages.DrawImage(image, Rect.Zero, Rect.Zero, (ImageSampling)99));
        session.Dispose();
        Assert.AreEqual(System.Drawing.Color.Lime.ToArgb(), bitmap.GetPixel(8, 12).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel(18, 12).ToArgb());
        Assert.AreEqual(System.Drawing.Color.Lime.ToArgb(), bitmap.GetPixel(26, 12).ToArgb());
        Assert.ThrowsExactly<ObjectDisposedException>(() => images.DrawImage(image, Rect.Zero, Rect.Zero));
    }

    [TestMethod]
    public void DirectImageValidatesBeforeCachingAndRestoresSamplingState()
    {
        using var bitmap = new Bitmap(32, 24);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(
            graphics,
            new RenderSurfaceInfo(new Size(32, 24), 32, 24, 1, 1, 1),
            () => { });
        var images = (IImageDrawingContext)session.Context;
        var sampledImages = (IImageSamplingDrawingContext)session.Context;
        var image = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 0, 0, 255 });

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
        var nativeSourceError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.DrawImage(image, new Rect(0, 0, double.Epsilon, 1), new Rect(0, 0, 1, 1)));
        Assert.AreEqual("source", nativeSourceError.ParamName);
        var nativeDestinationError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.DrawImage(image, new Rect(0, 0, 1, 1), new Rect(0, 0, double.Epsilon, 1)));
        Assert.AreEqual("destination", nativeDestinationError.ParamName);
        Assert.AreEqual(0, session.CachedImageCount);

        images.DrawImage(image, Rect.Zero, new Rect(0, 0, 1, 1));
        images.DrawImage(image, new Rect(0, 0, 1, 1), Rect.Zero);
        Assert.AreEqual(0, session.CachedImageCount);

        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        sampledImages.DrawImage(
            image,
            new Rect(0, 0, 1, 1),
            new Rect(2, 2, 4, 4),
            ImageSampling.Nearest);
        Assert.AreEqual(1, session.CachedImageCount);
        Assert.AreEqual(InterpolationMode.HighQualityBicubic, graphics.InterpolationMode);
        Assert.AreEqual(PixelOffsetMode.HighQuality, graphics.PixelOffsetMode);

        session.Context.FillRectangle(new Rect(2, 18, 4, 3), Colors.White);
        Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(3, 19).ToArgb());
    }

    [TestMethod]
    public void RepeatedImageDrawingReusesAndReleasesSessionCache()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        var first = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 0, 0, 255 });
        var second = DrawingImage.FromRgba32(1, 1, new byte[] { 0, 0, 255, 255 });
        var session = new WinFormsDrawingSession(graphics, Info(), () => { });
        var direct = (IImageDrawingContext)session.Context;
        var brushes = (IImageBrushDrawingContext)session.Context;
        var brush = new DrawingImageBrush(first, MicroSugar.Mxui.Media.ImageStretch.Fill);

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
    public void ImagePixelsPreserveSourceCropFractionalScaleAndTransparentEdges()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics, Info(), () => { });
        DrawingContextAssertions.DrawImagePixelScene(session.Context);
        session.Dispose();
        DrawingContextAssertions.VerifyImagePixelScene((x, y) => bitmap.GetPixel(x, y).ToArgb());
    }

    [TestMethod]
    public void ImageBrushTilesRemainSeamlessUnderTransformAndPathClip()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics, Info(), () => { });
        DrawingContextAssertions.DrawImageBrushTransformClipScene(session.Context);
        session.Dispose();
        DrawingContextAssertions.VerifyImageBrushTransformClipPixels((x, y) => bitmap.GetPixel(x, y).ToArgb());
    }

    [TestMethod]
    public void ImageBrushMirrorsTilesAndDoesNotLeakClip()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics, Info(), () => { });
        Assert.IsInstanceOfType<IImageBrushDrawingContext>(session.Context);
        var images = (IImageBrushDrawingContext)session.Context;
        var brush = new DrawingImageBrush(
            DrawingImage.FromRgba32(2, 1, new byte[]
            {
                255, 0, 0, 255,
                0, 0, 255, 255
            }),
            MicroSugar.Mxui.Media.ImageStretch.None,
            DrawingImageTileMode.Mirror,
            DrawingImageTileMode.Repeat,
            ImageSampling.Nearest);

        images.FillRectangle(new Rect(1, 1, 6, 2), brush);
        session.Context.FillRectangle(new Rect(1, 4, 2, 1), Colors.White);

        // Sample inside each source texel. The old x=4/6/12 positions lay exactly on
        // nearest-neighbor boundaries and changed ownership with the corrected half-pixel origin.
        Assert.IsTrue(bitmap.GetPixel(3, 5).B > bitmap.GetPixel(3, 5).R,
            "Negative odd tile must be mirrored horizontally.");
        Assert.IsTrue(bitmap.GetPixel(7, 5).R > bitmap.GetPixel(7, 5).B,
            "Centered tile must retain source orientation.");
        Assert.IsTrue(bitmap.GetPixel(11, 5).B > bitmap.GetPixel(11, 5).R,
            "Positive odd tile must be mirrored horizontally.");
        Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(3, 13).ToArgb());
    }

    [TestMethod]
    public void ImageBrushValidatesPublicArgumentsAndPreservesStateAfterFailure()
    {
        using var bitmap = new Bitmap(32, 24);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(32, 24), 32, 24, 1, 1, 1), () => { });
        var images = (IImageBrushDrawingContext)session.Context;
        var image = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 0, 0, 255 });
        var brush = new DrawingImageBrush(image, MicroSugar.Mxui.Media.ImageStretch.Fill);
        var emptyPath = new DrawingPathBuilder().Build();
        var path = new DrawingPathBuilder().AddRectangle(new Rect(1, 1, 8, 8)).Build();

        images.FillRectangle(Rect.Zero, brush);
        images.FillPath(emptyPath, Rect.Zero, brush);
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());

        var boundsError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.FillRectangle(new Rect(double.NaN, 0, 0, 0), brush));
        Assert.AreEqual("bounds", boundsError.ParamName);
        var brushBoundsError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.FillPath(path, new Rect(0, 0, double.PositiveInfinity, 1), brush));
        Assert.AreEqual("brushBounds", brushBoundsError.ParamName);
        var pathError = Assert.ThrowsExactly<ArgumentNullException>(() =>
            images.FillPath(null!, Rect.Zero, brush));
        Assert.AreEqual("path", pathError.ParamName);
        var fillRuleError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.FillPath(path, new Rect(0, 0, 10, 10), brush, (DrawingFillRule)99));
        Assert.AreEqual("fillRule", fillRuleError.ParamName);
        var brushError = Assert.ThrowsExactly<ArgumentNullException>(() =>
            images.FillRectangle(Rect.Zero, null!));
        Assert.AreEqual("brush", brushError.ParamName);

        session.Context.FillRectangle(new Rect(2, 18, 4, 3), Colors.White);
        Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(3, 19).ToArgb(),
            "Image-brush validation failures must not alter drawing state or consume the session.");
    }

    [TestMethod]
    public void ImageBrushProjectionFailurePrecedesNativeStateAndCache()
    {
        using var bitmap = new Bitmap(32, 24);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(32, 24), 32, 24, 1, 1, 1), () => { });
        var images = (IImageBrushDrawingContext)session.Context;
        var image = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 0, 0, 255 });
        var brush = new DrawingImageBrush(
            image,
            MicroSugar.Mxui.Media.ImageStretch.None,
            DrawingImageTileMode.Repeat,
            DrawingImageTileMode.Repeat);
        var tinySourceBrush = new DrawingImageBrush(
            image,
            new Rect(0, 0, double.Epsilon, 1),
            MicroSugar.Mxui.Media.ImageStretch.None);
        var overflowingTileBrush = new DrawingImageBrush(
            image,
            new Rect(0, 0, 1e-40, 1),
            MicroSugar.Mxui.Media.ImageStretch.UniformToFill);
        var path = new DrawingPathBuilder().AddRectangle(new Rect(0, 0, 1, 1)).Build();
        graphics.SmoothingMode = SmoothingMode.HighQuality;
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var smoothingBefore = graphics.SmoothingMode;
        var interpolationBefore = graphics.InterpolationMode;
        var pixelOffsetBefore = graphics.PixelOffsetMode;

        var brushError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.FillRectangle(new Rect(0, 0, 1, 1), tinySourceBrush));
        Assert.AreEqual("brush", brushError.ParamName);
        var boundsError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.FillRectangle(new Rect(0, 0, 1, 1), overflowingTileBrush));
        Assert.AreEqual("bounds", boundsError.ParamName);
        var brushBoundsError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            images.FillPath(path, new Rect(0, 0, 1, 1), overflowingTileBrush));
        Assert.AreEqual("brushBounds", brushBoundsError.ParamName);
        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
            images.FillRectangle(new Rect(0, 0, 300, 300), brush));
        StringAssert.Contains(error.Message, "65536");
        Assert.AreEqual(0, session.CachedImageCount);
        Assert.AreEqual(smoothingBefore, graphics.SmoothingMode);
        Assert.AreEqual(interpolationBefore, graphics.InterpolationMode);
        Assert.AreEqual(pixelOffsetBefore, graphics.PixelOffsetMode);

        session.Context.FillRectangle(new Rect(2, 18, 4, 3), Colors.White);
        Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(3, 19).ToArgb(),
            "Projection failure must leave the session usable without a leaked clip or transform.");
    }

    [TestMethod]
    public void TextDrawingUsesOptionalCapabilityAndLogicalTopLeftOrigin()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics, Info(), () => { });
        Assert.IsInstanceOfType<ITextDrawingContext>(session.Context);
        var text = (ITextDrawingContext)session.Context;
        text.DrawText("I", new Point(2, 2), Colors.White, new FontDescriptor(fontSize: 12));
        text.DrawText(string.Empty, new Point(0, 0), Colors.White);
        Assert.ThrowsExactly<ArgumentNullException>(() => text.DrawText(null!, Point.Zero, Colors.White));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.DrawText("x", new Point(double.NaN, 0), Colors.White));
        // Text rasterization differs by installed fonts. Assert that a scaled, local ink region exists.
        var hasInk = false;
        for (var y = 4; y < 34 && !hasInk; y++)
            for (var x = 4; x < 34; x++)
                if (bitmap.GetPixel(x, y).ToArgb() != System.Drawing.Color.Black.ToArgb()) { hasInk = true; break; }
        Assert.IsTrue(hasInk);
    }

    [TestMethod]
    public void TextLayoutWrapsTrimsAlignsAndDrawsInsideLogicalBox()
    {
        using var bitmap = new Bitmap(320, 240);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(160, 80), 320, 240, 2, 3, 1), () => { });
        Assert.IsInstanceOfType<ITextLayoutContext>(session.Context);
        var context = (ITextLayoutContext)session.Context;
        using var layout = context.CreateTextLayout(new TextLayoutRequest(
            "WinForms measures Unicode 字形 and wraps enough words to require an ellipsis.",
            new FontDescriptor(fontSize: 14), new Size(120, 40), TextLayoutWrapping.Wrap,
            TextLayoutAlignment.Center, TextLayoutTrimming.CharacterEllipsis,
            maxLines: 2, lineHeight: 20));

        Assert.AreEqual(120d, layout.Metrics.Size.Width, 0.01);
        Assert.AreEqual(40d, layout.Metrics.Size.Height, 0.01);
        Assert.AreEqual(2, layout.Metrics.LineCount);
        Assert.IsTrue(layout.Metrics.HasOverflow);
        Assert.IsTrue(layout.Metrics.Lines[^1].IsTrimmed);
        Assert.IsTrue(layout.Metrics.Lines.All(line => line.Left >= 0 && line.Width <= 120.01));
        Assert.AreEqual(20d, layout.Metrics.Lines[1].Top, 0.01);
        Assert.IsTrue(layout.Metrics.Lines[0].Baseline > 0 && layout.Metrics.Lines[0].Baseline <= 20);

        context.DrawTextLayout(layout, new Point(4, 4), Colors.White);
        var hasInk = false;
        for (var y = 12; y < 132 && !hasInk; y++)
            for (var x = 8; x < 250; x++)
                if (bitmap.GetPixel(x, y).ToArgb() != System.Drawing.Color.Black.ToArgb())
                { hasInk = true; break; }
        Assert.IsTrue(hasInk);
    }

    [TestMethod]
    public void TextLayoutResolvesRtlStartAndExplicitParagraphRanges()
    {
        using var bitmap = new Bitmap(400, 200);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(400, 200), 400, 200, 1, 1), () => { });
        var context = (ITextLayoutContext)session.Context;
        const string value = "مرحبا Mxui\nمحاذاة البداية";
        using var layout = context.CreateTextLayout(new TextLayoutRequest(value,
            new FontDescriptor(fontSize: 16), new Size(240, 60),
            alignment: TextLayoutAlignment.Start, direction: TextLayoutDirection.RightToLeft,
            lineHeight: 24));

        Assert.AreEqual(2, layout.Metrics.LineCount);
        Assert.IsTrue(layout.Metrics.Lines.All(line => line.Left > 0));
        Assert.AreEqual(0, layout.Metrics.Lines[0].TextStart);
        Assert.AreEqual(value.IndexOf('\n') + 1, layout.Metrics.Lines[1].TextStart);
        Assert.IsTrue(layout.Metrics.Lines.All(line =>
            Math.Abs(line.Left + line.Width - layout.Metrics.Size.Width) < 0.02));
    }

    [TestMethod]
    public void TextLayoutResolvesAutoDirectionPerParagraphAndUsesFirstStrongCharacter()
    {
        using var bitmap = new Bitmap(480, 240);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(480, 240), 480, 240, 1, 1), () => { });
        var context = (ITextLayoutContext)session.Context;
        const string value = "English paragraph\nمرحبا بالعالم\nabc مرحبا";
        using var layout = (GdiTextLayout)context.CreateTextLayout(new TextLayoutRequest(value,
            new FontDescriptor(fontSize: 16), new Size(260, 72),
            alignment: TextLayoutAlignment.Start, lineHeight: 22));

        CollectionAssert.AreEqual(new[] { false, true, false },
            layout.ResolvedRightToLeft.ToArray());
        Assert.AreEqual(0d, layout.Metrics.Lines[0].Left, 0.02);
        Assert.IsTrue(layout.Metrics.Lines[1].Left > 0);
        Assert.AreEqual(0d, layout.Metrics.Lines[2].Left, 0.02);

        using var adlam = (GdiTextLayout)context.CreateTextLayout(new TextLayoutRequest(
            "𞤀𞤢𞤤𞤢", new FontDescriptor(fontSize: 16), new Size(180, 24),
            alignment: TextLayoutAlignment.Start, lineHeight: 22));
        Assert.IsTrue(adlam.ResolvedRightToLeft.Single());
        Assert.IsTrue(adlam.Metrics.Lines.Single().Left > 0);
    }

    [TestMethod]
    public void TextLayoutRtlStartEndAndEllipsisRetainParagraphDirection()
    {
        using var bitmap = new Bitmap(360, 160);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(360, 160), 360, 160, 1, 1), () => { });
        var context = (ITextLayoutContext)session.Context;
        const string value = "مرحبا بالعالم هذا نص طويل للاختبار";
        var style = new FontDescriptor(fontSize: 16);
        using var start = (GdiTextLayout)context.CreateTextLayout(new TextLayoutRequest(value,
            style, new Size(110, 24), alignment: TextLayoutAlignment.Start,
            trimming: TextLayoutTrimming.CharacterEllipsis, lineHeight: 22));
        using var end = (GdiTextLayout)context.CreateTextLayout(new TextLayoutRequest(value,
            style, new Size(110, 24), alignment: TextLayoutAlignment.End,
            trimming: TextLayoutTrimming.CharacterEllipsis, lineHeight: 22));

        Assert.IsTrue(start.Metrics.Lines.Single().IsTrimmed);
        Assert.IsTrue(start.ResolvedRightToLeft.Single());
        Assert.IsTrue(start.UsesDirectionalEllipsis.Single());
        Assert.IsTrue(start.RenderedLines.Single().EndsWith("\u200f…", StringComparison.Ordinal));
        Assert.IsTrue(start.Metrics.Lines.Single().Left >= 0);
        Assert.AreEqual(0d, end.Metrics.Lines.Single().Left, 0.02);

        graphics.Clear(System.Drawing.Color.Black);
        context.DrawTextLayout(start, new Point(4, 4), Colors.White);
        Assert.IsTrue(Enumerable.Range(0, bitmap.Width).Any(x =>
            Enumerable.Range(0, 40).Any(y => bitmap.GetPixel(x, y).ToArgb() != System.Drawing.Color.Black.ToArgb())));
    }

    [TestMethod]
    public void TextLayoutWordEllipsisAndCollapsedWidthRemainBounded()
    {
        using var bitmap = new Bitmap(240, 120);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(240, 120), 240, 120, 1, 1), () => { });
        var context = (ITextLayoutContext)session.Context;
        const string value = "one two three four five";
        using var words = context.CreateTextLayout(new TextLayoutRequest(value,
            new FontDescriptor(fontSize: 14), new Size(70, 20),
            trimming: TextLayoutTrimming.WordEllipsis, lineHeight: 20, language: "en"));
        Assert.AreEqual(1, words.Metrics.LineCount);
        Assert.IsTrue(words.Metrics.HasOverflow);
        Assert.IsTrue(words.Metrics.Lines[0].IsTrimmed);
        Assert.IsTrue(words.Metrics.Lines[0].Width <= 70.01);
        Assert.IsTrue(words.Metrics.Lines[0].TextLength == 0 ||
            !char.IsWhiteSpace(value[words.Metrics.Lines[0].TextLength - 1]));

        using var collapsed = context.CreateTextLayout(new TextLayoutRequest("🙂🙂",
            constraint: new Size(0, 20), wrapping: TextLayoutWrapping.Wrap,
            trimming: TextLayoutTrimming.CharacterEllipsis, maxLines: 1, lineHeight: 20));
        Assert.AreEqual(0d, collapsed.Metrics.Size.Width);
        Assert.IsTrue(collapsed.Metrics.HasOverflow);
        Assert.IsTrue(collapsed.Metrics.Lines[0].IsTrimmed);
        Assert.AreEqual(0d, collapsed.Metrics.Lines[0].Width);
    }

    [TestMethod]
    public void TextLayoutCanCrossSessionsOnlyForSameHostAndGeneration()
    {
        using var bitmap = new Bitmap(240, 120);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        var owner = new object();
        var info = new RenderSurfaceInfo(new Size(240, 120), 240, 120, 1, 1, 7);
        TextLayout layout;
        using (var first = new WinFormsDrawingSession(graphics, info, owner, () => { }))
            layout = ((ITextLayoutContext)first.Context).CreateTextLayout(
                new TextLayoutRequest("Reusable layout", constraint: new Size(160, 30)));

        using (var second = new WinFormsDrawingSession(graphics, info, owner, () => { }))
            ((ITextLayoutContext)second.Context).DrawTextLayout(layout, new Point(2, 2), Colors.White);
        using (var foreign = new WinFormsDrawingSession(graphics, info, new object(), () => { }))
            Assert.ThrowsExactly<ArgumentException>(() =>
                ((ITextLayoutContext)foreign.Context).DrawTextLayout(layout, Point.Zero, Colors.White));
        using (var stale = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(info.LogicalSize, info.PixelWidth, info.PixelHeight,
                info.ScaleX, info.ScaleY, info.Generation + 1), owner, () => { }))
            Assert.ThrowsExactly<InvalidOperationException>(() =>
                ((ITextLayoutContext)stale.Context).DrawTextLayout(layout, Point.Zero, Colors.White));

        layout.Dispose();
        using var final = new WinFormsDrawingSession(graphics, info, owner, () => { });
        Assert.ThrowsExactly<ObjectDisposedException>(() =>
            ((ITextLayoutContext)final.Context).DrawTextLayout(layout, Point.Zero, Colors.White));
        Assert.ThrowsExactly<ArgumentNullException>(() =>
            ((ITextLayoutContext)final.Context).CreateTextLayout(null!));
    }

    [TestMethod]
    public void GradientBrushesUseLocalBoundsAndRadialR2IsSupported()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics, Info(), () => { });
        Assert.IsInstanceOfType<IBrushDrawingContext>(session.Context);
        var brushes = (IBrushDrawingContext)session.Context;
        brushes.FillRectangle(new Rect(2, 2, 10, 4), new MicroSugar.Mxui.Media.LinearGradientBrush(
            new Point(0, 0.5), new Point(1, 0.5),
            new MicroSugar.Mxui.Media.GradientStop(0, Colors.Red),
            new MicroSugar.Mxui.Media.GradientStop(1, Colors.Blue)));
        Assert.IsTrue(bitmap.GetPixel(5, 10).R > bitmap.GetPixel(5, 10).B);
        Assert.IsTrue(bitmap.GetPixel(21, 10).B > bitmap.GetPixel(21, 10).R);
        brushes.FillRectangle(new Rect(2, 8, 10, 8),
            new MicroSugar.Mxui.Media.RadialGradientBrush(Colors.Red, Colors.Blue));
        Assert.IsTrue(bitmap.GetPixel(14, 36).R > bitmap.GetPixel(14, 36).B,
            "The center of an R1 ellipse must use the first stop.");
        Assert.IsTrue(bitmap.GetPixel(5, 36).B > bitmap.GetPixel(5, 36).R,
            "The ellipse edge must use the last stop.");
        brushes.FillRectangle(new Rect(0, 0, 2, 2),
            new MicroSugar.Mxui.Media.RadialGradientBrush(
                new Point(0.5, 0.5), 0.5, 0.5, new Point(0.25, 0.5),
                new MicroSugar.Mxui.Media.GradientStop(0, Colors.Red),
                new MicroSugar.Mxui.Media.GradientStop(1, Colors.Blue)));
        Assert.IsTrue(bitmap.GetPixel(1, 2).R > bitmap.GetPixel(1, 2).B);
        Assert.ThrowsExactly<NotSupportedException>(() => brushes.FillRectangle(new Rect(0, 0, 2, 2),
            new MicroSugar.Mxui.Media.RadialGradientBrush(new Point(.5, .5), .5, .5,
                new Point(0, .5), new MicroSugar.Mxui.Media.GradientStop(0, Colors.Red),
                new MicroSugar.Mxui.Media.GradientStop(1, Colors.Blue))));
        session.Context.FillRectangle(new Rect(14, 2, 2, 2), Colors.White);
        Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(29, 7).ToArgb(),
            "Rejecting an invalid R2 focus must not consume the session or leak a clip/brush state.");
    }

    [TestMethod]
    public void LinearGradientPreservesAlphaAndDuplicateOffsetHardEdge()
    {
        using var bitmap = new Bitmap(64, 32);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(64, 32), 64, 32, 1, 1, 1), () => { });
        var brushes = (IBrushDrawingContext)session.Context;

        brushes.FillRectangle(new Rect(0, 0, 32, 8),
            new MicroSugar.Mxui.Media.LinearGradientBrush(
                new Point(0, 0.5), new Point(1, 0.5),
                new MicroSugar.Mxui.Media.GradientStop(0,
                    MicroSugar.Mxui.Media.Color.FromArgb(0, 255, 0, 0)),
                new MicroSugar.Mxui.Media.GradientStop(1, Colors.Red)));
        var transparentSide = bitmap.GetPixel(3, 4);
        var opaqueSide = bitmap.GetPixel(28, 4);
        Assert.IsTrue(transparentSide.R < opaqueSide.R,
            "Alpha must be interpolated before source-over compositing onto black.");
        Assert.IsTrue(transparentSide.R < 64, $"Unexpected transparent-side red: {transparentSide.R}.");
        Assert.IsTrue(opaqueSide.R > 192, $"Unexpected opaque-side red: {opaqueSide.R}.");

        brushes.FillRectangle(new Rect(0, 12, 32, 8),
            new MicroSugar.Mxui.Media.LinearGradientBrush(
                new Point(0, 0.5), new Point(1, 0.5),
                new MicroSugar.Mxui.Media.GradientStop(0, Colors.Red),
                new MicroSugar.Mxui.Media.GradientStop(0.5, Colors.Red),
                new MicroSugar.Mxui.Media.GradientStop(0.5, Colors.Blue),
                new MicroSugar.Mxui.Media.GradientStop(1, Colors.Blue)));
        var beforeEdge = bitmap.GetPixel(15, 16);
        var edge = bitmap.GetPixel(16, 16);
        var antialiasedEdge = bitmap.GetPixel(17, 16);
        var afterEdge = bitmap.GetPixel(18, 16);
        Assert.IsTrue(beforeEdge.R > 224 && beforeEdge.B < 32,
            $"The hard edge left side must remain red: {beforeEdge}.");
        Assert.IsTrue(edge.R > edge.B && antialiasedEdge.B > antialiasedEdge.R,
            $"GDI+ blends the two pixels at the hard edge, each toward its own side: {edge} {antialiasedEdge}.");
        Assert.IsTrue(afterEdge.B > 224 && afterEdge.R < 32,
            $"The hard edge right side must remain blue: {afterEdge}.");

        brushes.FillRectangle(new Rect(0, 24, 32, 8),
            new MicroSugar.Mxui.Media.LinearGradientBrush(
                new Point(0, 0.5), new Point(1, 0.5),
                new MicroSugar.Mxui.Media.GradientStop(0.25, Colors.Red),
                new MicroSugar.Mxui.Media.GradientStop(0.75, Colors.Blue)));
        var uncoveredStart = bitmap.GetPixel(2, 28);
        var uncoveredEnd = bitmap.GetPixel(29, 28);
        Assert.IsTrue(uncoveredStart.R > 224 && uncoveredStart.B < 32,
            $"The uncovered axis start must use the nearest stop: {uncoveredStart}.");
        Assert.IsTrue(uncoveredEnd.B > 224 && uncoveredEnd.R < 32,
            $"The uncovered axis end must use the nearest stop: {uncoveredEnd}.");
    }

    [TestMethod]
    public void RadialGradientPreservesAlphaDuplicateOffsetAndUncoveredEnds()
    {
        using var bitmap = new Bitmap(96, 32);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(96, 32), 96, 32, 1, 1, 1), () => { });
        var brushes = (IBrushDrawingContext)session.Context;

        brushes.FillRectangle(new Rect(0, 0, 32, 32),
            new MicroSugar.Mxui.Media.RadialGradientBrush(
                new MicroSugar.Mxui.Media.GradientStop(0,
                    MicroSugar.Mxui.Media.Color.FromArgb(0, 255, 0, 0)),
                new MicroSugar.Mxui.Media.GradientStop(1, Colors.Red)));
        var transparentCenter = bitmap.GetPixel(16, 16);
        var opaqueEdge = bitmap.GetPixel(30, 16);
        Assert.IsTrue(transparentCenter.R < 32,
            $"The transparent radial center must preserve the black background: {transparentCenter}.");
        Assert.IsTrue(opaqueEdge.R > 192,
            $"The opaque radial edge must composite as red: {opaqueEdge}.");

        brushes.FillRectangle(new Rect(32, 0, 32, 32),
            new MicroSugar.Mxui.Media.RadialGradientBrush(
                new MicroSugar.Mxui.Media.GradientStop(0, Colors.Red),
                new MicroSugar.Mxui.Media.GradientStop(0.5, Colors.Red),
                new MicroSugar.Mxui.Media.GradientStop(0.5, Colors.Blue),
                new MicroSugar.Mxui.Media.GradientStop(1, Colors.Blue)));
        var insideHardEdge = bitmap.GetPixel(54, 16);
        var outsideHardEdge = bitmap.GetPixel(59, 16);
        Assert.IsTrue(insideHardEdge.R > 224 && insideHardEdge.B < 32,
            $"The radial hard edge inner side must remain red: {insideHardEdge}.");
        Assert.IsTrue(outsideHardEdge.B > 224 && outsideHardEdge.R < 32,
            $"The radial hard edge outer side must remain blue: {outsideHardEdge}.");

        brushes.FillRectangle(new Rect(64, 0, 32, 32),
            new MicroSugar.Mxui.Media.RadialGradientBrush(
                new MicroSugar.Mxui.Media.GradientStop(0.25, Colors.Red),
                new MicroSugar.Mxui.Media.GradientStop(0.75, Colors.Blue)));
        var uncoveredCenter = bitmap.GetPixel(80, 16);
        var uncoveredEdge = bitmap.GetPixel(94, 16);
        Assert.IsTrue(uncoveredCenter.R > 224 && uncoveredCenter.B < 32,
            $"The uncovered radial center must use the nearest stop: {uncoveredCenter}.");
        Assert.IsTrue(uncoveredEdge.B > 224 && uncoveredEdge.R < 32,
            $"The uncovered radial edge must use the nearest stop: {uncoveredEdge}.");
    }

    [TestMethod]
    public void LinearGradientPathUsesExplicitBrushBoundsAndDoesNotLeakPaint()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics, Info(), () => { });
        var brushes = (IBrushDrawingContext)session.Context;
        var gradient = new MicroSugar.Mxui.Media.LinearGradientBrush(
            new Point(0, 0.5), new Point(1, 0.5),
            new MicroSugar.Mxui.Media.GradientStop(0, Colors.Red),
            new MicroSugar.Mxui.Media.GradientStop(1, Colors.Blue));
        var path = new DrawingPathBuilder()
            .MoveTo(8, 3).LineTo(18, 3).LineTo(18, 8).LineTo(8, 8).Close().Build();
        brushes.FillPath(path, new Rect(2, 2, 20, 8), gradient);
        session.Context.FillRectangle(new Rect(2, 12, 2, 2), Colors.White);
        var left = bitmap.GetPixel(17, 15);
        var right = bitmap.GetPixel(35, 15);
        Assert.IsTrue(left.R > left.B, "Path left side must retain the explicit brush bounds axis.");
        Assert.IsTrue(right.B > right.R, "Path right side must retain the explicit brush bounds axis.");
        Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(5, 38).ToArgb());
    }

    [TestMethod]
    public void RadialGradientPathUsesExplicitBrushBoundsAndDoesNotLeakPaint()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics, Info(), () => { });
        var brushes = (IBrushDrawingContext)session.Context;
        var path = new DrawingPathBuilder()
            .MoveTo(4, 4).LineTo(16, 4).LineTo(16, 12).LineTo(4, 12).Close().Build();
        brushes.FillPath(path, new Rect(2, 2, 16, 12),
            new MicroSugar.Mxui.Media.RadialGradientBrush(Colors.Red, Colors.Blue));
        session.Context.FillRectangle(new Rect(1, 15, 2, 2), Colors.White);

        Assert.IsTrue(bitmap.GetPixel(20, 24).R > bitmap.GetPixel(20, 24).B,
            "Path center must use the explicit brush bounds center.");
        Assert.IsTrue(bitmap.GetPixel(9, 24).B > bitmap.GetPixel(9, 24).R,
            "Path color must progress toward the explicit ellipse edge.");
        Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(3, 46).ToArgb());
    }

    [TestMethod]
    public void TransparentRadialGradientPathPreservesBackgroundAndEvenOddHole()
    {
        using var bitmap = new Bitmap(96, 40);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(96, 40), 96, 40, 1, 1, 1), () => { });
        var brushes = (IBrushDrawingContext)session.Context;
        var transparentCenter = new MicroSugar.Mxui.Media.RadialGradientBrush(
            new MicroSugar.Mxui.Media.GradientStop(0,
                MicroSugar.Mxui.Media.Color.FromArgb(0, 255, 0, 0)),
            new MicroSugar.Mxui.Media.GradientStop(1, Colors.Red));

        var triangle = new DrawingPathBuilder()
            .MoveTo(2, 30).LineTo(16, 2).LineTo(30, 30).Close().Build();
        brushes.FillPath(triangle, new Rect(0, 0, 32, 32), transparentCenter);
        Assert.IsTrue(bitmap.GetPixel(16, 16).R < 32,
            "The transparent center inside a non-rectangular path must reveal the original background.");
        Assert.IsTrue(bitmap.GetPixel(16, 29).R > 160,
            "The triangle near the radial edge must retain the opaque outer color.");
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(2, 2).ToArgb(),
            "The radial ellipse must remain clipped to the non-rectangular path.");

        var ring = new DrawingPathBuilder()
            .MoveTo(40, 2).LineTo(72, 2).LineTo(72, 34).LineTo(40, 34).Close()
            .MoveTo(50, 12).LineTo(62, 12).LineTo(62, 24).LineTo(50, 24).Close()
            .Build();
        brushes.FillPath(ring, new Rect(40, 2, 32, 32), transparentCenter,
            DrawingFillRule.EvenOdd);
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(56, 18).ToArgb(),
            "The EvenOdd hole must remain untouched by both the gradient and outer-color difference region.");
        Assert.IsTrue(bitmap.GetPixel(42, 4).R > 224,
            "The path corner outside the ellipse must be filled with the last stop.");
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(38, 18).ToArgb(),
            "The outer-color difference region must not escape the path.");
    }

    [TestMethod]
    public void RadialGradientDifferenceRegionSharesTransformAndOuterPathClip()
    {
        using var bitmap = new Bitmap(80, 48);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(80, 48), 80, 48, 1, 1, 1), () => { });
        var context = session.Context;
        var brushes = (IBrushDrawingContext)context;
        var clips = (IPathClipDrawingContext)context;
        var clipPath = new DrawingPathBuilder()
            .AddRectangle(new Rect(2, 2, 16, 16)).Build();
        var gradient = new MicroSugar.Mxui.Media.RadialGradientBrush(
            new MicroSugar.Mxui.Media.GradientStop(0,
                MicroSugar.Mxui.Media.Color.FromArgb(0, 255, 0, 0)),
            new MicroSugar.Mxui.Media.GradientStop(1, Colors.Red));

        using (context.Save())
        {
            // local (x,y) -> device (70 - 2y, 5 + 1.5x): clockwise quarter turn with
            // unequal scales. The clip and radial difference region must follow this same mapping.
            context.ConcatTransform(new DrawingTransform(0, 1.5, -2, 0, 70, 5));
            clips.ClipPath(clipPath);
            brushes.FillRectangle(new Rect(0, 0, 20, 20), gradient);
        }

        Assert.IsTrue(bitmap.GetPixel(50, 20).R < 32,
            "The transformed transparent center must reveal the original background.");
        Assert.IsTrue(bitmap.GetPixel(38, 20).R > 64,
            "The transformed radial body must remain aligned with its non-uniform transform.");
        Assert.IsTrue(bitmap.GetPixel(64, 10).R > 192,
            "The transformed outside-ellipse difference region must remain inside the path clip.");
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(68, 20).ToArgb(),
            "The outer path clip must reject transformed gradient pixels outside its fixed area.");

        context.FillRectangle(new Rect(2, 40, 4, 3), Colors.White);
        Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(3, 41).ToArgb(),
            "Restoring the state must remove both the transform and outer path clip.");
    }

    [TestMethod]
    public void GradientFillValidatesPublicArgumentsBeforeNoOpAndPreservesState()
    {
        using var bitmap = new Bitmap(32, 24);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(System.Drawing.Color.Black);
        using var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new Size(32, 24), 32, 24, 1, 1, 1), () => { });
        var brushes = (IBrushDrawingContext)session.Context;
        var gradient = new MicroSugar.Mxui.Media.LinearGradientBrush(Colors.Red, Colors.Blue);
        var emptyPath = new DrawingPathBuilder().Build();
        var path = new DrawingPathBuilder().AddRectangle(new Rect(1, 1, 8, 8)).Build();

        brushes.FillRectangle(Rect.Zero, gradient);
        brushes.FillPath(emptyPath, Rect.Zero, gradient);
        Assert.AreEqual(System.Drawing.Color.Black.ToArgb(), bitmap.GetPixel(0, 0).ToArgb());

        var boundsError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            brushes.FillRectangle(new Rect(double.NaN, 0, 0, 0), gradient));
        Assert.AreEqual("bounds", boundsError.ParamName);
        var brushBoundsError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            brushes.FillPath(path, new Rect(0, 0, double.PositiveInfinity, 1), gradient));
        Assert.AreEqual("brushBounds", brushBoundsError.ParamName);
        var pathError = Assert.ThrowsExactly<ArgumentNullException>(() =>
            brushes.FillPath(null!, Rect.Zero, gradient));
        Assert.AreEqual("path", pathError.ParamName);
        var fillRuleError = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            brushes.FillPath(path, new Rect(0, 0, 10, 10), gradient, (DrawingFillRule)99));
        Assert.AreEqual("fillRule", fillRuleError.ParamName);
        var brushError = Assert.ThrowsExactly<ArgumentNullException>(() =>
            brushes.FillRectangle(Rect.Zero, null!));
        Assert.AreEqual("brush", brushError.ParamName);
        Assert.ThrowsExactly<NotSupportedException>(() =>
            brushes.FillRectangle(Rect.Zero, new UnsupportedBrush()));
        Assert.ThrowsExactly<NotSupportedException>(() =>
            brushes.FillPath(emptyPath, Rect.Zero, new UnsupportedBrush()));

        session.Context.FillRectangle(new Rect(2, 18, 4, 3), Colors.White);
        Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(3, 19).ToArgb(),
            "Validation failures must not consume the session or alter its drawing state.");
    }

    [TestMethod]
    public void DisposalRestoresStateAndInvalidatesBorrowedContext()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.TranslateTransform(7, 9);
        graphics.SmoothingMode = SmoothingMode.None;
        using var before = graphics.Transform;
        var disposals = 0;
        var session = new WinFormsDrawingSession(graphics, Info(), () => disposals++);
        var context = session.Context;
        session.Dispose();
        session.Dispose();
        using var after = graphics.Transform;
        CollectionAssert.AreEqual(before.Elements, after.Elements);
        Assert.AreEqual(SmoothingMode.None, graphics.SmoothingMode);
        Assert.AreEqual(1, disposals);
        Assert.ThrowsExactly<ObjectDisposedException>(() => context.FillRectangle(Rect.Zero, Colors.Red));
        // The borrowed Graphics remains owned and usable by the host.
        graphics.Clear(System.Drawing.Color.White);
    }

    [TestMethod]
    public void DisposalCallbackFailureIsReportedOnceAndSessionRemainsDisposed()
    {
        using var bitmap = new Bitmap(8, 8);
        using var graphics = Graphics.FromImage(bitmap);
        var callbacks = 0;
        var expected = new InvalidOperationException("host disposal failed");
        var session = new WinFormsDrawingSession(graphics, Info(), () =>
        {
            callbacks++;
            throw expected;
        });
        var context = session.Context;

        var error = Assert.ThrowsExactly<InvalidOperationException>(() => session.Dispose());
        Assert.AreSame(expected, error);
        session.Dispose();

        Assert.AreEqual(1, callbacks);
        Assert.ThrowsExactly<ObjectDisposedException>(() =>
            context.FillRectangle(Rect.Zero, Colors.Red));
        graphics.Clear(System.Drawing.Color.White);
    }

    [TestMethod]
    public void InvalidGeometryIsRejectedAndEmptyShapesAreNoOps()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics, Info(), () => { });
        var context = session.Context;
        context.FillRectangle(Rect.Zero, Colors.Red);
        context.FillEllipse(Rect.Zero, Colors.Red);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.FillRectangle(new Rect(0, 0, -1, 2), Colors.Red));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.FillEllipse(new Rect(double.NaN, 0, 1, 2), Colors.Red));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.DrawLine(new Point(0, 0), new Point(1, 1), Colors.Red, 0));
    }

    [TestMethod]
    public void WrongThreadCannotDrawOrDispose()
    {
        using var bitmap = new Bitmap(80, 80);
        using var graphics = Graphics.FromImage(bitmap);
        using var session = new WinFormsDrawingSession(graphics, Info(), () => { });
        Exception? drawError = null;
        Exception? disposeError = null;
        var thread = new Thread(() =>
        {
            try { session.FillRectangle(Rect.Zero, Colors.Red); } catch (Exception e) { drawError = e; }
            try { session.Dispose(); } catch (Exception e) { disposeError = e; }
        });
        thread.Start();
        thread.Join();
        Assert.IsInstanceOfType<InvalidOperationException>(drawError);
        Assert.IsInstanceOfType<InvalidOperationException>(disposeError);
    }

    private sealed class UnsupportedBrush : MicroSugar.Mxui.Media.Brush
    {
        protected override bool EqualsCore(MicroSugar.Mxui.Media.Brush other) =>
            other is UnsupportedBrush;
        protected override int GetHashCodeCore() => typeof(UnsupportedBrush).GetHashCode();
    }
}
