namespace MicroSugar.Mxui.GTK4.Rendering;

// Native notify/final-release can arrive after unmount, including on a managed
// finalizer thread. Never read GTK widgets or run host state logic there.
internal sealed class Gtk4UiCallbackGate(int threadId, Action<Action> post) : IDisposable
{
    private readonly object _sync = new();
    private readonly Queue<Action> _work = new();
    private bool _closed, _pending;
    internal void Run(Action action)
    {
        if (Environment.CurrentManagedThreadId == threadId)
        {
            lock (_sync) { if (_closed) return; }
            action(); return;
        }
        lock (_sync)
        {
            if (_closed) return;
            // Duplicate notify callbacks only need one fresh state read.
            if (!_work.Contains(action)) _work.Enqueue(action);
            if (_pending) return;
            _pending = true;
        }
        try { post(Drain); }
        catch { lock (_sync) { _pending = false; _work.Clear(); } throw; }
    }
    private void Drain()
    {
        if (Environment.CurrentManagedThreadId != threadId)
            throw new InvalidOperationException("GTK4 callback scheduler did not dispatch to its UI thread.");
        while (true)
        {
            Action action;
            lock (_sync)
            {
                if (_closed || _work.Count == 0) { _pending = false; return; }
                action = _work.Dequeue();
            }
            try { action(); }
            catch { lock (_sync) { _pending = false; _work.Clear(); } throw; }
        }
    }
    public void Dispose()
    {
        lock (_sync) { _closed = true; _work.Clear(); _pending = false; }
        // The already posted delegate retains only this retired gate, no widget
        // or host: pending work was cleared. It becomes a no-op when pumped.
    }
}
