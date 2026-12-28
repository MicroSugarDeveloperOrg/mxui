using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingTextBlockTouchTests
{
    private static string LongSelectionText => string.Join("\n", Enumerable.Range(0, 35).Select(line => $"line{line:00} hello 😀 e\u0301 שלום مرحبا"));

    [TestMethod, DataRow(1d, 1d, PointerDeviceType.Touch), DataRow(2d, 1.5d, PointerDeviceType.Touch), DataRow(1d, 1d, PointerDeviceType.Mouse)]
    public void StationaryHandleAtTheEdgeScrollsAndRetargetsThePaintedText(double dpi, double transformScale, PointerDeviceType device)
    {
        TestSnapshots.Capture((int)(400 * dpi), (int)(400 * dpi), drawing =>
        {
            using var fixture = new Fixture(drawing, LongSelectionText, dpi);
            using var scroll = SelectionViewport(fixture);
            scroll.RenderTransform = DrawingTransform.Scaling(transformScale, transformScale);
            PointerEventArgs Pointer(PointerPhase phase, Point position) => new(phase, device)
                { PointerId = 7, Button = MouseButton.Left, X = position.X, Y = position.Y };
            if (device == PointerDeviceType.Touch) BeginHandleDrag(fixture);
            else
            {
                var caret = fixture.Caret(3);
                fixture.Scene.OnPointerPressed(Pointer(PointerPhase.Pressed, SelectionScenePoint(fixture.Block, new Point(caret.X, caret.Y + caret.Height / 2))));
            }
            var point = SelectionScenePoint(scroll, new Point(55, 95));
            fixture.Scene.OnPointerMoved(Pointer(PointerPhase.Moved, point)); fixture.Draw();
            var endBefore = fixture.Block.Selection.End;
            for (var i = 0; i < 12; i++) { fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(20)); fixture.Draw(); }
            Assert.IsTrue(scroll.VerticalOffset > 0);
            Assert.IsTrue(fixture.Block.Selection.End > endBefore, "A stationary finger must continue selecting newly exposed native text.");
            Assert.IsNull(fixture.Scene.CaretBounds); Assert.IsNull(fixture.Scene.EditingState);
            fixture.Scene.OnPointerReleased(Pointer(PointerPhase.Released, point)); fixture.Draw();
            var offset = scroll.VerticalOffset;
            fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(1));
            Assert.AreEqual(offset, scroll.VerticalOffset); Assert.IsFalse(fixture.Block.IsPointerDragging);
        }, dpi);
    }

    [TestMethod]
    public void NestedViewportConsumesItsOwnScrollBeforePassingTheExhaustedAxisToItsParent()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, LongSelectionText);
            fixture.Scene.Children.Remove(fixture.Block); fixture.Block.Height = 800;
            using var inner = new DrawingScrollViewer { Content = fixture.Block, Width = 300, Height = 100, IsInertiaEnabled = false };
            using var stack = new DrawingStack(); using var tail = new DrawingPanel { Height = 500 };
            stack.Children.Add(inner); stack.Children.Add(tail);
            using var outer = new DrawingScrollViewer { Content = stack, IsInertiaEnabled = false };
            fixture.Scene.Children.Add(outer); outer.Measure(300, 100); outer.Arrange(new Rect(20, 100, 300, 100)); fixture.Draw();
            BeginHandleDrag(fixture);
            var point = SelectionScenePoint(outer, new Point(55, 95));
            fixture.Scene.OnPointerMoved(Touch(PointerPhase.Moved, point)); fixture.Draw();
            fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(20)); fixture.Draw();
            Assert.IsTrue(inner.VerticalOffset > 0); Assert.AreEqual(0d, outer.VerticalOffset);
            inner.ScrollTo(inner.ScrollableExtent);
            fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(20)); fixture.Draw();
            Assert.AreEqual(inner.ScrollableExtent, inner.VerticalOffset);
            Assert.IsTrue(outer.VerticalOffset > 0, "The outer clipped edge must take over after the inner viewport is exhausted.");
            fixture.Scene.OnPointerCancelled(Touch(PointerPhase.Cancelled, point));
        });
    }

    [TestMethod, DataRow(0), DataRow(1), DataRow(2), DataRow(3), DataRow(4), DataRow(5), DataRow(6)]
    public void EdgeSelectionStopsOnGestureOrOwnerRetirement(int reason)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, LongSelectionText); using var scroll = SelectionViewport(fixture);
            BeginHandleDrag(fixture);
            var edge = SelectionScenePoint(scroll, new Point(55, 95));
            fixture.Scene.OnPointerMoved(Touch(PointerPhase.Moved, edge));
            fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(20)); fixture.Draw();
            Assert.IsTrue(scroll.VerticalOffset > 0);
            if (reason == 0) fixture.Scene.OnPointerCancelled(Touch(PointerPhase.Cancelled, edge));
            if (reason == 1) fixture.Scene.OnLostFocus(EventArgs.Empty);
            if (reason == 2) fixture.Block.IsSelectable = false;
            if (reason == 3) fixture.Block.IsEnabled = false;
            if (reason == 4) scroll.IsVisible = false;
            if (reason == 5) fixture.Scene.Children.Remove(scroll);
            if (reason == 6) fixture.Block.Text = "replacement";
            var offset = scroll.VerticalOffset;
            fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(50));
            fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(50));
            Assert.AreEqual(offset, scroll.VerticalOffset);
        });
    }

    [TestMethod]
    public void MovingBackIntoTheViewportOrReachingItsLimitLeavesNoScrollingWork()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, LongSelectionText); using var scroll = SelectionViewport(fixture);
            BeginHandleDrag(fixture);
            fixture.Scene.OnPointerMoved(Touch(PointerPhase.Moved, SelectionScenePoint(scroll, new Point(55, 95))));
            fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(20)); fixture.Draw();
            fixture.Scene.OnPointerMoved(Touch(PointerPhase.Moved, SelectionScenePoint(scroll, new Point(55, 50))));
            var offset = scroll.VerticalOffset;
            fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(1)); Assert.AreEqual(offset, scroll.VerticalOffset);
            scroll.ScrollTo(scroll.ScrollableExtent);
            fixture.Scene.OnPointerMoved(Touch(PointerPhase.Moved, SelectionScenePoint(scroll, new Point(55, 110))));
            fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(1)); Assert.AreEqual(scroll.ScrollableExtent, scroll.VerticalOffset);
        });
    }

    [TestMethod]
    public void ScrollChangedCanRemoveTheSelectedTextDuringAFrameWithoutUsingItsRetiredLayout()
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, LongSelectionText); using var scroll = SelectionViewport(fixture);
            BeginHandleDrag(fixture);
            scroll.ScrollChanged += (_, _) => { if (scroll.VerticalOffset > 0) scroll.Content = null; };
            fixture.Scene.OnPointerMoved(Touch(PointerPhase.Moved, SelectionScenePoint(scroll, new Point(55, 95))));
            fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(20));
            Assert.IsNull(fixture.Block.VisualParent); Assert.IsFalse(fixture.Block.IsTouchSelectionDragging);
            fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(20));
        });
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void HorizontalSelectionScrollHonorsDisabledAxes(bool disabled)
    {
        TestSnapshots.Capture(400, 400, drawing =>
        {
            using var fixture = new Fixture(drawing, "hello abcdefghijklmnopqrstuvwxyz abcdefghijklmnopqrstuvwxyz");
            using var scroll = SelectionViewport(fixture, width: 120);
            scroll.HorizontalScrollBarVisibility = disabled ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
            BeginHandleDrag(fixture);
            Assert.IsTrue(scroll.ScrollableWidth > 0, "The test must publish an extent wider than its viewport.");
            fixture.Scene.OnPointerMoved(Touch(PointerPhase.Moved, SelectionScenePoint(scroll, new Point(115, 50))));
            fixture.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(20)); fixture.Draw();
            Assert.AreEqual(disabled, scroll.HorizontalOffset == 0);
            Assert.AreEqual(0d, scroll.VerticalOffset, "An interior vertical coordinate must not scroll the other axis.");
        });
    }

    private static DrawingScrollViewer SelectionViewport(Fixture fixture, double width = 300)
    {
        fixture.Scene.Children.Remove(fixture.Block); fixture.Block.Height = 800;
        if (width < 300) fixture.Block.MinWidth = 300;
        var scroll = new DrawingScrollViewer { Content = fixture.Block, IsInertiaEnabled = false };
        fixture.Scene.Children.Add(scroll); scroll.Measure(width, 100); scroll.Arrange(new Rect(20, 100, width, 100)); fixture.Draw();
        return scroll;
    }
    private static void BeginHandleDrag(Fixture fixture)
    {
        var caret = fixture.Caret(3);
        Assert.IsTrue(fixture.Block.TryBeginTouchSelection(new Point(caret.X, caret.Y + caret.Height / 2)));
        fixture.Draw(); caret = fixture.Caret(fixture.Block.Selection.End);
        fixture.Scene.OnPointerPressed(Touch(PointerPhase.Pressed, SelectionScenePoint(fixture.Block, new Point(caret.X, caret.Bottom))));
        Assert.IsTrue(fixture.Block.IsTouchSelectionDragging);
    }
    private static Point SelectionScenePoint(IDrawingElement element, Point point)
    {
        for (var node = element; node is not null && node is not DrawingScene; node = node.VisualParent)
        {
            point = DrawingPresentation.GetTransform(node).TransformPoint(point);
            point = new Point(point.X + node.LayoutRect.X, point.Y + node.LayoutRect.Y);
        }
        return point;
    }
}
