using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

// WinForms 是阻塞式生命周期平台：应用级 context 的退出由 Core 窗口退出策略决定，
// 关闭后控制权回到 MxuiApplication.Run()，由 RunShutdownSequence() 顺序触发 OnStopping / OnStopped。
public class ApplicationLifeCycle : IBlockingLifeCycle, IApplicationStateLifeCycle, IApplicationMainWindowLifeCycle
{
    private WindowContext? _context;
    private PlatformPreferences.NativeApplicationThemeSession? _theme;
    private sealed class WindowContext(Form main) : ApplicationContext(main)
    {
        // Do not bind message-loop lifetime to the first/current native form. Core's RequestShutdown owns that policy.
        protected override void OnMainFormClosed(object? sender, EventArgs e) { }
    }
    public bool TrySetMainWindow(IWindow window)
    {
        if (_context is null || window.Handler?.PlatformView?.View is not Form form || form.IsDisposed) return false;
        _state.Attach(form);
        _context.MainForm = form;
        return true;
    }
    readonly WinFormsApplicationStateSource _state = new();
    public IApplicationStateSource ApplicationStateSource => _state;
    Task<bool> IBlockingLifeCycle.RunMessageLoop(IVirtualView mainView, Action? onRunning)
    {
        var platformView = mainView.Handler?.PlatformView;
        if (platformView is null) return Task.FromResult(false);
        if (platformView.View is not Form form) return Task.FromResult(false);
        if (mainView is IWindow sizing) WindowLayout.PrepareFirstShow(sizing);
        if (form.IsDisposed || platformView.IsDisposed) return Task.FromResult(false);

        // Form.Shown 在窗口首次显示后、UI 线程消息循环开始运转时触发，
        // 正是 OnRunning 的语义位置。
        EventHandler? shown = null;
        if (onRunning is not null)
        {
            void ShownHandler(object? s, EventArgs e)
            {
                form.Shown -= ShownHandler;
                onRunning.Invoke();
            }
            shown = ShownHandler;
            form.Shown += shown;
        }

        using var context = new WindowContext(form);
        _context = context;
        // WinForms 只在创建控件时自动安装同步上下文，而窗口是在启动准备阶段（另有上下文）建好的。
        // 不在这里补装，首次 Shown 和 OnRunning 里 await 之后就会回到线程池，而不是界面线程。
        var previous = SynchronizationContext.Current;
        if (previous is null || previous.GetType() == typeof(SynchronizationContext))
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try { _state.Attach(form); Application.Run(context); }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
            if (shown is not null) form.Shown -= shown;
            _context = null; _state.Detach();
        }

        return Task.FromResult(true);
    }

    Task<bool> IApplicationLifeCycle.OnStarting()
    {
        // DPI 感知模式（2026-09-15 修：原先写 SystemAware，且**从未生效过**）。
        //
        // ⚠️ 顺序是硬约束，本方法必须是"进程内第一个窗口诞生之前"执行的最后一站：
        // Win32 规定进程内一旦创建窗口，DPI 感知模式即被锁定，
        // 此后 SetProcessDpiAwarenessContext 一律失败。
        // 而 .NET 的 Application.SetHighDpiMode 恰好把失败**吞成一个 false**（不抛异常），
        // 于是"调用点太晚"这种错误在代码上完全看不出来。
        //
        // 本次踩到的正是这条：ApplicationBuilder.Build() 里的
        // `app.Dispatcher = _dispatcherFactory()` 会 new 出 MxuiDispatcher，
        // 而它当时在构造函数里访问 Control.Handle 强制建句柄 ——
        // 那发生在 Build() 期间，**早于**本方法。
        // 结果 SetHighDpiMode 恒返回 false，进程停在 DpiUnaware。
        // 从进程外用 GetProcessDpiAwareness 实测：修复前 Sample.Winforms 恒为 DpiUnaware (0)。
        // 默认调度器通过 AfterPlatform 初始化，在这里配置 DPI 后才建封送 HWND。
        //
        // 症状（也就是"看起来只是不够清晰"背后真正丢掉的东西）：
        // DpiUnaware 的进程被 Windows 整幅位图拉伸 —— 糊只是表象，
        // 实质是**收不到 WM_DPICHANGED**：跨屏拖动、运行中改系统缩放，
        // 都不会触发重新布局，只会被粗暴地拉伸。
        //
        // 为什么选 PerMonitorV2：它按窗口**所在显示器**给出真实 DPI，并向窗口发
        // WM_DPICHANGED，于是 ClientSize 变化 → WindowHandler.Form_ClientSizeChanged
        // → ClientWidth/Height → Core 重新布局，这条既有通道就自然接上了。
        //
        // ⚠️ 配套：感知模式生效之后，WinForms 的几何 API 收的就都是**物理像素**了，
        // 而 Core 一律是逻辑像素 —— 桥必须在窗口边界换算。
        // 这一层已补齐并收口在 Mxui.WinForms/Dpi.cs（此前是"1 逻辑单位 = 1 物理像素"
        // 的全链路直写，是八个平台里唯一没做换算的）。
        // 两者是**成对**的：只修感知不修换算，只会把"糊"换成"窗口偏小、文字装不下"。
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        if (MxuiApplication.SharedApplication is { } initialApp) NativeApplicationAppearance.ApplyInitialTheme(initialApp);
        Application.EnableVisualStyles();
        if (MxuiApplication.SharedApplication is { } app)
            _theme = new(app, static variant =>
            {
                // .NET 10 supplies native dark colors (Windows 11+, except high contrast).
                // Reapply an explicit mode when preferences change; System alone does not update live.
#pragma warning disable WFO5001
                var wasDark = Application.IsDarkModeEnabled;
                Application.SetColorMode(Equals(variant, ThemeVariant.Dark) ? SystemColorMode.Dark : SystemColorMode.Classic);
#pragma warning restore WFO5001
                NativeApplicationAppearance.RefreshOpenWindows(wasDark != Application.IsDarkModeEnabled);
            });
        //Application.SetCompatibleTextRenderingDefault(false);

        return Task.FromResult(true);
    }

    Task<bool> IApplicationLifeCycle.OnStopping()
    {
        return Task.FromResult(true);
    }

    Task<bool> IApplicationLifeCycle.OnStopped()
    {
        _theme?.Dispose(); _theme = null;
        return Task.FromResult(true);
    }

    /// <summary>
    /// 结束消息循环。由窗口登记册在"按 <see cref="AppExitMode"/> 该收摊了"时调用，
    /// 于是 <c>RunMessageLoop</c> 里那个 <c>Application.Run(context)</c> 返回，
    /// <c>MxuiApplication.RunAsync</c> 接着走完 OnStopping / OnStopped 序列 ——
    /// 这是阻塞式平台的正常收尾路径，不需要另起机制。
    ///
    /// <para>
    /// <c>Application.Exit()</c> 会让消息循环在<b>当前消息处理完之后</b>退出（不是立即、
    /// 也不是强杀），所以正在处理的关闭事件能跑完 —— 这正是我们想要的时机。
    /// 它本身幂等（重复调用无副作用），满足契约的可重入要求。
    /// </para>
    ///
    /// <para>
    /// 注意 <c>Application.Exit()</c> 还会把**其余还开着的窗体**一并关闭
    /// （那是 WinForms 自己的语义）。这与登记册的级联关闭会叠在一起，但两者都不冲突：
    /// 已出册的窗口在 <c>Unregister</c> 里会被"不在册就返回"挡掉，不会重复判定。
    /// </para>
    /// </summary>
    void IApplicationLifeCycle.RequestShutdown()
    {
        Application.Exit();
    }
}
