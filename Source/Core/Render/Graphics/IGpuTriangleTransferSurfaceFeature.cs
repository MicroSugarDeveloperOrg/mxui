using System.Numerics;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Explicit asynchronous copied-frame transport into a UI-owned triangle
/// target. This is not a shared device/context or a cross-queue fence. Completion
/// owns an immutable snapshot; Complete imports it on the target's owning thread.
/// Dispose discards it. Workers never access the write scope or UI GPU handles.</summary>
public interface IGpuTriangleTransferSurfaceFeature : IRenderSurfaceFeature
{
    event EventHandler? BackgroundCapacityAvailable;
    Exception? BackgroundRenderError { get; }
    bool TryRecordTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches,
        Matrix4x4 viewProjection, bool transparent, out Task<IGpuTriangleSubmission>? completion);
}

/// <summary>Optional extension of <see cref="IGpuTriangleTransferSurfaceFeature"/> supporting
/// asynchronous copied-frame <see cref="GpuScene3DSubmission"/> recording via binary packet transfer.</summary>
public interface IGpuScene3DTransferSurfaceFeature : IGpuTriangleTransferSurfaceFeature
{
    bool TryRecordScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission,
        bool transparent, out Task<IGpuTriangleSubmission>? completion);
}

public enum GpuTriangleBackgroundTransport
{
    SameDevice,
    CopiedFrame
}
