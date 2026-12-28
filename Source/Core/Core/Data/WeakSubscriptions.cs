using System.ComponentModel;

namespace MicroSugar.Mxui.Data;

/// <summary>Observes <see cref="INotifyPropertyChanged"/> without letting the publisher keep the listener alive.
/// The listener keeps and disposes the subscription; when the listener has been collected, the next event unsubscribes.</summary>
/// <remarks>The callback receives the listener as its first argument and must not capture it: use a static lambda.
/// Create, raise and dispose on one thread.</remarks>
public sealed class WeakPropertySubscription<T> : IDisposable where T : class
{
    private INotifyPropertyChanged? _source;
    private readonly WeakReference<T> _target;
    private readonly Action<T, object?, PropertyChangedEventArgs> _changed;
    /// <summary>Subscribes <paramref name="target"/> to <paramref name="source"/>.</summary>
    public WeakPropertySubscription(INotifyPropertyChanged source, T target,
        Action<T, object?, PropertyChangedEventArgs> changed)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _target = new(target ?? throw new ArgumentNullException(nameof(target)));
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
        try { source.PropertyChanged += Changed; } catch { Dispose(); throw; }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (_source is null) return;
        if (_target.TryGetTarget(out var target)) _changed(target, sender, args);
        else Dispose();
    }
    /// <summary>Unsubscribes. Safe to call more than once.</summary>
    public void Dispose()
    { var source = _source; _source = null; if (source is not null) source.PropertyChanged -= Changed; }
}

/// <summary>Observes an <see cref="EventHandler"/> event of a longer-lived publisher without letting it keep the listener alive.
/// The listener keeps and disposes the subscription; when the listener has been collected, the next event unsubscribes.</summary>
/// <remarks>The callback receives the listener as its first argument and must not capture it: use a static lambda.
/// Create, raise and dispose on one thread.</remarks>
/// <example><code>
/// _subscription = new WeakEventSubscription&lt;Session, MyView&gt;(session, this,
///     static (source, handler) => source.Changed += handler,
///     static (source, handler) => source.Changed -= handler,
///     static (view, sender, args) => view.Refresh());
/// </code></example>
public sealed class WeakEventSubscription<TSource, TTarget> : IDisposable
    where TSource : class where TTarget : class
{
    private TSource? _source;
    private readonly WeakReference<TTarget> _target;
    private readonly Action<TTarget, object?, EventArgs> _changed;
    private readonly Action<TSource, EventHandler> _remove;
    /// <summary>Subscribes <paramref name="target"/> through <paramref name="add"/>; <paramref name="remove"/> undoes it.</summary>
    public WeakEventSubscription(TSource source, TTarget target,
        Action<TSource, EventHandler> add, Action<TSource, EventHandler> remove,
        Action<TTarget, object?, EventArgs> changed)
    {
        if (add is null) throw new ArgumentNullException(nameof(add));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _target = new(target ?? throw new ArgumentNullException(nameof(target)));
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
        _remove = remove ?? throw new ArgumentNullException(nameof(remove));
        try { add(source, Changed); } catch { Dispose(); throw; }
    }
    private void Changed(object? sender, EventArgs args)
    {
        if (_source is null) return;
        if (_target.TryGetTarget(out var target)) _changed(target, sender, args);
        else Dispose();
    }
    /// <summary>Unsubscribes. Safe to call more than once.</summary>
    public void Dispose()
    { var source = _source; _source = null; if (source is not null) _remove(source, Changed); }
}

/// <summary>The <see cref="EventHandler{TEventArgs}"/> form of <see cref="WeakEventSubscription{TSource, TTarget}"/>.</summary>
public sealed class WeakEventSubscription<TSource, TTarget, TArgs> : IDisposable
    where TSource : class where TTarget : class
{
    private TSource? _source;
    private readonly WeakReference<TTarget> _target;
    private readonly Action<TTarget, object?, TArgs> _changed;
    private readonly Action<TSource, EventHandler<TArgs>> _remove;
    /// <summary>Subscribes <paramref name="target"/> through <paramref name="add"/>; <paramref name="remove"/> undoes it.</summary>
    public WeakEventSubscription(TSource source, TTarget target,
        Action<TSource, EventHandler<TArgs>> add, Action<TSource, EventHandler<TArgs>> remove,
        Action<TTarget, object?, TArgs> changed)
    {
        if (add is null) throw new ArgumentNullException(nameof(add));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _target = new(target ?? throw new ArgumentNullException(nameof(target)));
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
        _remove = remove ?? throw new ArgumentNullException(nameof(remove));
        try { add(source, Changed); } catch { Dispose(); throw; }
    }
    private void Changed(object? sender, TArgs args)
    {
        if (_source is null) return;
        if (_target.TryGetTarget(out var target)) _changed(target, sender, args);
        else Dispose();
    }
    /// <summary>Unsubscribes. Safe to call more than once.</summary>
    public void Dispose()
    { var source = _source; _source = null; if (source is not null) _remove(source, Changed); }
}
