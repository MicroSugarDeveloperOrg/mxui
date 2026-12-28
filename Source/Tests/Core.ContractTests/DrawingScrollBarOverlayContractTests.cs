using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingScrollBarOverlayContractTests
{
    private static DrawingScrollBarPresenter Chrome(DrawingScrollBar bar) => bar.TemplateNameScope!.Get<DrawingScrollBarPresenter>("PART_Chrome");
    private IMxuiApplication? _application;
    [TestInitialize] public void Isolate() { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _application!;
    private static PointerEventArgs Pointer(PointerPhase phase, double x, double y) => new(phase, PointerDeviceType.Mouse)
    { X = x, Y = y, PointerId = 1, Button = phase is PointerPhase.Pressed or PointerPhase.Released ? MouseButton.Left : MouseButton.None };
    private static PointerEventArgs Wheel(double x, double y, double delta = -120) => new(PointerPhase.WheelChanged, PointerDeviceType.Mouse)
    { X = x, Y = y, DeltaY = delta };
    private static void Layout(DrawingScrollViewer viewer, double width = 200, double height = 100)
    { viewer.Arrange(new Rect(0, 0, width, height)); viewer.UpdateLayout(); }

    [TestMethod]
    public void HiddenOverlayRetainsHitRegionAndAnimatesWithoutResizingContent()
    {
        using var scene = new DrawingScene(null); scene.OnLoaded();
        using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content }; scene.Children.Add(viewer);
        using var theme = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 200, 100)); Layout(viewer);
        var bar = viewer.VerticalScrollBar!; Assert.IsNotNull(bar); Assert.IsTrue(bar.IsVisible);
        Assert.AreEqual(0d, Chrome(bar).Opacity); Assert.IsNotNull(bar.TemplateRoot);
        var bounds = content.LayoutRect;
        Assert.AreSame(bar, scene.HitTest(new Point(195, 50)));
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 195, 50));
        Assert.IsTrue(scene.Animations.HasActiveAnimations);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(75)); Assert.AreEqual(.5d, Chrome(bar).Opacity, 1e-8);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(75)); Assert.AreEqual(1d, Chrome(bar).Opacity);
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 40, 50));
        scene.Animations.Tick(TimeSpan.FromMilliseconds(150)); Assert.AreEqual(1d, Chrome(bar).Opacity);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(bar).DisplayMode);
        scene.OnPointerExited();
        scene.Animations.Tick(TimeSpan.FromMilliseconds(150)); Assert.AreEqual(0d, Chrome(bar).Opacity);
        Assert.AreEqual(bounds, content.LayoutRect); Assert.AreEqual(200d, viewer.ViewportWidth);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void OverlayTrackAndDragSynchronizeOffsetsAndNeverScrollToRevealTheirOwnFocus()
    {
        using var scene = new DrawingScene(null); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content }; scene.Children.Add(viewer);
        using var theme = AntDesignStyles.Attach(scene); scene.Arrange(new Rect(0, 0, 200, 100)); Layout(viewer);
        viewer.ScrollTo(200); var bar = viewer.VerticalScrollBar!;
        Assert.AreEqual(200d, bar.Value); Assert.AreEqual(500d, bar.Maximum); Assert.AreEqual(100d, bar.ViewportSize);
        Assert.IsTrue(bar.Focus()); Assert.AreEqual(200d, viewer.VerticalOffset);
        bar.SetInteractiveValue(400); Assert.AreEqual(400d, viewer.VerticalOffset);
        viewer.ScrollTo(0); bar.IsMoveToPointEnabled = true;
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, 195, 15));
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 195, 95));
        scene.OnPointerReleased(Pointer(PointerPhase.Released, 195, 95));
        Assert.AreEqual(500d, viewer.VerticalOffset); Assert.AreEqual(viewer.VerticalOffset, bar.Value);
        Assert.IsFalse(bar.IsDragging);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void OrdinaryAndVirtualContentShareOverflowVisibilityAndReleaseOnlyOwnedChrome(bool virtualized)
    {
        using var content = new DrawingStack { Height = 600 };
        using var items = new DrawingVirtualizingItemsControl
        { ItemsSource = Enumerable.Range(0, 60).ToArray(), ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock { Height = 20, Text = "row" }) };
        var viewer = new DrawingScrollViewer { ItemExtent = 20 };
        if (virtualized) viewer.Items = items; else viewer.Content = content;
        Layout(viewer); var bar = viewer.VerticalScrollBar!; Assert.IsNotNull(bar);
        Assert.IsTrue(bar.IsVisible); Assert.IsTrue(bar.AutoHide);
        viewer.AutoHideScrollBars = false; Assert.AreEqual(1d, bar.Opacity);
        viewer.ScrollBarThickness = 18; viewer.UpdateLayout(); Assert.AreEqual(18d, bar.LayoutRect.Width); // Template layout places the chrome.
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        Assert.IsFalse(bar.IsVisible); viewer.ScrollTo(100); Assert.AreEqual(100d, viewer.VerticalOffset);
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Assert.AreEqual(0d, viewer.VerticalOffset); viewer.ScrollTo(100); Assert.AreEqual(0d, viewer.VerticalOffset);
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Visible; Assert.IsTrue(bar.IsVisible); Assert.IsFalse(bar.AutoHide);
        viewer.Dispose(); Assert.IsTrue(bar.IsDisposed); Assert.IsFalse(content.IsDisposed); Assert.IsFalse(items.IsDisposed);
        Assert.IsNull(virtualized ? items.VisualParent : content.VisualParent);
    }

    [TestMethod]
    public void BothAxesOverlayUseProportionalRangeAndViewportLocalCornerGeometry()
    {
        using var content = new DrawingStack { Height = 600, MinWidth = 700 };
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content }; Layout(viewer);
        var horizontal = viewer.HorizontalScrollBar!; var vertical = viewer.VerticalScrollBar!;
        Assert.IsTrue(horizontal.IsVisible); Assert.IsTrue(vertical.IsVisible);
        Assert.AreEqual(new Rect(188, 0, 12, 88), vertical.LayoutRect);
        Assert.AreEqual(new Rect(0, 88, 188, 12), horizontal.LayoutRect);
        viewer.ScrollTo(100, 200); Assert.AreEqual(100d, horizontal.Value); Assert.AreEqual(200d, vertical.Value);
        horizontal.SetInteractiveValue(300); Assert.AreEqual(300d, viewer.HorizontalOffset);
        Assert.AreEqual(200d, viewer.VerticalOffset);
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden; viewer.UpdateLayout();
        Assert.AreEqual(100d, vertical.LayoutRect.Height);
    }

    [TestMethod]
    public void WheelNeedsNoPriorMotionAndBubblesOnlyWhenDrawingViewportCannotMove()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 400 };
        using var viewer = new DrawingScrollViewer { Content = content }; scene.Children.Add(viewer);
        scene.Arrange(new Rect(0, 0, 200, 100)); Layout(viewer);
        var first = Wheel(40, 40); scene.OnPointerWheelChanged(first);
        Assert.AreEqual(120d, viewer.VerticalOffset); Assert.IsTrue(first.Handled);
        viewer.ScrollTo(viewer.ScrollableExtent); var edge = Wheel(40, 40); scene.OnPointerWheelChanged(edge);
        Assert.IsFalse(edge.Handled);
        var noPosition = new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse) { DeltaY = -120 };
        scene.OnPointerWheelChanged(noPosition); Assert.IsFalse(noPosition.Handled);
    }

    [TestMethod]
    public void NestedDrawingViewportAtItsEdgeForwardsWheelToTheOuterViewport()
    {
        using var scene = new DrawingScene(null); using var innerContent = new DrawingStack { Height = 400 };
        using var inner = new DrawingScrollViewer { Height = 80, Content = innerContent };
        using var outerContent = new DrawingStack { Height = 700 }; outerContent.Children.Add(inner);
        using var outer = new DrawingScrollViewer { Content = outerContent }; scene.Children.Add(outer);
        scene.Arrange(new Rect(0, 0, 200, 100)); Layout(outer); inner.UpdateLayout();
        inner.ScrollTo(inner.ScrollableExtent); var pointer = Wheel(40, 40); scene.OnPointerWheelChanged(pointer);
        Assert.AreEqual(120d, outer.VerticalOffset); Assert.IsTrue(pointer.Handled);
    }

    [TestMethod]
    public void DirectPointerConsumerCanPreventViewportWheelHandling()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingTextBlock { Text = "consume", Height = 400 };
        using var viewer = new DrawingScrollViewer { Content = content }; scene.Children.Add(viewer);
        scene.Arrange(new Rect(0, 0, 200, 100)); Layout(viewer);
        content.PointerWheelChanged += (_, pointer) => pointer.Handled = true;
        var input = Wheel(40, 40); scene.OnPointerWheelChanged(input);
        Assert.IsTrue(input.Handled); Assert.AreEqual(0d, viewer.VerticalOffset);
    }

    [TestMethod]
    public void ListPresenterUsesTheSameOverlayAndDoesNotCountBarsAsListItems()
    {
        using var scene = new DrawingScene(null); using var list = new DrawingListBox { Height = 100, ItemExtent = 20, ItemsSource = Enumerable.Range(0, 100).ToArray() };
        scene.Children.Add(list); using var theme = AntDesignStyles.Attach(scene);
        list.Measure(200, 100); list.Arrange(new Rect(0, 0, 200, 100)); list.UpdateLayout();
        var presenter = list.TemplateNameScope!.Find<DrawingListBoxPresenter>("PART_ItemsPresenter")!;
        Assert.IsNotNull(presenter.VerticalScrollBar); Assert.IsTrue(presenter.VerticalScrollBar.IsVisible);
        presenter.VerticalScrollBar.SetInteractiveValue(200);
        Assert.AreEqual(200d, presenter.VerticalOffset); Assert.AreEqual(-1, list.SelectedIndex);
        Assert.IsFalse(presenter.Items!.ItemContainers.Any(item => ReferenceEquals(item, presenter.VerticalScrollBar)));
    }

    [TestMethod]
    public void DetachingDuringRevealReleasesAnimationsAndCanReattachTheSameChrome()
    {
        using var scene = new DrawingScene(null); scene.OnLoaded();
        using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content }; scene.Children.Add(viewer);
        using var theme = AntDesignStyles.Attach(scene);
        scene.Arrange(new Rect(0, 0, 200, 100)); Layout(viewer);
        var bar = viewer.VerticalScrollBar!;
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 195, 50));
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.IsTrue(scene.Animations.HasActiveAnimations);
        var retired = Chrome(bar); scene.Children.Remove(viewer);
        Assert.IsFalse(scene.Animations.HasActiveAnimations); Assert.IsFalse(bar.IsDisposed);
        Assert.IsFalse(retired.IsDisposed); Assert.IsNull(retired.VisualRoot);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, retired.DisplayMode);
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 40, 50));
        scene.Children.Add(viewer); Layout(viewer);
        // A stationary mouse already inside the reattached viewport is revalidated
        // by the scene; it should reveal the indicator without requiring new motion.
        Assert.AreSame(bar, viewer.VerticalScrollBar); Assert.AreSame(retired, Chrome(bar));
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(bar).DisplayMode);
        scene.Animations.Tick(TimeSpan.FromMilliseconds(150));
        Assert.AreEqual(1d, Chrome(bar).Opacity);
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, 195, 50));
        Assert.IsTrue(scene.Animations.HasActiveAnimations);
        viewer.Dispose(); Assert.IsTrue(bar.IsDisposed); Assert.IsFalse(scene.Animations.HasActiveAnimations);
        Assert.IsFalse(content.IsDisposed);
    }

    [TestMethod]
    public void ReplacingBorrowedContentReusesChromeAndRefreshesRangeAndVisibility()
    {
        using var longContent = new DrawingStack { Height = 600 };
        using var shortContent = new DrawingStack { Height = 20 };
        using var viewer = new DrawingScrollViewer { Content = longContent }; Layout(viewer);
        var bar = viewer.VerticalScrollBar!; viewer.ScrollTo(200);
        viewer.Content = shortContent; Layout(viewer);
        Assert.AreSame(bar, viewer.VerticalScrollBar); Assert.IsFalse(bar.IsVisible);
        Assert.AreEqual(0d, viewer.VerticalOffset); Assert.AreEqual(0d, bar.Maximum);
        Assert.IsFalse(longContent.IsDisposed); Assert.IsNull(longContent.VisualParent);
        viewer.Content = longContent; Layout(viewer);
        Assert.AreSame(bar, viewer.VerticalScrollBar); Assert.IsTrue(bar.IsVisible);
        Assert.AreEqual(500d, bar.Maximum); Assert.AreEqual(0d, bar.Value);
    }
}
