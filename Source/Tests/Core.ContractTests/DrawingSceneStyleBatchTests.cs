using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingSceneStyleBatchTests
{
    [TestMethod]
    public void StyleWavePublishesOneFinalHitTestWithoutLosingCursorOrPropertyNotifications()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene();
        var panel = new DrawingStack();
        for (var i = 0; i < 40; i++) panel.Children.Add(new DrawingButton { Height = 20, Cursor = CursorShape.Hand, HorizontalAlignment = HorizontalAlignment.Left });
        scene.Content = panel; scene.Measure(800, 1000); scene.Arrange(new(0, 0, 800, 1000));
        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 10, Y = 10, PointerId = 0 });
        var hits = 0; var notified = 0;
        using var observer = RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Scene.Input.PrepareHitTest") hits++; });
        var first = (DrawingButton)panel.Children[0];
        first.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(DrawingButton.Width)) notified++; };
        using (DrawingStyles.BeginUpdate())
        {
            foreach (var child in panel.Children) ((DrawingButton)child).Width = 500;
            first.Cursor = CursorShape.Cross;
            Assert.AreEqual(1, notified, "Property notifications must remain synchronous.");
            Assert.AreEqual(0, hits, "Input must not lay out an intermediate style wave.");
        }
        Assert.IsTrue(hits <= 2, "Hover and physical cursor should sample the settled allocation once each: " + hits);
        Assert.AreEqual(CursorShape.Cross, scene.CurrentCursor);
        Assert.AreEqual(500d, first.LayoutRect.Width);
    }
    [TestMethod]
    public void NativeButtonCommandPublishesItsWholeMutationBeforeHitTesting()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene();
        var panel = new DrawingStack();
        for (var i = 0; i < 40; i++) panel.Children.Add(new DrawingButton { Height = 20, Cursor = CursorShape.Hand, HorizontalAlignment = HorizontalAlignment.Left });
        var hits = 0;
        var trigger = new DrawingButton { Command = new CommunityToolkit.Mvvm.Input.RelayCommand(() =>
        {
            foreach (var child in panel.Children) ((DrawingButton)child).Width = 500;
            Assert.AreEqual(0, hits, "Command callbacks must not measure partially updated siblings.");
        }) };
        panel.Children.Add(trigger);
        scene.Content = panel; scene.Measure(800, 1000); scene.Arrange(new(0, 0, 800, 1000));
        scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 10, Y = 10, PointerId = 0 });
        using var observer = RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Scene.Input.PrepareHitTest") hits++; });
        Assert.IsTrue(trigger.InvokeSemantic());
        Assert.IsTrue(hits <= 2, "One command should publish its final allocation: " + hits);
        Assert.AreEqual(500d, panel.Children[0].LayoutRect.Width);
    }
    private sealed class Surface : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(800, 1000), 800, 1000, 1, 0);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => throw new NotSupportedException("Resize-only surface.");
    }
    private sealed class ResourceElement : DrawingButton
    {
        protected override void OnReleaseDrawingResources() { InvalidateMeasure(); base.OnReleaseDrawingResources(); }
    }
    [TestMethod]
    public void DensityResizePublishesOneFinalInputGeometryAfterAllResourcesAreReleased()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene();
        var panel = new DrawingStack();
        for (var i = 0; i < 40; i++) panel.Children.Add(new ResourceElement { Height = 20, Cursor = CursorShape.Hand });
        scene.Content = panel;
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface);
        try
        {
            renderer.Resize(surface.Info); scene.Measure(800, 1000); scene.Arrange(new(0, 0, 800, 1000));
            scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 10, Y = 10, PointerId = 0 });
            var hits = 0;
            using var observer = RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Scene.Input.PrepareHitTest") hits++; });
            renderer.Resize(new(new Size(700, 900), 1400, 1800, 2, 0));
            Assert.IsTrue(hits <= 4, "Resource retirement must not hit test each intermediate invalidation: " + hits);
            Assert.AreEqual(new Size(700, 900), scene.LayoutRect.Size);
            Assert.AreEqual(CursorShape.Hand, scene.CurrentCursor);
            Assert.IsNotNull(scene.HitTest(new Point(10, 10)));
        }
        finally { renderer.Detach(); }
    }
}
