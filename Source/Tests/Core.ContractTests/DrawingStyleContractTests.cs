using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingStyleContractTests
{
    [TestMethod]
    public void OnlyDrawingControlsAreStyleableWhileBothBranchesShareIView()
    {
        Assert.IsTrue(typeof(IView).IsAssignableFrom(typeof(IDrawingElement)));
        Assert.IsTrue(typeof(IDrawingControl).IsAssignableFrom(typeof(IDrawingButton)));
        Assert.IsTrue(typeof(IStyleable).IsAssignableFrom(typeof(DrawingButton)));
        Assert.IsTrue(typeof(IStyleable).IsAssignableFrom(typeof(DrawingPanel)));
        Assert.IsFalse(typeof(IStyleable).IsAssignableFrom(typeof(IView)));
        Assert.IsFalse(typeof(IStyleable).IsAssignableFrom(typeof(Button)));
        Assert.IsFalse(typeof(IStyleable).IsAssignableFrom(typeof(DrawingScene)));
        Assert.IsFalse(typeof(IVirtualView).IsAssignableFrom(typeof(DrawingElement)));
        Assert.IsFalse(typeof(MxObject).IsAssignableFrom(typeof(DrawingElement)));
    }

    [TestMethod]
    public void MetadataChangesNotifyWithoutApplyingStylesOrOverwritingLocalValues()
    {
        using var button = new DrawingButton { Width = 80, Content = "Submit" }; // Content: a content-less button also publishes :empty
        IStyleable target = button;
        var changes = 0; target.StyleChanged += (_, _) => changes++;
        target.StyleId = "submit"; target.StyleClasses.Add("primary");
        Assert.AreEqual(2, changes);
        Assert.AreEqual(typeof(DrawingButton), target.StyleKey);
        Assert.AreEqual(80d, button.Width);
        target.StyleClasses.Remove("primary"); Assert.AreEqual(3, changes);
    }

    [TestMethod]
    public void StatesFollowInteractionAndAreReadOnly()
    {
        using var button = new DrawingButton(); button.Arrange(new Rect(0, 0, 80, 40));
        var changes = 0; button.StyleChanged += (_, _) => changes++;
        button.OnGotFocus(EventArgs.Empty);
        CollectionAssert.Contains(button.StyleStates.ToArray(), "focused");
        button.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
        { X = 10, Y = 10, PointerId = 0, Button = MouseButton.Left });
        CollectionAssert.Contains(button.StyleStates.ToArray(), "pressed");
        button.IsEnabled = false;
        CollectionAssert.Contains(button.StyleStates.ToArray(), "disabled");
        CollectionAssert.DoesNotContain(button.StyleStates.ToArray(), "pressed");
        Assert.IsTrue(changes >= 3);
        Assert.IsTrue(((ICollection<string>)button.StyleStates).IsReadOnly);
    }

    [TestMethod]
    public void ReparentingChangesStyleParentAndNotifiesDescendants()
    {
        using var scene = new DrawingScene(); using var parent = new DrawingPanel();
        using var child = new DrawingButton { Content = "Child" }; parent.Children.Add(child);
        Assert.AreSame(parent, child.StyleParent);
        var notifications = 0; child.StyleChanged += (_, _) => notifications++;
        scene.Children.Add(parent); Assert.AreEqual(1, notifications);
        parent.Children.Remove(child); Assert.IsNull(child.StyleParent);
        scene.Children.Add(child); Assert.IsNull(child.StyleParent); // Scene is not a style target.
    }

    [TestMethod]
    public void IViewMeasureArrangeRespectExplicitSizeMarginAlignmentAndLimits()
    {
        using var button = new DrawingButton(); IView view = button;
        view.Width = 40; view.Height = 20; view.Margin = new Thickness(5);
        view.HorizontalAlignment = HorizontalAlignment.Center;
        view.VerticalAlignment = VerticalAlignment.Bottom;
        view.Measure(100, 60);
        Assert.AreEqual(new Size(50, 30), view.DesiredSize);
        view.Arrange(new Rect(0, 0, 100, 60));
        Assert.AreEqual(new Rect(30, 35, 40, 20), view.LayoutRect);
        view.MinWidth = 70; view.MaxWidth = 60; view.Measure(50, 60);
        view.Arrange(new Rect(0, 0, 50, 60)); Assert.AreEqual(70d, view.LayoutRect.Width);
    }

    [TestMethod]
    public void LayoutInvalidationReusesOriginalSlotAndClippingMatchesHitTesting()
    {
        using var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 300, 200));
        using var panel = new DrawingPanel(); panel.Arrange(new Rect(10, 10, 50, 50)); scene.Children.Add(panel);
        using var button = new DrawingButton(); button.Arrange(new Rect(40, 0, 100, 40)); panel.Children.Add(button);
        Assert.IsNull(scene.HitTest(new Point(80, 20)));
        panel.ClipToBounds = false; Assert.AreSame(button, scene.HitTest(new Point(80, 20)));
        button.Width = 10; Assert.IsNull(scene.HitTest(new Point(80, 20)));
        button.Width = double.NaN; Assert.AreSame(button, scene.HitTest(new Point(80, 20)));
    }

    [TestMethod]
    public void LifecycleIsIdempotentAndFocusReturnsAcceptanceWithoutHandler()
    {
        using var button = new DrawingButton(); IView view = button;
        var loaded = 0; var unloaded = 0; var size = 0;
        view.Loaded += (_, _) => loaded++; view.Unloaded += (_, _) => unloaded++;
        view.SizeChanged += (_, _) => size++;
        view.OnLoaded(); view.OnLoaded(); view.OnUnloaded(); view.OnUnloaded();
        Assert.AreEqual(1, loaded); Assert.AreEqual(1, unloaded);
        Assert.IsFalse(view.Focus()); // No tree or focus coordinator.
        button.FocusRequested += (_, _) => button.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(view.Focus()); Assert.IsTrue(view.IsFocused);
        view.Arrange(new Rect(0, 0, 40, 20)); view.Arrange(new Rect(10, 0, 40, 20)); Assert.AreEqual(1, size);
        view.OnLoaded(); button.Dispose(); Assert.AreEqual(2, unloaded);
        Assert.IsFalse(view.Focus());
    }
}
