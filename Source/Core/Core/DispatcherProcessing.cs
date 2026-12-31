namespace MicroSugar.Mxui;

/// <summary>Marks the parts of the UI thread's work, such as drawing a frame, during which messages must not be processed.</summary>
internal static class DispatcherProcessing
{
    [ThreadStatic] private static int _disabled;

    // Controls cannot reference Render. The outermost native frame lends us
    // its scheduler on this thread only. Keep close requests in their original order.
    [ThreadStatic] internal static Func<Action, bool>? AfterDrawing;
    [ThreadStatic] private static Queue<Action>? _closes;

    internal static bool TryDeferClose(Action close)
    {
        if (AfterDrawing is not { } schedule) return false;
        if (_closes is null)
        {
            if (!schedule(CompleteCloses)) return false;
            _closes = new();
        }
        _closes.Enqueue(close);
        return true;
    }

    private static void CompleteCloses()
    {
        var pending = _closes!;
        _closes = null;
        // A Closed handler may enter a nested message loop. Queue the next
        // close before calling it so that loop can process the remaining work.
        // Dispatchers without nested frames can post inline (notably Wasm).
        if (pending.Count > 1 && MxuiApplication.SharedApplication?.Dispatcher is { } dispatcher &&
            dispatcher.SupportsNestedFrames())
        {
            void CompleteNext()
            {
                var close = pending.Dequeue();
                if (pending.Count > 0) dispatcher.Post(CompleteNext);
                close();
            }
            CompleteNext();
            return;
        }
        List<Exception>? errors = null;
        while (pending.Count > 0)
        {
            try { pending.Dequeue()(); }
            catch (Exception error) { (errors ??= new()).Add(error); }
        }
        if (errors is not null) throw new AggregateException(errors);
    }

    internal static bool IsDisabled => _disabled != 0;

    internal static Scope Disable() { _disabled++; return default; }

    internal readonly struct Scope : IDisposable { public void Dispose() => _disabled--; }
}
