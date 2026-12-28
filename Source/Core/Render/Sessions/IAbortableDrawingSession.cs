namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Optional drawing-session capability for discarding a frame after drawing fails.
/// Unlike <see cref="IDisposable.Dispose"/>, Abort must never submit pixels to the host.
/// It releases all frame-owned resources and is idempotent on the session's drawing thread.
/// </summary>
public interface IAbortableDrawingSession : IDrawingSession
{
    void Abort();
}
