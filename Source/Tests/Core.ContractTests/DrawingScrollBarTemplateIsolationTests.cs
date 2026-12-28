using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingScrollBarTemplateIsolationTests
{
    private IMxuiApplication? _application;
    [TestInitialize] public void Isolate() { _application = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup] public void Restore() => MxuiApplication.SharedApplication = _application!;
    private static DrawingScrollBarPresenter Chrome(DrawingScrollBar bar) => bar.TemplateNameScope!.Get<DrawingScrollBarPresenter>("PART_Chrome");
    private static PointerEventArgs Mouse(double x, double y) => new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = x, Y = y };
    private static DrawingControlTemplate PlainTemplate() => new(_ => new DrawingRangePresenter { Opacity = .7, ThumbThickness = 5 },
        context => context.RegisterName("PART_Track", context.Root));
    private static void Mount(DrawingScene scene, DrawingElement element, Rect bounds)
    { scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.Children.Add(element); scene.Arrange(new Rect(0, 0, 400, 300)); element.Arrange(bounds); element.UpdateLayout(); }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void BareScrollBarDoesNotEnforceAppearanceOrInventPresentationStates(bool autoHide)
    {
        using var scene = new DrawingScene(); using var bar = new DrawingScrollBar { Theme = null, AutoHide = autoHide, Opacity = .37 };
        Mount(scene, bar, new Rect(0, 0, 200, 12));
        scene.OnPointerMoved(Mouse(50, 6)); bar.Focus(); scene.OnKeyDown(new(Key.Right)); scene.OnPointerExited();
        bar.AutoHide = !autoHide;
        Assert.AreEqual(.37, bar.Opacity); Assert.AreEqual(ValueSource.Local, bar.GetValueSource(DrawingElement.OpacityProperty));
        Assert.IsTrue(bar.IsHitTestVisible); Assert.IsNull(bar.Transitions); Assert.IsNull(bar.TemplateRoot);
        Assert.IsFalse(bar.StyleStates.Any(state => state is "hidden" or "indicator" or "expanded"));
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void TrackOnlyCustomTemplateDoesNotAcquireThemePresentationBehavior(bool installTheme)
    {
        using var scene = new DrawingScene(); using var theme = installTheme ? AntDesignStyles.Attach(scene) : null;
        using var bar = new DrawingScrollBar { Template = PlainTemplate(), AutoHide = true, Opacity = .37 };
        Mount(scene, bar, new Rect(0, 0, 200, 12));
        var track = (DrawingRangePresenter)bar.TemplateRoot!;
        scene.OnPointerMoved(Mouse(50, 6)); scene.OnPointerExited(); bar.AutoHide = false;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(200));
        Assert.AreEqual(.37, bar.Opacity); Assert.AreEqual(.7, track.Opacity); Assert.AreEqual(5d, track.ThumbThickness);
        Assert.IsNull(bar.TemplateNameScope!.Find<DrawingScrollBarPresenter>("PART_Chrome"));
        Assert.IsNull(bar.Transitions); Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void ThemeChromeNeverOverwritesOwnerOrLocalTemplatePartAppearance()
    {
        using var scene = new DrawingScene(); using var theme = AntDesignStyles.Attach(scene);
        using var content = new DrawingStack { Height = 600, Opacity = .61 };
        using var viewer = new DrawingScrollViewer { Content = content };
        Mount(scene, viewer, new Rect(0, 0, 200, 100));
        var bar = viewer.VerticalScrollBar!; var chrome = Chrome(bar);
        var track = bar.TemplateNameScope!.Get<DrawingRangePresenter>("PART_Track");
        var arrow = bar.TemplateNameScope.Get<DrawingRepeatButton>("PART_IncreaseButton");
        bar.Opacity = .37; chrome.Transitions = null; chrome.Opacity = .23;
        track.Transitions = null; track.ThumbThickness = 5; arrow.IsHitTestVisible = false;
        var contentBounds = content.LayoutRect;
        scene.OnPointerMoved(Mouse(195, 50));
        Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, chrome.DisplayMode);
        scene.OnPointerExited();
        Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, chrome.DisplayMode);
        Assert.AreEqual(.37, bar.Opacity); Assert.AreEqual(ValueSource.Local, bar.GetValueSource(DrawingElement.OpacityProperty));
        Assert.AreEqual(.23, chrome.Opacity); Assert.AreEqual(ValueSource.Local, chrome.GetValueSource(DrawingElement.OpacityProperty));
        Assert.AreEqual(5d, track.ThumbThickness); Assert.IsFalse(arrow.IsHitTestVisible);
        Assert.AreEqual(contentBounds, content.LayoutRect); Assert.AreEqual(.61, content.Opacity);
    }

    [TestMethod]
    public void TemplateReplacementRetiresOnlyPresentationAndLeavesCustomAppearanceIntact()
    {
        using var scene = new DrawingScene(); using var theme = AntDesignStyles.Attach(scene);
        using var bar = new DrawingScrollBar { AutoHide = true, Opacity = .37 };
        Mount(scene, bar, new Rect(0, 0, 200, 12));
        var previous = Chrome(bar); scene.OnPointerMoved(Mouse(50, 6));
        Assert.IsTrue(scene.Animations.HasActiveAnimations);
        bar.Template = PlainTemplate(); bar.UpdateLayout();
        Assert.IsTrue(previous.IsDisposed); Assert.IsFalse(scene.Animations.HasActiveAnimations);
        bar.AutoHide = false; scene.OnPointerExited(); bar.Focus(); scene.OnKeyDown(new(Key.Right));
        Assert.AreEqual(.37, bar.Opacity); Assert.AreEqual(.7, ((DrawingElement)bar.TemplateRoot!).Opacity);
        Assert.IsNull(bar.Transitions); Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }

    [TestMethod]
    public void AnyTemplateOwnedViewportGetsPresentationWithoutHostOrContentCode()
    {
        using var scene = new DrawingScene(); using var theme = AntDesignStyles.Attach(scene);
        DrawingButton? content = null; DrawingScrollBar? bar = null;
        using var host = new DrawingTemplatedControl { Template = new DrawingControlTemplate(_ =>
        {
            var root = new DrawingPanel();
            content = new DrawingButton { Content = "Unmodified content", Opacity = .61 };
            bar = new DrawingScrollBar { Orientation = Orientation.Vertical, Width = 12, Height = 200, Maximum = 500 };
            root.Children.Add(content); root.Children.Add(bar); return root;
        }) };
        Mount(scene, host, new Rect(20, 20, 200, 200));
        content!.Arrange(new Rect(0, 0, 188, 200)); bar!.Arrange(new Rect(188, 0, 12, 200));
        var chrome = Chrome(bar); var bounds = content.LayoutRect;
        scene.OnPointerMoved(Mouse(40, 60)); Assert.AreEqual(DrawingScrollBarDisplayMode.Indicator, chrome.DisplayMode);
        scene.OnPointerMoved(Mouse(214, 100)); Assert.AreEqual(DrawingScrollBarDisplayMode.Expanded, chrome.DisplayMode);
        scene.OnPointerMoved(Mouse(350, 250)); Assert.AreEqual(DrawingScrollBarDisplayMode.Hidden, chrome.DisplayMode);
        Assert.AreEqual(bounds, content.LayoutRect); Assert.AreEqual(.61, content.Opacity);
        Assert.AreEqual(1d, host.Opacity); Assert.AreEqual(1d, bar.Opacity);
    }
}
