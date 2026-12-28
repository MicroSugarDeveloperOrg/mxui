using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingContentScrollContractTests
{
    [TestMethod]
    public void MaxHeightCapsNaturalContentOnlyWhenTheParentOffersUnboundedHeight()
    {
        using var content = new DrawingBorder { Height = 60 };
        using var viewer = new DrawingScrollViewer { Content = content, MaxHeight = 200 };
        using var styles = AntDesignStyles.Attach(viewer);

        viewer.Measure(380, 200);
        Assert.AreEqual(200d, viewer.DesiredSize.Height);
        viewer.Measure(380, double.PositiveInfinity);
        Assert.AreEqual(60d, viewer.DesiredSize.Height);

        content.Height = 360;
        viewer.Measure(380, double.PositiveInfinity);
        Assert.AreEqual(200d, viewer.DesiredSize.Height);
        viewer.Arrange(new Rect(0, 0, 380, 200));
        Assert.AreEqual(200d, viewer.ViewportHeight);
        Assert.AreEqual(360d, viewer.ExtentHeight);

        content.Height = 60;
        viewer.Height = 150;
        viewer.Measure(380, double.PositiveInfinity);
        Assert.AreEqual(150d, viewer.DesiredSize.Height);
    }

    [TestMethod]
    public void ContentBoundsUseTheSameMinimalScrollRulesAsNativeViewers()
    {
        using var content = new DrawingStack { Height = 1600, MinWidth = 800 };
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content };
        viewer.Arrange(new Rect(0, 0, 500, 300)); viewer.UpdateLayout(); viewer.ScrollTo(100, 600);
        var changes = 0; viewer.ScrollChanged += (_, _) => changes++;
        viewer.BringIntoView(new Rect(150, 650, 50, 100));
        Assert.AreEqual(0, changes); Assert.AreEqual(100d, viewer.HorizontalOffset); Assert.AreEqual(600d, viewer.VerticalOffset);
        viewer.BringIntoView(new Rect(80, 580, 50, 40));
        Assert.AreEqual(80d, viewer.HorizontalOffset); Assert.AreEqual(580d, viewer.VerticalOffset);
        viewer.BringIntoView(new Rect(600, 900, 50, 40));
        Assert.AreEqual(150d, viewer.HorizontalOffset); Assert.AreEqual(640d, viewer.VerticalOffset);
        viewer.BringIntoView(new Rect(0, 0, 800, 1600));
        Assert.AreEqual(150d, viewer.HorizontalOffset); Assert.AreEqual(640d, viewer.VerticalOffset);
        viewer.BringIntoView(new Rect(-10, -20, 20, 30));
        Assert.AreEqual(0d, viewer.HorizontalOffset); Assert.AreEqual(0d, viewer.VerticalOffset);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => viewer.BringIntoView(new Rect(double.NaN, 0, 1, 1)));
    }

    [TestMethod]
    public void FocusRevealsNestedViewportsAndPresentationBoundsWithoutRepeatedScrolling()
    {
        using var scene = new DrawingScene(null);
        using var outerContent = new DrawingStack { Height = 800 };
        using var innerContent = new DrawingStack { Height = 600 };
        using var outer = new DrawingScrollViewer { Content = outerContent };
        using var inner = new DrawingScrollViewer { Content = innerContent, Height = 100 };
        using var outerSpacer = new DrawingBorder { Height = 200 };
        using var innerSpacer = new DrawingBorder { Height = 400 };
        using var button = new DrawingButton { Height = 40, RenderTransform = DrawingTransform.Translation(0, 10) };
        innerContent.Children.Add(innerSpacer); innerContent.Children.Add(button);
        outerContent.Children.Add(outerSpacer); outerContent.Children.Add(inner);
        scene.Children.Add(outer);
        scene.Arrange(new Rect(0, 0, 200, 100)); outer.Arrange(new Rect(0, 0, 200, 100));
        scene.OnLoaded();
        Assert.IsTrue(button.Focus());
        Assert.AreEqual(350d, inner.VerticalOffset);
        Assert.AreEqual(200d, outer.VerticalOffset);
        var changes = 0; inner.ScrollChanged += (_, _) => changes++; outer.ScrollChanged += (_, _) => changes++;
        Assert.IsTrue(button.Focus()); Assert.AreEqual(0, changes);
    }

    [TestMethod]
    public void KeyboardRevealIncludesTemplateInkOnBothAxesAndRetiresItWithTheTemplate()
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingCanvas { MinWidth = 260, MinHeight = 260 };
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content };
        using var button = new DrawingButton { Width = 30, Height = 30 };
        button.Template = new DrawingControlTemplate(_ => new DrawingFocusAdorner
        {
            BorderBrush = MicroSugar.Mxui.Media.Brushes.Blue,
            BorderThickness = 2,
            Offset = 2
        });
        DrawingCanvas.SetLeft(button, 80);
        DrawingCanvas.SetTop(button, 80);
        content.Children.Add(button);
        scene.Children.Add(viewer);
        scene.Arrange(new Rect(0, 0, 100, 100));
        viewer.Arrange(new Rect(0, 0, 100, 100));
        viewer.UpdateLayout();
        scene.OnLoaded();
        scene.OnGotFocus(EventArgs.Empty);

        viewer.BringIntoView(button);
        Assert.AreEqual(10d, viewer.HorizontalOffset);
        Assert.AreEqual(10d, viewer.VerticalOffset);

        Assert.IsTrue(button.Focus());
        Assert.AreEqual(14d, viewer.HorizontalOffset);
        Assert.AreEqual(14d, viewer.VerticalOffset);
        viewer.ScrollTo(80, 80);
        Assert.IsTrue(button.Focus());
        Assert.AreEqual(76d, viewer.HorizontalOffset);
        Assert.AreEqual(76d, viewer.VerticalOffset);

        button.Width = 130;
        viewer.UpdateLayout();
        viewer.ScrollTo(80, 80);
        Assert.IsTrue(button.Focus());
        Assert.AreEqual(76d, viewer.HorizontalOffset, "The leading edge can fit even when the button is wider than the viewport.");
        Assert.IsTrue(button.Focus());
        Assert.AreEqual(76d, viewer.HorizontalOffset, "Repeated reveal keeps the same edge.");

        button.Width = 30;
        viewer.UpdateLayout();
        ((DrawingFocusAdorner)button.TemplateRoot!).Offset = 50;
        viewer.ScrollTo(0, 0);
        Assert.IsTrue(button.Focus());
        Assert.AreEqual(10d, viewer.HorizontalOffset, "Oversized ink keeps the element alignment.");
        Assert.AreEqual(10d, viewer.VerticalOffset);

        button.Template = new DrawingControlTemplate(_ => new DrawingPanel());
        viewer.UpdateLayout();
        viewer.ScrollTo(0, 0);
        Assert.IsTrue(button.Focus());
        Assert.AreEqual(10d, viewer.HorizontalOffset);
        Assert.AreEqual(10d, viewer.VerticalOffset);
    }

    [TestMethod]
    public void PointerFocusRevealsClippedButtonsIncludingAnAlreadyFocusedButton()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 400 };
        using var viewer = new DrawingScrollViewer { Content = content }; scene.Children.Add(viewer);
        var buttons = Enumerable.Range(0, 5).Select(_ => new DrawingButton { Height = 40, Width = 100 }).ToArray();
        foreach (var button in buttons) content.Children.Add(button);
        try
        {
            scene.Arrange(new Rect(0, 0, 200, 100)); viewer.Arrange(new Rect(0, 0, 200, 100));
            scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
            var clicks = 0; buttons[0].Click += (_, _) => clicks++;
            void Click(double y)
            {
                scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 75, Y = y, PointerId = 1 });
                scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 75, Y = y, PointerId = 1, Button = MouseButton.Left });
                scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { X = 75, Y = y, PointerId = 1, Button = MouseButton.Left });
            }
            viewer.ScrollTo(20); Click(5);
            Assert.AreEqual(0d, viewer.VerticalOffset); Assert.AreEqual(1, clicks);
            Click(5); Assert.AreEqual(0d, viewer.VerticalOffset); Assert.AreEqual(2, clicks);
            Click(90); Assert.AreEqual(20d, viewer.VerticalOffset); Assert.AreSame(buttons[2], scene.FocusedElement);
            Assert.IsTrue(buttons[4].Focus()); Assert.AreEqual(100d, viewer.VerticalOffset);
            using var foreign = new DrawingButton();
            Assert.ThrowsExactly<ArgumentException>(() => viewer.BringIntoView(foreign));
        }
        finally { foreach (var button in buttons) button.Dispose(); }
    }

    [TestMethod]
    public void VirtualizedBoundsRevealOnlyTheRequiredViewportWithoutHorizontalScrolling()
    {
        using var items = new DrawingVirtualizingItemsControl { ItemsSource = Enumerable.Range(0, 20000).ToArray() };
        using var viewer = new DrawingScrollViewer { Items = items, ItemExtent = 20 };
        viewer.Arrange(new Rect(0, 0, 300, 100)); viewer.UpdateLayout();
        viewer.BringIntoView(new Rect(1000, 2000, 40, 20));
        Assert.AreEqual(0d, viewer.HorizontalOffset); Assert.AreEqual(1920d, viewer.VerticalOffset);
        Assert.IsTrue(items.ItemContainers.Count < 20);
        viewer.BringIntoView(new Rect(0, 1920, 30, 20)); Assert.AreEqual(1920d, viewer.VerticalOffset);
    }
    [TestMethod]
    public void OrdinaryContentUsesBoundedViewportAndBorrowedLifetime()
    {
        using var content = new DrawingStack { Height = 1200, MinWidth = 500 };
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content };
        viewer.Arrange(new Rect(0, 0, 300, 200)); viewer.UpdateLayout();
        Assert.AreEqual(200d, viewer.ViewportHeight);
        Assert.AreEqual(1200d, viewer.ExtentHeight);
        Assert.AreEqual(500d, viewer.ExtentWidth);
        viewer.ScrollTo(10000, 10000);
        Assert.AreEqual(200d, viewer.HorizontalOffset);
        Assert.AreEqual(1000d, viewer.VerticalOffset);
        Assert.AreEqual(new Rect(-200, -1000, 500, 1200), content.LayoutRect);
        content.Height = 100;
        viewer.UpdateLayout();
        Assert.AreEqual(0d, viewer.VerticalOffset);
        viewer.Content = null;
        Assert.IsNull(content.VisualParent); Assert.IsFalse(content.IsDisposed);
        using var items = new DrawingVirtualizingItemsControl();
        viewer.Items = items;
        Assert.ThrowsExactly<InvalidOperationException>(() => viewer.Content = content);
        viewer.Items = null; viewer.Content = content;
        viewer.Dispose(); Assert.IsFalse(content.IsDisposed);
    }

    [TestMethod]
    public void WheelAndTouchPanCancelButtonClickAndClampAtEdges()
    {
        using var scene = new DrawingScene(null);
        using var content = new DrawingStack { Height = 1200 };
        using var button = new DrawingButton { Content = "pan", Height = 100 };
        using var viewer = new DrawingScrollViewer { Content = content };
        content.Children.Add(button); scene.Children.Add(viewer);
        scene.Arrange(new Rect(0, 0, 300, 200)); viewer.Arrange(new Rect(0, 0, 300, 200));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var clicks = 0; button.Click += (_, _) => clicks++;
        scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = 50, Y = 70, PointerId = 1 });
        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Touch) { X = 50, Y = 40, PointerId = 1 });
        scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Touch) { X = 50, Y = 40, PointerId = 1 });
        Assert.AreEqual(30d, viewer.VerticalOffset); Assert.AreEqual(0, clicks);
        scene.OnPointerWheelChanged(new(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { X = 50, Y = 40, DeltaY = -120 });
        Assert.AreEqual(150d, viewer.VerticalOffset);
        content.Dispose(); Assert.IsNull(viewer.Content); Assert.AreEqual(0d, viewer.ExtentHeight);
    }
}
