namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional UI-thread frame clock for ongoing work owned by an element.
/// Independent of the scene implementation and of any particular control.</summary>
public interface IDrawingFrameClock
{
    /// <summary>Subscribe before layout/paint. The callback is never run inline and receives
    /// a nonnegative frame delta; return false to complete. New subscriptions wait for the
    /// next frame. The owner must belong to this root's visual tree; null means refused.
    /// Subscriptions can be created before renderer attachment, without a private timer.
    /// Hidden owners/ancestors pause by default, without requesting idle frames; showing
    /// them resumes on the next invalidation. Detach/unload, owner removal/disposal, explicit
    /// Dispose or callback failure cancels and invokes cancelled once (not on completion).
    /// Implementations release callbacks before cancellation notification. Callers also
    /// dispose leases when their behavior or template ends. No renderer is required by
    /// the contract; hosts without this capability gracefully omit continuous motion.</summary>
    IDisposable? SubscribeFrames(IDrawingElement owner, Func<TimeSpan, bool> advance,
        Action? cancelled = null, DrawingFrameOptions options = DrawingFrameOptions.None);
}

/// <summary>Generic cancellation policies; interaction state remains owned by the caller.</summary>
[Flags]
public enum DrawingFrameOptions
{
    None = 0,
    CancelOnFocusLost = 1,
    CancelWhenHidden = 2
}
