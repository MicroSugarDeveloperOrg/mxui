using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public class DrawingNativeViewportFocusTests
{
    private sealed class NativeHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView { get; } = new PlatformView("native", 0, () => { });
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => true;
    }
    private sealed class Overlay(IView owner) : IDrawingNativeOverlayHost
    {
        public IView OwnerView => owner;
        public INativeOverlaySlot CreateSlot() => new Slot();
        private sealed class Slot : MicroSugar.Mxui.Rendering.INativeOverlaySlot
        {
            public bool Mount(object view, bool fill) => true;
            public void Unmount() { }
            public void Update(Rect bounds, Rect clip, bool visible) { }
            public void SetOrder(int order) { }
            public void Dispose() { }
        }
    }

    [TestMethod]
    public void ShrinkingDrawingViewportRevealsHostedNativeEditorWithoutTakingItsFocus()
    {
        TestAppContext.EnsureInitialized();
        using var owner = new Panel();
        using var window = new Window { Content = owner };
        using var scene = new DrawingScene(null) { Window = window };
        using var editor = new Panel { Width = 80, Height = 32, Focusable = true };
        using var native = new StackPanel { Height = 100, Handler = new NativeHandler() };
        native.Children.Add(new Panel { Height = 40 }); native.Children.Add(editor);
        using var host = new DrawingNativeViewHost { Height = 100, Content = native };
        using var content = new DrawingStack { Spacing = 0 };
        content.Children.Add(new DrawingBorder { Height = 200 }); content.Children.Add(host);
        content.Children.Add(new DrawingBorder { Height = 300 });
        using var viewer = new DrawingScrollViewer { Content = content };
        scene.Children.Add(viewer); scene.SetNativeOverlayHost(new Overlay(owner)); scene.OnLoaded();
        scene.Arrange(new Rect(0, 0, 400, 400)); viewer.Measure(400, 400); viewer.Arrange(new Rect(0, 0, 400, 400)); scene.UpdateLayout();
        editor.OnGotFocus(EventArgs.Empty);
        Assert.AreSame(editor, window.FocusedView);
        Assert.IsTrue(host.IsNativeMounted, "The native slot must be mounted.");
        Assert.AreSame(scene, host.VisualRoot);
        Assert.AreSame(host, native.Parent);
        Assert.IsTrue(editor.LayoutRect.Width > 0 && editor.LayoutRect.Height > 0, $"Editor geometry: {editor.LayoutRect}; root: {native.LayoutRect}; host: {host.LayoutRect}");
        Assert.IsTrue(scene.TryGetNativeFocus(out var focusedHost, out var bounds));
        Assert.AreSame(host, focusedHost); Assert.AreEqual(40d, bounds.Y); Assert.AreEqual(32d, bounds.Height);
        scene.Arrange(new Rect(0, 0, 400, 200)); viewer.Measure(400, 200); viewer.Arrange(new Rect(0, 0, 400, 200)); scene.UpdateLayout();
        Assert.AreEqual(72d, viewer.VerticalOffset, "Reveal the native editor, not its full host.");
        Assert.AreSame(editor, window.FocusedView, "Viewport correction cannot steal native focus.");
        var offset = viewer.VerticalOffset;
        viewer.ScrollTo(offset + 20); scene.UpdateLayout();
        Assert.AreEqual(offset + 20, viewer.VerticalOffset, "An intentional scroll is not repeatedly undone.");
        scene.Children.Remove(viewer);
        Assert.IsFalse(scene.TryGetNativeFocus(out _, out _), "Unmounted content cannot be a viewport focus target.");
    }
}
