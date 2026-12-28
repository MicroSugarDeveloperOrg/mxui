using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 scroll: ScrollViewer snap points (type / alignment), StackPanel snap points, IsScrollChainingEnabled.</summary>
[TestClass]
public class P4ScrollSnapPointsContractTests
{
    private static (DrawingScene Scene, DrawingScrollViewer Viewer, DrawingStack Stack) Create(int count = 6, double spacing = 0)
    {
        var scene = new DrawingScene(null);
        var stack = new DrawingStack { Spacing = spacing };
        for (var i = 0; i < count; i++) stack.Children.Add(new DrawingBorder { Height = 100 });
        var viewer = new DrawingScrollViewer { Content = stack, IsReducedMotionPreferred = true };
        scene.Children.Add(viewer); scene.Arrange(new Rect(0, 0, 300, 150)); viewer.Arrange(new Rect(0, 0, 300, 150));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.UpdateLayout();
        return (scene, viewer, stack);
    }
    private static void Wheel(DrawingScene scene, double deltaY) =>
        scene.OnPointerWheelChanged(new(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = 50, Y = 40, DeltaY = deltaY });
    private static void Pan(DrawingScene scene, double fromY, double toY)
    {
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = 50, Y = fromY, PointerId = 1, Timestamp = 0 });
        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Touch) { X = 50, Y = toY, PointerId = 1, Timestamp = 1000 });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Touch) { X = 50, Y = toY, PointerId = 1, Timestamp = 2000 });
    }

    [TestMethod]
    public void WithoutASnapTypeScrollingIsUnchanged()
    {
        var (scene, viewer, _) = Create();
        using (scene) using (viewer)
        {
            Wheel(scene, -120); Assert.AreEqual(120d, viewer.VerticalOffset);
            Pan(scene, 100, 30); Assert.AreEqual(190d, viewer.VerticalOffset);
        }
    }

    [TestMethod]
    public void MandatoryWheelAndReleaseRestOnItemEdges()
    {
        var (scene, viewer, _) = Create();
        using (scene) using (viewer)
        {
            viewer.VerticalSnapPointsType = SnapPointsType.Mandatory;
            Wheel(scene, -120); Assert.AreEqual(100d, viewer.VerticalOffset, "Nearest point to the wheel's destination.");
            Wheel(scene, -30); Assert.AreEqual(200d, viewer.VerticalOffset, "A small delta still moves to the next point.");
            Wheel(scene, 40); Assert.AreEqual(100d, viewer.VerticalOffset);
            Pan(scene, 100, 30); Assert.AreEqual(200d, viewer.VerticalOffset, "Offset 170 rests on the nearest point.");
            Pan(scene, 100, 70); Assert.AreEqual(200d, viewer.VerticalOffset, "Offset 230 rests back on 200.");
        }
    }

    [TestMethod]
    public void MandatorySingleMovesOnePointPerGesture()
    {
        var (scene, viewer, _) = Create();
        using (scene) using (viewer)
        {
            viewer.VerticalSnapPointsType = SnapPointsType.MandatorySingle;
            Pan(scene, 120, 90); Assert.AreEqual(100d, viewer.VerticalOffset, "A short pan still advances one point.");
            Pan(scene, 140, 10); Assert.AreEqual(200d, viewer.VerticalOffset, "A long pan advances only one point.");
            Wheel(scene, -500); Assert.AreEqual(300d, viewer.VerticalOffset);
        }
    }

    [TestMethod]
    public void CenterAlignmentAndRegularSpacing()
    {
        var (scene, viewer, stack) = Create(spacing: 10);
        using (scene) using (viewer)
        {
            viewer.VerticalSnapPointsType = SnapPointsType.Mandatory;
            viewer.VerticalSnapPointsAlignment = SnapPointsAlignment.Center;
            // Item centers 50, 160, 270... meet the viewport center (75): offsets -25 (out of range), 85, 195...
            Wheel(scene, -120); Assert.AreEqual(85d, viewer.VerticalOffset);
            stack.AreVerticalSnapPointsRegular = true;
            Assert.AreEqual(110d, stack.GetRegularSnapPoints(Orientation.Vertical, SnapPointsAlignment.Near, out var first));
            Assert.AreEqual(0d, first);
            Wheel(scene, -120); Assert.AreEqual(195d, viewer.VerticalOffset);
            Assert.AreEqual(0, stack.GetIrregularSnapPoints(Orientation.Horizontal, SnapPointsAlignment.Near).Count, "No points across the stacking axis.");
        }
    }

    [TestMethod]
    public void ScrollChainingCanBeDisabled()
    {
        using var scene = new DrawingScene(null);
        var innerStack = new DrawingStack(); innerStack.Children.Add(new DrawingBorder { Height = 150 });
        var inner = new DrawingScrollViewer { Content = innerStack, Height = 100 };
        var outerStack = new DrawingStack(); outerStack.Children.Add(inner); outerStack.Children.Add(new DrawingBorder { Height = 600 });
        using var outer = new DrawingScrollViewer { Content = outerStack };
        scene.Children.Add(outer); scene.Arrange(new Rect(0, 0, 300, 200)); outer.Arrange(new Rect(0, 0, 300, 200));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.UpdateLayout();
        inner.ScrollTo(50); // the inner viewer is at its end
        inner.IsScrollChainingEnabled = false;
        Wheel(scene, -40);
        Assert.AreEqual(0d, outer.VerticalOffset, "The edge does not hand the wheel to the enclosing viewer.");
        inner.IsScrollChainingEnabled = true;
        Wheel(scene, -40);
        Assert.AreEqual(40d, outer.VerticalOffset, "By default the wheel chains to the enclosing viewer.");
    }

    [TestMethod]
    public void StackRaisesSnapPointsChangedAfterArrangeWhileListened()
    {
        using var stack = new DrawingStack { Orientation = Orientation.Horizontal };
        stack.Children.Add(new DrawingBorder { Width = 40 });
        var raised = 0; stack.HorizontalSnapPointsChanged += (_, _) => raised++;
        stack.Arrange(new Rect(0, 0, 200, 30)); Assert.AreEqual(1, raised);
        stack.Arrange(new Rect(0, 0, 200, 30)); Assert.AreEqual(1, raised, "Unchanged points raise nothing.");
        stack.Children.Add(new DrawingBorder { Width = 40 }); stack.Arrange(new Rect(0, 0, 200, 30)); Assert.AreEqual(2, raised);
    }
}
