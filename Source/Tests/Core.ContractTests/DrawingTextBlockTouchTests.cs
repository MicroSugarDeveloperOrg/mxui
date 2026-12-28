using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class DrawingTextBlockTouchTests
{
    [TestMethod, DataRow(1d), DataRow(2d)]
    public void LongPressSelectsWordAndToolbarCopiesWithoutAnInputSession(double scale)
    {
        TestSnapshots.Capture((int)(400 * scale), (int)(400 * scale), drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world", scale);
            var block = fixture.Block; var scene = fixture.Scene;
            Assert.IsTrue(scene.TryBeginTouchSelection(fixture.ScenePoint(2)));
            fixture.Draw();
            Assert.AreEqual("hello", block.SelectedText);
            Assert.IsTrue(block.AreSelectionHandlesVisible);
            Assert.IsNull(scene.EditingState); Assert.IsNull(scene.CaretBounds);
            var toolbar = FindToolbar(scene)!;
            Assert.IsNotNull(toolbar); Assert.IsTrue(toolbar.IsOpen);
            var copy = toolbar.TemplateNameScope!.Get<DrawingButton>("PART_CopyButton");
            Assert.IsFalse(copy.Focusable); Assert.IsTrue(copy.IsEnabled);
            var click = CenterInScene(copy);
            scene.OnPointerPressed(Touch(PointerPhase.Pressed, click));
            scene.OnPointerReleased(Touch(PointerPhase.Released, click));
            Assert.AreEqual("hello", fixture.Clipboard.Value);
            Assert.IsFalse(toolbar.IsOpen); Assert.IsFalse(block.AreSelectionHandlesVisible);
            Assert.AreEqual("hello world", block.Text);
        }, scale);
    }

    [TestMethod]
    public void SelectAllRefreshesMenuAndDraggingAHandleCanCrossItsOtherEndpoint()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world\nsecond line");
            var block = fixture.Block; var scene = fixture.Scene;
            Assert.IsTrue(scene.TryBeginTouchSelection(fixture.ScenePoint(2))); fixture.Draw();
            var toolbar = FindToolbar(scene)!;
            toolbar.TemplateNameScope!.Get<DrawingButton>("PART_SelectAllButton").OnClick(new ClickEventArgs());
            fixture.Draw();
            Assert.AreEqual(block.Text, block.SelectedText);
            Assert.IsFalse(toolbar.TemplateNameScope.Get<DrawingButton>("PART_SelectAllButton").IsEnabled);
            Assert.IsTrue(toolbar.TemplateNameScope.Get<DrawingButton>("PART_CopyButton").IsEnabled);

            // Select the second word and drag its start past its logical end onto line two.
            Assert.IsTrue(scene.TryBeginTouchSelection(fixture.ScenePoint(8))); fixture.Draw();
            Assert.AreEqual("world", block.SelectedText);
            var handle = fixture.Caret(6);
            scene.OnPointerPressed(Touch(PointerPhase.Pressed, new Point(handle.X + 20, handle.Bottom + 100)));
            Assert.IsTrue(block.IsPointerDragging); Assert.IsFalse(toolbar.IsOpen);
            Assert.IsTrue(scene.IsTouchSelectionDragging);
            Assert.IsTrue(scene.TryBeginTouchSelection(fixture.ScenePoint(1)));
            Assert.AreEqual("world", block.SelectedText, "Holding a handle must not restart word selection.");
            var end = fixture.ScenePoint(18);
            scene.OnPointerMoved(Touch(PointerPhase.Moved, end)); fixture.Draw();
            scene.OnPointerReleased(Touch(PointerPhase.Released, end)); fixture.Draw();
            Assert.IsFalse(block.IsPointerDragging);
            Assert.AreEqual(new TextSelection(11, 7), block.Selection);
            Assert.IsTrue(block.AreSelectionHandlesVisible); Assert.IsTrue(toolbar.IsOpen);
        });
    }

    [TestMethod, DataRow("A😀B", 1, "😀"), DataRow("a e\u0301 z", 2, "e\u0301"),
        DataRow("a 👩‍👩‍👧‍👦 z", 2, "👩‍👩‍👧‍👦"), DataRow("中文文本", 1, "文"),
        DataRow("abc אבג xyz", 5, "אבג")]
    public void WordSelectionPreservesUnicodeClustersAndMixedDirection(string text, int offset, string expected)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, text);
            Assert.IsTrue(fixture.Scene.TryBeginTouchSelection(fixture.WordPoint(offset)));
            fixture.Draw();
            Assert.AreEqual(expected, fixture.Block.SelectedText);
        });
    }

    [TestMethod, DataRow(0), DataRow(1), DataRow(2), DataRow(3), DataRow(4), DataRow(5)]
    public void SelectionPresentationEndsWhenItsOwnerCannotBeUsed(int reason)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world");
            Assert.IsTrue(fixture.Scene.TryBeginTouchSelection(fixture.ScenePoint(2))); fixture.Draw();
            var toolbar = FindToolbar(fixture.Scene)!;
            if (reason == 0) fixture.Block.IsSelectable = false;
            if (reason == 1) fixture.Block.IsEnabled = false;
            if (reason == 2) fixture.Scene.Children.Remove(fixture.Block);
            if (reason == 3)
            {
                fixture.Block.Text = "new";
                Assert.IsFalse(fixture.Block.AreSelectionHandlesVisible, "A changed document cannot expose retired handle geometry before repaint.");
                fixture.Draw();
            }
            if (reason == 4) fixture.Block.IsVisible = false;
            if (reason == 5) fixture.Scene.OnLostFocus(EventArgs.Empty);
            fixture.Scene.HitTest(Point.Zero);
            Assert.IsFalse(toolbar.IsOpen); Assert.IsFalse(fixture.Block.AreSelectionHandlesVisible);
        });
    }

    [TestMethod]
    public void PassiveTextDoesNotRecurseIntoTheSceneAndOrdinaryTouchDoesNotSelect()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world");
            fixture.Block.IsSelectable = false;
            Assert.IsFalse(fixture.Scene.TryBeginTouchSelection(fixture.ScenePoint(2)));
            fixture.Block.IsSelectable = true;
            fixture.Scene.OnPointerPressed(Touch(PointerPhase.Pressed, fixture.ScenePoint(1)));
            fixture.Scene.OnPointerMoved(Touch(PointerPhase.Moved, fixture.ScenePoint(8)));
            fixture.Scene.OnPointerReleased(Touch(PointerPhase.Released, fixture.ScenePoint(8)));
            fixture.Draw();
            Assert.AreEqual(0, fixture.Block.Selection.Length); Assert.IsNull(FindToolbar(fixture.Scene));
        });
    }

    private static DrawingTextSelectionToolbar? FindToolbar(IDrawingElement element)
    {
        if (element is DrawingTextSelectionToolbar toolbar) return toolbar;
        if (element is not IDrawingContainer container) return null;
        foreach (var child in container.Children)
            if (FindToolbar(child) is { } found) return found;
        return null;
    }
    private static Point CenterInScene(IDrawingElement element)
    {
        var x = element.LayoutRect.Width / 2; var y = element.LayoutRect.Height / 2;
        for (var node = element; node is not null && node is not DrawingScene; node = node.VisualParent)
        { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
        return new Point(x, y);
    }

    [TestMethod]
    public void TouchPansOrdinaryTextButHandleDragRetainsTheSelectionGesture()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello world");
            var scene = fixture.Scene; var block = fixture.Block;
            scene.Children.Remove(block); block.Height = 400;
            using var scroll = new DrawingScrollViewer { Content = block, IsInertiaEnabled = false };
            scene.Children.Add(scroll); scroll.Measure(300, 100); scroll.Arrange(new Rect(20, 100, 300, 100)); fixture.Draw();
            DrawingInputRoutedEvents.RaisePointer(block, DrawingInputRoutedEvents.PointerPressed, Touch(PointerPhase.Pressed, new Point(40, 60)));
            DrawingInputRoutedEvents.RaisePointer(block, DrawingInputRoutedEvents.PointerMoved, Touch(PointerPhase.Moved, new Point(40, 20)));
            DrawingInputRoutedEvents.RaisePointer(block, DrawingInputRoutedEvents.PointerReleased, Touch(PointerPhase.Released, new Point(40, 20)));
            Assert.IsTrue(scroll.VerticalOffset > 0); Assert.AreEqual(0, block.Selection.Length);
            scroll.ScrollTo(0); scroll.Arrange(new Rect(20, 100, 300, 100));
            Assert.IsTrue(block.TryBeginTouchSelection(new Point(20, 7))); fixture.Draw();
            var caret = fixture.Caret(block.Selection.End);
            DrawingInputRoutedEvents.RaisePointer(block, DrawingInputRoutedEvents.PointerPressed, Touch(PointerPhase.Pressed, new Point(caret.X, caret.Bottom)));
            Assert.IsTrue(block.IsPointerDragging);
            DrawingInputRoutedEvents.RaisePointer(block, DrawingInputRoutedEvents.PointerMoved, Touch(PointerPhase.Moved, new Point(caret.X + 30, caret.Bottom - 30)));
            Assert.AreEqual(0d, scroll.VerticalOffset);
            DrawingInputRoutedEvents.RaisePointer(block, DrawingInputRoutedEvents.PointerCancelled, Touch(PointerPhase.Cancelled, Point.Zero));
        });
    }
    private static PointerEventArgs Touch(PointerPhase phase, Point point) => new(phase, PointerDeviceType.Touch)
        { PointerId = 7, Button = MouseButton.Left, X = point.X, Y = point.Y };
    internal sealed class Clipboard : ITextClipboard
    {
        public string? Value;
        public bool IsTextSupported => true;
        public Task<string?> GetTextAsync() => Task.FromResult(Value);
        public Task<bool> SetTextAsync(string? text) { Value = text; return Task.FromResult(true); }
    }
    internal sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new();
        internal readonly DrawingTextBlock Block;
        internal readonly Clipboard Clipboard = new();
        private readonly IDisposable _theme;
        private readonly IDrawingContext _drawing;
        private readonly TextLayout _layout;
        internal Fixture(IDrawingContext drawing, string text, double scale = 1)
        {
            _drawing = drawing;
            Block = new DrawingTextBlock { IsSelectable = true, Text = text, Width = 300, Height = 120, Wrapping = TextLayoutWrapping.Wrap };
            Scene.Children.Add(Block); Scene.TextClipboard = Clipboard;
            _theme = AntDesignStyles.Attach(Scene);
            Scene.Arrange(new Rect(0, 0, 400, 400)); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
            Block.Arrange(new Rect(20, 100, 300, 120)); Draw();
            _layout = ((ITextLayoutContext)_drawing).CreateTextLayout(new TextLayoutRequest(text, Block.TextStyle,
                new Size(300, double.PositiveInfinity), wrapping: TextLayoutWrapping.Wrap));
        }
        internal Rect Caret(int offset) => ((IMultilineTextGeometryContext)_drawing).GetCaretBounds(_layout, new TextCaretPosition(offset));
        internal Point ScenePoint(int offset) { var caret = Caret(offset); return new Point(20 + caret.X, 100 + caret.Y + caret.Height / 2); }
        internal Point WordPoint(int offset)
        {
            var length = System.Globalization.StringInfo.GetNextTextElement(Block.Text!, offset).Length;
            var rect = ((ITextRangeGeometryContext)_drawing).GetTextRangeBounds(_layout, offset, length).First();
            return new Point(20 + rect.X + rect.Width / 2, 100 + rect.Y + rect.Height / 2);
        }
        internal IDrawingContext Context => _drawing;
        internal void Draw(IDrawingContext? context = null) => Block.Draw(context ?? _drawing);
        public void Dispose() { _theme.Dispose(); Scene.Dispose(); Block.Dispose(); _layout.Dispose(); }
    }
}
