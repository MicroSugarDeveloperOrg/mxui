using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

// Source-linked into native backend tests: identical public contract, real backend contexts.
internal static class DrawingContextAssertions
{
    private sealed class SelectionHandlePainter : MicroSugar.Mxui.DrawControls.IDrawingTextSelectionHandlePresenter
    {
        internal int Calls;
        internal MicroSugar.Mxui.DrawControls.IDrawingTextSelectionHandleFrame? Last;
        public void Draw(IDrawingContext context, MicroSugar.Mxui.DrawControls.IDrawingTextSelectionHandleFrame frame)
        { Calls++; Last = frame; ((IBrushDrawingContext)context).FillRectangle(frame.Bounds, frame.Brush); }
    }
    public static void AssertTextMagnifierReplay(IMultilineTextGeometryContext context)
    {
        using var scene = new MicroSugar.Mxui.DrawControls.DrawingScene();
        using var block = new MicroSugar.Mxui.DrawControls.DrawingTextBlock {
            IsSelectable = true, Width = 280, Height = 100, Foreground = MicroSugar.Mxui.Media.Brushes.Black, SelectionBrush = MicroSugar.Mxui.Media.Brushes.Blue,
            Wrapping = TextLayoutWrapping.Wrap,
            RichText = new RichTextDocument(new[] { new RichTextRun("中文 e\u0301 😀\n"), new RichTextRun("שלום abc مرحبا") }) };
        scene.Children.Add(block); scene.Arrange(new Rect(0, 0, 300, 120)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        block.Arrange(new Rect(0, 0, 280, 100)); block.Focus(); block.SelectAll(); block.Draw(context);
        var presenter = new MicroSugar.Mxui.DrawControls.DrawingTextMagnifierPresenter();
        using var lens = new MicroSugar.Mxui.DrawControls.DrawingTextMagnifier { Width = 120, Height = 48,
            Template = new MicroSugar.Mxui.DrawControls.DrawingControlTemplate(_ => presenter,
                names => names.RegisterName("PART_MagnifierPresenter", presenter)) };
        Assert.IsTrue(lens.Show(block, new Point(24, 12), new Point(60, 70))); scene.HitTest(Point.Zero);
        Assert.IsTrue(block.TryDrawMagnifiedText(context, presenter, new Rect(0, 0, 100, 40), new Point(24, 12), 1.8, out var caret));
        Assert.IsTrue(caret.Height > 0); presenter.Draw(context);
        block.ReleaseDrawingResources();
        Assert.IsFalse(block.TryDrawMagnifiedText(context, presenter, new Rect(0, 0, 100, 40), Point.Zero, 1.8, out _));
        block.Draw(context); presenter.Draw(context);
        Assert.AreEqual(block.RichText.Text, block.SelectedText);
    }
    public static void AssertTextBoxMagnifierReplay(IMultilineTextGeometryContext context)
    {
        using var scene = new MicroSugar.Mxui.DrawControls.DrawingScene();
        var textPresenter = new MicroSugar.Mxui.DrawControls.DrawingTextBoxPresenter();
        using var box = new MicroSugar.Mxui.DrawControls.DrawingTextBox {
            Width = 280, Height = 100, AcceptsReturn = true, IsReadOnly = true, IsSelectionMagnifierEnabled = true,
            Foreground = MicroSugar.Mxui.Media.Brushes.Black, SelectionBrush = MicroSugar.Mxui.Media.Brushes.Blue, SelectionHandleBrush = MicroSugar.Mxui.Media.Brushes.Blue,
            Wrapping = TextLayoutWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top,
            RichText = new RichTextDocument(new[] { new RichTextRun("hello 中文 e\u0301 😀\n"), new RichTextRun("שלום abc مرحبا", new TextRunStyle(Color: Colors.Red)) }),
            Template = new MicroSugar.Mxui.DrawControls.DrawingControlTemplate(_ => textPresenter,
                names => names.RegisterName("PART_TextPresenter", textPresenter)) };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 300, 120)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        box.Arrange(new Rect(0, 0, 280, 100)); box.Focus();
        var tap = new MicroSugar.Mxui.Input.PointerEventArgs(MicroSugar.Mxui.Input.PointerPhase.Pressed, MicroSugar.Mxui.Input.PointerDeviceType.Touch)
            { PointerId = 7, X = 10, Y = 12, Button = MouseButton.Left };
        box.OnPointerPressed(tap); textPresenter.Draw(context); box.OnPointerReleased(tap);
        box.Selection = new TextSelection(0, 5); textPresenter.Draw(context);
        void BeginHandle()
        {
            Assert.IsTrue(box.TryGetSemanticTextGeometry(out var geometry));
            Assert.IsTrue(geometry.TryGetCaretBounds(5, out var caret));
            box.OnPointerPressed(new MicroSugar.Mxui.Input.PointerEventArgs(MicroSugar.Mxui.Input.PointerPhase.Pressed, MicroSugar.Mxui.Input.PointerDeviceType.Touch)
                { PointerId = 8, X = caret.X, Y = caret.Bottom, Button = MouseButton.Left });
            textPresenter.Draw(context);
        }
        BeginHandle();
        box.SelectionHandleSize = 18; box.SelectionHandleHitTestPadding = new Thickness(20);
        box.SelectionHandleBrush = new LinearGradientBrush(new Point(0, 0), new Point(1, 0),
            new[] { new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue) });
        textPresenter.Draw(context); Assert.IsTrue(box.AreSelectionHandlesVisible);
        var customHandles = new SelectionHandlePainter(); box.SelectionHandlePresenter = customHandles;
        textPresenter.Draw(context); Assert.AreEqual(2, customHandles.Calls); Assert.IsFalse(customHandles.Last!.IsActive);
        var lens = box.LogicalChildren.OfType<MicroSugar.Mxui.DrawControls.DrawingTextMagnifier>().Single();
        var presenter = new MicroSugar.Mxui.DrawControls.DrawingTextMagnifierPresenter();
        lens.Width = 120; lens.Height = 48;
        lens.Template = new MicroSugar.Mxui.DrawControls.DrawingControlTemplate(_ => presenter,
            names => names.RegisterName("PART_MagnifierPresenter", presenter)); scene.HitTest(Point.Zero);
        Assert.IsTrue(box.TryDrawMagnifiedText(context, presenter, new Rect(0, 0, 100, 40), new Point(24, 12), 1.8, out var magnified));
        Assert.IsTrue(magnified.Height > 0); presenter.Draw(context);
        box.ReleaseDrawingResources();
        Assert.IsFalse(lens.IsOpen);
        Assert.IsFalse(box.TryDrawMagnifiedText(context, presenter, new Rect(0, 0, 100, 40), Point.Zero, 1.8, out _));
        textPresenter.Draw(context);
        Assert.IsTrue(box.TryBeginTouchSelection(new Point(20, 12))); textPresenter.Draw(context);
        BeginHandle(); scene.HitTest(Point.Zero); presenter.Draw(context);
        Assert.IsTrue(lens.IsOpen); Assert.AreEqual(new TextSelection(0, 5), box.Selection);
    }
    public static void AssertMultilineTextGeometry(IMultilineTextGeometryContext context)
    {
        using var paragraphs = context.CreateTextLayout(new TextLayoutRequest("ab\r\n\r\nCD😀e\u0301\n",
            new MicroSugar.Mxui.Typography.FontDescriptor(fontSize: 18), lineHeight: 24));
        Assert.AreEqual(4, paragraphs.Metrics.LineCount);
        Assert.AreEqual(6, paragraphs.Metrics.Lines[2].TextStart);
        Assert.AreEqual(24d, context.GetCaretBounds(paragraphs, 4).Y, 0.01);
        var caret = context.GetCaretBounds(paragraphs, 8);
        Assert.AreEqual(8, context.HitTestText(paragraphs, new Point(caret.X, caret.Y + 10)).Position.TextPosition);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.GetCaretBounds(paragraphs, 3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.GetCaretBounds(paragraphs, 9));
        Assert.AreEqual(0, context.GetTextRangeBounds(paragraphs, 2, 2).Count);
        Assert.AreEqual(2, context.GetTextRangeBounds(paragraphs, 0, 12).Select(rect => rect.Y).Distinct().Count());
        using var wrapped = context.CreateTextLayout(new TextLayoutRequest("abcdefghijklmnopqrstuv",
            new MicroSugar.Mxui.Typography.FontDescriptor(fontSize: 18), new Size(48, double.PositiveInfinity),
            TextLayoutWrapping.Wrap, lineHeight: 24));
        Assert.IsTrue(wrapped.Metrics.LineCount > 1);
        var boundary = wrapped.Metrics.Lines[1].TextStart;
        var upstream = context.GetCaretBounds(wrapped, new TextCaretPosition(boundary, TextCaretAffinity.Upstream));
        var downstream = context.GetCaretBounds(wrapped, new TextCaretPosition(boundary));
        Assert.IsTrue(downstream.Y > upstream.Y);
        Assert.AreEqual(0, context.HitTestText(wrapped, new Point(upstream.X, upstream.Y + 10)).LineIndex);
        Assert.AreEqual(1, context.HitTestText(wrapped, new Point(downstream.X, downstream.Y + 10)).LineIndex);
        using var bidi = context.CreateTextLayout(new TextLayoutRequest("ab אב cd\nאב xy",
            new MicroSugar.Mxui.Typography.FontDescriptor(fontSize: 18), new Size(220, double.PositiveInfinity), lineHeight: 24));
        var leading = context.GetCaretBounds(bidi, new TextCaretPosition(3));
        var trailing = context.GetCaretBounds(bidi, new TextCaretPosition(5, TextCaretAffinity.Upstream));
        Assert.IsTrue(leading.X > trailing.X, "The embedded RTL run must retain its native visual edges.");
        var second = context.GetCaretBounds(bidi, 9);
        var secondEnd = context.GetCaretBounds(bidi, new TextCaretPosition(11, TextCaretAffinity.Upstream));
        Assert.IsTrue(second.X > secondEnd.X);
        Assert.AreEqual(24d, second.Y, 0.01);
        Assert.AreEqual(2, context.GetTextRangeBounds(bidi, 0, bidi.Request.Text.Length).Select(rect => rect.Y).Distinct().Count());
    }

    public static void DrawComplexDashScene(IDrawingContext context, bool curve)
    {
        context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Black);
        var styled = (IStyledStrokeDrawingContext)context;
        if (curve)
        {
            var path = new DrawingPathBuilder().MoveTo(2, 12).CubicTo(2, 0, 18, 0, 18, 12).Build();
            // A long first dash contains the apex; the second curve places it in a gap.
            styled.StrokePath(path, Colors.Red, new DrawingStrokeStyle(2, dashPattern: new[] { 100d, 4d }));
            using (context.Save())
            {
                context.ConcatTransform(DrawingTransform.Translation(0, 5));
                context.ClipRectangle(new Rect(5, 0, 10, 15));
                styled.StrokePath(path, Colors.White, new DrawingStrokeStyle(2, dashPattern: new[] { 4d, 100d }));
            }
        }
        else
        {
            using (context.Save())
            {
                context.ConcatTransform(DrawingTransform.Translation(2, 2));
                context.ClipRectangle(new Rect(-1, -1, 18, 18));
                var square = new DrawingPathBuilder().MoveTo(0, 0).LineTo(16, 0).LineTo(16, 16).LineTo(0, 16).Close().Build();
                styled.StrokePath(square, Colors.Red, new DrawingStrokeStyle(2, dashPattern: new[] { 12d, 4d }));
                using (context.Save())
                {
                    context.ClipRectangle(Rect.Zero);
                    context.FillRectangle(new Rect(-2, -2, 24, 24), Colors.Green);
                }
            }
        }
        context.FillRectangle(new Rect(8, 14, 4, 3), Colors.Blue);
    }
    public static void VerifyComplexDashPixels(Func<int, int, int> pixel, bool curve)
    {
        if (curve)
        {
            Assert.AreEqual(unchecked((int)0xffff0000), pixel(20, 9));
            Assert.AreEqual(unchecked((int)0xff000000), pixel(20, 24));
        }
        else
        {
            Assert.AreEqual(unchecked((int)0xffff0000), pixel(12, 6));
            Assert.AreEqual(unchecked((int)0xff000000), pixel(4, 12)); // Closing segment ends in a gap.
            Assert.AreEqual(unchecked((int)0xffff0000), pixel(4, 30)); // Explicit Close is stroked.
        }
        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(20, 45)); // Restored transform and clip.
    }
    public static void DrawDashScene(IDrawingContext context, double offset, double width)
    {
        context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Black);
        var path = new DrawingPathBuilder().MoveTo(0, 4).LineTo(20, 4)
            .MoveTo(0, 8).LineTo(20, 8).Build();
        ((IStyledStrokeDrawingContext)context).StrokePath(path, Colors.Red,
            new DrawingStrokeStyle(width, dashPattern: new[] { 4d, 4d }, dashOffset: offset));
        context.DrawLine(new Point(0, 12), new Point(20, 12), Colors.White, 2);
        context.StrokePath(new DrawingPathBuilder().MoveTo(0, 16).LineTo(20, 16).Build(), Colors.Blue, 2);
    }
    public static void VerifyDashPixels(Func<int, int, int> pixel, double offset)
    {
        foreach (var y in new[] { 12, 24 })
        {
            // Half a logical pixel is accounted for by choosing samples far from boundaries.
            foreach (var x in new[] { 2, 6, 10, 14, 18, 22, 26, 30 })
            {
                var phase = ((x / 2d + offset) % 8 + 8) % 8;
                Assert.AreEqual(phase < 4 ? unchecked((int)0xffff0000) : unchecked((int)0xff000000), pixel(x, y), $"x={x}, y={y}, phase={phase}");
            }
        }
        Assert.AreEqual(unchecked((int)0xffffffff), pixel(12, 36));
        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(12, 48));
    }
    public static void DrawStrokeStyleScene(IDrawingContext context, DrawingLineCap cap)
    {
        Assert.IsInstanceOfType<IStyledStrokeDrawingContext>(context);
        var styled = (IStyledStrokeDrawingContext)context;
        var path = new DrawingPathBuilder().MoveTo(6, 4).LineTo(14, 4).Build();
        Assert.ThrowsExactly<ArgumentNullException>(() => styled.StrokePath(path, Colors.Red, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => styled.StrokePath(null!, Colors.Red, new DrawingStrokeStyle()));
        context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Black);
        styled.StrokePath(path, Colors.Red, new DrawingStrokeStyle(4, cap, DrawingLineJoin.Bevel));
        // Default operations must reset the cap after the styled operation, without Save/Restore.
        context.DrawLine(new Point(6, 10), new Point(14, 10), Colors.White, 4);
        context.StrokePath(new DrawingPathBuilder().MoveTo(6, 16).LineTo(14, 16).Build(), Colors.Blue, 4);
    }
    public static void VerifyStrokeStylePixels(Func<int, int, int> pixel, DrawingLineCap cap)
    {
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(20, 12));
        Assert.AreEqual(cap == DrawingLineCap.Flat ? unchecked((int)0xff000000) : unchecked((int)0xffff0000), pixel(10, 12));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(9, 30));
        Assert.AreEqual(unchecked((int)0xffffffff), pixel(20, 30));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(9, 48));
        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(20, 48));
    }
    public static void DrawPathClipScene(IDrawingContext context, DrawingFillRule rule)
    {
        Assert.IsInstanceOfType<IPathClipDrawingContext>(context);
        var clip = (IPathClipDrawingContext)context;
        var empty = new DrawingPathBuilder().Build();
        Assert.ThrowsExactly<ArgumentNullException>(() => clip.ClipPath(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => clip.ClipPath(empty, (DrawingFillRule)99));
        context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Black);
        // Both figures deliberately left open: clipping uses their filled areas.
        var ring = new DrawingPathBuilder().MoveTo(0, 0).LineTo(16, 0).LineTo(16, 16).LineTo(0, 16)
            .MoveTo(4, 4).LineTo(12, 4).LineTo(12, 12).LineTo(4, 12).Build();
        using (context.Save())
        {
            context.ClipRectangle(new Rect(0, 0, 16, 20));
            context.ConcatTransform(DrawingTransform.Translation(2, 2));
            clip.ClipPath(ring, rule);
            // Later transforms change drawing, not the already-established clip.
            context.ConcatTransform(DrawingTransform.Translation(5, 0));
            context.FillRectangle(new Rect(-20, -20, 60, 60), Colors.Red);
            using (context.Save())
            {
                clip.ClipPath(empty);
                context.FillRectangle(new Rect(-20, -20, 60, 60), Colors.Green);
            }
            // Empty-clip restore should leave the parent path clip intact.
            context.FillRectangle(new Rect(-4, 2, 2, 2), Colors.White);
        }
        context.FillRectangle(new Rect(0, 0, 2, 2), Colors.Blue);
    }
    public static void VerifyPathClipPixels(Func<int, int, int> pixel, DrawingFillRule rule)
    {
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(8, 30));
        Assert.AreEqual(rule == DrawingFillRule.EvenOdd ? unchecked((int)0xff000000) : unchecked((int)0xffff0000), pixel(20, 30));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(34, 30)); // Rectangle intersection.
        Assert.AreEqual(unchecked((int)0xff000000), pixel(2, 30)); // Path clip did not move.
        Assert.AreEqual(unchecked((int)0xffffffff), pixel(8, 15));
        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(2, 2)); // Outer restore; avoid antialiased edges.
    }
    public static void DrawPathScene(IDrawingContext context, DrawingFillRule rule)
    {
        var empty = new DrawingPathBuilder().Build();
        Assert.ThrowsExactly<ArgumentNullException>(() => context.FillPath(null!, Colors.Red));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.FillPath(empty, Colors.Red, (DrawingFillRule)99));
        foreach (var width in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.StrokePath(empty, Colors.Red, width));
        context.FillPath(empty, Colors.Red);
        context.StrokePath(empty, Colors.Red);
        context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Black);
        var ring = new DrawingPathBuilder().MoveTo(2, 2).LineTo(18, 2).LineTo(18, 18).LineTo(2, 18).Close()
            .MoveTo(6, 6).LineTo(14, 6).LineTo(14, 14).LineTo(6, 14).Close().Build();
        context.FillPath(ring, Colors.Red, rule);
        using (context.Save())
        {
            context.ConcatTransform(DrawingTransform.Translation(0, 1));
            context.ClipRectangle(new Rect(0, 0, 20, 4));
            var curve = new DrawingPathBuilder().MoveTo(3, 3).CubicTo(3, 0, 17, 0, 17, 3).LineTo(17, 4).LineTo(3, 4).Close().Build();
            context.FillPath(curve, Colors.Blue);
        }
        context.StrokePath(new DrawingPathBuilder().MoveTo(4, 16).LineTo(10, 16).LineTo(10, 12).Build(), Colors.White, 2);
    }
    public static void VerifyPathPixels(Func<int, int, int> pixel, DrawingFillRule rule)
    {
        Assert.AreEqual(rule == DrawingFillRule.EvenOdd ? unchecked((int)0xff000000) : unchecked((int)0xffff0000), pixel(20, 24));
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(6, 30));
        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(20, 9));
        Assert.AreEqual(unchecked((int)0xffffffff), pixel(14, 48));
        // An open stroked figure must not acquire an implicit closing diagonal.
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(10, 44));
    }
    public static void DrawBooleanPathScene(IDrawingContext context)
    {
        context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Black);

        var topLeft = RectanglePath(1, 1, 6, 4);
        var topRight = RectanglePath(5, 1, 6, 4);
        context.FillPath(topLeft.Combine(topRight, DrawingPathBooleanOperation.Union), Colors.Red);

        var middleOuter = RectanglePath(1, 7, 10, 5);
        var middleHole = RectanglePath(4, 8, 4, 3);
        context.FillPath(middleOuter.Combine(middleHole, DrawingPathBooleanOperation.Difference),
            Colors.Green);

        var bottomLeft = RectanglePath(1, 14, 6, 4);
        var bottomRight = RectanglePath(5, 14, 6, 4);
        context.FillPath(bottomLeft.Combine(bottomRight, DrawingPathBooleanOperation.Xor), Colors.Blue);
    }
    public static void VerifyBooleanPathPixels(Func<int, int, int> pixel)
    {
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(4, 9));
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(20, 9));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(26, 9));

        Assert.AreEqual(unchecked((int)0xff008000), pixel(4, 27));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(10, 27));

        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(6, 48));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(12, 48));
        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(18, 48));
    }
    public static void DrawStrokeOutlinePathScene(IDrawingContext context)
    {
        context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Black);

        var solid = new DrawingPathBuilder()
            .MoveTo(2, 3).LineTo(9, 3).LineTo(9, 7).Build();
        var solidOutline = solid.StrokeToPath(
            new DrawingStrokeStyle(2, DrawingLineCap.Square, DrawingLineJoin.Round), 0.01);
        context.FillPath(solidOutline, Colors.Red);

        var dashed = new DrawingPathBuilder()
            .MoveTo(2, 10).LineTo(18, 10).Build();
        var dashedOutline = dashed.StrokeToPath(
            new DrawingStrokeStyle(2, dashPattern: new[] { 4d, 3d }), 0.01);
        context.FillPath(dashedOutline, Colors.Green, DrawingFillRule.EvenOdd);

        var closed = RectanglePath(3, 14, 14, 4);
        var closedOutline = closed.StrokeToPath(
            new DrawingStrokeStyle(2, join: DrawingLineJoin.Bevel), 0.01);
        context.FillPath(closedOutline, Colors.Blue, DrawingFillRule.EvenOdd);
    }
    public static void VerifyStrokeOutlinePathPixels(Func<int, int, int> pixel)
    {
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(3, 9)); // Square start cap.
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(18, 18)); // Joined vertical arm.
        Assert.AreEqual(unchecked((int)0xff000000), pixel(10, 18));

        Assert.AreEqual(unchecked((int)0xff008000), pixel(8, 30));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(15, 30)); // Dash gap.
        Assert.AreEqual(unchecked((int)0xff008000), pixel(22, 30));

        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(6, 48));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(20, 48)); // Closed-stroke hole.
    }
    public static void DrawConveniencePathScene(IDrawingContext context)
    {
        context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Black);

        var quadratic = new DrawingPathBuilder()
            .MoveTo(1, 7).LineTo(1, 5).QuadraticTo(5, 0, 9, 5).LineTo(9, 7).Close()
            .Build();
        context.FillPath(quadratic, Colors.Red);

        var arcSector = new DrawingPathBuilder()
            .MoveTo(10, 5).ArcTo(13, 5, 3, Math.PI, Math.PI)
            .LineTo(13, 5).Close().Build();
        context.FillPath(arcSector, Colors.Blue);

        var shapes = new DrawingPathBuilder()
            .AddEllipse(new Rect(1, 10, 7, 6))
            .AddRoundedRectangle(new Rect(10, 10, 9, 7), 3)
            .Build();
        context.FillPath(shapes, Colors.Green);
        context.FillPath(new DrawingPathBuilder()
            .AddRoundedRectangle(new Rect(10, 10, 9, 7), 3).Build(), Colors.White);
    }
    public static void VerifyConveniencePathPixels(Func<int, int, int> pixel)
    {
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(10, 12)); // Quadratic arch interior.
        Assert.AreEqual(unchecked((int)0xff000000), pixel(10, 3));

        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(26, 12)); // Arc sector.
        Assert.AreEqual(unchecked((int)0xff000000), pixel(26, 18));

        Assert.AreEqual(unchecked((int)0xff008000), pixel(9, 39)); // Ellipse center.
        Assert.AreEqual(unchecked((int)0xff000000), pixel(2, 30)); // Ellipse corner.

        Assert.AreEqual(unchecked((int)0xffffffff), pixel(28, 39));
        Assert.AreEqual(unchecked((int)0xffffffff), pixel(28, 33)); // Rounded top interior.
        Assert.AreEqual(unchecked((int)0xff000000), pixel(20, 30)); // Rounded corner.
    }
    private static DrawingPath RectanglePath(double x, double y, double width, double height) =>
        new DrawingPathBuilder()
            .MoveTo(x, y).LineTo(x + width, y).LineTo(x + width, y + height)
            .LineTo(x, y + height).Close()
            .Build();
    public static void DrawStateScene(IDrawingContext context)
    {
        context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Black);
        using (context.Save())
        {
            context.ConcatTransform(DrawingTransform.Translation(4, 2));
            context.ConcatTransform(DrawingTransform.Scaling(2, 1));
            context.ClipRectangle(new Rect(0, 0, 3, 8));
            context.ConcatTransform(DrawingTransform.Translation(1, 0));
            context.FillRectangle(new Rect(-10, -10, 30, 30), Colors.Red);
            using (context.Save())
            {
                context.ClipRectangle(Rect.Zero);
                context.FillRectangle(new Rect(-10, -10, 30, 30), Colors.Green);
            }
        }
        context.FillRectangle(new Rect(0, 0, 2, 2), Colors.Blue);
    }
    // Expected pixel positions assume a host scale of (2,3). Test shape interiors, not AA edges.
    public static void VerifyStatePixels(Func<int, int, int> pixel)
    {
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(10, 12));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(22, 12));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(4, 12));
        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(2, 2));
    }
    public static void DrawImagePixelScene(IDrawingContext context)
    {
        Assert.IsInstanceOfType<IImageSamplingDrawingContext>(context);
        var images = (IImageSamplingDrawingContext)context;
        context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Blue);

        // Magenta/cyan sentinel columns sit immediately outside the requested source rectangle.
        // Nearest sampling must never admit either sentinel into the fractional destination.
        var cropped = DrawingImage.FromRgba32(4, 2, new byte[]
        {
            255, 0, 255, 255, 255, 0, 0, 255, 0, 255, 0, 255, 0, 255, 255, 255,
            255, 0, 255, 255, 0, 0, 255, 255, 255, 255, 0, 255, 0, 255, 255, 255
        });
        images.DrawImage(cropped, new Rect(1, 0, 2, 2), new Rect(1.25, 0.75, 7.5, 5.5),
            ImageSampling.Nearest);
        Assert.IsInstanceOfType<IImageBrushDrawingContext>(context);
        ((IImageBrushDrawingContext)context).FillRectangle(new Rect(1.25, 8, 7.5, 5.5),
            new DrawingImageBrush(cropped, new Rect(1, 0, 2, 2), ImageStretch.Fill,
                DrawingImageTileMode.None, DrawingImageTileMode.None, ImageSampling.Nearest));

        // A transparent red texel must be black after premultiplication. Interpolating it toward
        // opaque red over blue should preserve red+blue energy instead of producing a dark fringe.
        var alphaEdge = DrawingImage.FromRgba32(2, 1, new byte[]
        {
            255, 0, 0, 0,
            255, 0, 0, 255
        });
        images.DrawImage(alphaEdge, new Rect(0, 0, 2, 1), new Rect(10.25, 0.75, 5.5, 5.5),
            ImageSampling.Linear);
    }
    public static void VerifyImagePixelScene(Func<int, int, int> pixel)
    {
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(6, 6));
        Assert.AreEqual(unchecked((int)0xff00ff00), pixel(14, 6));
        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(6, 15));
        Assert.AreEqual(unchecked((int)0xffffff00), pixel(14, 15));
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(6, 28));
        Assert.AreEqual(unchecked((int)0xff00ff00), pixel(14, 28));
        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(6, 37));
        Assert.AreEqual(unchecked((int)0xffffff00), pixel(14, 37));

        var mixed = false;
        for (var x = 21; x <= 31; x++)
        {
            var color = pixel(x, 10);
            var alpha = (color >> 24) & 255;
            var red = (color >> 16) & 255;
            var green = (color >> 8) & 255;
            var blue = color & 255;
            Assert.IsTrue(alpha >= 254, $"Linear alpha edge changed opaque target alpha at x={x}: {alpha}.");
            Assert.IsTrue(green <= 2, $"Linear alpha edge introduced green at x={x}: {green}.");
            Assert.IsTrue(red + blue >= 248, $"Linear alpha edge produced a dark fringe at x={x}: R={red}, B={blue}.");
            if (red >= 20 && blue >= 20) mixed = true;
        }
        Assert.IsTrue(mixed, "Linear sampling did not produce a measurable transition pixel.");
    }
    public static void DrawImageBrushTransformClipScene(IDrawingContext context)
    {
        Assert.IsInstanceOfType<IImageBrushDrawingContext>(context);
        Assert.IsInstanceOfType<IPathClipDrawingContext>(context);
        var images = (IImageBrushDrawingContext)context;
        context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Black);

        var white = DrawingImage.FromRgba32(1, 1, new byte[] { 255, 255, 255, 255 });
        var seamless = new DrawingImageBrush(white, ImageStretch.None,
            DrawingImageTileMode.Repeat, DrawingImageTileMode.Mirror, ImageSampling.Nearest);
        using (context.Save())
        {
            context.ConcatTransform(new DrawingTransform(1.25, 0, 0, 0.75, 0.5, 0.5));
            context.ClipRectangle(new Rect(0, 0, 8, 4));
            images.FillRectangle(new Rect(-1, -1, 10, 6), seamless);
        }

        var stripes = DrawingImage.FromRgba32(2, 1, new byte[]
        {
            255, 0, 0, 255,
            0, 0, 255, 255
        });
        var mirrored = new DrawingImageBrush(stripes, ImageStretch.None,
            DrawingImageTileMode.Mirror, DrawingImageTileMode.Repeat, ImageSampling.Nearest);
        var ring = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(8, 0).LineTo(8, 8).LineTo(0, 8).Close()
            .MoveTo(3, 2).LineTo(5, 2).LineTo(5, 6).LineTo(3, 6).Close()
            .Build();
        using (context.Save())
        {
            context.ConcatTransform(new DrawingTransform(1.25, 0, 0, 0.75, 0.5, 6));
            images.FillPath(ring, new Rect(0, 0, 8, 8), mirrored, DrawingFillRule.EvenOdd);
        }

        context.FillRectangle(new Rect(15, 18, 2, 1), Colors.Green);
    }
    public static void VerifyImageBrushTransformClipPixels(Func<int, int, int> pixel)
    {
        // The transformed clip covers device x=[1,21], y=[1.5,10.5]. Every interior pixel
        // crosses several fractional tile boundaries and must remain fully opaque white.
        // Exclude the one-device-pixel antialias ring at the transformed outer clip.
        for (var y = 3; y <= 8; y++)
            for (var x = 3; x <= 19; x++)
                Assert.AreEqual(unchecked((int)0xffffffff), pixel(x, y), $"Image tile seam at ({x},{y}).");
        Assert.AreEqual(unchecked((int)0xff000000), pixel(22, 6), "Rectangle clip leaked outside its transformed bounds.");

        // At local y=4, the mirror sequence is blue/red | hole | blue/red.
        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(4, 27));
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(7, 27));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(10, 27));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(12, 27));
        Assert.AreEqual(unchecked((int)0xff0000ff), pixel(15, 27));
        Assert.AreEqual(unchecked((int)0xffff0000), pixel(17, 27));
        Assert.AreEqual(unchecked((int)0xff000000), pixel(22, 27), "Path clip leaked outside the outer figure.");
        Assert.AreEqual(unchecked((int)0xff008000), pixel(31, 55), "Transform or clip leaked after Save/Restore.");
    }
    public static void VerifyScopes(IDrawingSession session)
    {
        var context = session.Context;
        var outer = context.Save();
        var inner = context.Save();
        Assert.ThrowsExactly<InvalidOperationException>(() => outer.Dispose());
        inner.Dispose(); outer.Dispose(); outer.Dispose();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.ConcatTransform(default));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.ClipRectangle(new Rect(0, 0, -1, 2)));
        var abandoned = context.Save();
        context.ClipRectangle(Rect.Zero);
        session.Dispose();
        abandoned.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => context.Save());
        Assert.ThrowsExactly<ObjectDisposedException>(() => context.ClipRectangle(Rect.Zero));
        Assert.ThrowsExactly<ObjectDisposedException>(() => context.ConcatTransform(DrawingTransform.Identity));
        if (context is IPathClipDrawingContext pathClip)
            Assert.ThrowsExactly<ObjectDisposedException>(() => pathClip.ClipPath(new DrawingPathBuilder().Build()));
    }
    public static void VerifyGeometry(IDrawingContext context)
    {
        foreach (var bounds in new[]
        {
            new Rect(double.NaN, 0, 1, 1), new Rect(0, double.PositiveInfinity, 1, 1),
            new Rect(0, 0, -1, 1), new Rect(0, 0, 1, -1),
            new Rect(0, 0, double.NaN, 1), new Rect(0, 0, 1, double.PositiveInfinity),
            new Rect(double.MaxValue, 0, double.MaxValue, 1),
            new Rect(0, double.MaxValue, 1, double.MaxValue)
        })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.FillRectangle(bounds, Colors.Red));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.FillEllipse(bounds, Colors.Red));
        }
        foreach (var width in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.DrawLine(new Point(1, 1), new Point(5, 5), Colors.Red, width));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.DrawLine(new Point(double.NaN, 0), new Point(1, 1), Colors.Red));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.DrawLine(new Point(0, 0), new Point(1, double.NegativeInfinity), Colors.Red));
        context.FillRectangle(new Rect(0, 0, 0, 5), Colors.Red);
        context.FillEllipse(new Rect(0, 0, 5, 0), Colors.Red);
        // Failed validation must leave the backend usable.
        context.FillRectangle(new Rect(1, 1, 4, 4), Colors.Red);
        context.FillEllipse(new Rect(2, 2, 2, 2), Colors.Blue);
        context.DrawLine(new Point(-2, 2), new Point(8, 2), Colors.White, 1);
    }
}
