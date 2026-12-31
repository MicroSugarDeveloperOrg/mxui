using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Input;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Rendering.Hosting;

public enum RenderRecoveryFaultPoint { Frame, ResourceReset, PresentationReset }

/// <summary>One UI-thread recovery attempt for all mounted drawing surfaces of a window.
/// Only a lost graphics device is retried automatically, a bounded number of times. Scene content faults can clear on new damage. Other failures wait for
/// <see cref="Retry"/>. No scene replacement, device borrowing or rendering-mode fallback.</summary>
public sealed class WindowRenderRecovery
{
    private readonly IWindow _window;
    private readonly RenderApplication _application;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly HashSet<DrawingContentView> _views = new();
    private readonly Command _retry;
    private bool _closed, _preparing, _deviceRetryPending, _contentFault;
    private const int MaximumDeviceRetries = 3;
    private static readonly TimeSpan DeviceRetryDelay = TimeSpan.FromMilliseconds(250), StableTime = TimeSpan.FromSeconds(30);
    private int _deviceRetries;
    private long _lastDeviceLoss;
    private RenderRecoveryFaultPoint? _injected;
    private CancellationTokenSource? _deadline;
    public RenderRecoveryStatus Status { get; private set; } = new(RenderRecoveryPhase.Ready);
    public event EventHandler? Changed;
    public ICommand RetryCommand => _retry;
    public bool CanRetry => !_closed && !_preparing && _views.Count > 0 && Status.Phase == RenderRecoveryPhase.Faulted;
    public bool CanInjectFault => !_closed && _application.EnableRecoveryFaultInjection && _views.Count > 0 &&
        Status.Phase is RenderRecoveryPhase.Ready or RenderRecoveryPhase.Faulted;
    internal WindowRenderRecovery(IWindow window, RenderApplication application)
    {
        _window = window; _application = application; _retry = new(() => Retry(), () => CanRetry);
        window.Closed += Closed; window.Shown += Shown;
        if (window is INotifyPropertyChanged notify) notify.PropertyChanged += WindowChanged;
    }
    private void Check() { if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Recover the window on its UI thread."); }
    internal void Add(DrawingContentView view)
    { Check(); if (_closed || !_views.Add(view)) return; view.RecoveryChanged += SurfaceChanged; if (view.RecoveryController is { } controller) Manage(controller); Refresh(); }
    internal void Remove(DrawingContentView view)
    { Check(); if (!_views.Remove(view)) return; view.RecoveryChanged -= SurfaceChanged; if (view.RecoveryController is { } controller) { controller.IsWindowRecoveryManaged = false; controller.RecoverDeviceLoss = null; } Refresh(); }
    private void Manage(RenderSurfaceController controller)
    { controller.IsWindowRecoveryManaged = true; controller.RecoverDeviceLoss = RecoverDeviceLoss; }
    private bool RecoverDeviceLoss(Exception error)
    {
        if (_closed) return false;
        if (_deviceRetryPending) return true; // Several surfaces usually report the same loss.
        var now = Stopwatch.GetTimestamp();
        if (_lastDeviceLoss != 0 && (now - _lastDeviceLoss) / (double)Stopwatch.Frequency >= StableTime.TotalSeconds) _deviceRetries = 0;
        _lastDeviceLoss = now;
        if (_deviceRetries >= MaximumDeviceRetries) return false;
        var delay = _deviceRetries++ == 0 ? TimeSpan.Zero : DeviceRetryDelay;
        try
        {
            // Bind the dispatcher on this UI thread; the failing draw callback must finish first.
            var dispatcher = _application.Dispatcher;
            if (dispatcher.IsInvokeRequired) return false;
            _deviceRetryPending = true;
            _ = RetryLater(new WeakReference<WindowRenderRecovery>(this), dispatcher, delay);
            return true;
        }
        catch (Exception) { _deviceRetryPending = false; return false; }
    }
    private static async Task RetryLater(WeakReference<WindowRenderRecovery> weak, IMxuiDispatcher dispatcher, TimeSpan delay)
    {
        try
        {
            await Task.Run(() => Task.Delay(delay)).ConfigureAwait(false);
            dispatcher.Invoke(() => { if (weak.TryGetTarget(out var recovery)) { recovery._deviceRetryPending = false; recovery.Retry(); } });
        }
        catch (ObjectDisposedException) { }
    }
    private void Set(RenderRecoveryPhase phase, RenderRecoveryStage stage = RenderRecoveryStage.None, Exception? error = null, int? attempt = null, bool contentFault = false)
    {
        if (_closed && phase != RenderRecoveryPhase.Closed) return;
        if (phase != RenderRecoveryPhase.WaitingForFrame) StopDeadline();
        _contentFault = contentFault;
        Status = new(phase, stage, _views.Select(v => v.RecoveryController?.RecoveryStatus.Generation ?? 0).DefaultIfEmpty().Max(), attempt ?? Status.Attempt, error);
        _retry.RaiseCanExecuteChanged(); Changed?.Invoke(this, EventArgs.Empty);
    }
    private void SurfaceChanged(object? sender, EventArgs args)
    { if (sender is DrawingContentView { RecoveryController: { } controller }) Manage(controller); if (!_preparing) Refresh(); }
    private void Refresh()
    {
        if (_closed || _preparing) return;
        var failure = _views.Select(v => v.RecoveryController)
            .FirstOrDefault(c => c?.RecoveryStatus.Phase == RenderRecoveryPhase.Faulted);
        if (failure is not null)
        {
            // A simultaneous device or window recovery failure still requires explicit recovery.
            var contentOnly = (Status.Phase == RenderRecoveryPhase.Ready || _contentFault) &&
                _views.All(v => v.RecoveryController is not { RecoveryStatus.Phase: RenderRecoveryPhase.Faulted, ContentFault: false });
            Set(RenderRecoveryPhase.Faulted, failure.RecoveryStatus.Stage, failure.RecoveryStatus.Error, contentFault: contentOnly);
            return;
        }
        if (Status.Phase is RenderRecoveryPhase.WaitingForFrame or RenderRecoveryPhase.Recovering ||
            (_contentFault && !_deviceRetryPending))
        {
            var controllers = _views.Select(v => v.RecoveryController).Where(c => c is not null).Cast<RenderSurfaceController>().ToArray();
            if (controllers.Length == 0 || controllers.Any(c => c.IsRecoveryVisible) &&
                controllers.All(c => !c.IsRecoveryVisible || c.RecoveryStatus.Phase == RenderRecoveryPhase.Ready)) Set(RenderRecoveryPhase.Ready);
        }
        else { _retry.RaiseCanExecuteChanged(); Changed?.Invoke(this, EventArgs.Empty); }
    }
    public bool Retry()
    {
        Check(); if (!CanRetry) return false;
        var controllers = _views.Select(v => v.RecoveryController).Where(c => c is not null).Cast<RenderSurfaceController>().Distinct().ToArray();
        if (controllers.Length == 0) return false;
        _preparing = true;
        var stage = RenderRecoveryStage.Resources;
        try
        {
            Set(RenderRecoveryPhase.Recovering, stage, attempt: Status.Attempt + 1);
            if (_closed) return false;
            // Stop and detach every participant before any shared target is rebuilt.
            foreach (var controller in controllers) controller.HoldRecovery();
            InjectAt(RenderRecoveryFaultPoint.ResourceReset);
            foreach (var controller in controllers)
                if (!controller.ResetRecovery()) throw new InvalidOperationException("The selected device owner has not made recovery ready. Retry explicitly after replacing the borrowed device.");
            if (_closed) return false;
            stage = RenderRecoveryStage.Presentation;
            InjectAt(RenderRecoveryFaultPoint.PresentationReset);
            var request = new WindowPresentationRecoveryRequest(); _window.Handler?.Invoke(WindowPresentationRecoveryRequest.Command, request);
            request.TrySetResult(false);
            if (_window.Backdrop == WindowBackdropKind.Transparent && !request.Result)
                throw new NotSupportedException("The selected transparent window bridge has no presentation recovery contract.");
            foreach (var property in new[] { nameof(IWindow.TitleBarLayoutMode), nameof(IWindow.Opacity), nameof(IWindow.Shape), nameof(IWindow.InputRegion) })
                _window.Handler?.UpdateValue(property);
            foreach (var view in _views.ToArray()) view.RefreshRecoveryGeometry();
            Set(RenderRecoveryPhase.WaitingForFrame, RenderRecoveryStage.FirstFrame);
            foreach (var controller in controllers) controller.ResumeRecovery();
        }
        catch (Exception error)
        {
            if (_closed) return false;
            foreach (var controller in controllers) controller.RecoveryFailed(error, stage);
            Set(RenderRecoveryPhase.Faulted, stage, error); return false;
        }
        finally { _preparing = false; }
        Refresh();
        if (Status.Phase == RenderRecoveryPhase.WaitingForFrame) StartDeadline();
        return Status.Phase != RenderRecoveryPhase.Faulted && !_closed;
    }
    /// <summary>Opt-in developer diagnostic. Never removes a real driver device.</summary>
    public bool InjectFailure(RenderRecoveryFaultPoint point = RenderRecoveryFaultPoint.Frame)
    {
        Check(); if (!CanInjectFault) return false;
        if (point is not (RenderRecoveryFaultPoint.Frame or RenderRecoveryFaultPoint.ResourceReset or RenderRecoveryFaultPoint.PresentationReset)) throw new ArgumentOutOfRangeException(nameof(point));
        if (point == RenderRecoveryFaultPoint.Frame && Status.Phase == RenderRecoveryPhase.Faulted) return false;
        _injected = point == RenderRecoveryFaultPoint.Frame ? null : point;
        if (Status.Phase != RenderRecoveryPhase.Faulted || point == RenderRecoveryFaultPoint.Frame)
            foreach (var view in _views.ToArray()) view.RecoveryController?.InjectFailure(new InvalidOperationException("Injected window frame failure (no native device removal)."));
        return true;
    }
    private void InjectAt(RenderRecoveryFaultPoint point)
    { if (_injected != point) return; _injected = null; throw new InvalidOperationException($"Injected recovery failure at {point}."); }
    private void StartDeadline()
    {
        // Establish a native marshalling target on this UI thread, before the
        // timeout first reaches the dispatcher from a worker continuation.
        try
        {
            var dispatcher = _application.Dispatcher;
            if (dispatcher.IsInvokeRequired) throw new InvalidOperationException("Arm recovery on the window UI thread.");
            StopDeadline(); var cancel = _deadline = new();
            _ = Expire(new WeakReference<WindowRenderRecovery>(this), dispatcher, Status.Attempt, _application.RecoveryTimeout, cancel.Token);
        }
        catch (Exception error) { FailWaiting(error); }
    }
    private static async Task Expire(WeakReference<WindowRenderRecovery> weak, IMxuiDispatcher dispatcher, int attempt, TimeSpan timeout, CancellationToken token)
    {
        try { await Task.Delay(timeout, token).ConfigureAwait(false); if (!token.IsCancellationRequested) dispatcher.Invoke(() => { if (!token.IsCancellationRequested && weak.TryGetTarget(out var owner)) owner.Timeout(attempt); }); }
        catch (OperationCanceledException) { } catch (ObjectDisposedException) { }
    }
    private void Timeout(int attempt)
    {
        if (_closed || Status.Attempt != attempt || Status.Phase != RenderRecoveryPhase.WaitingForFrame) return;
        // Hidden/minimized views wait for a real native expose instead of being falsely recovered.
        if (!_views.Any(v => v.RecoveryController?.IsRecoveryVisible == true)) { StopDeadline(); return; }
        FailWaiting(new TimeoutException("No complete recovery frame arrived before the deadline."));
    }
    private void FailWaiting(Exception error)
    {
        _preparing = true;
        try { foreach (var view in _views.ToArray()) view.RecoveryController?.RecoveryFailed(error, RenderRecoveryStage.FirstFrame); }
        finally { _preparing = false; }
        Set(RenderRecoveryPhase.Faulted, RenderRecoveryStage.FirstFrame, error);
    }
    private void Shown(object? sender, EventArgs args) { if (!_closed && Status.Phase == RenderRecoveryPhase.WaitingForFrame) StartDeadline(); }
    private void WindowChanged(object? sender, PropertyChangedEventArgs args)
    { if (args.PropertyName == nameof(IWindow.WindowState) && _window.WindowState != WindowState.Minimized) Shown(sender, EventArgs.Empty); }
    private void StopDeadline() { var old = _deadline; _deadline = null; if (old is not null) { old.Cancel(); old.Dispose(); } }
    private void Closed(object? sender, EventArgs args)
    {
        if (_closed) return; _closed = true; StopDeadline();
        _window.Closed -= Closed; _window.Shown -= Shown;
        if (_window is INotifyPropertyChanged notify) notify.PropertyChanged -= WindowChanged;
        foreach (var view in _views) view.RecoveryChanged -= SurfaceChanged;
        _views.Clear(); Set(RenderRecoveryPhase.Closed);
        Changed = null;
    }
}
