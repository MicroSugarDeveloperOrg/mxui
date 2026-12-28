namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>UI-thread metadata observation using the host's display source. It never
/// invalidates scene pixels or drives native animations; idle/paused layers do not loop.</summary>
public sealed class CompositionPresentationObserver : IDisposable
{
    private readonly IRenderSurfaceHost _host;
    private readonly Action<Action> _post;
    private readonly Func<bool> _active;
    private readonly HashSet<Action> _callbacks = new();
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private bool _disposed, _queued;
    private int _settleFrames;
    public Exception? LastError { get; private set; }
    public CompositionPresentationObserver(IRenderSurfaceHost host, Action<Action> post, Func<bool> active)
    { _host = host; _post = post; _active = active; }
    private void Check() { if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Presentation observation belongs to the host UI thread."); }
    public IDisposable Observe(Action callback)
    {
        Check(); if (_disposed) throw new ObjectDisposedException(nameof(CompositionPresentationObserver));
        if (callback is null) throw new ArgumentNullException(nameof(callback));
        if (_callbacks.Count == 0) _host.Frame += Frame;
        // Each subscription owns a distinct callback, including repeated delegates.
        Action owned = () => callback(); _callbacks.Add(owned); Invalidate();
        return new Subscription(this, owned);
    }
    public void Invalidate() { Check(); _settleFrames = 2; Queue(); }
    private void Queue()
    {
        Check(); if (_disposed || _queued || _callbacks.Count == 0) return;
        _queued = true;
        try { _post(() => { _queued = false; if (!_disposed && _callbacks.Count != 0 && _host.IsVisible && _host.Surface.IsAvailable) _host.RequestFrame(); }); }
        catch { _queued = false; throw; }
    }
    private void Frame(object? sender, EventArgs args)
    {
        if (_disposed || !_host.IsVisible || !_host.Surface.IsAvailable) return;
        foreach (var callback in _callbacks.ToArray()) if (_callbacks.Contains(callback))
            try { callback(); } catch (Exception error) { LastError = error; }
        if (!_disposed && (_active() || _settleFrames-- > 0)) Queue();
    }
    private void Remove(Action callback)
    { Check(); _callbacks.Remove(callback); if (_callbacks.Count == 0) _host.Frame -= Frame; }
    public void Dispose()
    { Check(); if (_disposed) return; _disposed = true; _callbacks.Clear(); _host.Frame -= Frame; }
    private sealed class Subscription(CompositionPresentationObserver owner, Action callback) : IDisposable
    { private bool _disposed; public void Dispose() { if (_disposed) return; _disposed = true; owner.Remove(callback); } }
}
