namespace MicroSugar.Mxui.macOS;

// AppKit 可能在消息循环返回前结束进程，Core 在 RequestShutdown 之前完成托管收尾。
public class ApplicationLifeCycle : IBlockingLifeCycle, IApplicationStateLifeCycle, IApplicationMainWindowLifeCycle
{
    private static LifetimeDelegate? s_delegate; // AppKit holds its delegate weakly
    private bool _running;
    public bool TrySetMainWindow(IWindow window) => _running && window.Handler?.PlatformView?.View is NSWindow;
    public IApplicationStateSource ApplicationStateSource { get; } = new MacApplicationStateSource();

    Task<bool> IBlockingLifeCycle.RunMessageLoop(IVirtualView mainView, Action? onRunning)
    {
        using var continuations=MxuiDispatcherBase.EnterSynchronizationContext(MxuiApplication.SharedApplication?.Dispatcher);

        var platformView = mainView.Handler?.PlatformView;
        if (platformView is null) return Task.FromResult(false);
        if (platformView.View is not NSWindow window) return Task.FromResult(false);

        // 首次激活使用通知中心，而不是 window.DidBecomeKey += ...：
        // WindowHandler 已经把主窗口的 WeakDelegate 换成了自己的 MxuiWindowDelegate，
        // 而 NSWindow 的那些 C# 事件由内嵌的私有 NSWindow._NSWindowDelegate 承载，
        // 再注册事件会命中 EnsureEventAndDelegateAreNotMismatched 并抛
        // InvalidOperationException（"Event registration is overwriting existing delegate"）。
        // 通知中心不经过 delegate，是这种情况下正确的观察方式；
        // AddObserver 的第三个参数按发送者过滤，等价于原来的"仅针对主窗口"。
        var center = NSNotificationCenter.DefaultCenter;

        // No initial-window WillClose -> Terminate observer: Core owns current-root shutdown policy.

        // A background launch may never make the main window key. Keep the early
        // key notification, but also signal readiness when AppKit finishes launching.
        NSObject? keyObserver = null, launchObserver = null;
        void StopObserving()
        {
            keyObserver?.Dispose();
            launchObserver?.Dispose();
            keyObserver = launchObserver = null;
        }
        void Ready(NSNotification notification)
        {
            var running = onRunning;
            onRunning = null;
            StopObserving();
            running?.Invoke();
        }

        _running = true;
        try
        {
            if (onRunning is not null)
            {
                keyObserver = center.AddObserver(NSWindow.DidBecomeKeyNotification, Ready, window);
                launchObserver = center.AddObserver(NSApplication.DidFinishLaunchingNotification, Ready);
            }
            if (mainView is IWindow sizing) WindowHandler.PrepareFirstShow(window, sizing);
            if (platformView.IsDisposed || window.Handle == IntPtr.Zero) return Task.FromResult(false);
            window.MakeKeyAndOrderFront(null);
            if (mainView is IWindow mainWindow)
                WindowHandler.ReportVisibility(window, mainWindow);
            NSApplication.Main(Environment.GetCommandLineArgs());
        }
        finally
        {
            _running = false;
            StopObserving();
        }

        return Task.FromResult(true);
    }

    Task<bool> IApplicationLifeCycle.OnStarting()
    {
        NSApplication.Init();
        // 使用属性方式设置激活策略（SetActivationPolicy 为受保护方法）
        NSApplication.SharedApplication.ActivationPolicy = NSApplicationActivationPolicy.Regular;
        // Standard NativeDock.Menu: without an app delegate of its own, the app gets one that serves MxuiApplication.DockMenu.
        if (NSApplication.SharedApplication.Delegate is null) NSApplication.SharedApplication.Delegate = s_delegate ??= new LifetimeDelegate();
        return Task.FromResult(true);
    }

    Task<bool> IApplicationLifeCycle.OnStopping() => Task.FromResult(true);

    Task<bool> IApplicationLifeCycle.OnStopped() => Task.FromResult(true);

    void IApplicationLifeCycle.RequestShutdown()
    {
        // Core has already made the close decision and completed managed cleanup.
        // During a native quit request AppKit is still waiting for our original answer.
        if (s_delegate is { } lifetime && NSApplication.SharedApplication.Delegate == lifetime)
        {
            lifetime.Committed = true;
            if (lifetime.Deciding) return;
        }
        NSApplication.SharedApplication.Terminate(null);
    }

    private sealed class LifetimeDelegate : MxuiApplicationDelegate
    {
        internal bool Deciding { get; private set; }
        internal bool Committed { get; set; }

        public override NSApplicationTerminateReply ApplicationShouldTerminate(NSApplication sender)
        {
            if (Committed) return NSApplicationTerminateReply.Now;
            if (Deciding) return NSApplicationTerminateReply.Cancel;

            Deciding = true;
            try
            {
                // TryShutdown synchronously calls RequestShutdown on success.
                return MxuiApplication.SharedApplication.TryShutdown()
                    ? NSApplicationTerminateReply.Now
                    : NSApplicationTerminateReply.Cancel;
            }
            finally { Deciding = false; }
        }
    }
}
