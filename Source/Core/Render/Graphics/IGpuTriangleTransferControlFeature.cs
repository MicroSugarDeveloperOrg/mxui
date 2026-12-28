namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional owner-thread control for copied triangles. Probing initializes
/// only the explicitly selected transport. Failure does not select software rendering.</summary>
public interface IGpuTriangleTransferControlFeature : IRenderSurfaceFeature
{
    event EventHandler? TriangleTransferStateChanged;
    GpuTriangleTransferStatus TriangleTransferStatus { get; }
    GpuTriangleTransferDiagnostics TriangleTransferDiagnostics { get; }
    bool IsTransferProfilingEnabled { get; set; }
    Task<GpuTriangleTransferStatus> ProbeTriangleTransferAsync();
    /// <summary>Explicitly retire a failed transport. Idle/healthy transports are
    /// unchanged. Outstanding snapshots may never publish into the new epoch.</summary>
    void RetryTriangleTransfer();
}

public enum GpuTriangleTransferState { Idle, Starting, Ready, Failed, Unavailable, Disposed }
public enum GpuTriangleTransferFailure { None, Unavailable, Startup, ContextLost, Worker, Timeout, Protocol, Import }

/// <summary>IsSupported is unknown until the worker context probe completes.
/// Ready proves API/context availability, not hardware acceleration.</summary>
public sealed class GpuTriangleTransferStatus(GpuTriangleTransferState state = GpuTriangleTransferState.Idle,
    bool? isSupported = null, GpuTriangleTransferFailure failure = GpuTriangleTransferFailure.None,
    string? reason = null, bool canRetry = false, long epoch = 0, int maximumPixelSize = 2048, int maximumPendingFrames = 2)
{
    public GpuTriangleTransferState State { get; } = state;
    public bool? IsSupported { get; } = isSupported;
    public GpuTriangleTransferFailure Failure { get; } = failure;
    public string? Reason { get; } = reason;
    public bool CanRetry { get; } = canRetry;
    public long Epoch { get; } = epoch;
    public int MaximumPixelSize { get; } = maximumPixelSize;
    public int MaximumPendingFrames { get; } = maximumPendingFrames;
}

public sealed class GpuTriangleTransferException(GpuTriangleTransferStatus status, Exception? inner = null)
    : InvalidOperationException(status.Reason ?? $"Triangle transfer {status.State}.", inner)
{
    public GpuTriangleTransferStatus Status { get; } = status;
}

/// <summary>Per-host cumulative counters across retry epochs. Durations are local
/// CPU/API intervals, enabled explicitly; they do not measure GPU completion.
/// ClientWait includes initialization, message copies, transport and event dispatch.</summary>
public sealed class GpuTriangleTransferDiagnostics(long workers = 0, long pending = 0, long bitmaps = 0,
    long bitmapBytes = 0, long transferredFrames = 0, long importedFrames = 0, long busyFrames = 0,
    long discardedFrames = 0, long restarts = 0, long failures = 0, long profiledRecordings = 0,
    long profiledImports = 0, double queueMilliseconds = 0, double renderMilliseconds = 0,
    double snapshotMilliseconds = 0, double recordRoundTripMilliseconds = 0,
    double clientWaitMilliseconds = 0, double importMilliseconds = 0)
{
    public long Workers { get; } = workers;
    public long Pending { get; } = pending;
    public long Bitmaps { get; } = bitmaps;
    public long BitmapBytes { get; } = bitmapBytes;
    public long TransferredFrames { get; } = transferredFrames;
    public long ImportedFrames { get; } = importedFrames;
    public long BusyFrames { get; } = busyFrames;
    public long DiscardedFrames { get; } = discardedFrames;
    public long Restarts { get; } = restarts;
    public long Failures { get; } = failures;
    public long ProfiledRecordings { get; } = profiledRecordings;
    public long ProfiledImports { get; } = profiledImports;
    public double QueueMilliseconds { get; } = queueMilliseconds;
    public double RenderMilliseconds { get; } = renderMilliseconds;
    public double SnapshotMilliseconds { get; } = snapshotMilliseconds;
    public double RecordRoundTripMilliseconds { get; } = recordRoundTripMilliseconds;
    public double ClientWaitMilliseconds { get; } = clientWaitMilliseconds;
    public double ImportMilliseconds { get; } = importMilliseconds;
}
