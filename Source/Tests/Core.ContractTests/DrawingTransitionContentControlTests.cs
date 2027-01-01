using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Animations;
using Tree = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.Fixture;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingTransitionContentControlTests
{
    [TestMethod]
    [DataRow(DrawingPageTransition.Flip, true)]
    [DataRow(DrawingPageTransition.FlipVertical, false)]
    public void FlipUnfoldsTheNewPageOnItsAxisAndRestoresTheBaseline(DrawingPageTransition mode, bool horizontal)
    {
        using var f = new Fixture(1.5);
        IDrawingTransitionContentControl policy = f.Host; policy.PageTransition = mode;
        var visual = DrawingComposition.GetElementVisual(f.Presenter);
        visual.ScaleX = 1.2; visual.ScaleY = .8; visual.CenterPoint = new Point(4, 5);
        f.Host.Content = f.Second; f.Layout();
        Assert.AreEqual(horizontal ? 1.2 * .001 : 1.2, visual.ScaleX, 1e-12, "The turning axis starts folded edge-on.");
        Assert.AreEqual(horizontal ? .8 : .8 * .001, visual.ScaleY, 1e-12);
        f.Host.CompleteTransition();
        Assert.AreEqual(1.2, visual.ScaleX); Assert.AreEqual(.8, visual.ScaleY);
        Assert.AreEqual(new Point(4, 5), visual.CenterPoint, "The centre is restored.");
    }

    [TestMethod]
    [DataRow(DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromRight, false, 200d, 0d, 1d)]
    [DataRow(DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromRight, true, -150d, 0d, 1d)]
    [DataRow(DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromLeft, false, -200d, 0d, 1d)]
    [DataRow(DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromLeft, true, 150d, 0d, 1d)]
    [DataRow(DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromBottom, false, 0d, 200d, 1d)]
    [DataRow(DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromBottom, true, 0d, 0d, 1d)]
    [DataRow(DrawingPageTransition.Entrance, DrawingSlideNavigationTransitionEffect.FromRight, false, 0d, 140d, 1d)]
    [DataRow(DrawingPageTransition.Entrance, DrawingSlideNavigationTransitionEffect.FromLeft, true, 0d, 0d, 1d)]
    [DataRow(DrawingPageTransition.Drill, DrawingSlideNavigationTransitionEffect.FromRight, false, 0d, 0d, .94)]
    [DataRow(DrawingPageTransition.Drill, DrawingSlideNavigationTransitionEffect.FromRight, true, 0d, 0d, 1.06)]
    [DataRow(DrawingPageTransition.Fade, DrawingSlideNavigationTransitionEffect.FromBottom, true, 0d, 0d, 1d)]
    public void DirectionalProfilesKeepDipDistancesAndPreserveNonIdentityBaseline(DrawingPageTransition mode,
        DrawingSlideNavigationTransitionEffect edge, bool reversed, double x, double y, double scale)
    {
        using var f = new Fixture(1.5);
        IDrawingTransitionContentControl policy = f.Host;
        policy.PageTransition = mode; policy.SlideEffect = edge; policy.IsTransitionReversed = reversed;
        var visual = DrawingComposition.GetElementVisual(f.Presenter);
        visual.OffsetX = 7; visual.OffsetY = -3; visual.ScaleX = 1.2; visual.ScaleY = .8;
        visual.Opacity = .65; visual.CenterPoint = new Point(4, 5);
        var completed = 0; f.Host.TransitionCompleted += (_, _) => completed++;
        f.Host.Content = f.Second; f.Layout();
        Assert.AreEqual(7 + x, visual.OffsetX); Assert.AreEqual(-3 + y, visual.OffsetY);
        Assert.AreEqual(1.2 * scale, visual.ScaleX, 1e-12); Assert.AreEqual(.8 * scale, visual.ScaleY, 1e-12);
        Assert.AreEqual(0d, visual.Opacity); Assert.IsNull(f.First.VisualParent);
        Assert.IsFalse(f.First.IsDisposed); Assert.AreEqual(0, f.Tree.Feature.Creates);
        f.Host.CompleteTransition();
        Assert.AreEqual(7d, visual.OffsetX); Assert.AreEqual(-3d, visual.OffsetY);
        Assert.AreEqual(1.2, visual.ScaleX); Assert.AreEqual(.8, visual.ScaleY);
        Assert.AreEqual(.65, visual.Opacity); Assert.AreEqual(new Point(4, 5), visual.CenterPoint);
        Assert.AreEqual(1, completed); Assert.IsFalse(f.Tree.Scene.Compositor!.HasActiveAnimations);
    }

    [TestMethod]
    [DataRow(DrawingPageTransition.Entrance)] [DataRow(DrawingPageTransition.Slide)] [DataRow(DrawingPageTransition.Drill)]
    public void EarlyFadeDoesNotCompleteOrSnapMotionAndPauseKeepsWholeGroup(DrawingPageTransition mode)
    {
        using var f = new Fixture(); f.Host.PageTransition = mode;
        var visual = DrawingComposition.GetElementVisual(f.Presenter); var completed = 0;
        f.Host.TransitionCompleted += (_, _) => completed++;
        f.Host.Content = f.Second; f.Layout();
        f.Tree.Scene.Compositor!.Tick(TimeSpan.FromMilliseconds(160));
        Assert.AreEqual(1d, visual.Opacity); Assert.IsTrue(f.Host.IsTransitioning); Assert.AreEqual(0, completed);
        var curve = new CubicBezierEasing(.1, .9, .2, 1).Ease(.5);
        if (mode == DrawingPageTransition.Entrance) Assert.AreEqual(140 * (1 - curve), visual.OffsetY, 1e-8);
        if (mode == DrawingPageTransition.Slide) Assert.AreEqual(200 * (1 - curve), visual.OffsetX, 1e-8);
        if (mode == DrawingPageTransition.Drill) Assert.AreEqual(.94 + .06 * curve, visual.ScaleX, 1e-8);
        var offset = visual.OffsetX; var scale = visual.ScaleX;
        f.Host.PauseTransition(); f.Tree.Scene.Compositor.Tick(TimeSpan.FromSeconds(1));
        Assert.IsTrue(f.Host.IsTransitionPaused); Assert.AreEqual(offset, visual.OffsetX); Assert.AreEqual(scale, visual.ScaleX);
        f.Host.ResumeTransition(); f.Tree.Scene.Compositor.Tick(TimeSpan.FromMilliseconds(160));
        Assert.IsFalse(f.Host.IsTransitioning); Assert.AreEqual(1, completed);
        Assert.AreEqual(0d, visual.OffsetX); Assert.AreEqual(0d, visual.OffsetY); Assert.AreEqual(1d, visual.ScaleX);
    }

    [TestMethod]
    public void EdgeChangesAndInheritedReducedMotionCancelWithoutReplayOrStaleCompletion()
    {
        using var f = new Fixture(); f.Host.PageTransition = DrawingPageTransition.Slide;
        var visual = DrawingComposition.GetElementVisual(f.Presenter); var completed = 0;
        f.Host.TransitionCompleted += (_, _) => completed++;
        f.Host.Content = f.Second; f.Layout();
        f.Host.SlideEffect = DrawingSlideNavigationTransitionEffect.FromBottom;
        Assert.IsFalse(f.Host.IsTransitioning); Assert.AreEqual(0d, visual.OffsetX);
        f.Host.Content = f.First; f.Layout(); Assert.AreEqual(200d, visual.OffsetY);
        f.Tree.Scene.IsReducedMotionPreferred = true;
        Assert.IsFalse(f.Host.IsTransitioning); Assert.AreEqual(0d, visual.OffsetY);
        f.Host.Content = f.Second; f.Layout(); Assert.IsFalse(f.Host.IsTransitioning);
        f.Tree.Scene.IsReducedMotionPreferred = false; f.Layout(); Assert.IsFalse(f.Host.IsTransitioning);
        f.Tree.Scene.Compositor!.Tick(TimeSpan.FromSeconds(5)); Assert.AreEqual(0, completed);
        f.Host.Content = f.First; f.Layout(); Assert.IsTrue(f.Host.IsTransitioning);
    }

    [TestMethod]
    [DataRow(1L)] [DataRow(1600000L)] [DataRow(6000000L)]
    public void ConfiguredDurationOwnsWholeGroupIncludingTinyIntervals(long ticks)
    {
        using var f = new Fixture(); f.Host.PageTransition = DrawingPageTransition.Drill;
        f.Host.TransitionDuration = TimeSpan.FromTicks(ticks);
        var completed = 0; f.Host.TransitionCompleted += (_, _) => completed++;
        f.Host.Content = f.Second; f.Layout(); Assert.IsTrue(f.Host.IsTransitioning);
        f.Tree.Scene.Compositor!.Tick(TimeSpan.FromTicks(ticks - 1)); Assert.IsTrue(f.Host.IsTransitioning);
        f.Tree.Scene.Compositor.Tick(TimeSpan.FromTicks(1)); Assert.IsFalse(f.Host.IsTransitioning);
        Assert.AreEqual(1, completed); Assert.IsFalse(f.Tree.Scene.Compositor.HasActiveAnimations);
    }

    [TestMethod]
    public void InvalidPolicyAssignmentPreservesCurrentAnimationAndPolicy()
    {
        using var f = new Fixture(); f.Host.PageTransition = DrawingPageTransition.Slide;
        f.Host.Content = f.Second; f.Layout();
        f.Host.SlideEffect = (DrawingSlideNavigationTransitionEffect)99;
        f.Host.PageTransition = (DrawingPageTransition)99;
        f.Host.TransitionDuration = TimeSpan.FromMilliseconds(-1);
        Assert.AreEqual(DrawingSlideNavigationTransitionEffect.FromRight, f.Host.SlideEffect);
        Assert.AreEqual(DrawingPageTransition.Slide, f.Host.PageTransition);
        Assert.AreEqual(TimeSpan.FromMilliseconds(320), f.Host.TransitionDuration);
        Assert.IsTrue(f.Host.IsTransitioning);
    }

    [TestMethod]
    public void ReturningDrillUsesDistinctScaleCurveAndLongerFade()
    {
        using var f = new Fixture(); f.Host.PageTransition = DrawingPageTransition.Drill;
        f.Host.IsTransitionReversed = true; f.Host.Content = f.Second; f.Layout();
        var visual = DrawingComposition.GetElementVisual(f.Presenter);
        f.Tree.Scene.Compositor!.Tick(TimeSpan.FromMilliseconds(80));
        var scale = new CubicBezierEasing(.12, 0, 0, 1).Ease(.25);
        var fade = new CubicBezierEasing(.17, .17, 0, 1).Ease(.25 / .9);
        Assert.AreEqual(1.06 - .06 * scale, visual.ScaleX, 1e-8);
        Assert.AreEqual(fade, visual.Opacity, 1e-8); Assert.IsTrue(visual.Opacity < 1);
        f.Host.CompleteTransition(); Assert.AreEqual(1d, visual.ScaleX); Assert.AreEqual(1d, visual.Opacity);
    }

    [TestMethod]
    public void NavigationHostInheritsProfilesAndBackDirectionWithoutKeepingTransientPagesAlive()
    {
        using var f = new Fixture(); f.Tree.Scene.Children.Remove(f.Host);
        using var nav = new DrawingNavigationView { Template = MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingContentControlResources.Create(), typeof(DrawingContentControl)),
            PageTransition = DrawingPageTransition.Slide, SlideEffect = DrawingSlideNavigationTransitionEffect.FromLeft };
        f.Tree.Scene.Children.Add(nav);
        nav.Register("home", _ => new DrawingTextBlock { Text = "home" }, DrawingPageCacheMode.Retain);
        nav.Register("details", _ => new DrawingTextBlock { Text = "details" });
        Assert.IsTrue(nav.Navigate("home")); Layout(); Assert.IsFalse(nav.IsTransitioning);
        var home = nav.Content; Assert.IsTrue(nav.Navigate("details")); Layout();
        var details = (IDrawingElement)nav.Content!;
        var visual = DrawingComposition.GetElementVisual((DrawingElement)nav.TemplateRoot!);
        Assert.AreEqual(-200d, visual.OffsetX);
        Assert.IsTrue(nav.GoBack()); Layout(); Assert.AreSame(home, nav.Content);
        Assert.IsTrue(details.IsDisposed); Assert.AreEqual(150d, visual.OffsetX);
        Assert.IsTrue(nav.GoForward()); Layout(); Assert.AreNotSame(details, nav.Content);
        Assert.AreEqual(-200d, visual.OffsetX); nav.CompleteTransition();
        Assert.IsFalse(f.Tree.Scene.Compositor!.HasActiveAnimations);
        void Layout() { nav.Measure(130, 90); nav.Arrange(new Rect(0, 0, 130, 90)); }
    }
    [TestMethod]
    [DataRow(DrawingPageTransition.None)] [DataRow(DrawingPageTransition.Fade)] [DataRow(DrawingPageTransition.Entrance)]
    [DataRow(DrawingPageTransition.Slide)] [DataRow(DrawingPageTransition.Drill)]
    public void ModesAnimateOnlyIncomingPresentationAndRestoreBaseline(DrawingPageTransition mode)
    {
        using var f = new Fixture(); var host = f.Host; host.PageTransition = mode;
        var visual = DrawingComposition.GetElementVisual(f.Presenter); visual.OffsetY = 2; visual.CenterPoint = new Point(3, 4);
        var completed = 0; host.TransitionCompleted += (_, _) => completed++;
        host.Content = f.Second; f.Layout();
        Assert.IsNull(f.First.VisualParent); Assert.IsNull(f.First.LogicalParent); Assert.IsFalse(f.First.IsDisposed);
        Assert.AreSame(host, f.Second.LogicalParent); Assert.AreEqual(mode != DrawingPageTransition.None, host.IsTransitioning);
        Assert.IsTrue(f.Second.RenderTransform.IsIdentity); Assert.AreEqual(1d, f.Second.Opacity);
        if (mode != DrawingPageTransition.None) Assert.AreEqual(0d, visual.Opacity);
        if (mode == DrawingPageTransition.Entrance) Assert.AreEqual(142d, visual.OffsetY);
        if (mode == DrawingPageTransition.Slide) Assert.AreEqual(200d, visual.OffsetX);
        if (mode == DrawingPageTransition.Drill) Assert.AreEqual(.94, visual.ScaleX, 1e-12);
        f.Tree.Scene.Compositor!.Tick(TimeSpan.FromMilliseconds(320));
        Assert.IsFalse(host.IsTransitioning); Assert.AreEqual(2d, visual.OffsetY); Assert.AreEqual(new Point(3, 4), visual.CenterPoint);
        Assert.AreEqual(1d, visual.Opacity); Assert.AreEqual(1d, visual.ScaleX);
        Assert.AreEqual(mode == DrawingPageTransition.None ? 0 : 1, completed);
    }

    [TestMethod]
    public void RapidSwitchPauseReverseNoneAndZeroDurationHaveBoundedOwnership()
    {
        using var f = new Fixture(); var host = f.Host; host.PageTransition = DrawingPageTransition.Slide;
        for (var i = 0; i < 100; i++) { host.Content = i % 2 == 0 ? f.Second : f.First; f.Layout(); }
        Assert.IsTrue(host.IsTransitioning); host.PauseTransition(); Assert.IsTrue(host.IsTransitionPaused);
        var visual = DrawingComposition.GetElementVisual(f.Presenter); var offset = visual.OffsetX;
        f.Tree.Scene.Compositor!.Tick(TimeSpan.FromSeconds(1)); Assert.AreEqual(offset, visual.OffsetX);
        host.ResumeTransition(); f.Tree.Scene.Compositor.Tick(TimeSpan.FromMilliseconds(320)); Assert.IsFalse(host.IsTransitioning);
        host.IsTransitionReversed = true; host.Content = f.Second; f.Layout(); Assert.AreEqual(-150d, visual.OffsetX);
        host.PageTransition = DrawingPageTransition.None; Assert.AreEqual(0d, visual.OffsetX); Assert.IsFalse(host.IsTransitioning);
        host.PageTransition = DrawingPageTransition.Slide; host.TransitionDuration = TimeSpan.Zero; host.Content = f.First; f.Layout();
        Assert.IsFalse(host.IsTransitioning); Assert.IsFalse(f.Tree.Scene.Compositor.HasActiveAnimations);
    }

    [TestMethod]
    public void GeneratedTemplatesDisposeOutgoingButBorrowedPagesNeverDo()
    {
        using var f = new Fixture(); var host = f.Host; var generated = new List<DrawingTextBlock>();
        host.Content = null;
        host.ContentTemplate = new DrawingDataTemplate(_ => { var text = new DrawingTextBlock { Text = "generated" }; generated.Add(text); return text; });
        host.Content = "one"; f.Layout(); var first = f.Presenter.PresentedContent!;
        host.Content = "two"; f.Layout(); var second = f.Presenter.PresentedContent!;
        Assert.IsTrue(first.IsDisposed); Assert.IsFalse(second.IsDisposed); Assert.IsTrue(host.IsTransitioning);
        host.Content = null; Assert.IsFalse(host.IsTransitioning); Assert.IsTrue(second.IsDisposed);
        host.ContentTemplate = null; Assert.IsTrue(generated.All(item => item.IsDisposed));
        Assert.IsFalse(f.First.IsDisposed); Assert.IsFalse(f.Second.IsDisposed);
    }

    [TestMethod]
    public void ResizeTemplateRemovalVisibilityUnloadAndSurfaceChangeCancelCleanly()
    {
        using var f = new Fixture(); var host = f.Host;
        host.Content = f.Second; f.Layout(); host.Arrange(new Rect(0, 0, 135, 90)); Assert.IsFalse(host.IsTransitioning);
        host.Content = f.First; f.Layout(); host.IsVisible = false; Assert.IsFalse(host.IsTransitioning); host.IsVisible = true;
        host.Content = f.Second; f.Layout(); host.OnUnloaded(); Assert.IsFalse(host.IsTransitioning); host.OnLoaded();
        host.Content = f.First; f.Layout(); f.Tree.Renderer.Resize(f.Tree.Surface.Info); Assert.IsFalse(host.IsTransitioning);
        host.Content = f.Second; f.Layout(); host.Template = MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingContentControlResources.Create(), typeof(DrawingContentControl)); Assert.IsFalse(host.IsTransitioning);
        host.Content = f.First; f.Layout(); host.Dispose(); Assert.IsFalse(host.IsTransitioning); Assert.IsFalse(f.First.IsDisposed);
        Assert.IsFalse(f.Tree.Scene.Compositor!.HasActiveAnimations);
    }

    [TestMethod]
    public void SemanticsAndPointerFollowCurrentPageAtAnimatedPosition()
    {
        using var f = new Fixture(); f.Host.Content = f.Second; f.Layout(); f.Tree.Scene.Compositor!.Tick(TimeSpan.FromMilliseconds(160));
        var bounds = DrawingSemanticTree.GetBounds(f.Tree.Scene, f.Second)!.Value;
        var hit = f.Tree.Scene.HitTest(new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2));
        Assert.IsNotNull(hit); Assert.IsNull(DrawingSemanticTree.GetBounds(f.Tree.Scene, f.First));
        Assert.IsFalse(f.First.IsDisposed); Assert.AreEqual(0, f.Tree.Feature.Creates);
    }

    [TestMethod]
    public void MultipleAssignmentsBeforeInitialPresentationNeverReplayAnOldTransition()
    {
        using var tree = new Tree(); using var host = new DrawingTransitionContentControl { Template = MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingContentControlResources.Create(), typeof(DrawingContentControl)) };
        tree.Scene.Children.Remove(tree.Target); tree.Scene.Children.Add(host);
        host.Content = "first"; host.Content = "second";
        host.Arrange(new Rect(0, 0, 130, 90)); Assert.IsFalse(host.IsTransitioning);
        host.Content = "third"; host.Content = "fourth"; host.Arrange(new Rect(0, 0, 130, 90)); Assert.IsTrue(host.IsTransitioning);
        host.CompleteTransition(); Assert.IsFalse(host.IsTransitioning);
    }

    [TestMethod]
    public void ResourceTemplateRefreshCancelsProjectionAnimationBeforeReplacingGeneratedContent()
    {
        using var f = new Fixture(); var host = f.Host;
        host.Content = "one"; f.Layout(); host.Content = "two"; f.Layout(); Assert.IsTrue(host.IsTransitioning);
        var old = f.Presenter.PresentedContent!;
        host.DataTemplates.Add(new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "new template" }));
        Assert.IsFalse(host.IsTransitioning); Assert.IsTrue(old.IsDisposed);
        Assert.IsFalse(f.Tree.Scene.Compositor!.HasActiveAnimations);
    }

    [TestMethod]
    public void ReentrantCompletionSwitchesToNewestContentWithoutStaleCallbacks()
    {
        using var f = new Fixture(); var completed = 0;
        f.Host.TransitionCompleted += (_, _) => { if (++completed == 1) f.Host.Content = f.First; };
        f.Host.Content = f.Second; f.Layout(); f.Tree.Scene.Compositor!.Tick(TimeSpan.FromMilliseconds(320));
        Assert.AreSame(f.First, f.Host.Content); f.Layout(); Assert.IsTrue(f.Host.IsTransitioning);
        f.Tree.Scene.Compositor.Tick(TimeSpan.FromMilliseconds(320)); Assert.AreEqual(2, completed); Assert.IsFalse(f.Host.IsTransitioning);
    }

    [TestMethod]
    [DataRow(DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromRight, false, -1, 0)]
    [DataRow(DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromRight, true, 1, 0)]
    [DataRow(DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromLeft, false, 1, 0)]
    [DataRow(DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromLeft, true, -1, 0)]
    [DataRow(DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromBottom, false, 0, -1)]
    [DataRow(DrawingPageTransition.Slide, DrawingSlideNavigationTransitionEffect.FromBottom, true, 0, 1)]
    [DataRow(DrawingPageTransition.Fade, DrawingSlideNavigationTransitionEffect.FromRight, false, 0, 0)]
    [DataRow(DrawingPageTransition.Drill, DrawingSlideNavigationTransitionEffect.FromRight, false, 0, 0)]
    [DataRow(DrawingPageTransition.Drill, DrawingSlideNavigationTransitionEffect.FromRight, true, 0, 0)]
    [DataRow(DrawingPageTransition.Flip, DrawingSlideNavigationTransitionEffect.FromRight, false, 0, 0)]
    [DataRow(DrawingPageTransition.FlipVertical, DrawingSlideNavigationTransitionEffect.FromRight, true, 0, 0)]
    public Task OutgoingPageHoldsItsEndpointUntilCompletionIsDispatched(DrawingPageTransition mode,
        DrawingSlideNavigationTransitionEffect edge, bool reversed, int x, int y) => DrawingUiThreadTest.Run(async dispatcher =>
    {
        using var tree = new Tree();
        using var theme = AntDesignStyles.Attach(tree.Scene);
        using var first = new DrawingBorder { Background = Brushes.Red };
        using var second = new DrawingBorder { Background = Brushes.Blue };
        using var host = new DrawingTransitionContentControl
        {
            PageTransition = mode, SlideEffect = edge, IsTransitionReversed = reversed,
            TransitionDuration = TimeSpan.FromMilliseconds(600)
        };
        tree.Scene.Children.Remove(tree.Target);
        tree.Scene.Children.Add(host);
        host.Content = first;
        tree.Scene.OnLoaded();
        host.Measure(160, 120);
        host.Arrange(new Rect(0, 0, 160, 120));
        tree.Render();
        var layer = host.TemplateNameScope!.Find<DrawingTransitionLayer>("PART_OutgoingPresenter")!;
        var presenter = host.TemplateNameScope.Find<DrawingContentPresenter>("PART_ContentPresenter")!;
        Assert.AreSame(first, presenter.PresentedContent, "The fixture must present the initial page before navigation.");
        var outgoing = DrawingComposition.GetElementVisual(layer);
        var compositor = tree.Scene.Compositor!;
        compositor.CompletionDispatcher = dispatcher;
        var completed = 0;
        host.TransitionCompleted += (_, _) => completed++;
        host.Content = second;
        host.Measure(160, 120);
        host.Arrange(new Rect(0, 0, 160, 120));
        Assert.AreSame(first, layer.PresentedContent);
        Assert.IsTrue(host.IsTransitioning);

        compositor.Tick(host.TransitionDuration);
        var expiredFrame = compositor.Commit();
        Assert.AreEqual(0, completed, "This frame must precede the deferred completion callback.");
        Assert.IsFalse(compositor.HasActiveAnimations, "The tracks must already be expired.");
        if (layer.PresentedContent is not null)
        {
            var old = expiredFrame.Visuals.Single(item => item.Id == outgoing.Id);
            switch (mode)
            {
                case DrawingPageTransition.Slide:
                    Assert.AreEqual(x * presenter.LayoutRect.Width, old.Transform.OffsetX, 1e-9, "Horizontal exit endpoint.");
                    Assert.AreEqual(y * presenter.LayoutRect.Height, old.Transform.OffsetY, 1e-9, "Vertical exit endpoint.");
                    break;
                case DrawingPageTransition.Flip:
                    Assert.AreEqual(.001, old.Transform.M11, 1e-9, "The old page must stay folded horizontally.");
                    break;
                case DrawingPageTransition.FlipVertical:
                    Assert.AreEqual(.001, old.Transform.M22, 1e-9, "The old page must stay folded vertically.");
                    break;
                case DrawingPageTransition.Drill:
                    Assert.AreEqual(reversed ? .94 : 1.06, old.Transform.M11, 1e-9, "Outgoing scale must reach its endpoint.");
                    Assert.AreEqual(reversed ? .94 : 1.06, old.Transform.M22, 1e-9, "Outgoing scale must reach its endpoint.");
                    Assert.AreEqual(0d, old.Opacity);
                    break;
                default:
                    Assert.AreEqual(0d, old.Opacity, "The old page must stay transparent.");
                    break;
            }
        }

        var published = false;
        var publishedWithOldPage = false;
        EventHandler frameRequested = (_, _) =>
        {
            published = true;
            publishedWithOldPage |= layer.PresentedContent is not null;
        };
        compositor.FrameRequested += frameRequested;
        tree.Scene.Invalidated += frameRequested;
        try { await Task.Yield(); }
        finally
        {
            compositor.FrameRequested -= frameRequested;
            tree.Scene.Invalidated -= frameRequested;
        }
        Assert.AreEqual(1, completed);
        Assert.IsTrue(published, "Finishing must publish the settled state.");
        Assert.IsFalse(publishedWithOldPage, "No invalidation may present partially cleaned-up state.");
        Assert.IsFalse(host.IsTransitioning);
        Assert.IsNull(layer.PresentedContent);
        Assert.IsFalse(first.IsDisposed);
        Assert.AreEqual(0d, outgoing.OffsetX);
        Assert.AreEqual(0d, outgoing.OffsetY);
        Assert.AreEqual(1d, outgoing.ScaleX);
        Assert.AreEqual(1d, outgoing.ScaleY);
        Assert.AreEqual(1d, outgoing.Opacity);
        Assert.AreEqual(0, compositor.Commit().Animations.Count);
    });

    [TestMethod]
    public void SlideTransitionSubPageTextBoxUpdatesCaretAndDrawnTextAfterFocusAndEdit()
    {
        using var surface = new RecordableSoftwareSurface(new Size(320, 200));
        using var scene = new DrawingScene(null);
        using var theme = AntDesignStyles.Attach(scene);
        using var login = new DrawingBorder { Width = 320, Height = 200 };
        using var textBox = new DrawingTextBox { Text = "100", Width = 240, Height = 36 };
        using var unrelated = new DrawingTextBox { Text = "keep", Width = 240, Height = 36 };
        var unrelatedDraws = 0;
        var unrelatedPresenter = new SpyTextBoxPresenter(() => unrelatedDraws++);
        unrelated.Theme = null;
        unrelated.Template = new DrawingControlTemplate(_ => unrelatedPresenter, ctx => ctx.RegisterName("PART_TextPresenter", unrelatedPresenter));
        using var subPage = new DrawingStack { Spacing = 8 };
        subPage.Children.Add(textBox);
        subPage.Children.Add(unrelated);
        using var subHost = new DrawingContentControl();
        using var home = new DrawingStack { Spacing = 8 };
        home.Children.Add(subHost);
        using var transition = new DrawingTransitionContentControl
        {
            PageTransition = DrawingPageTransition.Slide,
            SlideEffect = DrawingSlideNavigationTransitionEffect.FromRight,
            TransitionDuration = TimeSpan.FromMilliseconds(160),
            Content = login
        };
        scene.Content = transition;

        var renderer = scene.CreateRenderer();
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        long frame = 0;
        void Paint() => renderer.Render(new RenderFrame(++frame, TimeSpan.FromMilliseconds(frame * 16), TimeSpan.FromMilliseconds(16)));

        try
        {
            scene.OnLoaded();
            Paint();

            transition.Content = home;
            Paint();
            Assert.IsTrue(transition.IsTransitioning);
            scene.Compositor!.Tick(transition.TransitionDuration);
            transition.CompleteTransition();
            Assert.IsFalse(transition.IsTransitioning);
            Paint();

            subHost.Content = subPage;
            Paint();
            Assert.IsTrue(surface.DrawnTexts.Contains("100"), "Initial sub-page paint should render the initial text.");
            Assert.IsNull(textBox.CaretBounds);
            Assert.AreEqual(1, unrelatedDraws, "Unrelated presenter records once on initial paint.");

            surface.DrawnTexts.Clear();
            scene.OnGotFocus(EventArgs.Empty);
            Assert.IsTrue(textBox.Focus());
            scene.OnKeyDown(new KeyEventArgs(MicroSugar.Mxui.Input.Key.A, MicroSugar.Mxui.Input.ModifierKeys.Ctrl));
            scene.OnTextInput(new MicroSugar.Mxui.Input.TextInputEventArgs("987654"));
            Assert.IsTrue(textBox.IsFocused);
            Assert.AreEqual("987654", textBox.Text);

            Paint();

            Assert.IsNotNull(textBox.CaretBounds,
                $"C443: DrawingTextBox inside a post-transition sub-page kept CaretBounds == null after focus/edit (Rec={scene.CompositionContentRecordCount}, Rep={scene.CompositionContentReplayCount}).");
            Assert.IsTrue(surface.DrawnTexts.Contains("987654"),
                $"C443: Post-transition paint replayed stale text [{string.Join(", ", surface.DrawnTexts)}] instead of '987654'.");
            Assert.AreEqual(1, unrelatedDraws, "Unrelated presenter must stay cached and not re-record.");
        }
        finally
        {
            renderer.Detach();
        }
    }

    [TestMethod]
    public void SlideTransitionListBoxSelectionUpdatesVisualWithoutRerecordingUnrelatedPresenter()
    {
        using var surface = new RecordableSoftwareSurface(new Size(320, 200));
        using var scene = new DrawingScene(null);
        using var theme = AntDesignStyles.Attach(scene);
        using var login = new DrawingBorder { Width = 320, Height = 200 };
        using var list = new DrawingListBox { Theme = null, ItemsSource = new[] { "A", "B" }, SelectedIndex = 0, Width = 140, Height = 80 };
        var listPresenter = new SpyListBoxPresenter(list);
        list.Template = new DrawingControlTemplate(_ => listPresenter, ctx => ctx.RegisterName("PART_ItemsPresenter", listPresenter));
        using var unrelated = new DrawingListBox { Theme = null, ItemsSource = new[] { "X", "Y" }, SelectedIndex = 0, Width = 140, Height = 80 };
        var unrelatedPresenter = new SpyListBoxPresenter(unrelated);
        unrelated.Template = new DrawingControlTemplate(_ => unrelatedPresenter, ctx => ctx.RegisterName("PART_ItemsPresenter", unrelatedPresenter));

        using var home = new DrawingStack { Spacing = 8 };
        home.Children.Add(list);
        home.Children.Add(unrelated);
        using var transition = CreateSlideHost(login);
        scene.Content = transition;

        RunAfterSlide(scene, surface, transition, home, Paint =>
        {
            Assert.IsTrue(surface.DrawnTexts.Contains("list:0"));
            Assert.AreEqual(1, listPresenter.DrawCount);
            Assert.AreEqual(1, unrelatedPresenter.DrawCount);

            surface.DrawnTexts.Clear();
            list.SelectedIndex = 1;
            list.InvalidateVisual();
            Paint();

            Assert.IsTrue(surface.DrawnTexts.Contains("list:1"),
                $"C443: ListBox presenter stayed stale after selection change [{string.Join(", ", surface.DrawnTexts)}].");
            Assert.AreEqual(2, listPresenter.DrawCount);
            Assert.AreEqual(1, unrelatedPresenter.DrawCount, "Unrelated ListBox presenter must not re-record.");
        });
    }

    [TestMethod]
    public void SlideTransitionDataGridCellUpdateUpdatesVisual()
    {
        using var surface = new RecordableSoftwareSurface(new Size(360, 200));
        using var scene = new DrawingScene(null);
        using var theme = AntDesignStyles.Attach(scene);
        using var login = new DrawingBorder { Width = 360, Height = 200 };
        var row = new GridRow { Name = "Alpha" };
        using var grid = new DrawingDataGrid { Width = 300, Height = 120, ItemsSource = new[] { row } };
        grid.Columns.Add(new DrawingDataGridTextColumn
        {
            Header = "Name",
            Binding = new DrawingDataGridValueAccessor<GridRow, string>(
                static item => item.Name, static (item, value) => item.Name = value, propertyName: nameof(GridRow.Name))
        });
        var presenter = new SpyDataGridPresenter(grid);
        grid.Theme = null;
        grid.Template = new DrawingControlTemplate(_ => presenter, ctx => ctx.RegisterName("PART_DataGridPresenter", presenter));
        using var unrelated = new DrawingDataGrid { Width = 300, Height = 40, ItemsSource = new[] { new GridRow { Name = "Keep" } } };
        var unrelatedPresenter = new SpyDataGridPresenter(unrelated);
        unrelated.Theme = null;
        unrelated.Template = new DrawingControlTemplate(_ => unrelatedPresenter, ctx => ctx.RegisterName("PART_DataGridPresenter", unrelatedPresenter));

        using var home = new DrawingStack { Spacing = 8 };
        home.Children.Add(grid);
        home.Children.Add(unrelated);
        using var transition = CreateSlideHost(login);
        scene.Content = transition;

        RunAfterSlide(scene, surface, transition, home, Paint =>
        {
            Assert.IsTrue(surface.DrawnTexts.Contains("cell:Alpha"), "Initial DataGrid paint must render 'cell:Alpha'.");
            Assert.AreEqual(1, presenter.DrawCount);
            Assert.AreEqual(1, unrelatedPresenter.DrawCount);

            surface.DrawnTexts.Clear();
            row.Name = "Beta";
            grid.InvalidateVisual();
            Paint();

            Assert.IsTrue(surface.DrawnTexts.Contains("cell:Beta"),
                $"C443: DataGrid presenter stayed stale after cell update [{string.Join(", ", surface.DrawnTexts)}].");
            Assert.AreEqual(2, presenter.DrawCount);
            Assert.AreEqual(1, unrelatedPresenter.DrawCount, "Unrelated DataGrid presenter must not re-record.");
        });
    }

    [TestMethod]
    public void SlideTransitionTabControlSwitchUpdatesVisual()
    {
        using var surface = new RecordableSoftwareSurface(new Size(320, 200));
        using var scene = new DrawingScene(null);
        using var theme = AntDesignStyles.Attach(scene);
        using var login = new DrawingBorder { Width = 320, Height = 200 };
        using var tabs = new DrawingTabControl { Theme = null, ItemsSource = new[] { "One", "Two" }, SelectedIndex = 0, Width = 240, Height = 60 };
        var strip = new SpyTabStripPresenter(tabs);
        tabs.Template = new DrawingControlTemplate(_ => strip, ctx => ctx.RegisterName("PART_TabStrip", strip));
        using var unrelated = new DrawingTabControl { Theme = null, ItemsSource = new[] { "U1", "U2" }, SelectedIndex = 0, Width = 240, Height = 60 };
        var unrelatedStrip = new SpyTabStripPresenter(unrelated);
        unrelated.Template = new DrawingControlTemplate(_ => unrelatedStrip, ctx => ctx.RegisterName("PART_TabStrip", unrelatedStrip));

        using var home = new DrawingStack { Spacing = 8 };
        home.Children.Add(tabs);
        home.Children.Add(unrelated);
        using var transition = CreateSlideHost(login);
        scene.Content = transition;

        RunAfterSlide(scene, surface, transition, home, Paint =>
        {
            Assert.IsTrue(surface.DrawnTexts.Contains("tab:0"));
            Assert.AreEqual(1, strip.DrawCount);
            Assert.AreEqual(1, unrelatedStrip.DrawCount);

            surface.DrawnTexts.Clear();
            tabs.SelectedIndex = 1;
            Paint();

            Assert.IsTrue(surface.DrawnTexts.Contains("tab:1"),
                $"C443: TabControl strip presenter stayed stale after tab switch [{string.Join(", ", surface.DrawnTexts)}].");
            Assert.AreEqual(2, strip.DrawCount);
            Assert.AreEqual(1, unrelatedStrip.DrawCount, "Unrelated TabStrip presenter must not re-record.");
        });
    }

    [TestMethod]
    public void SlideTransitionMenuHoverUpdatesVisual()
    {
        using var surface = new RecordableSoftwareSurface(new Size(320, 200));
        using var scene = new DrawingScene(null);
        using var theme = AntDesignStyles.Attach(scene);
        using var login = new DrawingBorder { Width = 320, Height = 200 };
        using var menu = new DrawingMenu { Theme = null, Width = 240, Height = 40 };
        var item0 = new DrawingMenuItem { Header = "File" };
        var item1 = new DrawingMenuItem { Header = "Edit" };
        menu.Items.Add(item0);
        menu.Items.Add(item1);
        var menuPresenter = new SpyMenuPresenter(menu);
        menu.Template = new DrawingControlTemplate(_ => menuPresenter, ctx => ctx.RegisterName("PART_ItemsPresenter", menuPresenter));

        using var home = new DrawingStack { Spacing = 8 };
        home.Children.Add(menu);
        using var transition = CreateSlideHost(login);
        scene.Content = transition;

        RunAfterSlide(scene, surface, transition, home, Paint =>
        {
            Assert.IsTrue(surface.DrawnTexts.Contains("menu:none"));
            Assert.AreEqual(1, menuPresenter.DrawCount);

            surface.DrawnTexts.Clear();
            menuPresenter.HoveredHeader = "Edit";
            menu.InvalidateVisual();
            Paint();

            Assert.IsTrue(surface.DrawnTexts.Contains("menu:Edit"),
                $"C443: Menu presenter stayed stale after hover invalidation [{string.Join(", ", surface.DrawnTexts)}].");
            Assert.AreEqual(2, menuPresenter.DrawCount);
        });
    }

    [TestMethod]
    public void SlideTransitionMultilineTextBoxDrawsUpdatesAndRespectsBackendCapability()
    {
        // 1. Underlying context WITHOUT IMultilineTextGeometryContext / ITextMaskDrawingContext: recorder must NOT claim them.
        using (var basic = new RecordableSoftwareSurface(new Size(200, 100)))
        using (var session = basic.BeginDraw())
        {
            bool sawMultiline = true, sawTextMask = true;
            CompositionCommandList.Record(session.Context, rec =>
            {
                sawMultiline = rec is IMultilineTextGeometryContext;
                sawTextMask = rec is ITextMaskDrawingContext;
            });
            Assert.IsFalse(sawMultiline, "Recorder must not expose IMultilineTextGeometryContext when the underlying context does not implement it.");
            Assert.IsFalse(sawTextMask, "Recorder must not expose ITextMaskDrawingContext when the underlying context does not implement it.");
        }

        // 2. Underlying context WITH IMultilineTextGeometryContext & ITextMaskDrawingContext: multiline DrawingTextBox must draw and update after Slide.
        using var surface = new RecordableMultilineSoftwareSurface(new Size(320, 200));
        using var scene = new DrawingScene(null);
        using var theme = AntDesignStyles.Attach(scene);
        using var login = new DrawingBorder { Width = 320, Height = 200 };
        using var editor = new DrawingTextBox { AcceptsReturn = true, Text = "Line 1\nLine 2", Width = 260, Height = 90 };
        using var gradientLabel = new DrawingTextBlock
        {
            Text = "Grad",
            Foreground = new LinearGradientBrush(new Point(0, 0), new Point(1, 0),
                new[] { new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue) }),
            Width = 100, Height = 24
        };
        using var home = new DrawingStack { Spacing = 8 };
        home.Children.Add(editor);
        home.Children.Add(gradientLabel);
        using var transition = CreateSlideHost(login);
        scene.Content = transition;

        RunAfterSlide(scene, surface, transition, home, Paint =>
        {
            Assert.IsTrue(surface.DrawnTexts.Contains("Line 1\nLine 2"), "Initial multiline paint must succeed without NotSupportedException.");
            Assert.IsTrue(surface.TextMaskCount > 0, "Gradient text under composition must preserve ITextMaskDrawingContext during recording.");
            var masksAfterFirst = surface.TextMaskCount;

            surface.DrawnTexts.Clear();
            scene.OnGotFocus(EventArgs.Empty);
            Assert.IsTrue(editor.Focus());
            scene.OnKeyDown(new KeyEventArgs(MicroSugar.Mxui.Input.Key.A, MicroSugar.Mxui.Input.ModifierKeys.Ctrl));
            scene.OnTextInput(new MicroSugar.Mxui.Input.TextInputEventArgs("Edited\nLine 2"));
            Paint();

            Assert.IsNotNull(editor.CaretBounds, "Multiline DrawingTextBox must compute CaretBounds after post-transition focus/edit.");
            Assert.IsTrue(surface.DrawnTexts.Contains("Edited\nLine 2"),
                $"Multiline DrawingTextBox must redraw updated text [{string.Join(", ", surface.DrawnTexts)}].");
            Assert.IsTrue(surface.TextMaskCount > masksAfterFirst, "Replaying cached gradient text must replay PushTextMask.");
        });
    }

    private static DrawingTransitionContentControl CreateSlideHost(DrawingElement initial) => new()
    {
        PageTransition = DrawingPageTransition.Slide,
        SlideEffect = DrawingSlideNavigationTransitionEffect.FromRight,
        TransitionDuration = TimeSpan.FromMilliseconds(160),
        Content = initial
    };

    private static void RunAfterSlide(DrawingScene scene, IRenderSurface surface, DrawingTransitionContentControl transition, DrawingElement second, Action<Action> verify)
    {
        var renderer = scene.CreateRenderer();
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        long frame = 0;
        void Paint() => renderer.Render(new RenderFrame(++frame, TimeSpan.FromMilliseconds(frame * 16), TimeSpan.FromMilliseconds(16)));
        try
        {
            scene.OnLoaded();
            Paint();
            transition.Content = second;
            Paint();
            Assert.IsTrue(transition.IsTransitioning);
            scene.Compositor!.Tick(transition.TransitionDuration);
            transition.CompleteTransition();
            Assert.IsFalse(transition.IsTransitioning);
            Paint();
            verify(Paint);
        }
        finally { renderer.Detach(); }
    }

    private sealed class GridRow
    {
        public string Name { get; set; } = "";
    }

    private sealed class SpyDataGridPresenter(DrawingDataGrid owner) : DrawingDataGridPresenter
    {
        public int DrawCount;
        protected override void OnDraw(IDrawingContext context)
        {
            DrawCount++;
            var first = owner.ItemsSource?.Cast<GridRow>().FirstOrDefault()?.Name ?? "";
            ((ITextDrawingContext)context).DrawText($"cell:{first}", new Point(0, 0), Colors.Black);
            base.OnDraw(context);
        }
    }

    private sealed class SpyTextBoxPresenter(Action onDraw) : DrawingTextBoxPresenter
    {
        protected override void OnDraw(IDrawingContext context) { onDraw(); base.OnDraw(context); }
    }

    private sealed class SpyListBoxPresenter(DrawingListBox owner) : DrawingElement, IDrawingListBoxPresenter
    {
        public int DrawCount;
        public double ViewportHeight => LayoutRect.Height;
        public IDisposable Attach(IDrawingListBoxPresentationContext context) => new DummyLease();
        public void Synchronize() { }
        public void SynchronizeContainers() { }
        public void RefreshItems() { }
        public void ScrollIntoView(int index) { }
        public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => null;
        public void RecordSourceChange(System.Collections.Specialized.NotifyCollectionChangedEventArgs change) { }
        protected override void OnDraw(IDrawingContext context)
        {
            DrawCount++;
            ((ITextDrawingContext)context).DrawText($"list:{owner.SelectedIndex}", new Point(0, 0), Colors.Black);
        }
        private sealed class DummyLease : IDisposable { public void Dispose() { } }
    }

    private sealed class SpyTabStripPresenter(DrawingTabControl owner) : DrawingElement, IDrawingTabStripPresenter
    {
        public int DrawCount;
        public IDisposable Attach(IDrawingTabPresentationContext context) => new DummyLease();
        public void RefreshHeaders() { }
        public void RefreshPresentation(object? item = null) { }
        public void SynchronizeLayout() { }
        public void SynchronizeSelection() { }
        public void SynchronizeCloseButtons() { }
        public double ScrollOffset => 0;
        public void ScrollBy(double delta) { }
        public int HitTestItem(Point position) => -1;
        public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => null;
        public void RecordSourceChange(System.Collections.Specialized.NotifyCollectionChangedEventArgs change) { }
        protected override void OnDraw(IDrawingContext context)
        {
            DrawCount++;
            ((ITextDrawingContext)context).DrawText($"tab:{owner.SelectedIndex}", new Point(0, 0), Colors.Black);
        }
        private sealed class DummyLease : IDisposable { public void Dispose() { } }
    }

    private sealed class SpyMenuPresenter(DrawingMenu owner) : DrawingPanel(DrawingChildRelationship.Visual), IDrawingMenuPresenter
    {
        public int DrawCount;
        public string HoveredHeader = "none";
        public IDisposable Attach(IDrawingMenuPresentationContext context) => new DummyLease();
        public bool IsBorrowedChild(IDrawingElement child) => false;
        public void PresentItems(IReadOnlyList<IDrawingElement> items) { }
        public void EnsureVisible(IDrawingElement item) { }
        public double ViewportHeight => LayoutRect.Height;
        protected override void OnDraw(IDrawingContext context)
        {
            DrawCount++;
            _ = owner.Items.Count;
            ((ITextDrawingContext)context).DrawText($"menu:{HoveredHeader}", new Point(0, 0), Colors.Black);
        }
        private sealed class DummyLease : IDisposable { public void Dispose() { } }
    }

    private class RecordableSoftwareSurface(Size size) : IRenderSurface, IDrawingSurfaceFeature, IDisposable
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(size, (int)size.Width, (int)size.Height, 1, 1, 1);
        public List<string> DrawnTexts { get; } = new();
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public virtual IDrawingSession BeginDraw() => new Session(DrawnTexts);
        public void Dispose() { }

        protected class Session(List<string> drawnTexts) : IDrawingSession,
            IBrushDrawingContext, IImageSamplingDrawingContext, IImageBrushDrawingContext,
            IStyledStrokeDrawingContext, IPathClipDrawingContext, ITextDrawingContext,
            ITextStrokeDrawingContext, ITextRangeGeometryContext, IOpacityLayerDrawingContext, IRasterEffectLayerDrawingContext
        {
            public IDrawingContext Context => this;
            public void Dispose() { }
            public IDrawingState Save() => State.Instance;
            public IDrawingState PushOpacity(double opacity) => State.Instance;
            public IDrawingState PushBlur(double sigma, long budget) => State.Instance;
            public IDrawingState PushDropShadow(double sigma, double x, double y, Color color, long budget) => State.Instance;
            public void ConcatTransform(DrawingTransform transform) { }
            public void ClipRectangle(Rect bounds) { }
            public void FillPath(IDrawingPath path, Color color, DrawingFillRule rule = DrawingFillRule.NonZero) { }
            public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
            public void FillRectangle(Rect bounds, Color color) { }
            public void FillEllipse(Rect bounds, Color color) { }
            public void DrawLine(Point start, Point end, Color color, double width = 1) { }
            public void FillRectangle(Rect bounds, Brush brush) { }
            public void FillPath(DrawingPath path, Rect bounds, Brush brush, DrawingFillRule rule = DrawingFillRule.NonZero) { }
            public void FillRectangle(Rect bounds, DrawingImageBrush brush) { }
            public void FillPath(DrawingPath path, Rect bounds, DrawingImageBrush brush, DrawingFillRule rule = DrawingFillRule.NonZero) { }
            public void DrawImage(DrawingImage image, Rect source, Rect destination) { }
            public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling) { }
            public void StrokePath(DrawingPath path, Color color, DrawingStrokeStyle style) { }
            public void ClipPath(DrawingPath path, DrawingFillRule rule = DrawingFillRule.NonZero) { }
            public void DrawText(string text, Point origin, Color color, MicroSugar.Mxui.Typography.FontDescriptor? style = null) => drawnTexts.Add(text);
            public TextLayout CreateTextLayout(TextLayoutRequest request) => new Layout(request);
            public void DrawTextLayout(TextLayout layout, Point origin, Color color) => drawnTexts.Add(layout.Request.Text);
            public void StrokeTextLayout(TextLayout layout, Point origin, Color color, DrawingStrokeStyle style) => drawnTexts.Add(layout.Request.Text);
            public Rect GetCaretBounds(TextLayout layout, int position) => new(position * 8, 0, 1, 16);
            public int HitTestTextPosition(TextLayout layout, Point point) => Math.Clamp((int)(point.X / 8), 0, layout.Request.Text.Length);
            public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) => [new(start * 8, 0, length * 8, 16)];

            protected sealed class State : IDrawingState
            {
                public static readonly State Instance = new();
                public void Dispose() { }
            }

            protected sealed class Layout(TextLayoutRequest request)
                : TextLayout(request, new TextLayoutMetrics(new Size(Math.Max(8, request.Text.Length * 8), 16),
                    [new TextLineMetrics(0, request.Text.Length, 0, 0, Math.Max(8, request.Text.Length * 8), 16, 12)]))
            {
                protected override void DisposeCore() { }
            }
        }
    }

    private sealed class RecordableMultilineSoftwareSurface(Size size) : RecordableSoftwareSurface(size)
    {
        public int TextMaskCount;
        public override IDrawingSession BeginDraw() => new MultilineSession(DrawnTexts, () => TextMaskCount++);

        private sealed class MultilineSession(List<string> drawnTexts, Action onTextMask)
            : Session(drawnTexts), IMultilineTextGeometryContext, ITextMaskDrawingContext, IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext
        {
            public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position) => new(position.TextPosition * 8, 0, 1, 16);
            public TextHitTestResult HitTestText(TextLayout layout, Point point)
                => new(new TextCaretPosition(Math.Clamp((int)(point.X / 8), 0, layout.Request.Text.Length)), 0, true);
            public DrawingPaintMask PushTextMask(TextLayout layout, Point origin, Rect bounds)
            { onTextMask(); return new DrawingPaintMask(this, State.Instance); }
            public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation space, Rect? bounds, long budget) => State.Instance;
            public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation space, Rect? bounds, long budget) => State.Instance;
            public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? bounds, long budget) => State.Instance;
        }
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly Tree Tree;
        internal readonly DrawingTransitionContentControl Host = new() { Template = MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingContentControlResources.Create(), typeof(DrawingContentControl)) };
        internal readonly DrawingButton First = new() { Content = "first", Template = AntDesignButtonTemplate.Create() };
        internal readonly DrawingButton Second = new() { Content = "second", Template = AntDesignButtonTemplate.Create() };
        internal DrawingContentPresenter Presenter => (DrawingContentPresenter)Host.TemplateRoot!;
        internal Fixture(double scale = 1) { Tree = new(scale); Tree.Scene.Children.Remove(Tree.Target); Tree.Scene.Children.Add(Host); Host.Content = First; Tree.Scene.OnLoaded(); Layout(); Tree.Render(); }
        internal void Layout() { Host.Measure(130, 90); Host.Arrange(new Rect(0, 0, 130, 90)); }
        public void Dispose() { Host.Dispose(); First.Dispose(); Second.Dispose(); Tree.Dispose(); }
    }
}
