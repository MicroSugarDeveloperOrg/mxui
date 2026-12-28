using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class InputPaneAvoidanceCompositionTests
{
    private sealed class EnvironmentHandler(Window window) : IViewHandler
    {
        public WindowEnvironmentSnapshot Snapshot;
        public Action? Changed;
        public int Starts;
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
    private sealed class CaretButton : DrawingButton, ITextCaretSource
    { public Rect? CaretBounds => new Rect(4, 780, 1, 18); }
    private static void Layout(DrawingScene scene, double width = 1000, double height = 700)
    { scene.Measure(width, height); scene.Arrange(new Rect(0, 0, width, height)); scene.UpdateLayout(); }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference DetachedPage(Window window)
    {
        var scene = new DrawingScene(null); var avoid = new DrawingInputPaneAvoidance { Window = window, Child = new DrawingBorder() };
        scene.Content = avoid; scene.OnLoaded(); Layout(scene); return new(avoid);
    }
    [TestMethod]
    public void ALongLivedWindowDoesNotRetainAnUnreferencedPageWithoutManualDisposal()
    {
        TestAppContext.EnsureInitialized(); using var window = new Window(); window.Handler = new EnvironmentHandler(window);
        var page = DetachedPage(window);
        for (var i = 0; i < 3 && page.IsAlive; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(page.IsAlive); GC.KeepAlive(window);
    }

    [TestMethod]
    public void NativeHostAndDrawingOffsetsAreAutomaticAndNestedAvoidanceDoesNotDoubleSubtract()
    {
        TestAppContext.EnsureInitialized(); using var window = new Window { ClientWidth = 1000, ClientHeight = 700 };
        var handler = new EnvironmentHandler(window) { Snapshot = new(contentBounds: new Rect(0, 32, 1000, 700), inputPaneOcclusion: new Rect(0, 532, 1000, 200), isInputPaneVisible: true) }; window.Handler = handler;
        using var scene = new DrawingScene(null); using var inner = new DrawingInputPaneAvoidance { Child = new DrawingBorder() }; using var outer = new DrawingInputPaneAvoidance { Child = inner };
        scene.Content = outer; using var surface = new DrawingContentView(scene); using var native = new Panel(); native.Children.Add(surface); window.Content = native;
        surface.Arrange(new Rect(100, 80, 800, 600)); scene.OnLoaded(); Layout(scene, 800, 600);
        Assert.AreSame(window, scene.Window); Assert.AreEqual(new Point(100, 80), scene.NativeContentOrigin);
        Assert.AreEqual(420d, inner.LayoutRect.Height); Assert.AreEqual(420d, inner.Child!.LayoutRect.Height);
        outer.Arrange(new Rect(0, 100, 800, 500));
        Assert.AreEqual(320d, inner.LayoutRect.Height); Assert.AreEqual(320d, inner.Child!.LayoutRect.Height);
        Assert.AreEqual(1, handler.Starts);
    }
    [TestMethod]
    public void NativeScrollOffsetsUpdateTheHostOriginWithoutAnotherArrange()
    {
        TestAppContext.EnsureInitialized(); using var window = new Window { ClientWidth = 1000, ClientHeight = 700 };
        var handler = new EnvironmentHandler(window) { Snapshot = new(contentBounds: new Rect(0, 32, 1000, 700), inputPaneOcclusion: new Rect(0, 532, 1000, 200), isInputPaneVisible: true) }; window.Handler = handler;
        using var scene = new DrawingScene(null); using var child = new DrawingBorder(); using var avoid = new DrawingInputPaneAvoidance { Child = child }; scene.Content = avoid;
        using var surface = new DrawingContentView(scene) { Width = 1200, Height = 1200 };
        using var scroll = new ScrollViewer(); scroll.Children.Add(surface); window.Content = scroll;
        scroll.Measure(1000, 700); scroll.Arrange(new Rect(100, 40, 1000, 700)); scene.OnLoaded(); Layout(scene, 1200, 1200);
        Assert.AreEqual(new Point(100, 40), scene.NativeContentOrigin);
        var surfaceRect = surface.LayoutRect;
        scroll.OnScrollOffsetChanged(50, 100);
        Assert.AreEqual(surfaceRect, surface.LayoutRect); Assert.AreEqual(new Point(50, -60), scene.NativeContentOrigin);
        avoid.Arrange(new Rect(0, 0, 800, 600)); Assert.AreEqual(560d, child.LayoutRect.Height); Assert.AreEqual(1, handler.Starts);
    }
    [TestMethod]
    public void ExplicitOriginOverridesAutomationAndAlreadyResizedOrFloatingPanesDoNotReserveSpace()
    {
        TestAppContext.EnsureInitialized(); using var window = new Window(); var handler = new EnvironmentHandler(window) { Snapshot = new(contentBounds: new Rect(0, 0, 1000, 700), inputPaneOcclusion: new Rect(0, 500, 1000, 200), isInputPaneVisible: true) }; window.Handler = handler;
        using var scene = new DrawingScene(null) { Window = window, NativeContentOrigin = new Point(0, 80) };
        using var child = new DrawingBorder(); using var avoid = new DrawingInputPaneAvoidance { Child = child, ContentOrigin = Point.Zero }; scene.Content = avoid; scene.OnLoaded(); Layout(scene);
        Assert.AreEqual(500d, child.LayoutRect.Height);
        handler.Snapshot = new(contentBounds: new Rect(0, 0, 1000, 500), inputPaneOcclusion: new Rect(0, 500, 1000, 200), isInputPaneVisible: true); handler.Changed!(); Layout(scene, 1000, 500); Assert.AreEqual(500d, child.LayoutRect.Height);
        handler.Snapshot = new(contentBounds: new Rect(0, 0, 1000, 700), inputPaneOcclusion: new Rect(300, 500, 300, 200), isInputPaneVisible: true); handler.Changed!(); Layout(scene); Assert.AreEqual(700d, child.LayoutRect.Height);
    }
    [TestMethod]
    public void ShrinkingViewportRevealsCaretWithoutChangingBusinessSizeAndUserScrollingStaysPut()
    {
        using var scene = new DrawingScene(null); using var editor = new CaretButton { Height = 800, Width = 600 }; using var viewer = new DrawingScrollViewer { Content = editor }; scene.Content = viewer; scene.OnLoaded(); Layout(scene); scene.OnGotFocus(EventArgs.Empty); editor.Focus();
        Layout(scene, 1000, 400);
        Assert.AreEqual(800d, editor.Height); Assert.IsTrue(viewer.VerticalOffset >= 398); Assert.AreSame(editor, scene.FocusedElement);
        viewer.ScrollTo(0, 200); viewer.Arrange(new Rect(0, 0, 1000, 400)); Assert.AreEqual(200d, viewer.VerticalOffset);
        Layout(scene, 1000, 300); viewer.ScrollTo(0, 0); Layout(scene, 1000, 400); Assert.AreEqual(0d, viewer.VerticalOffset);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedEnvironmentChangesDoNotResubscribeOrLeakLayoutBudget()
    {
        TestAppContext.EnsureInitialized(); using var window = new Window(); var handler = new EnvironmentHandler(window); window.Handler = handler;
        using var scene = new DrawingScene(null) { Window = window, NativeContentOrigin = Point.Zero }; using var avoid = new DrawingInputPaneAvoidance { Child = new DrawingScrollViewer { Content = new DrawingButton { Height = 1200 } } }; scene.Content = avoid; scene.OnLoaded(); Layout(scene);
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var timer = Stopwatch.StartNew();
        for (var i = 0; i < 50; i++) { handler.Snapshot = new(contentBounds: new Rect(0, 0, 1000, 700), inputPaneOcclusion: i % 2 == 0 ? new Rect(0, 500, 1000, 200) : Rect.Zero, isInputPaneVisible: i % 2 == 0); handler.Changed!(); Layout(scene); }
        timer.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes; Assert.AreEqual(1, handler.Starts);
        Console.WriteLine($"InputPane 50 environment/layout changes, 1000x700 scene, no drawing: {timer.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.IsLessThan(5000d, timer.Elapsed.TotalMilliseconds); Assert.IsLessThan(100L * 1024 * 1024, bytes);
    }
}
