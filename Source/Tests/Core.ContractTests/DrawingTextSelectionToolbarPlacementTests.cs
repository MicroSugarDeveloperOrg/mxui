using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingTextSelectionToolbarPlacementTests
{
    [TestMethod, DataRow(1d), DataRow(2d)]
    public void TextBlockToolbarUsesTheSelectedLineInsteadOfTheWholeControl(double dpi)
    {
        TestSnapshots.Capture((int)(400 * dpi), (int)(400 * dpi), drawing =>
        {
            using var fixture = new DrawingTextBlockTouchTests.Fixture(drawing, "first line\nhello world", dpi);
            var caret = fixture.Caret(13);
            Assert.IsTrue(fixture.Block.TryBeginTouchSelection(new Point(caret.X, caret.Y + caret.Height / 2)));
            fixture.Draw(); fixture.Scene.HitTest(Point.Zero);
            var toolbar = fixture.Block.LogicalChildren.OfType<DrawingTextSelectionToolbar>().Single();
            Assert.AreEqual("hello", fixture.Block.SelectedText);
            var anchor = toolbar.PlacementAnchorBounds!.Value;
            Assert.AreEqual(caret.Y, anchor.Y, .01);
            Assert.IsTrue(anchor.Width < fixture.Block.LayoutRect.Width);
            Assert.IsTrue(anchor.Height < fixture.Block.LayoutRect.Height);
            Assert.IsTrue(toolbar.LayoutRect.Bottom <= fixture.Block.LayoutRect.Y + anchor.Top || toolbar.LayoutRect.Top >= fixture.Block.LayoutRect.Y + anchor.Bottom);
        }, dpi);
    }

    [TestMethod, DataRow(1d), DataRow(2d)]
    public void TextBoxToolbarUsesNativeGeometryIncludingInternalScroll(double dpi)
    {
        TestSnapshots.Capture((int)(400 * dpi), (int)(400 * dpi), drawing =>
        {
            using var fixture = new DrawingTextBoxMagnifierTests.Fixture(drawing, string.Join("\n", Enumerable.Range(0, 12).Select(i => $"row{i} hello world")), dpi);
            fixture.Box.Selection = new TextSelection(fixture.Box.Text.Length - 5, 5); fixture.Draw();
            var layout = fixture.Context.LastLayout!;
            var fragment = fixture.Context.GetTextRangeBounds(layout, fixture.Box.Text.Length - 5, 5).First();
            var origin = fixture.Context.LastOrigin;
            Assert.IsTrue(fixture.Box.TryBeginTouchSelection(new Point(origin.X + fragment.X + fragment.Width / 2, origin.Y + fragment.Y + fragment.Height / 2)));
            fixture.Draw(); fixture.Scene.HitTest(Point.Zero);
            var toolbar = fixture.Box.LogicalChildren.OfType<DrawingTextSelectionToolbar>().Single();
            var anchor = toolbar.PlacementAnchorBounds!.Value;
            Assert.IsTrue(toolbar.IsOpen); Assert.IsTrue(anchor.Top > 0);
            Assert.IsTrue(anchor.Bottom <= fixture.Box.LayoutRect.Height);
            Assert.IsTrue(anchor.Width < fixture.Box.LayoutRect.Width);
            Assert.AreEqual("world", fixture.Box.Text.Substring(fixture.Box.Selection.Start, fixture.Box.Selection.Length));
        }, dpi);
    }

    [TestMethod]
    public void AncestorScrollClipsTheAnchorAndDismissesAnInvisibleSelectionWithoutDeletingIt()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBlockTouchTests.Fixture(drawing, "hello world\nsecond line");
            fixture.Scene.Children.Remove(fixture.Block); fixture.Block.Height = 400;
            using var scroll = new DrawingScrollViewer { Content = fixture.Block, IsInertiaEnabled = false };
            fixture.Scene.Children.Add(scroll); scroll.Measure(300, 40); scroll.Arrange(new Rect(20, 100, 300, 40));
            Assert.IsTrue(fixture.Block.TryBeginTouchSelection(new Point(20, 7))); fixture.Draw(); fixture.Scene.HitTest(Point.Zero);
            var toolbar = fixture.Block.LogicalChildren.OfType<DrawingTextSelectionToolbar>().Single();
            Assert.IsTrue(toolbar.IsOpen);
            var selected = fixture.Block.Selection;
            scroll.ScrollTo(8); scroll.Arrange(new Rect(20, 100, 300, 40)); fixture.Scene.HitTest(Point.Zero);
            var clipped = toolbar.PlacementAnchorBounds!.Value;
            Assert.IsTrue(clipped.Top >= 8); Assert.IsTrue(clipped.Height < fixture.Caret(0).Height + fixture.Block.SelectionHandleSize);
            scroll.ScrollTo(200); scroll.Arrange(new Rect(20, 100, 300, 40)); fixture.Scene.HitTest(Point.Zero);
            Assert.IsFalse(toolbar.IsOpen); Assert.AreEqual(selected, fixture.Block.Selection);
        });
    }

    [TestMethod]
    public void ScaledSelectionStillCentersTheToolbarInSceneCoordinates()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new DrawingTextBlockTouchTests.Fixture(drawing, "hello world");
            fixture.Block.RenderTransform = DrawingTransform.Scaling(1.5, 1.5);
            Assert.IsTrue(fixture.Block.TryBeginTouchSelection(new Point(20, 7))); fixture.Draw(); fixture.Scene.HitTest(Point.Zero);
            var toolbar = fixture.Block.LogicalChildren.OfType<DrawingTextSelectionToolbar>().Single();
            var anchor = toolbar.PlacementAnchorBounds!.Value;
            var center = fixture.Block.LayoutRect.X + (anchor.X + anchor.Width / 2) * 1.5;
            var expectedX = Math.Max(0, Math.Min(center - toolbar.LayoutRect.Width / 2, fixture.Scene.LayoutRect.Width - toolbar.LayoutRect.Width));
            Assert.AreEqual(expectedX, toolbar.LayoutRect.X, .01);
            Assert.IsTrue(toolbar.LayoutRect.Top >= 0);
        });
    }
}
