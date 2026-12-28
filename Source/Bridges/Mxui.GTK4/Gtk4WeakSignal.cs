namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// Signal handlers that do not keep their target alive. GTK holds a connected handler as long as the widget lives, and a
/// view's handler holds its widget. A handler that captured the view's handler would therefore keep a view that nobody uses,
/// and its widget, until the process ends. Pass static functions.
/// </summary>
internal static class Gtk4WeakSignal
{
    internal static GObject.SignalHandler<TSender> For<TTarget, TSender>(TTarget target, Action<TTarget, TSender, EventArgs> handle)
        where TTarget : class where TSender : GObject.NativeObject
    {
        var weak = new WeakReference<TTarget>(target);
        return (sender, args) => { if (weak.TryGetTarget(out var alive)) handle(alive, sender, args); };
    }

    internal static GObject.SignalHandler<TSender, TArgs> WithArgs<TTarget, TSender, TArgs>(TTarget target, Action<TTarget, TSender, TArgs> handle)
        where TTarget : class where TSender : GObject.NativeObject where TArgs : GObject.SignalArgs
    {
        var weak = new WeakReference<TTarget>(target);
        return (sender, args) => { if (weak.TryGetTarget(out var alive)) handle(alive, sender, args); };
    }

    internal static GObject.ReturningSignalHandler<TSender, TArgs, bool> WithResult<TTarget, TSender, TArgs>(TTarget target, Func<TTarget, TSender, TArgs, bool> handle)
        where TTarget : class where TSender : GObject.NativeObject where TArgs : GObject.SignalArgs
    {
        var weak = new WeakReference<TTarget>(target);
        return (sender, args) => weak.TryGetTarget(out var alive) && handle(alive, sender, args);
    }
}

/// <summary>For an object with many handlers: it keeps its own handlers here and connects what <see cref="Weak{TSender}"/>
/// returns, so GTK does not keep the object alive. Disconnect with the returned handler.</summary>
internal sealed class Gtk4OwnedSignals
{
    private readonly List<Delegate> _handlers = new();

    private WeakReference<T> Own<T>(T handler) where T : Delegate { _handlers.Add(handler); return new(handler); }

    internal GObject.SignalHandler<TSender> Weak<TSender>(GObject.SignalHandler<TSender> handler) where TSender : GObject.NativeObject
    {
        var weak = Own(handler);
        return (sender, args) => { if (weak.TryGetTarget(out var alive)) alive(sender, args); };
    }

    internal GObject.SignalHandler<TSender, TArgs> Weak<TSender, TArgs>(GObject.SignalHandler<TSender, TArgs> handler)
        where TSender : GObject.NativeObject where TArgs : GObject.SignalArgs
    {
        var weak = Own(handler);
        return (sender, args) => { if (weak.TryGetTarget(out var alive)) alive(sender, args); };
    }

    /// <summary>Answers with the default value (false, null) once the owner is gone.</summary>
    internal GObject.ReturningSignalHandler<TSender, TArgs, TResult> Weak<TSender, TArgs, TResult>(GObject.ReturningSignalHandler<TSender, TArgs, TResult> handler)
        where TSender : GObject.NativeObject where TArgs : GObject.SignalArgs
    {
        var weak = Own(handler);
        return (sender, args) => weak.TryGetTarget(out var alive) ? alive(sender, args) : default!;
    }
}
