namespace MicroSugar.Mxui.Rendering;

/// <summary>One frame's drawing scope. Dispose ends drawing and restores borrowed native state,
/// but must not dispose the host target. Dispose is idempotent on the UI thread.
/// No drawing context may be used after disposal. Disposal is not a rollback on drawing failure.</summary>
public interface IDrawingSession : IDisposable
{
    IDrawingContext Context { get; }
}

/// <summary>Optional native buffer repair region, known only after BeginDraw locks the target.
/// Logical coordinates; null requires a complete redraw. The region must cover the requested
/// damage, and the backend preserves pixels outside it. Valid only for this session.</summary>
public interface IDrawingSessionDamage
{
    Rect? RepaintBounds { get; }
}
