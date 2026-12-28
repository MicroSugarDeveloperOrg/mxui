using System.Collections.Specialized;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Borrowed collection notification. The owner retains/disposes the lease;
/// the publisher only retains a weak owner and a static callback.</summary>
internal sealed class DrawingWeakCollectionSubscription<T> : IDisposable where T : class
{
    private INotifyCollectionChanged? _source;
    private readonly WeakReference<T> _target;
    private readonly Action<T, object?, NotifyCollectionChangedEventArgs> _changed;
    internal DrawingWeakCollectionSubscription(INotifyCollectionChanged source, T target,
        Action<T, object?, NotifyCollectionChangedEventArgs> changed)
    {
        _source = source; _target = new(target); _changed = changed;
        try { source.CollectionChanged += Changed; }
        catch { Dispose(); throw; }
    }
    private void Changed(object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (_source is null) return;
        if (_target.TryGetTarget(out var target)) _changed(target, sender, args);
        else Dispose();
    }
    public void Dispose()
    { var source = _source; _source = null; if (source is not null) source.CollectionChanged -= Changed; }
}
