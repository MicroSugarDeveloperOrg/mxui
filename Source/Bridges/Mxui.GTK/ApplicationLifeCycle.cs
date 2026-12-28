using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK.Native.Gtk;
using GtkWindow = MicroSugar.Mxui.GTK.Native.Gtk.Window;

namespace MicroSugar.Mxui.GTK;

// GTK 是阻塞式生命周期平台：Application.Run() 阻塞调用线程直至主窗口关闭，
// 关闭后控制权回到 MxuiApplication.Run()，由 RunShutdownSequence() 顺序触发 OnStopping / OnStopped。
public class ApplicationLifeCycle : IBlockingLifeCycle, IApplicationStateLifeCycle, IApplicationMainWindowLifeCycle
{
    private readonly string? _applicationId;
    private bool _running;

    public ApplicationLifeCycle() : this(null) { }

    internal ApplicationLifeCycle(string? applicationId)
        => _applicationId = RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? applicationId : null;
    private PlatformPreferences.GtkNativeThemeSession? _theme;
    private Native.Settings? _settings;
    public bool TrySetMainWindow(IWindow window) => _running && (window.Handler as ViewHandler)?.PlatformView?.View is GtkWindow;
    public IApplicationStateSource ApplicationStateSource { get; } = new MicroSugar.Mxui.PlatformState.GtkApplicationStateSource(false);
    Task<bool> IBlockingLifeCycle.RunMessageLoop(IVirtualView mainView, System.Action? onRunning)
    {
        using var continuations=MxuiDispatcherBase.EnterSynchronizationContext(MxuiApplication.SharedApplication?.Dispatcher);

        // 走非泛型 ViewHandler 的可空 PlatformView：IViewHandler.PlatformView 转发到泛型基类那个
        // `?? throw` 的属性，handler 已装配但平台视图尚未建好时会抛而不是返回 null。
        var platformView = (mainView.Handler as ViewHandler)?.PlatformView;
        if (platformView is null) return Task.FromResult(false);
        if (platformView.View is not GtkWindow window) return Task.FromResult(false);

        // Core's current main-window/last-window policy owns shutdown, not the initial native window.

        // 在窗口首次显示（Realized）后触发 OnRunning
        Native.Gdk.WidgetSignal? realized = null;
        if (onRunning is not null)
        {
            void ShownHandler()
            {
                realized?.Disconnect(window.Handle);
                realized = null;
                onRunning.Invoke();
            }
            realized = new(window.Handle, "realize", ShownHandler);
        }

        _running = true;
        try
        {
            if (mainView is IWindow sizing) WindowLayout.PrepareFirstShow(sizing);
            if (platformView.IsDisposed) return Task.FromResult(false);
            Native.Abi.gtk_widget_show_all(window.Handle);
            Native.Abi.gtk_main();
        }
        finally { _running = false; realized?.Disconnect(window.Handle); }
        return Task.FromResult(true);
    }

    Task<bool> IApplicationLifeCycle.OnStarting()
    {
        // DPI 感知档位（2026-09-16 加）。
        //
        // GTK 自己给自己挑的默认档位是 SYSTEM_AWARE：只按主屏 DPI 渲染，窗口拖到别的缩放比例的
        // 屏上时由 Windows 整幅位图拉伸过去 —— 不重排、不跟随，窗口自己的 GetDpiForWindow
        // 会一直停在主屏的 DPI。框架在这里改成 per-monitor，窗口才会跟着所在屏走。
        //
        // ⚠️ 位置是硬约束：必须早于 Gtk.Application.Init()（也早于进程内任何窗口）。
        // Win32 规定进程内一旦创建窗口，DPI 感知模式即被锁定，此后设置一律失败 ——
        // 与 WinForms 桥的 Application.SetHighDpiMode 是同一个约束。
        // 详细依据（含"为什么不能用 GDK_WIN32_PER_MONITOR_HIDPI"）见 Gtk3DpiInterop 的类注释。
        Gtk3DpiInterop.TryEnablePerMonitorAwareness();

        MicroSugar.Mxui.PlatformState.GtkX11Threading.InitializeBeforeToolkit();
        InitializeToolkit();
        if (_applicationId is { } appId)
        {
            // InitializeToolkit initializes the program name from the entry assembly.
            // Use the desktop entry ID before the first X11 or Wayland surface is mapped.
            Native.Settings.SetProgramName(appId);
            Native.Settings.SetProgramClass(appId);
        }
        if (MxuiApplication.SharedApplication is { } app)
        {
            var settings = _settings = new Native.Settings();
            _theme = new(app, 3, () => settings.ThemeName, () => settings.PreferDark,
                (name, dark) => { if (settings.ThemeName != name) settings.ThemeName = name; if (settings.PreferDark != dark) settings.PreferDark = dark; });
            settings.Observe(() => _theme?.SettingsChanged());
        }
        return Task.FromResult(true);
    }

    // Keep GTK static initialization out of the caller's JIT compilation so
    // XInitThreads really precedes the toolkit's first Xlib call.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void InitializeToolkit()
    {
        if (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name is { } program)
            Native.Settings.SetProgramName(program);
        Native.GtkThread.Initialize();
    }

    Task<bool> IApplicationLifeCycle.OnStopping() => Task.FromResult(true);

    Task<bool> IApplicationLifeCycle.OnStopped()
    {
        _settings?.Dispose();
        _settings = null;
        _theme?.Dispose(); _theme = null; return Task.FromResult(true);
    }

    /// <summary>
    /// 退出 GTK 主循环。由窗口登记册在"按 <see cref="AppExitMode"/> 该收摊了"时调用。
    /// </summary>
    /// <remarks>
    /// <para>
    /// GTK3 是阻塞式平台：<c>RunMessageLoop</c> 里的 <c>Application.Run()</c> 阻塞调用线程，
    /// 所以"结束应用"就是让那个循环退出 —— <c>Gtk.Application.Quit()</c> 正是为此存在的。
    /// 循环一退出，<c>RunMessageLoop</c> 返回，<c>MxuiApplication.RunAsync</c> 接着
    /// 线性走完 OnStopping / OnStopped。
    /// </para>
    /// <para>
    /// 不直接绑定首窗 Destroyed；当前主窗口和最后窗口关闭的判断均由 Core 登记册负责。
    /// </para>
    /// </remarks>
    void IApplicationLifeCycle.RequestShutdown()
    {
        Native.Abi.gtk_main_quit();
    }
}
