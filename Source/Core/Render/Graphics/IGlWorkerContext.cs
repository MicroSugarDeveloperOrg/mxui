namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional host-owned shared GL context factory product. Capture on the
/// consumer thread; enter on a worker. The host coordinates current-context and
/// native display lifetime. Retire runs cleanup with the peer context current,
/// then destroys it, possibly deferred to the native owner. No pixels cross this API.</summary>
public interface IGlWorkerContext
{
    bool IsConsumerCurrent { get; }
    nint Resolve(string name);
    IDisposable EnterCurrent(CancellationToken cancellation);
    void Retire(Action cleanup);
}

/// <summary>Optional owner-coordinated drain of bounded CPU recording. A host
/// whose consumer context excludes its worker must temporarily hand off that
/// context while waiting. This never waits for GPU pixels or publishes a frame.</summary>
public interface IGpuBackgroundTriangleDrainFeature : IRenderSurfaceFeature
{
    void DrainBackgroundTriangles(Task completion);
}
