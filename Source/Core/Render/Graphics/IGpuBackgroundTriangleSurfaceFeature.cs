using System.Numerics;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering;
/// <summary>Optional explicit same-device background triangle submission. The UI
/// owns the write scope until the CPU submission task completes; workers never
/// access it. Complete inserts native queue dependencies on the owning UI thread.
/// Task completion means CPU recording; the host frame owns submission. It never means GPU completion. Events may arrive on a worker.</summary>
public interface IGpuBackgroundTriangleSurfaceFeature : IRenderSurfaceFeature
{
    event EventHandler? BackgroundCapacityAvailable;
    Exception? BackgroundRenderError { get; }

    bool TryRecordTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent, out Task<IGpuTriangleSubmission>? completion);
}

/// <summary>Optional extension of <see cref="IGpuBackgroundTriangleSurfaceFeature"/> supporting
/// full multi-primitive industrial <see cref="GpuScene3DSubmission"/> recording off the UI thread.</summary>
public interface IGpuBackgroundScene3DSurfaceFeature : IGpuBackgroundTriangleSurfaceFeature
{
    bool TryRecordScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission, bool transparent, out Task<IGpuTriangleSubmission>? completion);
}

public interface IGpuTriangleSubmission : IDisposable
{
    GpuMeshUploadDiagnostics MeshDiagnostics { get; }

    /// <summary>Consume once on the owning UI thread and original write target.
    /// Same-device adapters establish queue dependencies; copied-frame adapters import
    /// their owned snapshot. The caller publishes only after successful consumption.
    /// Disposal without consumption discards the result; this is not a GPU wait.</summary>
    void Complete(GpuSurfaceWriteFrame target);
}
