using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct2D;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class MultilineTextGeometryTests
{
    [TestMethod]
    public void NativeRightEdgePreservesOverflowBeyondFloatPrecision()
    {
        const double width = 192;
        const double reportedRight = 192.000003814697265625;
        var outside = (double)MathF.BitIncrement((float)width);
        Assert.IsGreaterThan(width, reportedRight);
        Assert.AreEqual(width, DirectWriteTextLayout.NormalizeNativeRightEdge(reportedRight, width));
        Assert.AreEqual(outside, DirectWriteTextLayout.NormalizeNativeRightEdge(outside, width));
        Assert.AreEqual(191.75, DirectWriteTextLayout.NormalizeNativeRightEdge(191.75, width));
        Assert.AreEqual(reportedRight, DirectWriteTextLayout.NormalizeNativeRightEdge(reportedRight, double.PositiveInfinity));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NativeLineBoundsStillReportRealWidthAndHeightOverflow(bool explicitLineHeight)
    {
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        using var session = backend.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero));
        var context = (IMultilineTextGeometryContext)session.Context;
        var style = new FontDescriptor("Arial", 16);
        using var fits = Layout(192, 40);
        using var tooNarrow = Layout(8, 40);
        using var tooShort = Layout(192, 1);

        Assert.IsFalse(fits.Metrics.HasOverflow);
        Assert.AreEqual(1, fits.Metrics.LineCount);
        Assert.IsTrue(tooNarrow.Metrics.HasOverflow);
        Assert.IsGreaterThan(8d, tooNarrow.Metrics.Lines.Single().Width);
        Assert.IsTrue(tooShort.Metrics.HasOverflow);
        Assert.AreEqual(0, tooShort.Metrics.LineCount);

        TextLayout Layout(double width, double height) => context.CreateTextLayout(new(
            "\u202EABC 12\u202C 中", style, new Size(width, height),
            lineHeight: explicitLineHeight ? 24 : null, direction: TextLayoutDirection.RightToLeft));
    }

    [TestMethod]
    public void FrameFormatsShareImmutableSettingsAndKeepExplicitLineSpacingPrivate()
    {
        using var graphics = new Direct3D11Device();
        using var native = new D2DDevice(graphics);
        using var formats = new DirectWriteTextLayout.FormatPool(native);
        var style = new FontDescriptor("Arial", 20);
        using var first = formats.Acquire(new("one", style), false, TextLayoutWrapping.NoWrap);
        using var second = formats.Acquire(new("two", style, new Size(300, 50)), false, TextLayoutWrapping.NoWrap);
        Assert.AreSame(first.Format, second.Format);
        using var right = formats.Acquire(new("two", style), true, TextLayoutWrapping.NoWrap);
        Assert.AreNotSame(first.Format, right.Format);
        using var end = formats.Acquire(new("two", style, alignment: TextLayoutAlignment.End), false, TextLayoutWrapping.NoWrap);
        Assert.AreNotSame(first.Format, end.Format);
        using var language = formats.Acquire(new("two", style, language: "ar"), false, TextLayoutWrapping.NoWrap);
        Assert.AreNotSame(first.Format, language.Format);
        using var spacing = formats.Acquire(new("two", style, lineHeight: 30), false, TextLayoutWrapping.NoWrap);
        using var otherSpacing = formats.Acquire(new("two", style, lineHeight: 30), false, TextLayoutWrapping.NoWrap);
        Assert.AreNotSame(first.Format, spacing.Format);
        Assert.AreNotSame(spacing.Format, otherSpacing.Format);
    }

    [TestMethod]
    public void FractionalLinesUseTheirExactBottomForLayoutAndHeightConstraints()
    {
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        using var session = backend.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero));
        var geometry = (IMultilineTextGeometryContext)session.Context;
        const string text = "שלום 123 (abc)\nمرحبا سلام\nDevanagari: क्षि हिन्दी";
        // Three native lines of this height round down when accumulated in float.
        const double lineHeight = 19.867422103881836;
        var font = new FontDescriptor("Arial", 14);
        var bottom = 3 * lineHeight;
        foreach (var height in new[] { double.PositiveInfinity, bottom, Math.BitDecrement(bottom) })
        {
            using var layout = geometry.CreateTextLayout(new(text, font, new Size(double.PositiveInfinity, height),
                TextLayoutWrapping.Wrap, lineHeight: lineHeight));
            int count = height < bottom ? 2 : 3;
            Assert.AreEqual(count, layout.Metrics.LineCount);
            Assert.AreEqual(count < 3, layout.Metrics.HasOverflow);
            Assert.AreEqual(count * lineHeight, layout.Metrics.Size.Height);
            for (int i = 0; i < count; i++)
            {
                var line = layout.Metrics.Lines[i];
                Assert.AreEqual(i * lineHeight, line.Top);
                Assert.AreEqual(lineHeight, line.Height);
                Assert.AreEqual(line.Top, geometry.GetCaretBounds(layout, line.TextStart).Y);
            }
        }
    }

    [TestMethod]
    public void BoundedSingleLineRetainsAlignmentAndCaretGeometry()
    {
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        using var session = backend.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero));
        var geometry = (IMultilineTextGeometryContext)session.Context;
        foreach (var text in new[] { "abc xyz", "אבג דהו", "abc אבג xyz" })
            foreach (var alignment in new[] { TextLayoutAlignment.Start, TextLayoutAlignment.Center, TextLayoutAlignment.End })
            {
                var style = new FontDescriptor("Arial", 20);
                using var direct = geometry.CreateTextLayout(new(text, style, new Size(400, 80),
                    alignment: alignment));
                var line = direct.Metrics.Lines.Single();
                // Explicit line spacing uses the paragraph/visible-line path.
                using var paragraph = geometry.CreateTextLayout(new(text, style, new Size(400, 80),
                    alignment: alignment, lineHeight: line.Height));
                var reference = paragraph.Metrics.Lines.Single();
                Assert.AreEqual(reference.Left, line.Left, 0.01);
                Assert.AreEqual(reference.Width, line.Width, 0.01);
                Assert.AreEqual(reference.Baseline, line.Baseline, 0.01);
                Assert.IsFalse(line.IsTrimmed);
                for (var i = 0; i <= text.Length; i++)
                {
                    var caret = new TextCaretPosition(i);
                    Assert.AreEqual(geometry.GetCaretBounds(paragraph, caret).X,
                        geometry.GetCaretBounds(direct, caret).X, 0.01);
                }
            }
    }

    [TestMethod]
    public void UnconstrainedRtlCenterAndEndLayoutsRetainFiniteNativeCaretAdvances()
    {
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        using var session = backend.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero));
        var geometry = (IMultilineTextGeometryContext)session.Context;
        foreach (var direction in new[] { TextLayoutDirection.LeftToRight, TextLayoutDirection.RightToLeft })
            foreach (var alignment in new[] { TextLayoutAlignment.Start, TextLayoutAlignment.Center, TextLayoutAlignment.End })
            {
                using var layout = geometry.CreateTextLayout(new(direction == TextLayoutDirection.RightToLeft ? "אבגד " : "abcd ",
                    new FontDescriptor("Arial", 24), alignment: alignment, direction: direction));
                Assert.IsTrue(layout.Metrics.Size.Width > 30 && layout.Metrics.Size.Width < 200);
                var first = geometry.GetCaretBounds(layout, new TextCaretPosition(0));
                var second = geometry.GetCaretBounds(layout, new TextCaretPosition(1));
                Assert.IsTrue(Math.Abs(first.X - second.X) > 1);
                Assert.IsTrue(first.X >= -0.01 && first.X <= 200);
                var whitespace = geometry.GetCaretBounds(layout, new TextCaretPosition(4));
                var end = geometry.GetCaretBounds(layout, new TextCaretPosition(5, TextCaretAffinity.Upstream));
                Assert.IsTrue(Math.Abs(whitespace.X - end.X) > 1);
            }
    }

    [TestMethod]
    public void GpuEditorMovesThroughMixedVisualRunsAndCollapsesRtlSelection()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var box = new DrawingTextBox { Text = "abc אבג xyz", TextStyle = new FontDescriptor("Arial", 24) };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 600, 60)); box.Arrange(new Rect(0, 0, 600, 60)); scene.OnGotFocus(EventArgs.Empty);
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        using var session = backend.BeginGpuDraw(Info(1.5), new(1, TimeSpan.Zero, TimeSpan.Zero));
        box.Selection = new TextSelection(0, 0); Paint();
        var previous = box.CaretBounds!.Value.X;
        var reversed = false;
        for (var i = 0; i < 10; i++)
        {
            var offset = box.CaretPosition.TextPosition;
            scene.OnKeyDown(new KeyEventArgs(Key.Right)); Paint();
            Assert.IsTrue(box.CaretBounds!.Value.X > previous);
            reversed |= box.CaretPosition.TextPosition < offset;
            previous = box.CaretBounds.Value.X;
        }
        Assert.IsTrue(reversed);
        box.Text = "אבגד"; box.Selection = new TextSelection(0, 0); Paint();
        scene.OnKeyDown(new KeyEventArgs(Key.Left, ModifierKeys.Shift));
        scene.OnKeyDown(new KeyEventArgs(Key.Left, ModifierKeys.Shift));
        Assert.AreEqual(new TextSelection(0, 2), box.Selection,
            $"start={box.Selection.Start}, length={box.Selection.Length}, caret={box.CaretPosition}");
        scene.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreEqual(0, box.CaretPosition.TextPosition);
        void Paint() => PaintElement(box);
        void PaintElement(IDrawingElement element)
        {
            element.Draw(session.Context);
            if (element is IDrawingContainer container)
                foreach (var child in container.Children) PaintElement(child);
        }
    }

    [TestMethod]
    public void DrawingTextBoxUsesGpuGeometryForWrappedNavigationAndComposition()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var box = new DrawingTextBox { AcceptsReturn = true, Wrapping = TextLayoutWrapping.Wrap,
            Text = "abcdefghijk\r\nمرحبا بالعالم\r\n最后一行", LineHeight = 24, TextStyle = new FontDescriptor(fontSize: 20) };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 90, 130)); box.Arrange(new Rect(0, 0, 90, 130)); scene.OnGotFocus(EventArgs.Empty);
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        using var session = backend.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero));
        box.Selection = new MicroSugar.Mxui.Input.TextSelection(0, 0); Paint();
        scene.OnKeyDown(new KeyEventArgs(Key.End)); Paint();
        var end = box.CaretPosition;
        Assert.AreEqual(TextCaretAffinity.Upstream, end.Affinity);
        var y = box.CaretBounds!.Value.Y;
        scene.OnKeyDown(new KeyEventArgs(Key.Right)); Paint();
        Assert.AreEqual(end.TextPosition, box.CaretPosition.TextPosition);
        Assert.IsTrue(box.CaretBounds!.Value.Y > y);
        scene.OnTextComposition(new TextCompositionEventArgs("中文\n预览")); Paint();
        Assert.IsTrue(box.TryGetSemanticTextEditingGeometry(out var geometry));
        Assert.IsTrue(geometry.LineStarts.Count > 3);
        Assert.IsTrue(geometry.GetVisibleRangeBounds(0, geometry.Text.Length).Count > 0);
        scene.OnTextInput(new TextInputEventArgs("中文\n提交")); Paint();
        Assert.IsTrue(box.Text.Contains("中文\n提交"));
        void Paint() => PaintElement(box);
        void PaintElement(IDrawingElement element)
        {
            element.Draw(session.Context);
            if (element is IDrawingContainer container)
                foreach (var child in container.Children) PaintElement(child);
        }
    }

    [TestMethod]
    public void SoftWrapAffinityRoundTripsOnTheChosenVisualLine()
    {
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        using var session = backend.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero));
        var geometry = (IMultilineTextGeometryContext)session.Context;
        using var layout = geometry.CreateTextLayout(new("abcdefghijklmnopqrstuvwxyz", new FontDescriptor("Arial", 20),
            new Size(55, 160), TextLayoutWrapping.Wrap));
        Assert.IsTrue(layout.Metrics.LineCount >= 2);
        var boundary = layout.Metrics.Lines[1].TextStart;
        Assert.AreEqual(boundary, layout.Metrics.Lines[0].TextLength);
        var previous = geometry.GetCaretBounds(layout, new TextCaretPosition(boundary, TextCaretAffinity.Upstream));
        var following = geometry.GetCaretBounds(layout, new TextCaretPosition(boundary));
        Assert.AreEqual(layout.Metrics.Lines[0].Top, previous.Y, 0.001);
        Assert.AreEqual(layout.Metrics.Lines[1].Top, following.Y, 0.001);
        Assert.IsTrue(previous.X > following.X);
        var previousHit = geometry.HitTestText(layout, new(previous.X - 0.1, previous.Y + previous.Height / 2));
        var followingHit = geometry.HitTestText(layout, new(following.X + 0.1, following.Y + following.Height / 2));
        Assert.AreEqual(new TextCaretPosition(boundary, TextCaretAffinity.Upstream), previousHit.Position);
        Assert.AreEqual(new TextCaretPosition(boundary), followingHit.Position);
        Assert.AreEqual(0, previousHit.LineIndex);
        Assert.AreEqual(1, followingHit.LineIndex);
        Assert.AreEqual(following.Y, geometry.GetCaretBounds(layout, boundary).Y, 0.001);
        var range = geometry.GetTextRangeBounds(layout, boundary - 1, 2);
        Assert.AreEqual(2, range.Select(rect => Math.Round(rect.Y, 2)).Distinct().Count());
    }

    [TestMethod]
    public void ParagraphSeparatorsEmptyLinesAndGraphemesRemainDistinct()
    {
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        using var session = backend.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero));
        var geometry = (IMultilineTextGeometryContext)session.Context;
        const string text = "abc\r\n\r\nمرحبا بالعالم\nA😀e\u0301";
        using var layout = geometry.CreateTextLayout(new(text, new FontDescriptor("Arial", 20), new Size(400, 160)));
        Assert.AreEqual(4, layout.Metrics.LineCount);
        var empty = layout.Metrics.Lines[1];
        var emptyCaret = geometry.GetCaretBounds(layout, new TextCaretPosition(empty.TextStart, TextCaretAffinity.Upstream));
        Assert.AreEqual(empty.Top, emptyCaret.Y, 0.001);
        Assert.AreEqual(1, geometry.HitTestText(layout, new(20, empty.Top + empty.Height / 2)).LineIndex);
        Assert.AreEqual(0, geometry.GetTextRangeBounds(layout, 3, 2).Count);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => geometry.GetCaretBounds(layout, 4));
        var arabic = layout.Metrics.Lines[2];
        var start = geometry.GetCaretBounds(layout, arabic.TextStart);
        var end = geometry.GetCaretBounds(layout, arabic.TextStart + arabic.TextLength);
        Assert.IsTrue(start.X > end.X);
        Assert.AreEqual(arabic.Top, start.Y, 0.001);
        var tail = layout.Metrics.Lines[3].TextStart;
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => geometry.GetCaretBounds(layout, tail + 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => geometry.GetTextRangeBounds(layout, tail + 3, 1));
        Assert.AreEqual(3, geometry.GetTextRangeBounds(layout, 0, text.Length).Select(rect => Math.Round(rect.Y, 2)).Distinct().Count());
    }

    [TestMethod]
    public void BidiBoundaryKeepsBothNativeSidesAndDisjointSelection()
    {
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        using var session = backend.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero));
        var geometry = (IMultilineTextGeometryContext)session.Context;
        using var layout = geometry.CreateTextLayout(new("ab אבג cd", new FontDescriptor("Arial", 20), new Size(300, 80)));
        var before = geometry.GetCaretBounds(layout, new TextCaretPosition(3, TextCaretAffinity.Upstream));
        var after = geometry.GetCaretBounds(layout, new TextCaretPosition(3));
        Assert.IsTrue(Math.Abs(before.X - after.X) > 5);
        Assert.AreEqual(new TextCaretPosition(3, TextCaretAffinity.Upstream),
            geometry.HitTestText(layout, new(before.X - 0.1, before.Height / 2)).Position);
        Assert.AreEqual(new TextCaretPosition(3),
            geometry.HitTestText(layout, new(after.X - 0.1, after.Height / 2)).Position);
        var ranges = geometry.GetTextRangeBounds(layout, 0, 4).OrderBy(rect => rect.X).ToArray();
        Assert.IsTrue(ranges.Length >= 2);
        Assert.IsTrue(ranges.Zip(ranges.Skip(1), (left, right) => right.X - left.Right).Any(gap => gap > 1));
    }

    [TestMethod]
    public void OutsideHiddenTrimmedDisposedAndForeignQueriesAreExplicit()
    {
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        using var other = new Direct2DGpuDrawingBackend((_, _) => { });
        using var session = backend.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero));
        using var otherSession = other.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero));
        var geometry = (IMultilineTextGeometryContext)session.Context;
        using var layout = geometry.CreateTextLayout(new("abc\ndef", new FontDescriptor("Arial", 20), new Size(200, 80)));
        var above = geometry.HitTestText(layout, new(-double.MaxValue, -100));
        var below = geometry.HitTestText(layout, new(double.MaxValue, 500));
        Assert.AreEqual(0, above.LineIndex); Assert.IsFalse(above.IsInside);
        Assert.AreEqual(1, below.LineIndex); Assert.AreEqual(7, below.Position.TextPosition); Assert.IsFalse(below.IsInside);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => geometry.HitTestText(layout, new(double.NaN, 0)));
        Assert.ThrowsExactly<ArgumentException>(() => ((IMultilineTextGeometryContext)otherSession.Context).HitTestText(layout, Point.Zero));
        using var hidden = geometry.CreateTextLayout(new("abc\ndef", maxLines: 1));
        Assert.ThrowsExactly<NotSupportedException>(() => geometry.GetCaretBounds(hidden, 5));
        Assert.ThrowsExactly<NotSupportedException>(() => geometry.GetTextRangeBounds(hidden, 0, 7));
        using var untrimmed = geometry.CreateTextLayout(new("abc", trimming: TextLayoutTrimming.CharacterEllipsis));
        Assert.AreEqual(0, geometry.HitTestText(untrimmed, Point.Zero).LineIndex);
        using var trimmed = geometry.CreateTextLayout(new("abcdefghi", new FontDescriptor("Arial", 20), new Size(24, 40), trimming: TextLayoutTrimming.CharacterEllipsis));
        Assert.IsTrue(trimmed.Metrics.Lines[0].IsTrimmed);
        Assert.ThrowsExactly<NotSupportedException>(() => geometry.HitTestText(trimmed, Point.Zero));
        layout.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => geometry.HitTestText(layout, Point.Zero));
        using var empty = geometry.CreateTextLayout(new(""));
        Assert.AreEqual(-1, geometry.HitTestText(empty, Point.Zero).LineIndex);
        Assert.AreEqual(0d, geometry.GetCaretBounds(empty, new TextCaretPosition(0)).Y);
        using var trailingBreak = geometry.CreateTextLayout(new("abc\n", new FontDescriptor("Arial", 20)));
        Assert.AreEqual(2, trailingBreak.Metrics.LineCount);
        Assert.AreEqual(trailingBreak.Metrics.Lines[1].Top, geometry.GetCaretBounds(trailingBreak, 4).Y, 0.001);
    }

    [TestMethod]
    public void NewQueriesKeepHostGenerationAndThreadOwnership()
    {
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        TextLayout layout;
        using (var session = backend.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero)))
            layout = ((IMultilineTextGeometryContext)session.Context).CreateTextLayout(new("abc\ndef"));
        using (layout)
        {
            using var session = backend.BeginGpuDraw(new(new Size(640, 200), 640, 200, 1, 2), new(2, TimeSpan.Zero, TimeSpan.Zero));
            var geometry = (IMultilineTextGeometryContext)session.Context;
            Assert.ThrowsExactly<InvalidOperationException>(() => geometry.GetCaretBounds(layout, new TextCaretPosition(0)));
            Assert.ThrowsExactly<InvalidOperationException>(() => geometry.HitTestText(layout, Point.Zero));
            Assert.ThrowsExactly<InvalidOperationException>(() => geometry.GetTextRangeBounds(layout, 0, 3));
            using var current = geometry.CreateTextLayout(new("abc\ndef"));
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { geometry.HitTestText(current, Point.Zero); } catch (Exception error) { failure = error; }
            });
            thread.Start(); thread.Join();
            Assert.IsInstanceOfType<InvalidOperationException>(failure);
        }
    }

    [TestMethod]
    public void SelectionAndCaretUseLogicalCoordinatesWithTransformAndHighDpi()
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        Rect selected;
        using (var session = backend.BeginGpuDraw(Info(1.5), new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            var geometry = (IMultilineTextGeometryContext)session.Context;
            using var layout = geometry.CreateTextLayout(new("abc\ndef", new FontDescriptor("Arial", 20), new Size(200, 80), lineHeight: 32));
            selected = geometry.GetTextRangeBounds(layout, 4, 3).Single();
            Assert.AreEqual(32d, geometry.GetCaretBounds(layout, 4).Y, 0.001);
            var before = geometry.GetCaretBounds(layout, 5);
            using (geometry.Save())
            {
                geometry.ConcatTransform(DrawingTransform.Translation(20, 10));
                Assert.AreEqual(before, geometry.GetCaretBounds(layout, new TextCaretPosition(5)));
                geometry.FillRectangle(selected, Media.Colors.Blue);
                geometry.DrawTextLayout(layout, Point.Zero, Media.Colors.White);
            }
        }
        Assert.IsNotNull(output);
        var pixels = GpuPixelProbe.Read(device, output);
        var x = (int)Math.Floor((selected.X + selected.Width / 2 + 20) * 1.5);
        var y = (int)Math.Floor((selected.Y + selected.Height - 2 + 10) * 1.5);
        var pixel = (y * 960 + x) * 4;
        Assert.AreEqual((byte)255, pixels[pixel]);
        Assert.AreEqual((byte)255, pixels[pixel + 3]);
    }

    [TestMethod]
    public void LetterSpacingWidensLinesAndFeaturesApplyToNativeLayouts()
    {
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        using var session = backend.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero));
        var geometry = (IMultilineTextGeometryContext)session.Context;
        var style = new FontDescriptor("Arial", 20);
        using var plain = geometry.CreateTextLayout(new("abcd", style));
        using var spaced = geometry.CreateTextLayout(new("abcd", style.WithTypography(FontStretch.Normal, 3, null)));
        Assert.AreEqual(plain.Metrics.Size.Width + 4 * 3, spaced.Metrics.Size.Width, .5);
        using var wrapped = geometry.CreateTextLayout(new("abcd abcd", style.WithTypography(FontStretch.Condensed, 3, FontFeatureCollection.Parse("liga=0, kern=0")),
            new Size(spaced.Metrics.Size.Width + 2, 200), TextLayoutWrapping.Wrap));
        Assert.AreEqual(2, wrapped.Metrics.LineCount);
        Assert.IsTrue(geometry.GetCaretBounds(wrapped, 4).X > plain.Metrics.Size.Width);
    }

    [TestMethod]
    public void LeftToRightTrimmingReportsIsTrimmedOnlyWhenTruncated()
    {
        using var backend = new Direct2DGpuDrawingBackend((_, _) => { });
        using var session = backend.BeginGpuDraw(Info(), new(1, TimeSpan.Zero, TimeSpan.Zero));
        var geometry = (IMultilineTextGeometryContext)session.Context;
        var style = new FontDescriptor("Arial", 20);
        const string text = "DirectWrite left-to-right trimming check";

        foreach (var trimming in new[] { TextLayoutTrimming.CharacterEllipsis, TextLayoutTrimming.WordEllipsis })
        {
            using var truncated = geometry.CreateTextLayout(new(text, style, new Size(90, 40),
                TextLayoutWrapping.NoWrap, trimming: trimming, direction: TextLayoutDirection.LeftToRight));
            Assert.AreEqual(1, truncated.Metrics.LineCount);
            Assert.IsTrue(truncated.Metrics.Lines[0].IsTrimmed, $"Expected IsTrimmed=true for {trimming} when width is insufficient.");

            using var fits = geometry.CreateTextLayout(new(text, style, new Size(600, 40),
                TextLayoutWrapping.NoWrap, trimming: trimming, direction: TextLayoutDirection.LeftToRight));
            Assert.AreEqual(1, fits.Metrics.LineCount);
            Assert.IsFalse(fits.Metrics.Lines[0].IsTrimmed, $"Expected IsTrimmed=false for {trimming} when width is sufficient.");
        }
    }

    private static RenderSurfaceInfo Info(double scale = 1)
        => new(new Size(640, 200), (int)(640 * scale), (int)(200 * scale), scale, 1);
}
