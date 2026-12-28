using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingPageTransitionSampleTests
{
    [TestMethod]
    [DataRow(RenderSamplePageTransition.Entrance)] [DataRow(RenderSamplePageTransition.Slide)]
    [DataRow(RenderSamplePageTransition.Drill)] [DataRow(RenderSamplePageTransition.Suppress)]
    public void ModesAnimatePresentationOnlyAndRestoreSingleInteractivePage(RenderSamplePageTransition mode)
    {
        TestSnapshots.Capture(500, 1000, drawing =>
        {
            using var fixture = new Fixture(drawing); var page = fixture.Page; page.SelectTransition(mode);
            page.NextPage.OnClick();
            // Visibility changes are laid out on the next ordinary renderer frame.
            fixture.Render(TimeSpan.Zero);
            var before = page.DetailsPage.LayoutRect;
            Assert.IsTrue(before.Width > 0 && before.Height > 0);
            Assert.AreEqual(1, page.CurrentPage); Assert.AreEqual(1, page.BackStackCount);
            Assert.IsFalse(page.OverviewPage.IsVisible); Assert.IsTrue(page.DetailsPage.IsVisible);
            Assert.AreEqual(mode != RenderSamplePageTransition.Suppress, page.IsTransitioning);
            Assert.AreEqual(1d, page.DetailsPage.Opacity); Assert.IsTrue(page.DetailsPage.RenderTransform.IsIdentity);
            if (mode != RenderSamplePageTransition.Suppress)
            {
                var visual = DrawingComposition.GetElementVisual(page.DetailsPage);
                Assert.AreEqual(0d, visual.Opacity);
                if (mode == RenderSamplePageTransition.Entrance) Assert.AreEqual(28d, visual.OffsetY);
                if (mode == RenderSamplePageTransition.Slide) Assert.AreEqual(64d, visual.OffsetX);
                if (mode == RenderSamplePageTransition.Drill)
                {
                    Assert.AreEqual(.92, visual.ScaleX, 1e-12);
                    Assert.AreEqual(new Point(before.Width / 2, before.Height / 2), visual.CenterPoint);
                }
            }
            fixture.Scene.Compositor!.Tick(TimeSpan.FromMilliseconds(160));
            Assert.AreEqual(before, page.DetailsPage.LayoutRect);
            fixture.Scene.Compositor.Tick(TimeSpan.FromMilliseconds(160));
            Assert.IsFalse(page.IsTransitioning); Assert.AreEqual(0, page.ActiveAnimationCount);
            Assert.IsFalse(fixture.Scene.Compositor.HasActiveAnimations);
            if (mode != RenderSamplePageTransition.Suppress)
                Assert.IsTrue(DrawingComposition.GetElementVisual(page.DetailsPage).Transform.IsIdentity);
            page.DetailsAction.OnClick(); page.BackPage.OnClick();
            Assert.AreEqual(0, page.CurrentPage); Assert.AreEqual(0, page.BackStackCount); Assert.IsFalse(page.BackPage.IsEnabled);
            if (mode == RenderSamplePageTransition.Slide) Assert.AreEqual(-64d, DrawingComposition.GetElementVisual(page.OverviewPage).OffsetX);
            if (mode == RenderSamplePageTransition.Drill) Assert.AreEqual(1.08, DrawingComposition.GetElementVisual(page.OverviewPage).ScaleX, 1e-12);
            fixture.Scene.Compositor.Tick(TimeSpan.FromMilliseconds(320));
            page.NextPage.OnClick(); StringAssert.Contains((string)page.DetailsAction.Content!, "1");
        });
    }

    [TestMethod]
    public void RapidNavigationBoundsHistoryAndAnimationsAndModeChangesCancelOldCompletion()
    {
        TestSnapshots.Capture(500, 1000, drawing =>
        {
            using var fixture = new Fixture(drawing); var page = fixture.Page; page.DrillMode.OnClick();
            for (var index = 0; index < 150; index++)
            {
                Assert.IsTrue(page.NavigateTo(1 - page.CurrentPage));
                Assert.IsTrue(page.ActiveAnimationCount <= 3); Assert.IsTrue(page.BackStackCount <= 32);
                Assert.AreNotEqual(page.OverviewPage.IsVisible, page.DetailsPage.IsVisible);
            }
            var route = page.CurrentPage; page.SuppressMode.OnClick(); fixture.Scene.Compositor!.Tick(TimeSpan.FromSeconds(2));
            Assert.AreEqual(route, page.CurrentPage); Assert.AreEqual(0, page.ActiveAnimationCount);
            Assert.IsFalse(fixture.Scene.Compositor.HasActiveAnimations); Assert.IsFalse(page.NavigateTo(route));
            page.ResetNavigation.OnClick(); Assert.AreEqual(0, page.CurrentPage); Assert.AreEqual(0, page.BackStackCount);
            Assert.IsFalse(page.GoBack());
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => page.NavigateTo(2));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => page.SelectTransition((RenderSamplePageTransition)99));
        });
    }

    [TestMethod]
    public void PauseFinishAndUnloadAffectOnlyThisSamplesOwnedAnimations()
    {
        TestSnapshots.Capture(500, 1000, drawing =>
        {
            using var fixture = new Fixture(drawing); var page = fixture.Page;
            using var other = fixture.Scene.Compositor!.CreateContainerVisual();
            using var builder = fixture.Scene.Compositor.CreateDoubleKeyFrameAnimation(); builder.Duration = TimeSpan.FromSeconds(2);
            builder.InsertKeyFrame(0, 0); builder.InsertKeyFrame(1, 100); using var unrelated = other.StartAnimation(CompositionVisual.OffsetXProperty, builder);
            page.NextPage.OnClick(); page.PauseTransition.OnClick(); Assert.IsTrue(page.IsTransitionPaused);
            fixture.Scene.Compositor.Tick(TimeSpan.FromMilliseconds(160));
            Assert.AreEqual(0d, DrawingComposition.GetElementVisual(page.DetailsPage).Opacity); Assert.IsTrue(other.OffsetX > 0);
            Assert.IsFalse(unrelated.IsPaused); page.PauseTransition.OnClick(); fixture.Scene.Compositor.Tick(TimeSpan.FromMilliseconds(160));
            Assert.IsFalse(page.IsTransitionPaused); page.FinishTransition.OnClick(); Assert.IsFalse(page.IsTransitioning);
            Assert.AreEqual(1d, DrawingComposition.GetElementVisual(page.DetailsPage).Opacity); Assert.IsFalse(unrelated.IsCanceled);
            page.BackPage.OnClick(); page.OnUnloaded(); Assert.AreEqual(0, page.ActiveAnimationCount);
            Assert.IsFalse(unrelated.IsCanceled); fixture.Scene.Compositor.Tick(TimeSpan.FromMilliseconds(320)); Assert.AreEqual(0, page.CurrentPage);
        });
    }

    [TestMethod]
    [DataRow(1d)] [DataRow(1.5d)]
    public void PaintingIsClippedAndInputUsesAnimatedPositionAtBothScales(double scale)
    {
        var outside = -1;
        var pixels = TestSnapshots.Capture((int)(500 * scale), (int)(2000 * scale), drawing =>
        {
            using var fixture = new Fixture(drawing, scale); var page = fixture.Page; page.DrillMode.OnClick(); page.NextPage.OnClick();
            fixture.Render(TimeSpan.FromMilliseconds(160));
            var bounds = DrawingSemanticTree.GetBounds(fixture.Scene, page.DetailsAction)!.Value;
            var hit = fixture.Scene.HitTest(new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2));
            Assert.IsTrue(Within(hit, page.DetailsAction)); Assert.IsFalse(Within(hit, page.OverviewPage));
            var stage = Origin(page.PageViewport);
            outside = ((int)((stage.Y - 2) * scale) * fixture.Surface.Info.PixelWidth + (int)(2 * scale)) * 4;
            using var save = drawing.Save();
            drawing.ConcatTransform(DrawingTransform.Translation(0, 1000));
            fixture.Render(TimeSpan.FromMilliseconds(160)); Assert.IsFalse(page.IsTransitioning);
            page.FinishTransition.OnClick(); Assert.IsTrue(DrawingComposition.GetElementVisual(page.DetailsPage).Transform.IsIdentity);
        }, scale).CopyRgba32Pixels();
        Assert.AreEqual((byte)255, pixels[outside]); Assert.AreEqual((byte)255, pixels[outside + 1]);
        Assert.AreEqual((byte)255, pixels[outside + 2]); Assert.AreEqual((byte)255, pixels[outside + 3]);
    }

    [TestMethod]
    public void ResizeGenerationDetachAndReattachLeaveNoStaleAnimationOrOldPage()
    {
        TestSnapshots.Capture(500, 1000, drawing =>
        {
            using var fixture = new Fixture(drawing); var page = fixture.Page; page.SlideMode.OnClick(); page.NextPage.OnClick();
            page.PageViewport.Arrange(new Rect(0, 0, 300, 380)); Assert.IsFalse(page.IsTransitioning);
            page.BackPage.OnClick(); Assert.IsTrue(page.IsTransitioning);
            fixture.Surface.Info = new(new Size(500, 1000), 500, 1000, 1, 1, 2); fixture.Renderer.Resize(fixture.Surface.Info);
            Assert.IsFalse(page.IsTransitioning); Assert.IsTrue(page.OverviewPage.IsVisible); Assert.IsFalse(page.DetailsPage.IsVisible);
            page.NextPage.OnClick(); fixture.Renderer.Detach(); Assert.AreEqual(0, page.ActiveAnimationCount);
            Assert.IsTrue(page.DetailsPage.IsVisible); Assert.IsFalse(page.OverviewPage.IsVisible);
            fixture.Renderer.Attach(fixture.Surface); fixture.Renderer.Resize(fixture.Surface.Info); fixture.Layout();
            page.BackPage.OnClick(); Assert.IsTrue(page.IsTransitioning); fixture.Render(TimeSpan.FromMilliseconds(320));
            Assert.AreEqual(0, page.CurrentPage); Assert.IsFalse(page.IsTransitioning);
        });
    }

    [TestMethod]
    public void SharedGalleryEntryAndUnmountedSampleNeedNoPlatformConstructorOrNativeFeature()
    {
        var index = RenderSampleGalleryPage.PageId(Array.FindIndex(RenderSampleGalleryPage.Categories, category => category.Contains("Composition 页面切换", StringComparison.Ordinal)));
        Assert.AreEqual(42, index); using var gallery = new RenderSampleGalleryPage(index, _ => { });
        Assert.IsTrue(gallery.PageHeight >= 1000);
        using var page = new RenderSamplePageTransitions(); page.OpenDetails.OnClick();
        Assert.AreEqual(1, page.CurrentPage); Assert.IsFalse(page.IsTransitioning); Assert.IsTrue(page.GoBack());
        Assert.IsTrue(page.OverviewPage.IsVisible); page.Dispose(); Assert.IsFalse(page.NavigateTo(1));
    }

    [TestMethod]
    public void RetiringAnimatedPageReleasesTreeWhileSceneAndCompositorStayAlive()
    {
        using var scene = new DrawingScene(null) { Background = Brushes.White };
        using var styles = AntDesignStyles.Attach(scene);
        TestSnapshots.Capture(500, 1000, drawing =>
        {
            var surface = new Surface(drawing, 1); var renderer = scene.CreateRenderer();
            renderer.Attach(surface); renderer.Resize(surface.Info); scene.OnLoaded();
            try
            {
                var references = RetireAnimatedPage(scene, renderer);
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                Assert.IsTrue(references.All(reference => !reference.IsAlive));
                Assert.IsFalse(scene.Compositor!.HasActiveAnimations);
                GC.KeepAlive(scene); GC.KeepAlive(styles); GC.KeepAlive(renderer);
            }
            finally { renderer.Detach(); }
        });
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static List<WeakReference> RetireAnimatedPage(DrawingScene scene, IRenderSurfaceRenderer renderer)
    {
        var page = new RenderSamplePageTransitions(); scene.Children.Add(page); page.Arrange(new Rect(0, 0, 500, 1000));
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); page.DrillMode.OnClick(); page.NextPage.OnClick();
        renderer.Render(new(2, TimeSpan.FromMilliseconds(160), TimeSpan.FromMilliseconds(160)));
        var references = new List<WeakReference>(); var nodes = new Stack<IDrawingElement>(); nodes.Push(page);
        var seen = new HashSet<IDrawingElement>();
        while (nodes.Count > 0)
        {
            var node = nodes.Pop(); if (!seen.Add(node)) continue; references.Add(new(node));
            foreach (var child in node.LogicalChildren) nodes.Push(child);
            if (node is IDrawingContainer container) foreach (var child in container.Children) nodes.Push(child);
        }
        page.Dispose(); scene.Children.Remove(page);
        renderer.Render(new(3, TimeSpan.FromMilliseconds(320), TimeSpan.FromMilliseconds(160)));
        return references;
    }

    private static Point Origin(IDrawingElement element)
    {
        double x = 0, y = 0; for (IDrawingElement? node = element; node is not null; node = node.VisualParent)
        { x += node.LayoutRect.X; y += node.LayoutRect.Y; }
        return new(x, y);
    }
    private static bool Within(IDrawingElement? element, IDrawingElement ancestor)
    { for (var current = element; current is not null; current = current.VisualParent) if (ReferenceEquals(current, ancestor)) return true; return false; }
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null) { Background = Brushes.White };
        internal readonly RenderSamplePageTransitions Page = new();
        internal readonly Surface Surface; internal readonly IRenderSurfaceRenderer Renderer; private readonly IDisposable _styles;
        private int _frame;
        internal Fixture(IDrawingContext drawing, double scale = 1)
        {
            Surface = new(drawing, scale); Scene.Children.Add(Page); _styles = AntDesignStyles.Attach(Scene);
            Renderer = Scene.CreateRenderer(); Renderer.Attach(Surface); Renderer.Resize(Surface.Info);
            Scene.OnLoaded(); Layout(); Render(TimeSpan.Zero);
        }
        internal void Layout() => Page.Arrange(new Rect(0, 0, 500, 1000));
        internal void Render(TimeSpan delta) => Renderer.Render(new(++_frame, TimeSpan.FromMilliseconds(_frame * 16), delta));
        public void Dispose() { Renderer.Detach(); _styles.Dispose(); Scene.Dispose(); Page.Dispose(); }
    }
    private sealed class Surface(IDrawingContext drawing, double scale) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; set; } = new(new Size(500, 1000), (int)(500 * scale), (int)(1000 * scale), scale, scale, 1);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new Session(drawing);
        private sealed class Session(IDrawingContext context) : IDrawingSession
        {
            public IDrawingContext Context => context;
            public void Dispose() { }
        }
    }
}
