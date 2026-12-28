namespace MicroSugar.Mxui;

/// <summary>Platform focus callbacks and requests, attached automatically by the native handler provider.</summary>
public interface IViewFocusAdapter
{
    IDisposable? Bind(IView view, IPlatformView platformView);
    bool RequestFocus(IPlatformView platformView);
}

/// <summary>Weak virtual-view endpoint for a native focus subscription. The handler owns its lifetime.</summary>
public abstract class ViewFocusBinding(IView view) : IDisposable
{
    private readonly WeakReference<IView> _view = new(view);
    private bool _disposed;
    protected void Gained() { if (!_disposed && _view.TryGetTarget(out var view)) view.OnGotFocus(EventArgs.Empty); }
    protected void Lost() { if (!_disposed && _view.TryGetTarget(out var view)) view.OnLostFocus(EventArgs.Empty); }
    public void Dispose() { if (_disposed) return; _disposed = true; Unsubscribe(); }
    protected abstract void Unsubscribe();
}
