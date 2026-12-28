using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class RenderRecoveryTests
{
    [TestMethod]
    public void ResourceHostDoesNotHideTheRenderersIndependentProducerRecovery()
    {
        var host = new Host(); var renderer = new ProducerRenderer();
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Fail(new InvalidOperationException("lost")); controller.Retry(); host.Tick();
        Assert.AreEqual(1, renderer.Resets);
        Assert.AreEqual(RenderRecoveryPhase.Ready, controller.RecoveryStatus.Phase);
    }
    [TestMethod]
    public void NativeSubmissionFailureIsObservedAndRetryReleasesBeforeReset()
    {
        var host = new Host(); var renderer = new Renderer(host.Calls);
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick();
        var error = new InvalidOperationException("native submission failed after Render");
        host.Fail(error);
        Assert.AreSame(error, controller.LastError);
        Assert.AreEqual(RenderRecoveryStage.NativeSurface, controller.RecoveryStatus.Stage);
        Assert.AreEqual("MXUIREC005", controller.RecoveryStatus.Code);
        var frames = renderer.Frames;
        controller.InvalidateVisual(); host.Tick(); Assert.AreEqual(frames, renderer.Frames);
        host.Calls.Clear(); controller.Retry();
        CollectionAssert.AreEqual(new[] { "reset", "attach", "resize" }, host.Calls);
        Assert.AreEqual(RenderRecoveryPhase.WaitingForFrame, controller.RecoveryStatus.Phase);
        host.Tick();
        Assert.AreEqual(RenderRecoveryPhase.Ready, controller.RecoveryStatus.Phase);
        Assert.IsNull(controller.LastError); Assert.AreEqual(1, controller.RecoveryStatus.Attempt);
    }

    [TestMethod]
    public void LateNativeFrameRejectionCancelsRequestsUntilExplicitRecovery()
    {
        var host = new Host();
        var renderer = new Renderer(host.Calls);
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        var error = new InvalidOperationException("Frame rejected before native presentation");
        var failures = 0;
        controller.Failed += (_, _) => failures++;
        EventHandler rejectAfterRendering = (_, _) =>
        {
            Assert.AreEqual(1, renderer.Frames);
            controller.InvalidateVisual();
            throw error;
        };

        host.Frame += rejectAfterRendering;
        host.TickNative();
        host.Frame -= rejectAfterRendering;

        Assert.AreSame(error, host.LastError);
        Assert.AreSame(error, controller.LastError);
        Assert.AreEqual(RenderRecoveryPhase.Faulted, controller.RecoveryStatus.Phase);
        Assert.AreEqual(RenderRecoveryStage.NativeSurface, controller.RecoveryStatus.Stage);
        Assert.IsFalse(host.IsAvailable);
        Assert.IsFalse(host.HasPendingRequest);

        host.Change();
        controller.InvalidateVisual();
        host.Tick();
        Assert.AreEqual(1, failures);
        Assert.AreEqual(1, renderer.Frames);
        Assert.IsFalse(host.HasPendingRequest);

        controller.Retry();
        Assert.IsTrue(host.IsAvailable);
        Assert.IsTrue(host.HasPendingRequest);
        Assert.AreEqual(RenderRecoveryPhase.WaitingForFrame, controller.RecoveryStatus.Phase);
        host.TickNative();
        Assert.AreEqual(2, renderer.Frames);
        Assert.IsNull(controller.LastError);
        Assert.AreEqual(RenderRecoveryPhase.Ready, controller.RecoveryStatus.Phase);
        Assert.IsFalse(host.HasPendingRequest);
    }

    [TestMethod]
    public void UnreadyOrThrowingOwnerKeepsFailureAndNeverAttachesAnotherBackend()
    {
        var host = new Host { ResetReady = false }; var renderer = new Renderer(host.Calls);
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        var error = new InvalidOperationException("lost borrowed device"); host.Fail(error);
        host.Calls.Clear(); controller.Retry();
        Assert.AreSame(error, controller.LastError);
        CollectionAssert.AreEqual(new[] { "reset" }, host.Calls);
        host.Tick(); Assert.AreEqual(0, renderer.Frames);
        host.ResetError = new InvalidOperationException("native reset rejected"); controller.Retry();
        Assert.AreSame(host.ResetError, controller.LastError);
        Assert.AreEqual(RenderRecoveryStage.Resources, controller.RecoveryStatus.Stage);
        host.ResetError = null; host.ResetReady = true; controller.Retry(); host.Tick();
        Assert.IsNull(controller.LastError); Assert.AreEqual(RenderRecoveryPhase.Ready, controller.RecoveryStatus.Phase);
        Assert.AreEqual(3, controller.RecoveryStatus.Attempt);
    }

    [TestMethod]
    public void FailedRecoveryFrameStopsUntilAnotherExplicitRetryAndLateCallbacksAfterCloseAreIgnored()
    {
        var host = new Host(); var renderer = new Renderer(host.Calls) { RenderError = new InvalidOperationException("frame") };
        var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.Tick(); controller.Retry(); host.Tick();
        Assert.AreEqual(RenderRecoveryPhase.Faulted, controller.RecoveryStatus.Phase);
        var count = renderer.Frames; host.Tick(); Assert.AreEqual(count, renderer.Frames);
        controller.Dispose(); host.Change(); host.Tick();
        Assert.AreEqual(RenderRecoveryPhase.Closed, controller.RecoveryStatus.Phase);
        Assert.AreEqual(count, renderer.Frames);
        Assert.ThrowsExactly<ObjectDisposedException>(() => controller.Retry());
    }

    [TestMethod]
    public void RepeatedStateAndDamageNotificationsPreserveALateHostError()
    {
        var host = new Host();
        var renderer = new Renderer(host.Calls);
        using var controller = new RenderSurfaceController(host) { Renderer = renderer };
        host.TickNative();
        var error = new InvalidOperationException("late host error");
        host.Fail(error);
        host.Change();
        controller.InvalidateVisual();
        host.Tick();
        Assert.AreSame(error, controller.LastError);
        Assert.AreEqual(1, renderer.Frames);
        Assert.IsFalse(host.HasPendingRequest);
        controller.Retry();
        host.TickNative();
        Assert.AreEqual(2, renderer.Frames);
        Assert.AreEqual(RenderRecoveryPhase.Ready, controller.RecoveryStatus.Phase);
    }

    private sealed class Host : IRenderSurfaceHost, IRenderSurface, IRenderSurfaceResourceRecoveryFeature, IRenderSurfaceFailureFeature
    {
        public IRenderSurface Surface => this;
        public IPlatformView PlatformView { get; } = new PlatformView<object>(new(), 0, () => { });
        public bool IsVisible => true;
        public bool IsAvailable => LastError is null;
        public RenderSurfaceInfo Info { get; private set; } = new(new Size(1040, 820), 2080, 1640, 2, 1);
        public bool IsRecovering => false;
        public bool IsRecoveryReady => ResetReady && LastError is null;
        public bool ResetReady = true;
        public Exception? ResetError;
        public Exception? LastError { get; private set; }
        public List<string> Calls { get; } = new();
        public event EventHandler? StateChanged;
        public event EventHandler? Frame;
        public bool RequestRecovery()
        {
            Calls.Add("reset"); if (ResetError is not null) throw ResetError;
            if (!ResetReady) return false;
            LastError = null; Info = new(Info.LogicalSize, Info.PixelWidth, Info.PixelHeight, Info.ScaleX, Info.ScaleY, Info.Generation + 1);
            Change(); return true;
        }
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public void Fail(Exception error) { LastError = error; Change(); }
        public void Change() => StateChanged?.Invoke(this, EventArgs.Empty);
        public void Tick() => Frame?.Invoke(this, EventArgs.Empty);
        public bool HasPendingRequest { get; private set; }
        public void TickNative()
        {
            if (!HasPendingRequest) return;
            HasPendingRequest = false;
            try { Tick(); }
            catch (Exception error) { Fail(error); }
        }
        public void RequestFrame() => HasPendingRequest = true;
        public void CancelFrame() => HasPendingRequest = false;
        public void SetFrame(Rect rect) { }
        public void Dispose() { }
    }
    private sealed class Renderer(List<string> calls) : IRenderSurfaceRenderer
    {
        public int Frames;
        public Exception? RenderError;
        public void Attach(IRenderSurface surface) => calls.Add("attach");
        public void Resize(RenderSurfaceInfo info) => calls.Add("resize");
        public void Render(RenderFrame frame) { Frames++; if (RenderError is not null) throw RenderError; }
        public void Detach() => calls.Add("detach");
    }
    private sealed class ProducerRenderer : IRenderSurfaceRenderer, IRenderSurfaceRecoveryFeature
    {
        public int Resets;
        public bool IsRecovering => false;
        public bool IsRecoveryReady => true;
        public bool RequestRecovery() { Resets++; return true; }
        public void Attach(IRenderSurface surface) { }
        public void Resize(RenderSurfaceInfo info) { }
        public void Render(RenderFrame frame) { }
        public void Detach() { }
    }
}
