using System.Runtime.ExceptionServices;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Runs notifications after tree state commits. Every action is attempted in order.</summary>
internal sealed class DrawingNotificationBatch
{
    private List<Exception>? _errors;

    internal void Run(Action action)
    {
        try { action(); }
        catch (Exception error) { (_errors ??= new()).Add(error); }
    }

    // Disposal of viewport-owned cells is a hot path on page exit. Invoke the
    // object directly instead of allocating an instance-method delegate per node.
    internal void Dispose(IDisposable? target)
    {
        if (target is null) return;
        try { target.Dispose(); }
        catch (Exception error) { (_errors ??= new()).Add(error); }
    }

    internal void Run<T>(T target, Action<T> action)
    {
        try { action(target); }
        catch (Exception error) { (_errors ??= new()).Add(error); }
    }

    internal void ThrowIfAny()
    {
        var errors = _errors;
        if (errors is null || errors.Count == 0) return;
        if (errors.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
        throw new AggregateException(errors);
    }
}
