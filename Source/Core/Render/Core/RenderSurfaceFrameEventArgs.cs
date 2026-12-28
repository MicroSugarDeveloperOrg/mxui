namespace MicroSugar.Mxui.Rendering;

/// <summary>Immutable native clock sample. Source identifies a monotonic time domain, not a
/// renderer. Timestamp is not translated into wall time. TargetTimestamp is a prediction only.</summary>
public sealed class RenderSurfaceFrameEventArgs : EventArgs
{
    public TimeSpan Timestamp { get; }
    public TimeSpan? TargetTimestamp { get; }
    public string Source { get; }
    internal bool UseCallbackTimeForAnimation { get; }
    public RenderSurfaceFrameEventArgs(TimeSpan timestamp, string source, TimeSpan? targetTimestamp = null)
        : this(timestamp, source, targetTimestamp, useCallbackTimeForAnimation: false) { }

    /// <summary>Keep display timestamps for presentation while timing animations from delivery
    /// when a queued native sample can reach the UI thread late.</summary>
    internal RenderSurfaceFrameEventArgs(TimeSpan timestamp, string source, TimeSpan? targetTimestamp, bool useCallbackTimeForAnimation)
    {
        if (timestamp < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timestamp));
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("A clock domain is required.", nameof(source));
        if (targetTimestamp < timestamp) throw new ArgumentOutOfRangeException(nameof(targetTimestamp));
        Timestamp = timestamp; Source = source; TargetTimestamp = targetTimestamp;
        UseCallbackTimeForAnimation = useCallbackTimeForAnimation;
    }
    public static RenderSurfaceFrameEventArgs MonotonicNow() => new(
        TimeSpan.FromSeconds((double)System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency), "monotonic");
}
