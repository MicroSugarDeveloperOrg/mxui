namespace MicroSugar.Mxui;

public class PlatformView(object platformView, nint handle, Action dispose) : IPlatformView
{
    bool _disposed = false;

    // Bridges whose native toolkit recreates a view handle can expose its current
    // handle without replacing the managed view or its handler.
    public virtual nint Handle => handle;

    public bool IsDisposed => _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        dispose?.Invoke();
    }

    public object? View => platformView;
}
