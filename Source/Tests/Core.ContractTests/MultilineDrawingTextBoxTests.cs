using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class MultilineDrawingTextBoxTests
{
    [TestMethod]
    public void VerticalDragKeepsItsAnchorAndStopsScrollingOnRelease()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { AcceptsReturn = true,
            Text = string.Join("\n", Enumerable.Range(0, 20).Select(index => $"row{index:00}")), LineHeight = 24 };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 120, 70)); box.Arrange(new Rect(0, 0, 120, 70)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        TestSnapshots.Capture(120, 70, drawingContext =>
        {
            box.Selection = new TextSelection(0, 0); Paint();
            scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 8)); Paint();
            scene.OnPointerMoved(Pointer(PointerPhase.Moved, 100)); Paint();
            var first = box.Selection;
            for (var frame = 0; frame < 5; frame++)
            { scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(50)); Paint(); }
            Assert.AreEqual(first.Start, box.Selection.Start);
            Assert.IsTrue(box.Selection.Length > first.Length);
            scene.OnPointerReleased(Pointer(PointerPhase.Released, 100)); Paint();
            var released = box.Selection;
            Assert.IsFalse(box.AdvancePointerAutoScroll(TimeSpan.FromMilliseconds(50)));
            scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(50)); Paint();
            Assert.AreEqual(released, box.Selection);
            void Paint() => box.DrawTemplateContent(drawingContext);
            static PointerEventArgs Pointer(PointerPhase phase, double y) => new(phase, PointerDeviceType.Mouse)
                { X = 7, Y = y, Button = MouseButton.Left, PointerId = 1 };
        });
    }

    [TestMethod]
    public void ParagraphAlignmentAndGeometryRefreshFollowEditorProperties()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { AcceptsReturn = true, Text = "abc\nxyz", LineHeight = 24 };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 180, 100)); box.Arrange(new Rect(0, 0, 180, 100)); scene.OnGotFocus(EventArgs.Empty);
        TestSnapshots.Capture(180, 100, drawingContext =>
        {
            box.Selection = new TextSelection(0, 0); Paint();
            var start = box.CaretBounds!.Value;
            box.TextAlignment = TextLayoutAlignment.End; Paint();
            Assert.IsTrue(box.CaretBounds!.Value.X > start.X + 100);
            Assert.IsTrue(box.TryGetSemanticTextGeometry(out var before));
            box.LineHeight = 32; Paint();
            Assert.IsTrue(box.TryGetSemanticTextGeometry(out var after));
            Assert.IsTrue(after.Version > before.Version);
            Assert.IsTrue(after.TryGetCaretBounds(0, out var caret));
            Assert.AreEqual(32d, caret.Height);
            Assert.IsTrue(box.SetSemanticSelection(4, 4)); Paint();
            Assert.AreEqual(TextCaretAffinity.Downstream, box.CaretPosition.Affinity);
            Assert.AreEqual(32d, box.CaretBounds!.Value.Y - start.Y);
            void Paint() => box.DrawTemplateContent(drawingContext);
        });
    }

    [TestMethod]
    public void NativeGeometryNavigatesVisualLinesAndKeepsPreferredColumn()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { AcceptsReturn = true, Text = "abcd\r\nx\r\nabcd", LineHeight = 24 };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 180, 100)); box.Arrange(new Rect(0, 0, 180, 100)); scene.OnGotFocus(EventArgs.Empty);
        TestSnapshots.Capture(180, 100, drawingContext =>
        {
            box.Selection = new TextSelection(3, 0); Paint();
            Press(Key.Down); Assert.AreEqual(7, box.CaretPosition.TextPosition);
            Press(Key.Down); Assert.AreEqual(12, box.CaretPosition.TextPosition);
            Press(Key.Up, ModifierKeys.Shift); Assert.AreEqual(new TextSelection(7, 5), box.Selection);
            Press(Key.Home); Assert.AreEqual(6, box.CaretPosition.TextPosition);
            Press(Key.End); Assert.AreEqual(7, box.CaretPosition.TextPosition);
            Press(Key.End, ModifierKeys.Ctrl); Assert.AreEqual(13, box.CaretPosition.TextPosition);
            Assert.IsTrue(box.TryGetSemanticTextGeometry(out var geometry));
            CollectionAssert.AreEqual(new[] { 0, 6, 9 }, geometry.LineStarts.ToArray());
            Assert.AreEqual(9, geometry.HitTest(new Point(geometry.ClipBounds.Left, geometry.ClipBounds.Top + 49)));
            void Paint() => box.DrawTemplateContent(drawingContext);
            void Press(Key key, ModifierKeys modifiers = ModifierKeys.None)
            { scene.OnKeyDown(new KeyEventArgs(key, modifiers)); Paint(); }
        });
    }

    [TestMethod]
    public void SoftWrapHasTwoCaretSidesAndSelectionsSpanActualVisualLines()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { AcceptsReturn = true, Wrapping = TextLayoutWrapping.Wrap,
            Text = "abcdefghijklmnopqrstuv", LineHeight = 22, TextStyle = new FontDescriptor(fontSize: 16) };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 70, 120)); box.Arrange(new Rect(0, 0, 70, 120)); scene.OnGotFocus(EventArgs.Empty);
        TestSnapshots.Capture(70, 120, drawingContext =>
        {
            box.Selection = new TextSelection(0, 0); Paint();
            scene.OnKeyDown(new KeyEventArgs(Key.End)); Paint();
            var end = box.CaretPosition; var previousY = box.CaretBounds!.Value.Y;
            Assert.AreEqual(TextCaretAffinity.Upstream, end.Affinity);
            scene.OnKeyDown(new KeyEventArgs(Key.Right)); Paint();
            Assert.AreEqual(end.TextPosition, box.CaretPosition.TextPosition);
            Assert.AreEqual(TextCaretAffinity.Downstream, box.CaretPosition.Affinity);
            Assert.IsTrue(box.CaretBounds!.Value.Y > previousY);
            scene.OnKeyDown(new KeyEventArgs(Key.Left)); Paint();
            Assert.AreEqual(end, box.CaretPosition);
            box.Selection = new TextSelection(0, box.Text.Length); Paint();
            Assert.IsTrue(box.TryGetSemanticTextGeometry(out var geometry));
            Assert.IsTrue(geometry.GetVisibleRangeBounds(0, box.Text.Length).Select(rect => rect.Y).Distinct().Count() > 1);
            void Paint() => box.DrawTemplateContent(drawingContext);
        });
    }

    [TestMethod]
    public void NewlinesCompositionHistoryAndVerticalPointerHitUseOneDocument()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { AcceptsReturn = true, Text = "A😀e\u0301\nB", LineHeight = 24 };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 140, 100)); box.Arrange(new Rect(0, 0, 140, 100)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        TestSnapshots.Capture(140, 100, drawingContext =>
        {
            box.Selection = new TextSelection(box.Text.Length, 0); Paint();
            scene.OnKeyDown(new KeyEventArgs(Key.Return)); Paint();
            Assert.AreEqual("A😀e\u0301\nB\n", box.Text);
            scene.OnTextComposition(new TextCompositionEventArgs("中文\n预览")); Paint();
            Assert.IsTrue(box.EditingState!.AcceptsReturn);
            Assert.AreEqual(24d, box.CaretBounds!.Value.Height);
            Assert.IsTrue(box.TryGetSemanticTextEditingGeometry(out var editing));
            Assert.IsTrue(editing.LineStarts.Count >= 4);
            scene.OnTextInput(new TextInputEventArgs("中文\n提交")); Paint();
            Assert.IsTrue(box.Text.EndsWith("中文\n提交"));
            Assert.IsTrue(box.Undo()); Assert.AreEqual("A😀e\u0301\nB\n", box.Text);
            Assert.IsTrue(box.Undo()); Assert.AreEqual("A😀e\u0301\nB", box.Text);
            Assert.IsTrue(box.Redo()); Paint();
            scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse)
                { X = 7, Y = 30, Button = MouseButton.Left, PointerId = 1 }); Paint();
            Assert.AreEqual(6, box.CaretPosition.TextPosition);
            Assert.IsTrue(box.ReplaceSemanticTextRange(6, 1, "first\nsecond")); Paint();
            Assert.IsTrue(box.Text.Contains("first\nsecond"));
            box.IsReadOnly = true;
            Assert.IsFalse(box.ReplaceSemanticTextRange(0, 1, "x\ny"));
            void Paint() => box.DrawTemplateContent(drawingContext);
        });
    }

    [TestMethod]
    public void ScrollingDoesNotMoveSelectionAndResizeRebuildsWrapGeometry()
    {
        using var scene = new DrawingScene();
        using var box = new DrawingTextBox { AcceptsReturn = true, Wrapping = TextLayoutWrapping.Wrap,
            Text = string.Join("\n", Enumerable.Repeat("abcdefghijk", 12)), LineHeight = 24 };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 50, 70)); box.Arrange(new Rect(0, 0, 50, 70)); scene.OnGotFocus(EventArgs.Empty);
        TestSnapshots.Capture(220, 120, drawingContext =>
        {
            box.DrawTemplateContent(drawingContext);
            var selected = box.Selection;
            Assert.IsTrue(box.CaretBounds!.Value.Bottom <= 70);
            scene.OnPointerWheelChanged(new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse)
                { X = 20, Y = 30, DeltaY = 48 });
            box.DrawTemplateContent(drawingContext);
            Assert.AreEqual(selected, box.Selection);
            box.Selection = new TextSelection(0, 0); box.DrawTemplateContent(drawingContext);
            Assert.IsTrue(box.TryGetSemanticTextGeometry(out var before));
            scene.Arrange(new Rect(0, 0, 220, 120)); box.Arrange(new Rect(0, 0, 220, 120)); box.DrawTemplateContent(drawingContext);
            Assert.IsTrue(box.TryGetSemanticTextGeometry(out var after));
            Assert.IsTrue(after.Version > before.Version);
            Assert.IsTrue(after.LineStarts.Count < before.LineStarts.Count);
        });
    }
}
