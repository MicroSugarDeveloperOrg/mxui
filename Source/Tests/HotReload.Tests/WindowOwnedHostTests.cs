using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.HotReload;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HotReloadTests;

public sealed partial class ReloadTests
{
    // Only headless window services are global; the reload dispatcher belongs to each test.
    private static readonly Lazy<IMxuiApplication> WindowApplication = new(() =>
        ApplicationBuilder.UseMxuiApp(() => new WindowTestApp())
            .Use(() => new WindowTestLifeCycle()).UseViewHandler(() => new WindowTestProvider()).Build());
    private sealed class WindowTestApp : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    private sealed class WindowTestLifeCycle : IApplicationLifeCycle
    {
        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public void RequestShutdown() { }
    }
    private sealed class WindowTestProvider : ViewHandlerProviderBase
    {
        protected override IViewHandler? OnCreateViewHandler(Type type)
            => typeof(IWindow).IsAssignableFrom(type) ? new WindowTestHandler() : null;
    }
    private sealed class WindowTestHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => true;
        public void DisconnectHandler() => VirtualView = null;
    }
    [TestMethod]
    public async Task WindowOwnedHostPreservesFocusSelectionAndScrollWithoutManualRegistration()
    {
        _ = WindowApplication.Value;
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var window = new Window(); using var scene = new DrawingScene(null);
            using var service = new HotReloadService(dispatcher);
            DrawingTextBox editor = null!; DrawingScrollViewer scroll = null!;
            using var host = HotReloadView.Create(service, () => Page("initial", out editor, out scroll));
            scene.Content = host; scene.OnLoaded();
            Assert.AreEqual(0, Refresh(service).UpdatedTargets, "An unhosted scene must not be retained.");
            scene.Window = window;
            scene.Arrange(new Rect(0, 0, 500, 300)); scene.UpdateLayout();
            editor.Text = "user edited"; Assert.IsTrue(editor.SetSemanticSelection(9, 2));
            Assert.IsTrue(scene.RestoreLogicalFocus(editor)); scroll.ScrollTo(500);
            var offset = scroll.VerticalOffset; var old = host.Child;
            Assert.AreEqual(1, Refresh(service).UpdatedTargets);
            Assert.IsTrue(old!.IsDisposed); Assert.AreEqual("user edited", editor.Text);
            Assert.AreEqual(2, editor.SemanticTextState.Caret); Assert.AreEqual(9, editor.Selection.End);
            Assert.AreSame(editor, scene.FocusedElement); Assert.AreEqual(offset, scroll.VerticalOffset); Assert.IsTrue(offset > 0);
            scene.OnUnloaded();
            Assert.AreEqual(0, Refresh(service).UpdatedTargets);
            var detached = host.Child;
            Assert.IsFalse(detached!.IsDisposed);
            scene.OnLoaded(); Assert.AreEqual(1, Refresh(service).UpdatedTargets);
            var current = host.Child;
            window.OnClosed(EventArgs.Empty);
            Assert.AreEqual(0, Refresh(service).UpdatedTargets);
            Assert.AreSame(current, host.Child); Assert.IsFalse(current!.IsDisposed);
            host.Dispose(); Assert.IsTrue(editor.IsDisposed); Assert.IsTrue(scroll.IsDisposed);
        });
    }

    [TestMethod]
    public async Task SharedSceneSurvivesOneHostRemovalAndRetainsExplicitLease()
    {
        _ = WindowApplication.Value;
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var window = new Window(); using var scene = new DrawingScene(null) { Window = window };
            using var service = new HotReloadService(dispatcher);
            using var explicitLease = service.TrackScene(scene);
            using var left = new HotReloadView(service, () => new DrawingTextBlock { Text = "left" });
            using var right = new HotReloadView(service, () => Page("initial", out _, out _));
            var stack = new DrawingStack(); stack.Children.Add(left); stack.Children.Add(right); scene.Content = stack; scene.OnLoaded();
            Assert.AreEqual(2, Refresh(service).UpdatedTargets);
            stack.Children.Remove(left);
            var detached = left.Child;
            Assert.AreEqual(1, Refresh(service).UpdatedTargets); Assert.AreSame(detached, left.Child);
            stack.Children.Remove(right);
            // The explicit API still owns its scene lease, independently of both automatic hosts.
            Assert.ThrowsExactly<InvalidOperationException>(() => service.TrackScene(scene));
            explicitLease.Dispose();
            using var again = service.TrackScene(scene);
            stack.Children.Add(left); Assert.AreEqual(1, Refresh(service).UpdatedTargets);
        });
    }

    [TestMethod]
    public async Task HostCanMoveBetweenWindowsAndFactoryFailureKeepsContent()
    {
        _ = WindowApplication.Value;
        using var dispatcher = new Dispatcher();
        await dispatcher.InvokeAsync(() =>
        {
            using var firstWindow = new Window(); using var secondWindow = new Window();
            using var first = new DrawingScene(null) { Window = firstWindow };
            using var second = new DrawingScene(null) { Window = secondWindow };
            using var service = new HotReloadService(dispatcher);
            var fail = false;
            using var host = new HotReloadView(service, () => fail ? throw new InvalidOperationException("factory") : new DrawingTextBlock());
            first.Content = host; first.OnLoaded(); second.OnLoaded(); Assert.AreEqual(1, Refresh(service).UpdatedTargets);
            first.Content = null; second.Content = host;
            firstWindow.OnClosed(EventArgs.Empty);
            Assert.AreEqual(1, Refresh(service).UpdatedTargets);
            var current = host.Child; fail = true;
            Assert.IsFalse(service.ReloadAsync().GetAwaiter().GetResult().Succeeded);
            Assert.AreSame(current, host.Child); Assert.IsFalse(current!.IsDisposed);
            fail = false; second.Window = null; Assert.AreEqual(0, Refresh(service).UpdatedTargets);
            second.Window = secondWindow; Assert.AreEqual(1, Refresh(service).UpdatedTargets);
            host.Dispose(); Assert.AreEqual(0, Refresh(service).UpdatedTargets); Assert.IsTrue(host.IsDisposed);
        });
    }
}
