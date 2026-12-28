using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingScrollBarThreeStageTests
{
    private static DrawingScrollBarPresenter Chrome(DrawingScrollBar bar) => bar.TemplateNameScope!.Get<DrawingScrollBarPresenter>("PART_Chrome");
    private IMxuiApplication? _application;
    [TestInitialize] public void Isolate() { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _application!;
    private static PointerEventArgs Mouse(PointerPhase phase, double x, double y) => new(phase, PointerDeviceType.Mouse)
    { X = x, Y = y, PointerId = 71, Button = MouseButton.Left };
    private static void Settle(DrawingScene scene) => scene.Animations.Tick(TimeSpan.FromMilliseconds(200));
    private static void Mount(DrawingScene scene, DrawingScrollViewer viewer)
    { scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.Children.Add(viewer); scene.Arrange(new Rect(0, 0, 200, 100)); viewer.Arrange(new Rect(0, 0, 200, 100)); viewer.UpdateLayout(); }

    [TestMethod]
    public void ViewportIndicatorExpandsAtEdgeAndReturnsToHiddenWithoutLayoutChange()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content }; using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        var bar = viewer.VerticalScrollBar!; var track = bar.TemplateNameScope!.Get<DrawingRangePresenter>("PART_Track");
        var arrow = bar.TemplateNameScope.Get<DrawingRepeatButton>("PART_IncreaseButton");
        var bounds = content.LayoutRect; var travel = track.LayoutRect; var thumb = track.ThumbDiameter;
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(bar).DisplayMode);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 30, 30)); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(bar).DisplayMode); Assert.AreEqual(2d, track.ThumbThickness);
        Assert.AreEqual(0d, arrow.Opacity); Assert.IsFalse(arrow.IsHitTestVisible);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, 50)); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(bar).DisplayMode); Assert.AreEqual(8d, track.ThumbThickness);
        Assert.AreEqual(1d, arrow.Opacity); Assert.IsTrue(arrow.IsHitTestVisible);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 30, 30)); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(bar).DisplayMode);
        scene.OnPointerExited(); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(bar).DisplayMode); Assert.AreEqual(0d, Chrome(bar).Opacity);
        Assert.AreEqual(bounds, content.LayoutRect); Assert.AreEqual(travel, track.LayoutRect); Assert.AreEqual(thumb, track.ThumbDiameter);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void MovingBetweenHandledDescendantsDoesNotHideTheViewportIndicator()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600 };
        using var first = new DrawingButton { Height = 40 }; using var second = new DrawingButton { Height = 40 };
        content.Children.Add(first); content.Children.Add(second);
        using var viewer = new DrawingScrollViewer { Content = content }; using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        DrawingTree.AddHandler(first, DrawingInputRoutedEvents.PointerMoved, (_, e) => e.Handled = true);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 30, 20)); Settle(scene);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 30, 60));
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(viewer.VerticalScrollBar!).DisplayMode);
        Assert.AreEqual(1d, Chrome(viewer.VerticalScrollBar!).Opacity);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void EndButtonsStepRepeatClampAndRespectReversedDirection(bool horizontal)
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600, MinWidth = 700 };
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content, AutoHideScrollBars = false };
        using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        var bar = horizontal ? viewer.HorizontalScrollBar! : viewer.VerticalScrollBar!;
        bar.SmallChange = 7; bar.Value = 50;
        var increase = bar.TemplateNameScope!.Get<DrawingRepeatButton>("PART_IncreaseButton");
        var decrease = bar.TemplateNameScope.Get<DrawingRepeatButton>("PART_DecreaseButton");
        var x = bar.LayoutRect.X + increase.LayoutRect.X + increase.LayoutRect.Width / 2;
        var y = bar.LayoutRect.Y + increase.LayoutRect.Y + increase.LayoutRect.Height / 2;
        Assert.AreSame(increase, scene.HitTest(new Point(x, y)));
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, x, y)); scene.OnPointerPressed(Mouse(PointerPhase.Pressed, x, y));
        Assert.AreEqual(57d, bar.Value, "Arrow focus must not reveal/scroll the chrome as content.");
        increase.AdvanceRepeat(TimeSpan.FromMilliseconds(increase.Delay)); Assert.AreEqual(64d, bar.Value);
        scene.OnPointerReleased(Mouse(PointerPhase.Released, x, y));
        increase.AdvanceRepeat(TimeSpan.FromSeconds(1)); Assert.AreEqual(64d, bar.Value);
        Assert.AreEqual(bar.Value, horizontal ? viewer.HorizontalOffset : viewer.VerticalOffset);
        bar.IsDirectionReversed = true; increase.OnClick(); Assert.AreEqual(57d, bar.Value);
        decrease.OnClick(); Assert.AreEqual(64d, bar.Value);
        bar.Value = bar.Minimum; Assert.IsFalse(increase.IsEnabled); increase.OnClick(); Assert.AreEqual(bar.Minimum, bar.Value);
        bar.Value = bar.Maximum; Assert.IsFalse(decrease.IsEnabled); decrease.OnClick(); Assert.AreEqual(bar.Maximum, bar.Value);
    }

    [TestMethod]
    public void ExpandedThumbRemainsCapturedOutsideTheViewportAndReleasesCleanly()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content }; using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        var bar = viewer.VerticalScrollBar!;
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, 20));
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 195, 20)); Assert.IsTrue(bar.IsDragging);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 300, 200));
        Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(bar).DisplayMode);
        scene.OnPointerReleased(Mouse(PointerPhase.Released, 300, 200));
        Assert.IsFalse(bar.IsDragging); Assert.AreEqual(bar.Maximum, bar.Value);
        Settle(scene); Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(bar).DisplayMode);
        Assert.IsTrue(bar.IsFocused, "Mouse focus may remain without keeping chrome expanded.");
    }

    [TestMethod]
    public void DeferredScrollingMovesContentOnlyWhenTheThumbDragEnds()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content, IsDeferredScrollingEnabled = true }; using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        var bar = viewer.VerticalScrollBar!;
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, 20));
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 195, 20)); Assert.IsTrue(bar.IsDragging);
        Assert.AreEqual(0d, viewer.VerticalOffset, "Pressing the thumb itself does not scroll.");
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, 60));
        Assert.IsTrue(bar.Value > 0, "The thumb follows the pointer.");
        Assert.AreEqual(0d, viewer.VerticalOffset, "Content stays put while the thumb is dragged.");
        scene.OnPointerReleased(Mouse(PointerPhase.Released, 195, 60));
        Assert.IsFalse(bar.IsDragging);
        Assert.IsTrue(viewer.VerticalOffset > 0);
        Assert.AreEqual(bar.Value, viewer.VerticalOffset, .5, "Releasing the thumb applies its position once.");
    }

    [TestMethod]
    public void BothAxesShareViewportHoverWhileOnlyTheHoveredAxisExpands()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600, MinWidth = 700 };
        using var viewer = new DrawingScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content }; using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 30, 30));
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(viewer.VerticalScrollBar!).DisplayMode);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(viewer.HorizontalScrollBar!).DisplayMode);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, 40));
        Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(viewer.VerticalScrollBar!).DisplayMode);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(viewer.HorizontalScrollBar!).DisplayMode);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 40, 95));
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(viewer.VerticalScrollBar!).DisplayMode);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(viewer.HorizontalScrollBar!).DisplayMode);
    }

    [TestMethod]
    public void DisableHideAndDetachClearHoverAndDoNotRetainAnimations()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content }; using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        var bar = viewer.VerticalScrollBar!;
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 30, 30)); viewer.IsEnabled = false; Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(bar).DisplayMode);
        viewer.IsEnabled = true; Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(bar).DisplayMode);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 30, 30)); viewer.IsVisible = false; Settle(scene);
        viewer.IsVisible = true; Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(bar).DisplayMode);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, 50)); var retired = Chrome(bar); scene.Children.Remove(viewer);
        Assert.IsFalse(scene.Animations.HasActiveAnimations); Assert.IsFalse(retired.IsDisposed);
        Assert.IsNull(retired.VisualRoot); Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, retired.DisplayMode);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 300, 200)); scene.Children.Add(viewer); viewer.UpdateLayout();
        Assert.AreSame(retired, Chrome(bar));
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(bar).DisplayMode);
    }

    [TestMethod]
    public void TouchPanningDoesNotPretendToBeMouseHover()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content }; using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Touch) { X = 40, Y = 40, PointerId = 7 });
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(viewer.VerticalScrollBar!).DisplayMode);
        viewer.AutoHideScrollBars = false; Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(viewer.VerticalScrollBar!).DisplayMode);
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void MouseClickFocusDoesNotPreventReturningToIndicatorAndHidden(bool arrow)
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content }; using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        var bar = viewer.VerticalScrollBar!; bar.Value = 50;
        var y = arrow ? 94 : 30;
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, y));
        scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 195, y)); scene.OnPointerReleased(Mouse(PointerPhase.Released, 195, y));
        Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(bar).DisplayMode);
        Assert.IsNotNull(scene.FocusedElement);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 30, 30)); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(bar).DisplayMode);
        Assert.AreEqual(2d, bar.TemplateNameScope!.Get<DrawingRangePresenter>("PART_Track").ThumbThickness);
        scene.OnPointerExited(); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(bar).DisplayMode); Assert.AreEqual(0d, Chrome(bar).Opacity);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void KeyboardCanRevealChromeButSubsequentMouseMotionRestoresPointerPolicy()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content }; using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        var bar = viewer.VerticalScrollBar!;
        Assert.IsTrue(bar.Focus()); scene.OnKeyDown(new(Key.Down)); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(bar).DisplayMode);
        Assert.IsTrue(bar.Value > 0);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 30, 30)); Settle(scene);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(bar).DisplayMode);
        Assert.IsTrue(bar.IsFocused);
        scene.OnPointerExited(); Settle(scene); Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(bar).DisplayMode);
    }

    [TestMethod]
    public void CoordinateFreeSceneHoverRevalidationPreservesExpandedChrome()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content }; using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        var bar = viewer.VerticalScrollBar!;
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, 50));
        DrawingInputRoutedEvents.RaisePointer(bar, DrawingInputRoutedEvents.PointerEntered, new(PointerPhase.Entered, PointerDeviceType.Unknown));
        Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, Chrome(bar).DisplayMode);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 30, 30));
        DrawingInputRoutedEvents.RaisePointer(viewer, DrawingInputRoutedEvents.PointerEntered, new(PointerPhase.Entered, PointerDeviceType.Unknown));
        Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, Chrome(bar).DisplayMode);
    }

    [TestMethod]
    public void MotionWithinOneStateDoesNotRestartTheRevealAnimation()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content }; using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        var bar = viewer.VerticalScrollBar!; var track = bar.TemplateNameScope!.Get<DrawingRangePresenter>("PART_Track");
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, 50)); scene.Animations.Tick(TimeSpan.FromMilliseconds(75));
        Assert.AreEqual(.5d, Chrome(bar).Opacity, 1e-8);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, 51)); scene.Animations.Tick(TimeSpan.FromMilliseconds(75));
        Assert.AreEqual(1d, Chrome(bar).Opacity); Assert.AreEqual(8d, track.ThumbThickness);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void ReducedMotionUsesTheSameStatesWithoutAnimating()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content, IsReducedMotionPreferred = true };
        using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        var bar = viewer.VerticalScrollBar!; var track = bar.TemplateNameScope!.Get<DrawingRangePresenter>("PART_Track");
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 30, 30)); Assert.AreEqual(1d, Chrome(bar).Opacity); Assert.AreEqual(2d, track.ThumbThickness);
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, 50)); Assert.AreEqual(8d, track.ThumbThickness);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void UnloadingDuringArrowRepeatStopsItsSceneClock()
    {
        using var scene = new DrawingScene(null); using var content = new DrawingStack { Height = 600 };
        using var viewer = new DrawingScrollViewer { Content = content }; using var theme = AntDesignStyles.Attach(scene); Mount(scene, viewer);
        var bar = viewer.VerticalScrollBar!; scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, 50));
        var arrow = bar.TemplateNameScope!.Get<DrawingRepeatButton>("PART_IncreaseButton");
        scene.OnPointerMoved(Mouse(PointerPhase.Moved, 195, 94)); scene.OnPointerPressed(Mouse(PointerPhase.Pressed, 195, 94));
        var value = bar.Value; Assert.IsTrue(value > 0);
        scene.OnUnloaded(); arrow.AdvanceRepeat(TimeSpan.FromSeconds(1));
        Assert.AreEqual(value, bar.Value); Assert.IsFalse(arrow.IsPressed);
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, Chrome(bar).DisplayMode);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void TemplateReplacementRemovesOldArrowHandlersAndRetainsLegacyTrackTemplates()
    {
        using var scene = new DrawingScene(null); using var theme = AntDesignStyles.Attach(scene);
        using var bar = new DrawingScrollBar { Value = 50 }; scene.Children.Add(bar); bar.Arrange(new Rect(0, 0, 200, 12));
        var old = bar.TemplateNameScope!.Get<DrawingRepeatButton>("PART_IncreaseButton");
        bar.Template = new DrawingControlTemplate(owner =>
        {
            var part = new DrawingRangePresenter(); var scope = new DrawingNameScope(); scope.Register("PART_Track", part);
            DrawingTree.SetNameScope(part, scope); return part;
        });
        bar.ApplyTemplate(); bar.Arrange(new Rect(0, 0, 200, 12));
        Assert.IsTrue(old.IsDisposed); old.OnClick(); Assert.AreEqual(50d, bar.Value);
        Assert.IsNull(bar.TemplateNameScope!.Find<DrawingRepeatButton>("PART_IncreaseButton"));
        bar.OnGotFocus(EventArgs.Empty); bar.OnKeyDown(new(Key.PageDown)); Assert.AreEqual(60d, bar.Value);
        bar.OnKeyDown(new(Key.PageUp)); Assert.AreEqual(50d, bar.Value);
    }
}
