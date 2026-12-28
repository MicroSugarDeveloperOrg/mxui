using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingButtonContractTests
{
    [TestMethod]
    public void CursorUsesCommonAncestorDuringCaptureThenTracksOverlappingChanges()
    {
        using var root = new DrawingScene(); root.Arrange(new Rect(0, 0, 200, 80));
        using var a = new DrawingButton { Cursor = CursorShape.Hand };
        using var b = new DrawingButton { Cursor = CursorShape.Cross };
        a.Arrange(new Rect(0, 0, 60, 40)); b.Arrange(new Rect(80, 0, 60, 40));
        root.Children.Add(a); root.Children.Add(b);
        root.OnLoaded();
        root.OnPointerMoved(MouseAt(10, 10));
        root.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
        { X = 10, Y = 10, PointerId = 0, Button = MouseButton.Left });
        Assert.AreSame(a, root.CapturedElement);
        Assert.AreEqual(CursorShape.Hand, root.CurrentCursor);
        root.OnPointerMoved(MouseAt(90, 10));
        Assert.AreSame(a, root.CapturedElement);
        Assert.IsNull(root.CurrentCursor);
        root.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
        { X = 90, Y = 10, PointerId = 0, Button = MouseButton.Left });
        Assert.AreEqual(CursorShape.Cross, root.CurrentCursor);
        b.IsVisible = false; Assert.IsNull(root.CurrentCursor);
        b.IsVisible = true; Assert.AreEqual(CursorShape.Cross, root.CurrentCursor);
        root.OnLostFocus(EventArgs.Empty); Assert.IsNull(root.CurrentCursor);
    }

    private static PointerEventArgs MouseAt(double x, double y) => new(PointerPhase.Moved, PointerDeviceType.Mouse)
    { X = x, Y = y, PointerId = 0 };

    [TestMethod]
    public void CursorFollowsHitTreeAndReevaluatesWithoutMouseMotion()
    {
        using var root = new DrawingScene { Cursor = CursorShape.Arrow };
        root.Arrange(new Rect(0, 0, 200, 100));
        using var panel = new DrawingPanel { Cursor = CursorShape.Cross };
        panel.Arrange(new Rect(0, 0, 100, 60)); root.Children.Add(panel);
        using var button = new DrawingButton(); button.Arrange(new Rect(0, 0, 50, 40)); panel.Children.Add(button);
        root.OnPointerMoved(MouseAt(10, 10)); Assert.AreEqual(CursorShape.Cross, root.CurrentCursor);
        button.Cursor = CursorShape.Hand; Assert.AreEqual(CursorShape.Hand, root.CurrentCursor);
        button.Cursor = CursorShape.Default; Assert.AreEqual(CursorShape.Default, root.CurrentCursor);
        button.Cursor = CursorShape.Hand;
        button.IsEnabled = false; Assert.AreEqual(CursorShape.Hand, root.CurrentCursor);
        button.IsEnabled = true; Assert.AreEqual(CursorShape.Hand, root.CurrentCursor);
        panel.Children.Remove(button); Assert.AreEqual(CursorShape.Arrow, root.CurrentCursor);
        root.OnPointerExited(); Assert.IsNull(root.CurrentCursor);
        Assert.AreEqual(CursorShape.Arrow, root.Cursor);
    }

    [TestMethod]
    public void HostMapsCursorAndFallsBackToViewWithoutChangingContentValues()
    {
        using var fixture = new Fixture();
        fixture.Adapter.Cursor = CursorShape.Cross;
        fixture.Button.Cursor = CursorShape.Hand;
        fixture.Scene.OnPointerMoved(MouseAt(10, 10));
        Assert.AreEqual(CursorShape.Hand, fixture.Host.Cursor);
        fixture.Scene.OnPointerExited(); Assert.AreEqual(CursorShape.Cross, fixture.Host.Cursor);
        fixture.Adapter.Dispose(); Assert.AreEqual(CursorShape.Default, fixture.Host.Cursor);
        Assert.AreEqual(CursorShape.Hand, fixture.Button.Cursor);
        fixture.Button.Cursor = CursorShape.Wait; Assert.AreEqual(CursorShape.Default, fixture.Host.Cursor);
    }

    [TestMethod]
    public void MissingCursorFeatureDoesNotBreakPointerRouting()
    {
        using var fixture = new Fixture(); fixture.Host.SupportsCursor = false;
        fixture.Button.Cursor = CursorShape.Hand;
        fixture.Scene.OnPointerMoved(MouseAt(10, 10));
        Assert.AreEqual(CursorShape.Hand, fixture.Scene.CurrentCursor);
        Assert.AreEqual(CursorShape.Default, fixture.Host.Cursor);
    }
}
