namespace MicroSugar.Mxui.HarmonyOS;

internal sealed class HarmonyOSApplicationStateSource : ApplicationStateSourceBase
{
    private long _activeVersion;
    private ApplicationStateSnapshot _last = ApplicationStateSnapshot.Unknown;

    public override ApplicationStateCapabilities Capabilities =>
        ApplicationStateCapabilities.Visibility | ApplicationStateCapabilities.Activity;

    protected override void StartCore(long version)
    {
        _activeVersion = version;
        Publish(version, _last);
    }

    protected override void StopCore()
    {
        _activeVersion = 0;
    }

    internal void Update(ApplicationVisibility visibility, bool focused)
    {
        _last = new ApplicationStateSnapshot(visibility,
            focused ? ApplicationActivity.Active : ApplicationActivity.Inactive);
        if (_activeVersion != 0) Publish(_activeVersion, _last);
    }
}

/// <summary>
/// HarmonyOS is a hosted lifecycle platform driven by UIAbility / WindowStage.
/// RequestShutdown is intentionally a no-op: the system owns the ability.
/// </summary>
public sealed class ApplicationLifeCycle : IHostedLifeCycle, IApplicationStateLifeCycle
{
    private readonly HarmonyOSApplicationStateSource _stateSource = new();

    private ApplicationVisibility _visibility;
    private IDisposable? _synchronizationContext;
    private bool _destroyed;
    private bool _started;

    public IApplicationStateSource ApplicationStateSource => _stateSource;

    public Task<bool> OnStarting()
    {
        EnsureSynchronizationContext();
        return Task.FromResult(true);
    }
    public Task<bool> OnStopping() => Task.FromResult(true);
    public Task<bool> OnStopped() => Task.FromResult(true);

    void IApplicationLifeCycle.RequestShutdown()
    {
        // UIAbility lifecycle is owned by the OS in single-window mode.
    }

    public Task<bool> StartApplication(IVirtualView mainView, ApplicationShutdownCallbacks callbacks)
    {
        if (_destroyed) return Task.FromResult(false);
        EnsureSynchronizationContext();
        HarmonyOSContext.ShutdownCallbacks = callbacks;

        if (mainView is IWindow windowView)
        {
            if (HarmonyOSContext.Windows.Primary?.IsVisible != false)
                windowView.OnShown(EventArgs.Empty);
            windowView.OnLoaded();
            windowView.InvalidateMeasure();
            windowView.OnPlatformInitialized();
            if (HarmonyOSContext.Windows.Primary?.IsFocused == true)
                windowView.OnActivated(EventArgs.Empty);
        }

        callbacks.OnRunning?.Invoke();
        return Task.FromResult(true);
    }

    // A Stage may be recreated while the same UIAbility and managed application stay alive.
    // Return true only for the initial attachment, when the host should call RunAsync.
    public bool AttachStage(long id, nint content, int width, int height, double density)
    {
        if (_destroyed || content == 0) return false;
        if (_started && HarmonyOSContext.Windows.Primary is { NodeContentHandle: 0 } detached &&
            detached.WindowId != id && !HarmonyOSContext.Windows.TryGet(id, out _))
            HarmonyOSContext.Windows.RebindPrimary(detached, id);
        if (HarmonyOSContext.Windows.TryGet(id, out var existing) && existing is not null)
        {
            existing.AttachStage(content, width, height, density);
            existing.SetVisible(_visibility != ApplicationVisibility.Background && !existing.IsHidden);
            // Hidden while it was still opening: the host has to know before it shows the window.
            if (existing is { IsSecondary: true, IsHidden: true }) HarmonyOSHostCommands.Post("windowHide", id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else
        {
            var window = new HarmonyOSWindow(id, content, width, height, density);
            window.SetVisible(_visibility != ApplicationVisibility.Background);
            HarmonyOSContext.Windows.Register(window, makePrimary: true);
        }
        if (HarmonyOSContext.Windows.Primary?.WindowId == id && MxuiApplication.IsInitialized)
            ApplicationColorMode.Start(MxuiApplication.SharedApplication, id);
        if (_started) return false;
        _started = true;
        return true;
    }

    public void DetachStage(long id)
    {
        if (!HarmonyOSContext.Windows.TryGet(id, out var window) || window is null) return;
        if (window.IsSecondary)
        {
            // The system destroyed one sub-window; the stage and its pending requests stay.
            HarmonyOSContext.Windows.Unregister(id);
            return;
        }
        ApplicationColorMode.Stop(id);
        try { window.DetachStage(); }
        finally
        {
            HarmonyOSAsyncRequests.CancelAll();
            _stateSource.Update(_visibility, false);
        }
    }

    public void NotifyFocus(long id, bool focused)
    {
        if (_destroyed || !HarmonyOSContext.Windows.TryGet(id, out var window) ||
            window is not { NodeContentHandle: not 0 }) return;
        window.SetFocused(focused && window.IsVisible);
        _stateSource.Update(_visibility, HarmonyOSContext.Windows.All.Any(static item => item.IsFocused));
    }

    public void NotifyForeground() => SetVisibility(ApplicationVisibility.Foreground);
    public void NotifyBackground() => SetVisibility(ApplicationVisibility.Background);

    private void SetVisibility(ApplicationVisibility visibility)
    {
        if (_destroyed) return;
        _visibility = visibility;
        foreach (var window in HarmonyOSContext.Windows.All)
            window.SetVisible(visibility == ApplicationVisibility.Foreground && window.NodeContentHandle != 0 && !window.IsHidden);
        _stateSource.Update(visibility, HarmonyOSContext.Windows.All.Any(static item => item.IsFocused));
    }

    public void NotifyDestroyed()
    {
        if (_destroyed) return;
        _destroyed = true;
        ApplicationColorMode.Stop();
        var callbacks = HarmonyOSContext.ShutdownCallbacks;
        HarmonyOSContext.ShutdownCallbacks = null;
        HarmonyOSContext.SetUiSynchronizationContext(null);
        var synchronizationContext = Interlocked.Exchange(ref _synchronizationContext, null);
        try { callbacks?.OnStopping?.Invoke(); }
        finally
        {
            HarmonyOSAsyncRequests.CancelAll();
            try { HarmonyOSContext.Windows.Clear(); }
            finally
            {
                try { callbacks?.OnStopped?.Invoke(); }
                finally { synchronizationContext?.Dispose(); }
            }
        }
    }

    private void EnsureSynchronizationContext()
    {
        if (_synchronizationContext is not null) return;
        _synchronizationContext = MxuiDispatcherBase.EnterSynchronizationContext(MxuiApplication.SharedApplication?.Dispatcher);
        HarmonyOSContext.SetUiSynchronizationContext(SynchronizationContext.Current);
    }
}
