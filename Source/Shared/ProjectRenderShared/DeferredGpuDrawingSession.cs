namespace MicroSugar.Mxui.Rendering;

// Session completion is separate from native publication (EGL swap, queue
// submit, etc.). A later callback failure must cancel even a disposed session.
internal sealed class DeferredGpuDrawingSession(IAbortableDrawingSession inner) : IAbortableDrawingSession
{
    private bool _disposed;
    internal bool Completed { get; private set; }
    public IDrawingContext Context => inner.Context;
    public void Abort()
    {
        Completed = false;
        if (_disposed) return;
        try { inner.Abort(); } finally { _disposed = true; }
    }
    public void Dispose()
    {
        if (_disposed) return;
        try { inner.Dispose(); Completed = true; } finally { _disposed = true; }
    }
}
