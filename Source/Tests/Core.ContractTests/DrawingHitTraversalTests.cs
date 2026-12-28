using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingHitTraversalTests
{
    private sealed class PolicyPanel : DrawingPanel
    {
        internal bool Policy = true;
        public override bool IsInputEnabled => Policy && base.IsInputEnabled;
    }
    private sealed class DecliningHit : DrawingElement, IDrawingHitTestElement
    {
        internal Action? Read;
        public bool ContainsPoint(Point point) { Read?.Invoke(); return false; }
        protected override void OnDraw(IDrawingContext context) { }
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void SiblingHitsObserveInheritedWritesAndUnsignaledVirtualPolicy(bool inheritedWrite)
    {
        using var scene = new DrawingScene(); scene.Arrange(new(0, 0, 200, 100));
        using var parent = new PolicyPanel(); scene.Children.Add(parent); parent.Arrange(new(0, 0, 100, 60));
        using var back = new DrawingButton { IsEnabled = true };
        parent.Children.Add(back); back.Arrange(new(0, 0, 80, 40));
        using var front = new DecliningHit(); parent.Children.Add(front); front.Arrange(new(0, 0, 80, 40));
        front.Read = () => { if (inheritedWrite) parent.IsEnabled = false; else parent.Policy = false; };
        Assert.IsNull(scene.HitTest(new(10, 10)));
        Assert.IsNull(BindableInheritedReadScope.Current);
        parent.IsEnabled = true; parent.Policy = true; front.Read = null;
        Assert.AreSame(back, scene.HitTest(new(10, 10)), "No enabled contribution survives a hit pass.");
        Assert.IsNull(BindableInheritedReadScope.Current);
    }
    [TestMethod]
    public void InverseTransformPrecedesBoundsRejectionAndUnclippedOverflowStillHits()
    {
        using var scene = new DrawingScene(); scene.Arrange(new(0, 0, 300, 100));
        using var parent = new DrawingPanel { RenderTransform = DrawingTransform.Translation(100, 0) };
        scene.Children.Add(parent); parent.Arrange(new(0, 0, 40, 40));
        using var child = new DrawingButton(); parent.Children.Add(child); child.Arrange(new(0, 0, 80, 40));
        Assert.AreSame(child, scene.HitTest(new(110, 10)));
        Assert.IsNull(scene.HitTest(new(150, 10)));
        parent.ClipToBounds = false;
        Assert.AreSame(child, scene.HitTest(new(150, 10)));
        parent.Clip = DrawingGeometry.Rectangle(new(0, 0, 45, 40));
        Assert.IsNull(scene.HitTest(new(150, 10)), "Explicit clips still restrict unclipped overflow.");
        parent.Clip = null; parent.ClipToBounds = true; parent.CornerRadius = new(20);
        Assert.IsNull(scene.HitTest(new(101, 1)));
        Assert.AreSame(child, scene.HitTest(new(120, 20)));
    }

    [TestMethod]
    public void TouchMoveDoesNotRouteToTheDisposedCaptureTarget()
    {
        using var scene = new DrawingScene();
        scene.Arrange(new(0, 0, 200, 100));
        using var button = new DrawingButton();
        scene.Children.Add(button);
        button.Arrange(new(0, 0, 80, 40));
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);

        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch)
        { X = 10, Y = 10, PointerId = 7 });
        Assert.AreSame(button, scene.GetCapturedElement(7));
        button.Dispose();

        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Touch)
        { X = 15, Y = 15, PointerId = 7 });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Touch)
        { X = 15, Y = 15, PointerId = 7 });
        Assert.IsNull(scene.GetCapturedElement(7));
    }

    [TestMethod]
    [DataRow("replace page")]
    [DataRow("remove control")]
    [DataRow("dispose control")]
    [DataRow("dispose page")]
    [DataRow("unload and reload")]
    [DataRow("detach and reattach")]
    public void RetiringCapturedSubtreeCancelsBeforeTheUpdatePublishes(string action)
    {
        using var scene = new DrawingScene();
        using var page = new DrawingPanel();
        using var button = new DrawingButton();
        using var replacement = new DrawingPanel();
        scene.Children.Add(page);
        page.Children.Add(button);
        scene.OnLoaded();
        scene.Arrange(new(0, 0, 200, 100));
        page.Arrange(new(0, 0, 100, 50));
        button.Arrange(new(0, 0, 80, 40));
        scene.OnGotFocus(EventArgs.Empty);

        var cancellations = 0;
        var lost = 0;
        var moves = 0;
        var releases = 0;
        button.PointerCaptureLost += (_, _) => lost++;
        using var cancelledHandler = DrawingTree.AddHandler(button, DrawingInputRoutedEvents.PointerCancelled, (_, _) => cancellations++);
        using var movedHandler = DrawingTree.AddHandler(button, DrawingInputRoutedEvents.PointerMoved, (_, _) => moves++);
        using var releasedHandler = DrawingTree.AddHandler(button, DrawingInputRoutedEvents.PointerReleased, (_, _) => releases++);

        PointerEventArgs Touch(PointerPhase phase, double x = 10) => new(phase, PointerDeviceType.Touch)
        { X = x, Y = 10, PointerId = 7 };

        scene.OnPointerPressed(Touch(PointerPhase.Pressed));
        scene.OnPointerMoved(Touch(PointerPhase.Moved));
        Assert.AreSame(button, scene.GetCapturedElement(7));
        Assert.AreEqual(1, moves);
        using (scene.BeginUpdate())
        {
            switch (action)
            {
                case "replace page": scene.Children[0] = replacement; break;
                case "remove control": page.Children.Remove(button); break;
                case "dispose control": button.Dispose(); break;
                case "dispose page": page.Dispose(); break;
                case "unload and reload": page.OnUnloaded(); break;
                case "detach and reattach": scene.Children.Remove(page); break;
            }
            Assert.AreEqual(0, scene.CaptureCount);
            Assert.AreEqual(1, cancellations);
            Assert.AreEqual(1, lost);
            scene.OnPointerMoved(Touch(PointerPhase.Moved, 150));
            scene.OnPointerReleased(Touch(PointerPhase.Released, 150));
            Assert.AreEqual(1, moves);
            Assert.AreEqual(0, releases);
            Assert.AreEqual(1, lost);
        }
        if (action is not ("unload and reload" or "detach and reattach")) return;
        if (action == "unload and reload") page.OnLoaded();
        else scene.Children.Add(page);
        page.Arrange(new(0, 0, 100, 50));
        button.Arrange(new(0, 0, 80, 40));

        scene.OnPointerPressed(Touch(PointerPhase.Pressed));
        Assert.AreSame(button, scene.GetCapturedElement(7));
        scene.OnPointerReleased(Touch(PointerPhase.Released));
        Assert.AreEqual(0, scene.CaptureCount);
        Assert.AreEqual(2, lost);
        Assert.AreEqual(1, releases);
    }

    [TestMethod]
    public void DetachingInHoverCallbackDoesNotDispatchTheAlreadyResolvedMove()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton();
        scene.Children.Add(button);
        scene.OnLoaded();
        scene.Arrange(new(0, 0, 160, 100));
        button.Arrange(new(0, 0, 80, 40));
        var moves = 0;
        var exits = 0;
        using var enter = DrawingTree.AddHandler(button, DrawingInputRoutedEvents.PointerEntered, (_, _) => scene.Children.Remove(button));
        using var move = DrawingTree.AddHandler(button, DrawingInputRoutedEvents.PointerMoved, (_, _) => moves++);
        using var exit = DrawingTree.AddHandler(button, DrawingInputRoutedEvents.PointerExited, (_, _) => exits++);

        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 10, Y = 10 });

        Assert.IsFalse(scene.IsMouseOver(button));
        Assert.AreEqual(0, moves);
        Assert.AreEqual(1, exits);
    }

    [TestMethod]
    public void HoverCallbacksCanReplaceThePhysicalVisualWithoutReusingItsCursorHit()
    {
        using var scene = new DrawingScene(); scene.Arrange(new(0, 0, 200, 100));
        using var first = new DrawingButton { Cursor = CursorShape.Hand };
        using var replacement = new DrawingButton { Cursor = CursorShape.Cross };
        scene.Children.Add(first); first.Arrange(new(0, 0, 80, 40));
        var moves = 0;
        using var entered = DrawingTree.AddHandler(first, DrawingInputRoutedEvents.PointerEntered, (_, _) =>
        {
            if (replacement.VisualParent is not null) return;
            scene.Children.Add(replacement); replacement.Arrange(new(0, 0, 80, 40));
        });
        using var moved = DrawingTree.AddHandler(first, DrawingInputRoutedEvents.PointerMoved, (_, _) => moves++);
        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 10, Y = 10 });
        Assert.AreEqual(1, moves, "The move target was resolved before enter callbacks.");
        Assert.AreSame(replacement, scene.HitTest(new(10, 10)));
        Assert.AreEqual(CursorShape.Cross, scene.CurrentCursor, "Cursor refresh must see callback mutations.");
    }
}
