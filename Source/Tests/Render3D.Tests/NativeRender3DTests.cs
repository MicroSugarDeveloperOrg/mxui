using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed partial class NativeRender3DTests
{
    [TestMethod]
    public void NativeViewportDoesNotAdvertiseTextureImportAndOnlySubmitsDirtyState()
    {
        using var host = new Host(); using var renderer = new NativeRender3DRenderer(); host.Mount();
        Assert.IsNull(host.GetFeature<IRenderSurfaceGpuFeature>()); renderer.Attach(host); renderer.Resize(host.Info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(1, host.Submits); Assert.IsFalse(renderer.Capabilities.SameDevice);
        renderer.Content = null; renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
        Assert.IsFalse(host.Latest!.HasContent); Assert.AreEqual(2, host.Submits);
        renderer.Detach(); Assert.IsNull(host.Latest);
    }
    [TestMethod]
    public void DetachingAfterDisposeDoesNothing()
    {
        using var host = new Host(); host.Mount(); var renderer = new NativeRender3DRenderer(); renderer.Attach(host);
        renderer.Dispose(); renderer.Detach();
        Assert.IsNull(host.Latest);
    }
    [TestMethod]
    public void NativeHostMailboxReplacesLatestAndRestoresGenerationWithoutKeepingAFrameHistory()
    {
        using var host = new Host(); host.Mount(); using var renderer = new NativeRender3DRenderer(); renderer.Attach(host); renderer.Resize(host.Info);
        for (var i = 0; i < 100; i++) { renderer.Camera = new(new(3 + i * .01f, 2, 4), System.Numerics.Vector3.Zero, System.Numerics.Vector3.UnitY); renderer.Render(new(i, TimeSpan.Zero, TimeSpan.Zero)); }
        Assert.AreEqual(100, host.Submits); var generation = host.Info.Generation;
        host.Unmount(); Assert.IsNull(host.Latest); host.Mount(); Assert.IsTrue(host.Info.Generation > generation);
    }
    [TestMethod]
    public void NativeBudgetFitsMinimumAndUnsupportedContentStillFails()
    {
        using var host = new Host(); using var renderer = new NativeRender3DRenderer(new(maximumBytes: 16)); renderer.Attach(host);
        host.Mount();
        renderer.Resize(host.Info);
        renderer.Render(new(1, default, default));
        Assert.AreEqual(1, host.Latest!.Info.PixelWidth);
        Assert.AreEqual(1, host.Latest.Info.PixelHeight);
        Assert.IsNull(renderer.Diagnostics.OutputError);
        Assert.ThrowsExactly<NotSupportedException>(() => renderer.Content = new OtherContent());
    }
    [TestMethod]
    public void NativeInputHasOneOwnerAndDisposeRemovesCallbackBeforeHostDestruction()
    {
        using var host = new Host(); var view = new Viewport3D(); var received = 0;
        view.PointerPressed += (_, e) => { received++; Assert.AreEqual(12d, e.X); };
        var lease = host.BindInput(view, view); host.SetInputEnabled(true, false);
        Assert.ThrowsExactly<InvalidOperationException>(() => host.BindInput(view, view));
        host.Press(); Assert.AreEqual(1, received); lease.Dispose(); host.Press(); Assert.AreEqual(1, received);
        Assert.AreEqual(1, host.PointerReleases); view.Dispose();
    }
    [TestMethod]
    public void HandlerDisconnectDisposesInputAndRendererBeforeNativeTarget()
    {
        var host = new Host(); var handler = new RenderSurfaceHandler(host); using var renderer = new NativeRender3DRenderer();
        using var viewport = new Viewport3D { Renderer = renderer }; handler.SetVirtualView(viewport); host.Mount(); host.Tick();
        handler.DisconnectHandler(); Assert.AreEqual(1, host.PointerReleases); Assert.IsTrue(host.NativeDisposed); Assert.IsNull(host.Latest);
        handler.DisconnectHandler();
    }
    [TestMethod]
    public void NativeHostDisposalNotifiesAttachedControllerBeforeReleasingResources()
    {
        using var host = new Host();
        using var renderer = new NativeRender3DRenderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Mount();
        host.Tick();
        Assert.IsNotNull(host.Latest);

        var requests = host.Requests;
        var notifications = 0;
        host.StateChanged += (_, _) =>
        {
            notifications++;
            Assert.IsFalse(host.IsAvailable);
            Assert.IsFalse(host.IsVisible);
            Assert.IsFalse(host.NativeDisposed);
            Assert.IsNull(host.GetFeature<INativeRender3DFeature>());
            Assert.ThrowsExactly<ObjectDisposedException>(() => host.SetInputEnabled(false, false));
        };

        host.Dispose();

        Assert.AreEqual(1, notifications);
        Assert.AreEqual(requests, host.Requests);
        Assert.IsNull(controller.LastError);
        Assert.ThrowsExactly<InvalidOperationException>(() => renderer.Resize(host.Info));
        Assert.IsNull(host.Latest);
        Assert.IsTrue(host.NativeDisposed);
        Assert.ThrowsExactly<ObjectDisposedException>(() => host.GetFeature<INativeRender3DFeature>());
    }
    private sealed class OtherContent : IRender3DContent { }
    [TestMethod]
    public void HideCancelsDragAndDetachClearsTheNativeTarget()
    {
        using var host = new Host(); using var view = new Viewport3D(); host.Mount();
        using var input = host.BindInput(view, view); host.SetInputEnabled(true, false);
        var cancelled = 0; view.PointerCancelled += (_, _) => cancelled++;
        host.Press(); host.Unmount(); Assert.AreEqual(1, cancelled);
        host.Mount(); using var renderer = new NativeRender3DRenderer(); renderer.Attach(host); renderer.Resize(host.Info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); var requests = host.Requests;
        renderer.Detach(); Assert.IsNull(host.Latest); Assert.IsTrue(host.Requests > requests);
    }
    [TestMethod]
    public void ReentrantInvalidationDuringSubmitIsNotLost()
    {
        using var host = new Host(); using var renderer = new NativeRender3DRenderer(); host.Mount(); renderer.Attach(host); renderer.Resize(host.Info);
        host.OnSubmitted = () => renderer.Content = null;
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); host.OnSubmitted = null;
        renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(2, host.Submits); Assert.IsFalse(host.Latest!.HasContent);
    }
    [TestMethod]
    public void DisposingNativeHostNotifiesControllerWithoutThrowingAndThrowsAfterCompletion()
    {
        var host = new Host(); var handler = new RenderSurfaceHandler(host); using var renderer = new NativeRender3DRenderer();
        using var viewport = new Viewport3D { Renderer = renderer }; handler.SetVirtualView(viewport); host.Mount(); host.Tick();
        // Simulate native window close (Form.WmClose) disposing the child host while the controller is still subscribed.
        // StateChanged triggers RenderSurfaceController.OnStateChanged -> GetFeature<IRenderSurfaceFailureFeature>(),
        // which must not throw ObjectDisposedException during disposal, while still throwing once Dispose completes.
        var stateEvents = 0;
        IRenderSurfaceFailureFeature? failureDuringDispose = null;
        host.StateChanged += (_, _) => { stateEvents++; failureDuringDispose = host.GetFeature<IRenderSurfaceFailureFeature>(); };
        host.Dispose();
        Assert.IsTrue(stateEvents > 0);
        Assert.IsNull(failureDuringDispose);
        Assert.IsTrue(host.NativeDisposed);
        Assert.IsFalse(host.IsAvailable);
        Assert.IsNull(host.Latest);
        Assert.ThrowsExactly<ObjectDisposedException>(() => host.GetFeature<IRenderSurfaceInputFeature>());
        handler.DisconnectHandler();
    }
    [TestMethod]
    public void NativePaintFailureReachesViewportRenderFailed()
    {
        // Device or swapchain creation fails inside the platform paint callback, outside Render.
        var host = new Host(); var handler = new RenderSurfaceHandler(host); using var renderer = new NativeRender3DRenderer();
        using var viewport = new Viewport3D { Renderer = renderer }; handler.SetVirtualView(viewport); host.Mount(); host.Tick();
        Exception? reported = null; viewport.RenderFailed += (_, _) => reported = viewport.LastRenderError;
        var error = new NotSupportedException("Vulkan create instance failed.");
        host.Fail(error);
        // The controller fails and detaches the renderer; the viewport keeps the native error.
        Assert.AreSame(error, reported);
        Assert.AreSame(error, viewport.LastRenderError);
        handler.DisconnectHandler(); host.Dispose();
    }
    [TestMethod]
    public void ThrowingCancellationStillUnbindsInputOwner()
    {
        using var host = new Host(); using var view = new Viewport3D();
        var lease = host.BindInput(view, view); host.SetInputEnabled(true, false);
        view.PointerCancelled += (_, _) => throw new InvalidOperationException("User callback.");
        host.Press(); Assert.ThrowsExactly<InvalidOperationException>(lease.Dispose);
        using var nextLease = host.BindInput(view, view); Assert.AreEqual(1, host.PointerReleases);
    }
    private sealed class Host : NativeRender3DSurfaceHost
    {
        public override string Backend => "test native GPU";
        public NativeRender3DFrame? Latest => LatestFrame;
        public int Submits, PointerReleases, Requests; public bool NativeDisposed; public Action? OnSubmitted;
        public Host() => PlatformView = new PlatformView<object>(new(), 0, Dispose);
        protected override void Submitted() { Submits++; OnSubmitted?.Invoke(); }
        public void Mount() => UpdateSurface(new(100, 80), 200, 160, 2, true, true);
        public void Unmount() => UpdateSurface(new(100, 80), 200, 160, 2, false, false);
        public void Tick() => SurfaceFrame();
        public void Fail(Exception error) => ReportError(error);
        public void Send(PointerEventArgs args) => Pointer(args);
        public void Press() => Pointer(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = 12, Y = 13 });
        public override void ReleasePointer() => PointerReleases++;
        public override void RequestFrame() => Requests++;
        public override void SetFrame(Rect rect) { }
        protected override void DisposeNative() => NativeDisposed = true;
    }

    [TestMethod]
    public void HidingAfterSecondaryReleaseCancelsCameraDrag()
    {
        using var host = new Host();
        using var view = new Viewport3D();
        host.Mount();
        using var input = host.BindInput(view, view);
        host.SetInputEnabled(true, false);
        var orbit = new Orbit();
        view.ViewportInteractions.Add(orbit);
        void Send(PointerPhase phase, MouseButton button) =>
            host.Send(new(phase, PointerDeviceType.Mouse) { X = 5, Y = 8, Button = button, Modifiers = ModifierKeys.Ctrl });
        Send(PointerPhase.Pressed, MouseButton.Left);
        Send(PointerPhase.Pressed, MouseButton.Right);
        Send(PointerPhase.Released, MouseButton.Right);
        host.Unmount();
        Assert.AreEqual(1, orbit.Cancels);
        Assert.AreEqual(0, orbit.Ends);
    }
}
