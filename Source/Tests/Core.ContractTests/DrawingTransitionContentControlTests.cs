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
