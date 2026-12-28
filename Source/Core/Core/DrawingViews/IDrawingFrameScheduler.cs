namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional UI-thread service for coalescing work before a scene's next layout and paint.</summary>
public interface IDrawingFrameScheduler
{
    /// <summary>Schedules one callback, never intentionally runs it inline. Returns null when no renderer
    /// can supply a frame; callers then use their synchronous path. Dispose cancels pending work.
    /// Cancellation (including renderer detach) invokes cancelled once; completed work does not.
    /// Callers own the lease and cancel it when their visual/template lifetime ends.</summary>
    IDisposable? ScheduleBeforeRender(Action callback, Action? cancelled = null);
}

/// <summary>Optional damage-scoped scheduling. The callback should keep visual changes
/// inside the supplied subtree; changes escaping the acquired repaint region require repair.</summary>
public interface IDrawingScopedFrameScheduler : IDrawingFrameScheduler
{
    IDisposable? ScheduleBeforeRender(IDrawingElement source, Action callback, Action? cancelled = null);
}

public static class DrawingFrameScheduler
{
    /// <summary>Use subtree damage when supported; foreign hosts retain their existing scheduling semantics.</summary>
    public static IDisposable? ScheduleBeforeRender(this IDrawingFrameScheduler scheduler, IDrawingElement source,
        Action callback, Action? cancelled = null)
        => scheduler is IDrawingScopedFrameScheduler scoped
            ? scoped.ScheduleBeforeRender(source, callback, cancelled)
            : scheduler.ScheduleBeforeRender(callback, cancelled);
}
