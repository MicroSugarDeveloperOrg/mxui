namespace MicroSugar.Mxui.Rendering.Metal;

// Publication observers run exactly once, including when another observer fails.
// Cancellation must release every pending cross-queue handoff before retirement.
internal sealed class MetalFrameObservers
{
    private readonly List<Action<bool>> _callbacks = new();
    private bool _resolved;
    internal void Add(Action<bool> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (_resolved) throw new InvalidOperationException("The native frame publication has already been resolved.");
        _callbacks.Add(callback);
    }
    internal void Resolve(bool submitted)
    {
        if (_resolved) return;
        _resolved = true;
        var callbacks = _callbacks.ToArray(); _callbacks.Clear(); Exception? failure = null;
        foreach (var callback in callbacks)
            try { callback(submitted); } catch (Exception error) { failure ??= error; }
        if (failure is not null) throw failure;
    }
}
