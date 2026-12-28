using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class FloatingInputPaneAvoidanceTests
{
    private sealed class Editor : DrawingButton, ITextCaretSource
    {
        internal Rect Caret = new(300, 400, 1, 18);
        internal Action? Painting;
        public Rect? CaretBounds => IsFocused ? Caret : null;
        protected override void OnDraw(IDrawingContext context) { base.OnDraw(context); Painting?.Invoke(); }
    }
    private sealed class Surface : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(1000, 700), 1500, 1050, 1.5, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new Session();
        private sealed class Session : IDrawingSession
        {
            public IDrawingContext Context { get; } = new DrawingShapePerformanceTests.ProbeContext();
            public void Dispose() { }
        }
    }
    private sealed class EnvironmentHandler(Window window) : IViewHandler
    {
        internal WindowEnvironmentSnapshot Snapshot = new(contentBounds: new Rect(0, 0, 1000, 700), isInputPaneVisible: false);
        internal Action? Changed;
        internal int Starts;
        public IVirtualView? VirtualView => window;
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView view) { }
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null)
        {
            if (args is not WindowEnvironmentRequest request) return false;
            if (request.Invalidated is { } callback) { Starts++; Changed = callback; }
            request.SetResult(Snapshot); return true;
        }
    }
    private sealed class Fixture : IDisposable
    {
        internal readonly Window Window;
        internal readonly EnvironmentHandler Environment;
        internal readonly DrawingScene Scene;
        internal readonly Editor Editor = new() { Height = 1200, Width = 800 };
        internal readonly DrawingScrollViewer Viewer;
        internal readonly DrawingInputPaneAvoidance Avoid;
        internal Fixture()
        {
            TestAppContext.EnsureInitialized(); Window = new(); Environment = new(Window); Window.Handler = Environment;
            Scene = new(null) { Window = Window, NativeContentOrigin = Point.Zero };
            Viewer = new() { Content = Editor, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto }; Avoid = new() { Child = Viewer }; Scene.Content = Avoid;
            Scene.OnLoaded(); Layout(); Scene.OnGotFocus(EventArgs.Empty); Editor.Focus();
        }
        internal void Layout() { Scene.Measure(1000, 700); Scene.Arrange(new Rect(0, 0, 1000, 700)); Scene.UpdateLayout(); }
        internal void Panes(params Rect[] panes)
        {
            Environment.Snapshot = new WindowEnvironmentSnapshot(contentBounds: new Rect(0, 0, 1000, 700), isInputPaneVisible: true).WithInputPaneOcclusions(panes);
            Environment.Changed!(); Layout();
        }
        public void Dispose() { Scene.Dispose(); Window.Dispose(); }
    }
    [TestMethod]
    public void FloatingPaneMovesOnlyTheCaretAndClosingDoesNotRestoreAnOldScrollPosition()
    {
        using var f = new Fixture(); f.Panes(new Rect(250, 350, 300, 200));
        Assert.AreEqual(68d, f.Viewer.VerticalOffset); Assert.AreEqual(700d, f.Viewer.ViewportHeight); Assert.AreEqual(1200d, f.Editor.Height);
        Assert.IsTrue(f.Scene.CaretBounds!.Value.Bottom <= 350); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
        f.Environment.Snapshot = new(contentBounds: new Rect(0, 0, 1000, 700), isInputPaneVisible: false); f.Environment.Changed!(); f.Layout();
        Assert.AreEqual(68d, f.Viewer.VerticalOffset); Assert.AreEqual(1, f.Environment.Starts);
    }
    [TestMethod]
    public void DockedPaneRevealsTheWholeEditorWhenItsCaretAlreadyFits()
    {
        using var f = new Fixture(); f.Viewer.Content = null;
        f.Editor.Height = 54; f.Editor.Caret = new Rect(40, 5, 1, 18);
        var content = new DrawingStack();
        content.Children.Add(new DrawingBorder { Height = 470 });
        content.Children.Add(f.Editor);
        content.Children.Add(new DrawingBorder { Height = 400 });
        f.Viewer.Content = content; f.Layout(); f.Editor.Focus();

        f.Panes(new Rect(0, 500, 1000, 200));

        Assert.AreEqual(24d, f.Viewer.VerticalOffset);
        Assert.AreSame(f.Editor, f.Scene.FocusedElement);
    }
    [TestMethod]
    public void UserScrollIsRespectedAndTypingCanRevealANewlyOccludedCaret()
    {
        using var f = new Fixture(); f.Panes(new Rect(250, 350, 300, 200));
        f.Viewer.ScrollTo(0, 10); f.Scene.InvalidateVisual(); f.Layout(); Assert.AreEqual(10d, f.Viewer.VerticalOffset);
        f.Editor.Caret = new Rect(300, 420, 1, 18); f.Editor.InvalidateVisual();
        Assert.AreEqual(88d, f.Viewer.VerticalOffset);
    }
    [TestMethod]
    public void SplitRegionsPreserveTheGapAndNeverBecomeAnArtificialBottomInset()
    {
        using var f = new Fixture(); f.Panes(new Rect(0, 350, 250, 350), new Rect(600, 350, 400, 350));
        Assert.AreEqual(new Rect(0, 350, 1000, 350), f.Environment.Snapshot.InputPaneOcclusion);
        Assert.AreEqual(0d, DrawingInputPaneAvoidance.GetBottomOverlap(f.Environment.Snapshot, Point.Zero, new Size(1000, 700)));
        Assert.AreEqual(0d, f.Viewer.VerticalOffset); Assert.AreEqual(700d, f.Viewer.ViewportHeight);
        f.Editor.Caret = new Rect(100, 400, 1, 18); f.Editor.InvalidateVisual();
        Assert.AreEqual(68d, f.Viewer.VerticalOffset);
    }
    [TestMethod]
    public void CandidateMustAvoidEveryRegionAndCanPreferAShorterHorizontalMove()
    {
        using var f = new Fixture(); f.Panes(new Rect(250, 350, 300, 200), new Rect(250, 250, 300, 110));
        Assert.AreEqual(168d, f.Viewer.VerticalOffset);
        f.Editor.MinWidth = 1400; f.Editor.Caret = new Rect(700, 400, 1, 18); f.Panes(); f.Viewer.ScrollTo(0, 0); f.Layout();
        f.Panes(new Rect(650, 250, 300, 400)); Assert.AreEqual(51d, f.Viewer.HorizontalOffset); Assert.AreEqual(0d, f.Viewer.VerticalOffset);
    }
    [TestMethod]
    public void DisabledAxesUnreachableTargetsAndScrolledAwayEditorsDoNotCreateBlankSpace()
    {
        using var f = new Fixture(); f.Viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        f.Panes(new Rect(250, 350, 300, 200)); Assert.AreEqual(0d, f.Viewer.VerticalOffset);
        f.Viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        f.Panes(new Rect(0, 0, 900, 700)); Assert.AreEqual(0d, f.Viewer.VerticalOffset); Assert.AreEqual(700d, f.Viewer.ViewportHeight);
        f.Panes(); f.Viewer.ScrollTo(0, 500); f.Panes(new Rect(250, 350, 300, 200)); Assert.AreEqual(500d, f.Viewer.VerticalOffset);
    }
    [TestMethod]
    public void ContentOriginAndAxisAlignedScalingUseTheSameSceneCoordinatesAsTheCaret()
    {
        using var f = new Fixture(); f.Scene.NativeContentOrigin = new Point(100, 80);
        f.Viewer.RenderTransformOrigin = new RelativePoint(0, 0); f.Viewer.RenderTransform = DrawingTransform.Scaling(1.25, 1.5);
        f.Panes(new Rect(400, 630, 300, 130));
        Assert.IsTrue(f.Viewer.VerticalOffset > 0); Assert.IsTrue(f.Scene.CaretBounds!.Value.Bottom <= 550.001);
        Assert.AreEqual(700d, f.Viewer.ViewportHeight); Assert.AreEqual(1200d, f.Editor.Height);
        using var manual = new Fixture(); manual.Scene.NativeContentOrigin = new Point(100, 80); manual.Avoid.ContentOrigin = Point.Zero;
        manual.Panes(new Rect(250, 350, 300, 200)); Assert.AreEqual(68d, manual.Viewer.VerticalOffset);
    }
    [TestMethod]
    public void AClampedInnerViewportCanUseAnOuterViewportWithinTheAvoidanceBoundary()
    {
        using var f = new Fixture(); f.Viewer.Content = null; f.Editor.Height = 400; f.Editor.Caret = new Rect(300, 100, 1, 18);
        using var inner = new DrawingScrollViewer { Height = 400, Content = f.Editor };
        using var content = new DrawingStack { Height = 1400 }; using var rest = new DrawingBorder { Height = 1000 };
        content.Children.Add(inner); content.Children.Add(rest); f.Viewer.Content = content; f.Layout(); f.Editor.Focus();
        f.Panes(new Rect(250, 50, 300, 200));
        Assert.AreEqual(0d, inner.VerticalOffset); Assert.AreEqual(68d, f.Viewer.VerticalOffset);
        Assert.IsTrue(f.Scene.CaretBounds!.Value.Bottom <= 50);
    }
    [TestMethod]
    public void NestedAvoidanceHasOneOwnerAndDoesNotMakeCompetingScrollMoves()
    {
        using var f = new Fixture(); f.Avoid.Child = null;
        using var inner = new DrawingInputPaneAvoidance { Child = f.Viewer }; f.Avoid.Child = inner; f.Layout(); f.Editor.Focus();
        var moves = 0; f.Viewer.ScrollChanged += (_, _) => moves++;
        f.Panes(new Rect(250, 350, 300, 200));
        Assert.AreEqual(68d, f.Viewer.VerticalOffset); Assert.AreEqual(1, moves); Assert.AreEqual(700d, f.Viewer.ViewportHeight);
    }
    [TestMethod]
    public void RegionSnapshotsAreImmutableAndEqualityIncludesTheObservedGaps()
    {
        var input = new[] { new Rect(0, 350, 250, 350), new Rect(600, 350, 400, 350) };
        var initial = new WindowEnvironmentSnapshot(contentBounds: new Rect(0, 32, 1000, 700), isInputPaneVisible: true);
        var split = initial.WithInputPaneOcclusions(input); var same = initial.WithInputPaneOcclusions(input);
        input[0] = Rect.Zero; Assert.AreEqual(2, split.InputPaneOcclusionCount); Assert.AreEqual(new Rect(0, 318, 250, 350), split.GetContentOcclusion(0));
        Assert.AreEqual(split, same); Assert.AreEqual(split.GetHashCode(), same.GetHashCode());
        var inset = split.WithContentBounds(new Rect(0, 64, 1000, 668));
        Assert.AreEqual(2, inset.InputPaneOcclusionCount); Assert.AreEqual(new Rect(0, 286, 250, 350), inset.GetContentOcclusion(0));
        Assert.AreEqual(split.InputPaneOcclusion, inset.InputPaneOcclusion);
        var legacy = new WindowEnvironmentSnapshot(contentBounds: initial.ContentBounds, inputPaneOcclusion: new Rect(0, 350, 250, 350), isInputPaneVisible: true);
        var one = initial.WithInputPaneOcclusions(new[] { legacy.InputPaneOcclusion!.Value });
        Assert.AreEqual(legacy, one); Assert.AreEqual(legacy.GetHashCode(), one.GetHashCode());
        Assert.AreNotEqual(new WindowEnvironmentSnapshot(contentBounds: initial.ContentBounds, inputPaneOcclusion: split.InputPaneOcclusion, isInputPaneVisible: true), split);
        Assert.AreEqual(Rect.Zero, initial.WithInputPaneOcclusions(Array.Empty<Rect>()).InputPaneOcclusion);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => initial.WithInputPaneOcclusions(new[] { new Rect(double.NaN, 0, 1, 1) }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => split.GetInputPaneOcclusion(2));
    }
    [TestMethod]
    public void CaretPublishedWhilePaintingIsAvoidedBeforeTheNextPaint()
    {
        using var f = new Fixture(); f.Panes(new Rect(250, 350, 300, 200));
        var renderer = f.Scene.CreateRenderer(); var surface = new Surface(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            var painted = false;
            f.Editor.Painting = () =>
            {
                painted = true; f.Editor.Painting = null; Assert.IsTrue(f.Scene.IsRendering);
                f.Editor.Caret = new Rect(300, 420, 1, 18); f.Editor.InvalidateVisual();
                Assert.AreEqual(68d, f.Viewer.VerticalOffset);
            };
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); Assert.IsTrue(painted); Assert.AreEqual(68d, f.Viewer.VerticalOffset);
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(88d, f.Viewer.VerticalOffset);
        }
        finally { renderer.Detach(); }
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void EnvironmentChangesAndSteadyFramesKeepARegularViewportAndOneObservation()
    {
        using var f = new Fixture(); var bytes = GC.GetAllocatedBytesForCurrentThread(); var timer = Stopwatch.StartNew();
        for (var i = 0; i < 50; i++) { f.Panes(); f.Viewer.ScrollTo(0, 0); f.Panes(new Rect(250, 350 + i % 2, 300, 200)); }
        var settled = f.Viewer.VerticalOffset;
        for (var i = 0; i < 1000; i++) f.Scene.InvalidateVisual();
        timer.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Assert.AreEqual(1, f.Environment.Starts); Assert.AreEqual(settled, f.Viewer.VerticalOffset); Assert.AreEqual(700d, f.Viewer.ViewportHeight);
        Console.WriteLine($"Floating pane 100 environment/layout changes + 1000 unchanged invalidations, 1000x700, no drawing: {timer.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.IsLessThan(5000d, timer.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, bytes);
    }
}
