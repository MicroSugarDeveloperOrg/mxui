namespace MicroSugar.Mxui.DrawControls;

/// <summary>A theme can retain a closing popup until its motion finishes. Acquire during
/// Closing and dispose on the UI thread. No deferral means immediate removal.</summary>
public sealed class DrawingPopupClosingEventArgs : EventArgs
{
    private Action? _complete;
    private int _leases;
    private bool _accepting = true;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    internal DrawingPopupClosingEventArgs(Action complete) => _complete = complete;
    internal bool IsAccepting => _accepting && _complete is not null;
    public IDisposable GetDeferral()
    {
        CheckThread();
        if (!_accepting || _complete is null) throw new InvalidOperationException("Closing deferrals must be acquired during the Closing callback.");
        _leases++;
        return new Deferral(this);
    }
    internal void Seal() { _accepting = false; Finish(); }
    internal void Cancel() { _accepting = false; _complete = null; }
    private void Finish()
    {
        if (_accepting || _leases != 0) return;
        var complete = _complete; _complete = null; complete?.Invoke();
    }
    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != _thread) throw new InvalidOperationException("Popup closing belongs to its UI thread.");
    }
    private sealed class Deferral(DrawingPopupClosingEventArgs owner) : IDisposable
    {
        private DrawingPopupClosingEventArgs? _owner = owner;
        public void Dispose()
        {
            var current = _owner;
            if (current is null) return;
            current.CheckThread(); _owner = null; current._leases--; current.Finish();
        }
    }
}
