using Microsoft.UI.Xaml;

namespace MicroSugar.Mxui.WinUI;

// WinUI 是接管式生命周期平台：Microsoft.UI.Xaml.Application.Start 在 Program.cs 里
// 已接管主线程，进入 OnLaunched 时消息队列已在运转。
// 本类负责：激活当前主窗口 + 把应用级退出请求与 Application.UnhandledException 桥接到
// ApplicationShutdownCallbacks，让 MxuiApplication 的 OnRunning / OnStopping / OnStopped / OnError
// 在平台真实时机被触发。
public class ApplicationLifeCycle : IHostedLifeCycle, IApplicationStateLifeCycle, IApplicationMainWindowLifeCycle
{
    readonly WinUIApplicationStateSource _applicationState = new();
    public IApplicationStateSource ApplicationStateSource => _applicationState;
    private Window? _mainWindow;
    private ApplicationShutdownCallbacks? _callbacks;
    private bool _shutdownRequested;

    public bool TrySetMainWindow(IWindow window)
    {
        if (_callbacks is null || _shutdownRequested || window.Handler?.PlatformView?.View is not Window native) return false;
        _applicationState.Attach(WinRT.Interop.WindowNative.GetWindowHandle(native));
        if (_mainWindow is not null) _mainWindow.Closed -= OnWindowClosed;
        _mainWindow = native;
        native.Closed += OnWindowClosed;
        return true;
    }


 

    private void OnWindowClosed(object sender, Microsoft.UI.Xaml.WindowEventArgs e)
    {
        // Core's WindowHandler reports Closed and decides shutdown. Closing the original/Login
        // window, or keeping another window in OnLastWindowClosed/Never, must not tear down the app.
        if (ReferenceEquals(sender, _mainWindow) && _shutdownRequested) CompleteShutdown();
    }

    private void CompleteShutdown()
    {
        var callbacks = _callbacks;
        _callbacks = null;
        if (callbacks is null) return;
        DetachNativeObservers();
        // Core composes app/platform stopping in the same order as the blocking lifecycle.
        try { callbacks.OnStopping?.Invoke(); }
        finally { callbacks.OnStopped?.Invoke(); }
    }

    private void DetachNativeObservers()
    {
        if (_mainWindow is not null) _mainWindow.Closed -= OnWindowClosed;
        _mainWindow = null;
        // Release both per-window and application-wide subscriptions, including failed startup.
        try
        {
            if (Application.Current is not null)
                Application.Current.UnhandledException -= OnUnhandledException;
        }
        catch { /* ignore */ }

    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        // 把异常转发给应用层集中处理；默认 Handled 保持 false，
        // 让平台自身的崩溃流程继续，避免静默吞掉致命错误。
        if (_callbacks?.OnError is not null && e.Exception is not null)
        {
            _callbacks.OnError.Invoke(e.Exception);
        }
    }

    Task<bool> IHostedLifeCycle.StartApplication(IVirtualView mainView, ApplicationShutdownCallbacks callbacks)
    {
        var platformView = mainView?.Handler?.PlatformView;
        if (platformView?.View is not Window window)
            return Task.FromResult(false);

        if (mainView is IWindow sizing) WindowLayout.PrepareFirstShow(sizing);
        if (platformView.IsDisposed) return Task.FromResult(false);
        _mainWindow = window;
        _callbacks = callbacks;
        _shutdownRequested = false;
        DispatcherShutdownMode? previousShutdownMode = null;
        try
        {
            _applicationState.Attach(WinRT.Interop.WindowNative.GetWindowHandle(window));
            // Observe the current root only. App shutdown is explicitly decided by the Core registry.
            window.Closed += OnWindowClosed;
            try
            {
                if (Application.Current is { } app)
                {
                    previousShutdownMode = app.DispatcherShutdownMode;
                    app.DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
                    app.UnhandledException += OnUnhandledException;
                }
            }
            catch { /* No native Application in design-time contexts. */ }

            // The native message loop already runs in OnLaunched; activation completes this startup.
            if (mainView is IWindow { Handler: WindowHandler handler } windowView)
                handler.CenterScreenBeforeActivation(window, windowView);
            window.Activate();
            callbacks.OnRunning?.Invoke();
            return Task.FromResult(true);
        }
        catch
        {
            _callbacks = null;
            DetachNativeObservers();
            if (previousShutdownMode is { } previous)
            {
                try
                {
                    if (Application.Current is { } app)
                        app.DispatcherShutdownMode = previous;
                }
                catch { /* Preserve the original startup failure. */ }
            }
            throw;
        }
    }

    Task<bool> IApplicationLifeCycle.OnStarting() => Task.FromResult(true);

    Task<bool> IApplicationLifeCycle.OnStopping() => Task.FromResult(true);

    Task<bool> IApplicationLifeCycle.OnStopped() => Task.FromResult(true);

    /// <summary>
    /// 请 WinUI 退出应用。由窗口登记册在"按 <see cref="AppExitMode"/> 该收摊了"时调用。
    /// </summary>
    /// <remarks>
    /// <para>
    /// WinUI 属于接管式平台：<c>Microsoft.UI.Xaml.Application.Start</c> 在 Program.cs 里
    /// 已经占住了主线程，我们不在它的调用栈里，没有"退出消息循环"这种操作可做 ——
    /// 只能请平台自己退出。<c>Application.Current.Exit()</c> 就是这么个请求：
    /// 它关闭当前应用的所有窗口并结束消息泵，随后作为进程正常退出。
    /// </para>
    /// <para>
    /// 收尾回调只运行一次，然后请求原生退出。不能依赖首窗 Closed：它可能已经被交接关闭。
    /// </para>
    /// <para>
    /// <c>Application.Current</c> 在设计时 / 单元测试等没有 XAML 应用上下文的场景下为 null，
    /// 这种时候本就无所谓"退出"，静默忽略即可。整个调用用 try 包住是同一层考虑：
    /// 平台已经在退出途中时再调一次会抛，那属于预期内的竞态，不是错误。
    /// </para>
    /// </remarks>
    void IApplicationLifeCycle.RequestShutdown()
    {
        if (_shutdownRequested) return;
        _shutdownRequested = true;
        try
        {
            CompleteShutdown();
        }
        finally
        {
            try { TransparentWindowBackdrop.ShutdownQueue(); Application.Current?.Exit(); }
            catch { /* The native application may already be exiting. */ }
        }
    }
}
