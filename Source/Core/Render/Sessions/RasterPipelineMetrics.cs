using System.Diagnostics;
using System.Threading;

namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Cumulative timings for a raster renderer. All durations use <see cref="Stopwatch.Frequency"/>
/// ticks. Readback can include deferred native filter execution and synchronization.
/// </summary>
public readonly struct RasterPipelineMetricsSnapshot
{
    public long RenderRequests { get; }
    public long CompletedRenders { get; }
    public long EffectLayers { get; }
    public long Snapshots { get; }
    public long Submissions { get; }
    public long RenderTicks { get; }
    public long EffectSetupTicks { get; }
    public long SnapshotTicks { get; }
    public long ReadbackTicks { get; }
    public long PixelConversionTicks { get; }
    public long SubmissionTicks { get; }

    internal RasterPipelineMetricsSnapshot(long renderRequests, long completedRenders,
        long effectLayers, long snapshots, long submissions, long renderTicks,
        long effectSetupTicks, long snapshotTicks, long readbackTicks,
        long pixelConversionTicks, long submissionTicks)
    {
        RenderRequests = renderRequests;
        CompletedRenders = completedRenders;
        EffectLayers = effectLayers;
        Snapshots = snapshots;
        Submissions = submissions;
        RenderTicks = renderTicks;
        EffectSetupTicks = effectSetupTicks;
        SnapshotTicks = snapshotTicks;
        ReadbackTicks = readbackTicks;
        PixelConversionTicks = pixelConversionTicks;
        SubmissionTicks = submissionTicks;
    }

    public static long TicksPerSecond => Stopwatch.Frequency;
}

/// <summary>Thread-safe diagnostic counters; not used to change rendering behavior.</summary>
public sealed class RasterPipelineMetrics
{
    private long _renderRequests, _completedRenders, _effectLayers, _snapshots, _submissions;
    private long _renderTicks, _effectSetupTicks, _snapshotTicks, _readbackTicks;
    private long _pixelConversionTicks, _submissionTicks;

    public RasterPipelineMetricsSnapshot Read() => new(
        Interlocked.Read(ref _renderRequests), Interlocked.Read(ref _completedRenders),
        Interlocked.Read(ref _effectLayers), Interlocked.Read(ref _snapshots),
        Interlocked.Read(ref _submissions), Interlocked.Read(ref _renderTicks),
        Interlocked.Read(ref _effectSetupTicks), Interlocked.Read(ref _snapshotTicks),
        Interlocked.Read(ref _readbackTicks), Interlocked.Read(ref _pixelConversionTicks),
        Interlocked.Read(ref _submissionTicks));

    public void RecordRender(long elapsedTicks, bool completed)
    {
        Interlocked.Increment(ref _renderRequests);
        if (completed) Interlocked.Increment(ref _completedRenders);
        Interlocked.Add(ref _renderTicks, elapsedTicks);
    }

    public void RecordEffectLayer(long setupTicks)
    {
        Interlocked.Increment(ref _effectLayers);
        Interlocked.Add(ref _effectSetupTicks, setupTicks);
    }

    public void RecordEffectSetup(long setupTicks)
        => Interlocked.Add(ref _effectSetupTicks, setupTicks);

    public void RecordSnapshot(long elapsedTicks, long readbackTicks, long pixelConversionTicks)
    {
        Interlocked.Increment(ref _snapshots);
        Interlocked.Add(ref _snapshotTicks, elapsedTicks);
        Interlocked.Add(ref _readbackTicks, readbackTicks);
        Interlocked.Add(ref _pixelConversionTicks, pixelConversionTicks);
    }

    public void RecordSubmission(long elapsedTicks)
    {
        Interlocked.Increment(ref _submissions);
        Interlocked.Add(ref _submissionTicks, elapsedTicks);
    }
}
