using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingScrollWheelShortcutTests
{
    [TestMethod]
    [DataRow(ModifierKeys.Ctrl)]
    [DataRow(ModifierKeys.Shift)]
    [DataRow(ModifierKeys.Ctrl | ModifierKeys.Shift)]
    [DataRow(ModifierKeys.Ctrl | ModifierKeys.Alt)]
    public void ShortcutScrollsOnlyHorizontalAndPreservesNativeHorizontalDelta(ModifierKeys modifiers)
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingStack { MinWidth = 800, Height = 600 };
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content };
        scene.Children.Add(viewer); scene.Arrange(new Rect(0, 0, 200, 100));
        viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout(); viewer.ScrollTo(100, 50);
        var wheel = Wheel(modifiers, -120, -10); scene.OnPointerWheelChanged(wheel);
        Assert.IsTrue(wheel.Handled); Assert.AreEqual(230d, viewer.HorizontalOffset); Assert.AreEqual(50d, viewer.VerticalOffset);
        scene.OnPointerWheelChanged(Wheel(modifiers, 120));
        Assert.AreEqual(110d, viewer.HorizontalOffset); Assert.AreEqual(50d, viewer.VerticalOffset);
    }

    [TestMethod]
    public void PlainWheelStillScrollsVerticallyAndHorizontalDeviceDeltasRemainHorizontal()
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingStack { MinWidth = 800, Height = 600 };
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content };
        scene.Children.Add(viewer); scene.Arrange(new Rect(0, 0, 200, 100)); viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        scene.OnPointerWheelChanged(Wheel(ModifierKeys.None, -120));
        Assert.AreEqual(0d, viewer.HorizontalOffset); Assert.AreEqual(120d, viewer.VerticalOffset);
        scene.OnPointerWheelChanged(Wheel(ModifierKeys.None, 0, -80));
        Assert.AreEqual(80d, viewer.HorizontalOffset); Assert.AreEqual(120d, viewer.VerticalOffset);
    }

    [TestMethod]
    public void MissingHorizontalRangeDoesNotTurnShortcutIntoVerticalScrolling()
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content };
        scene.Children.Add(viewer); scene.Arrange(new Rect(0, 0, 200, 100)); viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        var wheel = Wheel(ModifierKeys.Ctrl, -120); scene.OnPointerWheelChanged(wheel);
        Assert.IsFalse(wheel.Handled); Assert.AreEqual(0d, viewer.VerticalOffset);
    }

    [TestMethod]
    public void VerticalVirtualItemsDoNotConsumeHorizontalShortcut()
    {
        using var scene = new DrawingScene(null);
        using var items = new DrawingVirtualizingItemsControl { ItemsSource = Enumerable.Range(0, 100).ToArray() };
        using var viewer = new DrawingScrollViewer { Items = items, ItemExtent = 20 };
        scene.Children.Add(viewer); scene.Arrange(new Rect(0, 0, 200, 100)); viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        var wheel = Wheel(ModifierKeys.Ctrl, -120); scene.OnPointerWheelChanged(wheel);
        Assert.IsFalse(wheel.Handled); Assert.AreEqual(0d, viewer.VerticalOffset);
        scene.OnPointerWheelChanged(Wheel(ModifierKeys.None, -120)); Assert.AreEqual(120d, viewer.VerticalOffset);
    }

    [TestMethod]
    public void HorizontalEdgeBubblesTheSameShortcutToOuterViewport()
    {
        using var scene = new DrawingScene(null);
        using var innerContent = new DrawingStack { MinWidth = 500, Height = 300 };
        using var inner = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = innerContent, Width = 200, Height = 100 };
        using var outerContent = new DrawingStack { MinWidth = 800, Height = 600 };
        outerContent.Children.Add(inner);
        using var outer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = outerContent };
        scene.Children.Add(outer); scene.Arrange(new Rect(0, 0, 200, 100)); outer.Arrange(new Rect(0, 0, 200, 100)); outer.UpdateLayout();
        inner.ScrollTo(inner.ScrollableWidth, 0);
        var wheel = Wheel(ModifierKeys.Ctrl, -120); scene.OnPointerWheelChanged(wheel);
        Assert.IsTrue(wheel.Handled); Assert.AreEqual(120d, outer.HorizontalOffset);
        Assert.AreEqual(0d, inner.VerticalOffset); Assert.AreEqual(0d, outer.VerticalOffset);
        outer.ScrollTo(outer.ScrollableWidth, 0);
        var edge = Wheel(ModifierKeys.Ctrl, -120); scene.OnPointerWheelChanged(edge); Assert.IsFalse(edge.Handled);
    }

    [TestMethod]
    [DataRow(ScrollBarVisibility.Hidden, true)]
    [DataRow(ScrollBarVisibility.Disabled, false)]
    public void AxisPolicyNotScrollbarAppearanceDeterminesShortcutConsumption(ScrollBarVisibility visibility, bool consumed)
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingStack { MinWidth = 800, Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content, HorizontalScrollBarVisibility = visibility };
        scene.Children.Add(viewer); scene.Arrange(new Rect(0, 0, 200, 100)); viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        var wheel = Wheel(ModifierKeys.Ctrl, -120); scene.OnPointerWheelChanged(wheel);
        Assert.AreEqual(consumed, wheel.Handled); Assert.AreEqual(consumed ? 120d : 0d, viewer.HorizontalOffset); Assert.AreEqual(0d, viewer.VerticalOffset);
    }

    [TestMethod]
    public void InvalidInputIncludingOverflowIsIgnored()
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingStack { MinWidth = 800, Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content };
        scene.Children.Add(viewer); scene.Arrange(new Rect(0, 0, 200, 100)); viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout();
        foreach (var wheel in new[] { Wheel(ModifierKeys.Ctrl, double.NaN), Wheel(ModifierKeys.Ctrl, double.NegativeInfinity),
            Wheel(ModifierKeys.Ctrl, -1, double.PositiveInfinity), Wheel(ModifierKeys.Ctrl, -double.MaxValue, -double.MaxValue) })
        { scene.OnPointerWheelChanged(wheel); Assert.IsFalse(wheel.Handled); }
        Assert.AreEqual(0d, viewer.HorizontalOffset); Assert.AreEqual(0d, viewer.VerticalOffset);
    }

    private static PointerEventArgs Wheel(ModifierKeys modifiers, double y, double x = 0) =>
        new(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = 40, Y = 40, DeltaX = x, DeltaY = y, Modifiers = modifiers };
}
