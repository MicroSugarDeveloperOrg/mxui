using Metal;
using MetalKit;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace MicroSugar.Mxui.Rendering.ThreeD.Metal;

/// <summary>Source-linked optional Metal pipeline. Device comes from the owning MTKView;
/// two bounded uniform slots, no readback or CPU wait for GPU completion.</summary>
[SupportedOSPlatform("ios15.0"), SupportedOSPlatform("macos14.0")]
internal sealed unsafe class MetalCubePresenter : IDisposable, IGpuMeshDiagnosticsFeature
{
    private readonly GpuMeshUploadDiagnostics _emptyMeshDiagnostics = new();
    public GpuMeshUploadDiagnostics MeshDiagnostics => _mesh?.Diagnostics ?? _emptyMeshDiagnostics;
    private IMTLCommandQueue? _queue;
    private MicroSugar.Mxui.Rendering.Metal.MetalTrianglePipeline? _mesh;
    private readonly int[] _busy = new int[2];
    private int _retry;
    private volatile bool _disposed;
    private readonly Action _redraw;
    private readonly Action<Exception> _failed;
    public MetalCubePresenter(MTKView view, Action redraw, Action<Exception> failed)
    {
        _redraw = redraw; _failed = failed;
        try
        {
            var device = view.Device ?? throw new NotSupportedException("Metal device unavailable.");
            _queue = device.CreateCommandQueue() ?? throw new NotSupportedException("No Metal command queue.");
            _mesh = new(view.Device!, view.ColorPixelFormat);
        }
        catch (Exception error) { DrawingSessionCleanup.Rollback(error, Dispose); throw; }
    }
    public bool Draw(MTKView view, NativeRender3DFrame? frame)
    {
        if (_disposed) return false;
        var slot = -1;
        for (var i = 0; i < 2; i++) if (Interlocked.CompareExchange(ref _busy[i], 1, 0) == 0) { slot = i; break; }
        if (slot < 0)
        {
            Interlocked.Exchange(ref _retry, 1);
            // Completion can race the failed acquisition before _retry is published.
            // Recover that wake-up without waiting or growing the submission queue.
            if ((Volatile.Read(ref _busy[0]) == 0 || Volatile.Read(ref _busy[1]) == 0) && Interlocked.Exchange(ref _retry, 0) != 0) _redraw();
            return false;
        }
        bool committed = false;
        try
        {
            using var pass = view.CurrentRenderPassDescriptor; using var drawable = view.CurrentDrawable;
            if (pass is null || drawable is null) return false; // Hidden/occluded: do not poll for drawables.
            pass.ColorAttachments[0].ClearColor = new MTLClearColor(0, 0, 0, frame?.Transparent == false ? 1 : 0);
            var depthAttachment = pass.DepthAttachment ?? throw new InvalidOperationException("Metal viewport needs a depth attachment.");
            depthAttachment.ClearDepth = frame?.SceneSubmission?.ReversedZ == true ? 0 : 1;
            using var command = _queue!.CommandBuffer() ?? throw new InvalidOperationException("No Metal command buffer.");
            if (frame?.SceneSubmission is { } sceneSubmission)
                _mesh!.EncodeScene(command, pass, sceneSubmission);
            else
                _mesh!.Encode(command, pass, frame?.Batches.Count > 0 ? frame.Batches : frame?.HasContent == true ? Render3DContent.Cube(System.Numerics.Matrix4x4.Identity) : Array.Empty<GpuTriangleBatch>(), frame?.ViewProjection ?? System.Numerics.Matrix4x4.Identity);
            command.PresentDrawable(drawable);
            var releasedSlot = slot;
            command.AddCompletedHandler(completed =>
            {
                Volatile.Write(ref _busy[releasedSlot], 0);
                if (_disposed) return;
                if (completed.Status == MTLCommandBufferStatus.Error) _failed(new InvalidOperationException("Metal command: " + completed.Error?.LocalizedDescription));
                else if (Interlocked.Exchange(ref _retry, 0) != 0) _redraw();
            });
            command.Commit(); committed = true; return true;
        }
        finally { if (!committed) Volatile.Write(ref _busy[slot], 0); }
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        // Committed command buffers retain their native resources until GPU completion.
        // Do not WaitUntilCompleted and do not overwrite a busy uniform slot.
        DrawingSessionCleanup.Run(() => _mesh?.Dispose(), () => _queue?.Dispose());
    }
}
