namespace MicroSugar.Mxui;

public enum WindowFullScreenPhase { Windowed, Entering, FullScreen, Exiting, Failed }

/// <summary>Native acknowledgement, separate from the requested IsFullScreen value.</summary>
public sealed class WindowFullScreenStatus
{
    public bool Requested { get; }
    public bool Actual { get; }
    public WindowFullScreenPhase Phase { get; }
    public string? ErrorCode { get; }
    public string? ErrorMessage { get; }
    public WindowFullScreenStatus(bool requested, bool actual, WindowFullScreenPhase phase, string? errorCode = null, string? errorMessage = null)
    { Requested = requested; Actual = actual; Phase = phase; ErrorCode = errorCode; ErrorMessage = errorMessage; }
}

/// <summary>UI-thread native full-screen handshake. Latest requests are coalesced;
/// an unacknowledged operation expires without retries or rendering-mode changes.</summary>
public sealed class WindowFullScreenTransition : IDisposable
{
    private readonly IWindow _window;
    private readonly IMxuiDispatcher _dispatcher;
    private readonly Func<bool> _actual;
    private readonly Action<bool> _apply;
    private readonly TimeSpan _timeout;
    private readonly bool _observeAfterApply;
    private CancellationTokenSource? _deadline;
    private bool? _pending;
    private bool _notifying, _disposed, _lastActual;
    private long _generation;
    public WindowFullScreenTransition(IWindow window, IMxuiDispatcher dispatcher, Func<bool> actual, Action<bool> apply, TimeSpan? timeout = null, bool observeAfterApply = true)
    {
        _window = window ?? throw new ArgumentNullException(nameof(window));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _actual = actual ?? throw new ArgumentNullException(nameof(actual)); _apply = apply ?? throw new ArgumentNullException(nameof(apply));
        _timeout = timeout ?? TimeSpan.FromSeconds(10);
        _observeAfterApply = observeAfterApply;
        if (_timeout <= TimeSpan.Zero || _timeout.TotalMilliseconds > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(timeout));
        _window.Closed += WindowClosed;
    }
    public void Request()
    {
        if (_disposed || _notifying) return;
        if (_pending is bool pending)
        {
            _window.OnFullScreenStatusChanged(new(_window.IsFullScreen, _lastActual, pending ? WindowFullScreenPhase.Entering : WindowFullScreenPhase.Exiting));
            return;
        }
        try { _lastActual = _actual(); }
        catch (Exception error) { Fail("MXUIWIN012", error.Message); return; }
        var target = _window.IsFullScreen;
        if (target == _lastActual) { PublishStable(); return; }
        Start(target, true);
    }
    /// <summary>Native animation began independently of an application request.</summary>
    public void NativeTransition(bool target)
    {
        if (_disposed || _pending is not null) return;
        SyncRequest(target); Start(target, false);
    }
    private void Start(bool target, bool apply)
    {
        _pending = target;
        var generation = ++_generation;
        var cancel = _deadline = new CancellationTokenSource();
        var token = cancel.Token;
        _window.OnFullScreenStatusChanged(new(target, _lastActual, target ? WindowFullScreenPhase.Entering : WindowFullScreenPhase.Exiting));
        if (_disposed || generation != _generation || _pending != target) return;
        _ = Expire(new WeakReference<WindowFullScreenTransition>(this), _dispatcher, generation, _timeout, token);
        if (!apply) return;
        try { _apply(target); }
        catch (Exception error) { Fail("MXUIWIN012", error.Message); return; }
        if (!_disposed && _observeAfterApply) ObserveCurrent();
    }
    public void Observe(bool actual)
    {
        if (_disposed) return;
        _lastActual = actual;
        if (_pending is bool target)
        {
            if (actual != target) return;
            _pending = null; StopDeadline(); PublishStable();
            if (_window.IsFullScreen != actual) Request();
        }
        else
        {
            // Unrelated configure notifications must not erase a failure before
            // an application can inspect it. A new request or actual state change settles it.
            if (_window.FullScreenStatus.Phase == WindowFullScreenPhase.Failed && _window.FullScreenStatus.Actual == actual && _window.IsFullScreen == actual) return;
            SyncRequest(actual); PublishStable();
        }
    }
    private void ObserveCurrent()
    {
        bool actual;
        try { actual = _actual(); }
        catch (Exception error) { Fail("MXUIWIN012", error.Message); return; }
        Observe(actual);
    }
    public void Fail(string code, string message)
    {
        if (_disposed) return;
        var requested = _window.IsFullScreen;
        _pending = null; StopDeadline();
        try { _lastActual = _actual(); } catch (Exception) { /* Preserve the last acknowledged state if the native host is gone. */ }
        SyncRequest(_lastActual);
        _window.OnFullScreenStatusChanged(new(requested, _lastActual, WindowFullScreenPhase.Failed, code, message));
    }
    private void SyncRequest(bool actual)
    {
        _notifying = true;
        try { _window.IsFullScreen = actual; } finally { _notifying = false; }
    }
    private void PublishStable() => _window.OnFullScreenStatusChanged(new(_window.IsFullScreen, _lastActual,
        _lastActual ? WindowFullScreenPhase.FullScreen : WindowFullScreenPhase.Windowed));
    private void CheckDeadline(long generation)
    {
        if (_disposed || generation != _generation || _pending is null) return;
        ObserveCurrent();
        if (!_disposed && generation == _generation && _pending is not null)
            Fail("MXUIWIN012", "The native window did not acknowledge the full-screen request before the deadline. The request was reset to the actual state.");
    }
    private static async Task Expire(WeakReference<WindowFullScreenTransition> weak, IMxuiDispatcher dispatcher, long generation, TimeSpan delay, CancellationToken token)
    {
        try
        {
            await Task.Delay(delay, token).ConfigureAwait(false);
            if (!token.IsCancellationRequested) dispatcher.Invoke(() => { if (weak.TryGetTarget(out var owner)) owner.CheckDeadline(generation); });
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { } // Dispatcher/window teardown.
    }
    private void StopDeadline()
    {
        var old = _deadline; _deadline = null;
        if (old is not null) { old.Cancel(); old.Dispose(); }
    }
    private void WindowClosed(object? sender, EventArgs args) => Dispose();
    public void Dispose() { if (_disposed) return; _disposed = true; _window.Closed -= WindowClosed; _pending = null; StopDeadline(); }
}
