using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>UI-thread model observation without a publisher-to-control ownership edge.
/// Callers retain and dispose the lease; callbacks must be static and must not capture the target.</summary>
internal sealed class DrawingWeakPropertySubscription<T> : IDisposable where T : class
{
    private INotifyPropertyChanged? _source;
    private readonly WeakReference<T> _target;
    private readonly Action<T, object?, PropertyChangedEventArgs, int> _changed;
    private readonly int _index;
    internal DrawingWeakPropertySubscription(INotifyPropertyChanged source, T target,
        Action<T, object?, PropertyChangedEventArgs, int> changed, int index = 0)
    {
        _source = source; _target = new(target); _changed = changed; _index = index;
        try { source.PropertyChanged += Changed; }
        catch { Dispose(); throw; }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (_source is null) return;
        if (_target.TryGetTarget(out var target)) _changed(target, sender, args, _index);
        else Dispose();
    }
    public void Dispose()
    { var source = _source; _source = null; if (source is not null) source.PropertyChanged -= Changed; }
}
