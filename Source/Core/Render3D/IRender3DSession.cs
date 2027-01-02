using MicroSugar.Mxui.Rendering.Composition;
namespace MicroSugar.Mxui.Rendering.ThreeD;

public sealed class Render3DCapabilities(string backend, bool sameDevice, bool depth, bool picking)
{
    public string Backend { get; } = backend;
    public bool SameDevice { get; } = sameDevice;
    public bool Depth { get; } = depth;
    public bool Picking { get; } = picking;
}
/// <summary>CPU submission timing only; not a GPU completion timer or presented-frame latency.</summary>
public sealed class Render3DFrameDiagnostics
{
    /// <summary>Optional owning-pipeline counters; shared GPU devices may include other 3D sessions.</summary>
    public GpuMeshUploadDiagnostics? MeshUploads { get; set; }
    /// <summary>Copied-frame transport diagnostics, separate from mesh decode/upload.
    /// Snapshot may include previous retry epochs; null on other transports.</summary>
    public GpuTriangleTransferDiagnostics? TriangleTransfer { get; set; }
    public long SubmittedFrames { get; set; }
    public long SkippedBusyFrames { get; set; }
    /// <summary>Output admission failure from the latest resize, cleared on successful admission.</summary>
    public Exception? OutputError { get; internal set; }
    public long AllocatedBytes { get; set; }
    public TimeSpan LastSubmitDuration { get; set; }
    public string? DeviceDescription { get; set; }
    public bool? HardwareAccelerated { get; set; }
    /// <summary>Last compiled Scene3DGraph statistics and any legacy fallback warnings; null for flat mesh content.</summary>
    public Scene3DCompileDiagnostics? SceneCompile { get; set; }
}
public interface IRender3DSession : IGpuSurfaceProducer, IRender3DView
{
    // Keep declarations on this interface for already compiled optional adapters.
    new Render3DCapabilities Capabilities { get; }
    new Render3DFrameDiagnostics Diagnostics { get; }
    new Camera3D Camera { get; set; }
    new IRender3DContent? Content { get; set; }
    new event EventHandler? FrameRequested;
}
/// <summary>Explicit optional adapter. No default engine is installed or discovered using reflection.</summary>
public sealed class Render3DSurfaceProducer : IGpuSurfaceProducer, IRenderSurfaceRecoveryFeature, IRenderSurfaceContentChangeSource
{
    public IRender3DSession Session { get; }
    event EventHandler? IRenderSurfaceContentChangeSource.ContentChanged
    {
        add
        {
            if (Session is IRenderSurfaceContentChangeSource source) source.ContentChanged += value;
            else Session.FrameRequested += value;
        }
        remove
        {
            if (Session is IRenderSurfaceContentChangeSource source) source.ContentChanged -= value;
            else Session.FrameRequested -= value;
        }
    }
    public Render3DSurfaceProducer(IRender3DSession session) => Session = session ?? throw new ArgumentNullException(nameof(session));
    public bool IsRecovering => (Session as IRenderSurfaceRecoveryFeature)?.IsRecovering == true;
    public bool IsRecoveryReady => (Session as IRenderSurfaceRecoveryFeature)?.IsRecoveryReady ?? true;
    public bool RequestRecovery() => (Session as IRenderSurfaceRecoveryFeature)?.RequestRecovery() ?? true;
    public void Attach(IRenderSurfaceGpuFeature device) => Session.Attach(device);
    public void Resize(RenderSurfaceInfo info) => Session.Resize(info);
    public IGpuSurfaceLease? Render(RenderFrame frame) => Session.Render(frame);
    public void Detach() => Session.Detach();
    public void Dispose() => Session.Dispose();
}
/// <summary>Optional adapter classifier. Device failures must escape leaf error throttling so
/// the owning renderer can replace its device and invalidate the complete generation.</summary>
public interface IRender3DDeviceFailureSource
{
    bool IsDeviceLost(Exception error);
}

/// <summary>Optional recovery diagnostics and explicit retry. A false retry result
/// means old resources cannot yet be safely retired; it is not a software fallback.</summary>
public interface IRender3DRecoverySource
{
    Render3DRecoveryStatus RecoveryStatus { get; }
    Exception? RecoveryError { get; }
    int RecoveryAttempts { get; }
    bool RetryRendering();
}
