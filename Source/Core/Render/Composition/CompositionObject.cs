namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>UI-thread-owned retained object. Not a view, handler, bindable or layout object.</summary>
public abstract class CompositionObject : IDisposable
{
    public MxuiCompositor Compositor { get; }
    public long Id { get; }
    public bool IsDisposed { get; private set; }
    protected CompositionObject(MxuiCompositor compositor)
    {
        Compositor = compositor ?? throw new ArgumentNullException(nameof(compositor));
        Id = compositor.Register(this);
    }
    protected internal void CheckAccess()
    {
        Compositor.CheckAccess();
        if (IsDisposed) throw new ObjectDisposedException(GetType().Name);
    }
    protected void Changed() { CheckAccess(); Compositor.Invalidate(); }
    public void Dispose()
    {
        if (IsDisposed) return;
        Compositor.CheckThread();
        IsDisposed = true;
        try { DisposeCore(); }
        finally { Compositor.Unregister(this); }
    }
    protected virtual void DisposeCore() { }
}
