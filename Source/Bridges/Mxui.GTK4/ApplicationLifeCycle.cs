using System.Text;
using Gtk;
using GtkWindow = Gtk.Window;

namespace MicroSugar.Mxui.GTK4;

// GTK4 是阻塞式生命周期平台：Gtk.Application.Run() 阻塞调用线程直至最后一个窗口被移除，
// 关闭后控制权回到 MxuiApplication.Run()，由 RunShutdownSequence() 顺序触发 OnStopping / OnStopped。
//
// 与 GTK3 桥接的关键差别：GTK3 用 Gtk.Application.Init() + Gtk.Application.Run() 这套全局静态入口；
// GTK4 移除了 gtk_init()，改为"一切都挂在一个 Gtk.Application 实例上"，
// 主循环也必须由该实例驱动（Gio.Application.Run），因此本类的实例状态比 GTK3 版本重一些。
public class ApplicationLifeCycle : IBlockingLifeCycle, IApplicationStateLifeCycle, IApplicationMainWindowLifeCycle
{
    private readonly string? _applicationId;
    private bool _running;

    public ApplicationLifeCycle() : this(null) { }

    internal ApplicationLifeCycle(string? applicationId)
        => _applicationId = OperatingSystem.IsLinux() ? applicationId : null;
    private PlatformPreferences.GtkNativeThemeSession? _theme;
    private Gtk4NativeThemeSession? _modernTheme;
    private GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? _themeNotify;
    private Gtk.Settings? _themeSettings;
    private GtkWindow? _mainWindow;
    public bool TrySetMainWindow(IWindow window)
    {
        if (!_running || _application is null || (window.Handler as ViewHandler)?.PlatformView?.View is not GtkWindow native) return false;
        _application.AddWindow(native); // Keep GApplication alive before the old root is closed.
        _mainWindow = native;
        return true;
    }
    public IApplicationStateSource ApplicationStateSource { get; } = new MicroSugar.Mxui.PlatformState.GtkApplicationStateSource(true);
    // GirCore 在 Windows 上就是按这个名字去 LoadLibrary 的（Gtk.Internal.ImportResolver）。
    const string Gtk4NativeLibrary = "libgtk-4-1.dll";

    // GDK win32 后端（gdkdisplay-win32.c）在初始化时读的开关：设了这个变量就用
    // PER_MONITOR_AWARE_V2，否则退回 SYSTEM_AWARE。GDK 只判"变量是否存在"，不解析其值。
    const string PerMonitorHidpiVariable = "GDK_WIN32_PER_MONITOR_HIDPI";

    // 在 OnStarting 中创建（此时主视图尚未构造），在 RunMessageLoop 中接收主窗口。
    Gtk.Application? _application;
    private bool _ownsMainContext;

    Task<bool> IApplicationLifeCycle.OnStarting()
    {
        // ⚠️ 必须在 Gtk.Application.New 之前 —— 那一句会触发 GirCore 的静态构造函数去
        // LoadLibrary(libgtk-4-1.dll)，而 GDK 的 win32 后端只在初始化那一刻读一次这个变量。
        //EnablePerMonitorHidpi();

        MicroSugar.Mxui.PlatformState.GtkX11Threading.InitializeBeforeToolkit();
        try
        {
            // NonUnique：跳过 DBus 单实例注册。容器 / CI / 无 session bus 的环境下，
            // 注册失败会让 g_application_run 立即返回，示例程序会"闪退"且没有任何输出，
            // 排查成本远高于放弃单实例语义的代价。
            // application-id 用与 GTK3 示例并列的独立值，避免同一台机器上两个桥接互相顶掉对方。
            _application = CreateToolkitApplication();
        }
        catch (Exception ex) when (ex is TypeInitializationException or DllNotFoundException)
        {
            // GirCore 把原生库加载放在类型静态构造函数里：
            //   Gtk.Application..cctor -> Gtk.Module.Initialize -> Gtk.Internal.Functions.Init -> libgtk-4-1.dll
            // 原生库缺失时对外只表现为 "The type initializer for 'Gtk.Application' threw an exception"，
            // 完全看不出是缺 GTK4 运行时 —— 这是本桥接最容易踩、也最难自查的一个失败点（尤其在
            // Windows 上只做编译验证的时候），故在此替换为可操作的提示。
            throw new InvalidOperationException(BuildMissingRuntimeMessage(), ex);
        }

        // GirCore releases collected wrappers with g_main_context_invoke. While nobody owns the default
        // context, that destroys GTK objects on the finalizer thread, and GTK's own GL texture release can
        // wait forever. Gtk.Application.Run only owns the context while it runs, so the UI thread also
        // keeps it while windows are prepared before Run and retired after it.
        _ownsMainContext = GLib.MainContext.Default().Acquire();
        // Set before the application's own OnStarting, so an application can still install another handler there.
        GLib.UnhandledException.SetHandler(static error => EndAfterCallbackFailure(error, MxuiApplication.SharedApplication as MxuiApplication, Environment.Exit));
        return Task.FromResult(true);
    }

    private static int _ending;

    /// <summary>
    /// An exception cannot cross the native callback that raised it. GirCore's default prints it and ends the
    /// process; the application hears of it first, as it does for an unhandled exception under WinUI.
    /// </summary>
    internal static void EndAfterCallbackFailure(Exception error, MxuiApplication? application, Action<int> exit)
    {
        Console.Error.WriteLine($"Unhandled exception in a GTK callback: {error}");
        // OnError may run a nested loop (a message box); a second failure there ends the process at once.
        if (Interlocked.Exchange(ref _ending, 1) == 0)
        {
            try { application?.ReportError(error); }
            catch (Exception failure) { Console.Error.WriteLine($"OnError failed: {failure}"); }
        }
        exit(1);
        Volatile.Write(ref _ending, 0);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private Gtk.Application CreateToolkitApplication()
        => Gtk.Application.New(_applicationId ?? "microsugar.mxui.gtk4.sample", Gio.ApplicationFlags.NonUnique);

    /// <summary>
    /// 把进程声明为 per-monitor DPI 感知（仅 Windows；其余平台不做事）。
    /// </summary>
    /// <remarks>
    /// <b>为什么框架必须自己动手</b>：GTK 的 win32 后端在初始化时（<c>gdk/win32/gdkdisplay-win32.c</c>
    /// 的 <c>_gdk_win32_enable_hidpi</c>）给自己挑的默认档位是 <c>DPI_AWARENESS_CONTEXT_SYSTEM_AWARE</c>：
    /// <code>
    /// if (g_getenv ("GDK_WIN32_PER_MONITOR_HIDPI") != NULL)
    ///     hidpi_mode_ctx = DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2;
    /// else
    ///     hidpi_mode_ctx = DPI_AWARENESS_CONTEXT_SYSTEM_AWARE;   /* ← 默认 */
    /// </code>
    /// <b>SystemAware 的表现</b>：只按<b>主屏</b> DPI 渲染，窗口被拖到别的缩放比例的屏上时由 Windows
    /// 把整幅位图拉伸过去 —— 不重排、窗口自己的 <c>GetDpiForWindow</c> 会一直停在主屏的 DPI。
    /// 实测（144dpi 主屏 → 216dpi 副屏）窗口从 1028x929 被拉到 1542x1394，DPI 恒为 144。
    /// <para>
    /// <b>为什么 GTK4 用环境变量而不是 Win32 API</b>（GTK3 桥恰好相反，见 <c>Gtk3DpiInterop</c>）：
    /// GTK4 的运行时（本机 4.24）<b>认</b>这个变量，用它等于让 GDK 用自己的机制把档位设置好，
    /// 比外部抢跑 <c>SetProcessDpiAwarenessContext</c> 更贴合它的初始化流程。
    /// 实测两种写法结果完全一致（进程 <c>PerMonitorAware(2)</c>、跨屏
    /// <c>1028x929 → 2056x1858</c>（正好 2×、逻辑尺寸守恒）），故取环境变量这一种。
    /// </para>
    /// <para>
    /// <b>已知取舍</b>：GTK 的缩放因子只做<b>整数倍</b>（144dpi → 1、216dpi → 2，不是 2.25），
    /// 所以跨屏时窗口的<b>表观尺寸</b>会跳档；默认档表观恒定但模糊且不重排。
    /// 这是 per-monitor 唯一的代价，与"能不能开"是两件事。
    /// </para>
    /// <para>
    /// 应用清单 / 兼容性设置优先于本设置 —— 那种情况下 GDK 会拿到 <c>ERROR_ACCESS_DENIED</c>
    /// 并回读线程上下文按既定档位办事，行为不受影响，故这里无需做任何检测。
    /// </para>
    /// </remarks>
    static void EnablePerMonitorHidpi()
    {
        if (!OperatingSystem.IsWindows()) return;
        Environment.SetEnvironmentVariable(PerMonitorHidpiVariable, "1");
    }

    /// <summary>原生运行时缺失时的诊断文本。</summary>
    /// <remarks>
    /// 除了给出各平台的安装命令，还会主动查找本机已存在的 GTK4 运行时目录。
    /// 原因是「运行时没装」和「装了、但当前进程的环境块还是旧的」这两件事的外观完全一样，
    /// 却要采取完全相反的处理（前者去装，后者只需重启启动它的进程）——
    /// 实测这是最耗时的排查点，所以让框架自己把答案查出来，而不是把猜测留给使用者。
    /// </remarks>
    static string BuildMissingRuntimeMessage()
    {
        var message = new StringBuilder();
        message.AppendLine("GTK4 原生运行时未能加载，无法创建 Gtk.Application。");
        message.AppendLine("GirCore 的托管程序集不携带原生库，必须由系统提供 " + Gtk4NativeLibrary + " 及其依赖链");
        message.AppendLine("（libgobject-2.0-0.dll / libgio-2.0-0.dll / libgdk-4-1.dll / libgraphene 等）。");
        message.AppendLine();

        var onPath = FindOnProcessPath();
        var nearby = FindInWellKnownLocations();

        if (onPath is not null)
        {
            message.AppendLine("已在当前进程的 PATH 中找到运行时：" + onPath);
            message.AppendLine("能被看到却依然加载失败，说明缺的是依赖链中的其它库，或位数不匹配");
            message.AppendLine("（x64 进程必须加载 x64 的 DLL）。请以内层异常为准，它指明了具体是哪个库。");
        }
        else if (nearby.Count > 0)
        {
            message.AppendLine("本机已经装好 GTK4 运行时，但它不在当前进程的 PATH 中：");
            foreach (var dir in nearby) message.AppendLine("    " + dir);
            message.AppendLine();
            message.AppendLine("这几乎总是意味着：运行时是刚装/刚改完 PATH 的，而启动本程序的终端、IDE 或");
            message.AppendLine("资源管理器在那之前就已启动 —— 环境变量只对之后新建的进程生效，");
            message.AppendLine("旧进程仍然持有旧的 PATH，所以「明明装了却还是找不到」。");
            message.AppendLine("任选一种方式解决：");
            message.AppendLine("    1. 重启发起启动的程序：F5 调试请完全关闭 IDE 再打开；");
            message.AppendLine("       双击 exe 启动则要重启 explorer.exe，或注销后重新登录。");
            message.AppendLine("    2. 或者本次启动临时带上（PowerShell）：");
            message.AppendLine("         $env:PATH = \"" + nearby[0] + ";$env:PATH\"");
        }
        else
        {
            message.AppendLine("本机未发现 GTK4 运行时。请先安装（Windows 上建议走 MSYS2，");
            message.AppendLine("比 gvsbuild 的 GitHub Releases 在国内网络下可靠得多）：");
            message.AppendLine("    - Windows：pacman -S mingw-w64-ucrt-x86_64-gtk4");
            message.AppendLine("      然后把 C:\\msys64\\ucrt64\\bin 加入 PATH");
            message.AppendLine("    - Debian / Ubuntu：apt install libgtk-4-1");
            message.AppendLine("    - Fedora：dnf install gtk4");
            message.AppendLine("    - macOS：brew install gtk4");
        }

        message.Append("内层异常的 Message 会指明具体是哪个库加载失败。");
        return message.ToString();
    }

    /// <summary>在当前进程的 PATH 各目录里找原生库，返回命中的目录。</summary>
    static string? FindOnProcessPath()
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path)) return null;

        foreach (var raw in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var dir = raw.Trim();
            if (dir.Length == 0) continue;
            if (File.Exists(Path.Combine(dir, Gtk4NativeLibrary))) return dir;
        }

        return null;
    }

    /// <summary>在常见的安装落点里找原生库，返回命中的目录（仅 Windows 上探测）。</summary>
    static List<string> FindInWellKnownLocations()
    {
        var found = new List<string>();
        if (!OperatingSystem.IsWindows()) return found;

        string[] candidates =
        [
            @"C:\msys64\ucrt64\bin",
            @"C:\msys64\mingw64\bin",
            @"C:\gtk\bin",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GTK4", "bin"),
        ];

        foreach (var dir in candidates)
        {
            if (File.Exists(Path.Combine(dir, Gtk4NativeLibrary))) found.Add(dir);
        }

        return found;
    }

    Task<bool> IBlockingLifeCycle.RunMessageLoop(IVirtualView mainView, Action? onRunning)
    {
        using var continuations=MxuiDispatcherBase.EnterSynchronizationContext(MxuiApplication.SharedApplication?.Dispatcher);

        // 走非泛型 ViewHandler 的可空 PlatformView：IViewHandler.PlatformView 转发到泛型基类那个
        // `?? throw` 的属性，handler 已装配但平台视图尚未建好时会抛而不是返回 null。
        var platformView = (mainView.Handler as ViewHandler)?.PlatformView;
        if (platformView is null) return Task.FromResult(false);
        if (platformView.View is not GtkWindow window) return Task.FromResult(false);

        var application = _application;
        if (application is null) return Task.FromResult(false);

        // 顺序约束（实测得出，非文档推测）：窗口只能在 GApplication::startup 之后加入窗口列表。
        // 若在 Run() 之前直接 AddWindow，GTK4 会报
        //   Gtk-CRITICAL: New application windows must be added after the GApplication::startup signal has been emitted.
        // 窗口不会被计入窗口列表，紧接着 g_application_run 因为"没有窗口可持有"立即返回，
        // 整个程序无输出静默退出（exit code 0）—— 这是本桥接最容易误判成"已跑通"的失败模式。
        var held = false;
        GtkWindow? startupWindow = window;
        application.OnStartup += (_, _) =>
        {
            application.Hold(); held = true; // Core decides shutdown, including Never and transient zero-window handoffs.
            if (MxuiApplication.SharedApplication is { } app && Gtk.Settings.GetDefault() is { } settings)
                StartNativeTheme(app, settings);
            _running = true; _mainWindow = startupWindow;
            if (startupWindow is not null) application.AddWindow(startupWindow);
            startupWindow = null;
        };

        // 同样必须处理 activate，否则 GLib-GIO 报
        //   Your application does not implement g_application_activate() and has no handlers connected to the 'activate' signal.
        // 上屏动作因此放在这里，而不是 Run() 之前 —— 那正是上面那条 CRITICAL 的根因。
        application.OnActivate += (_, _) =>
        {
            if (ReferenceEquals(_mainWindow, window) && mainView is IWindow sizing)
            {
                WindowHandler.ShowPrepared(window, sizing, activate: true);
                return;
            }
            _mainWindow?.Present();
        };

        if (onRunning is not null)
        {
            // GTK4 没有 GTK3 的 GtkWidget:realized 之后"窗口已上屏"的更贴切信号；
            // widget 首次 map（真正进入场景图）才是 OnRunning 的语义位置。
            // 该回调只触发一次，触发后立即退订。
            GObject.SignalHandler<Widget>? mapped = null;
            mapped = (sender, args) =>
            {
                if (mapped is not null) window.OnMap -= mapped;
                onRunning.Invoke();
            };
            window.OnMap += mapped;
        }

        // 阻塞直至最后一个窗口被关闭/移除，这正是 RunMessageLoop 的退出条件。
        // 传 argv[0] 是 GApplication 的惯例：它要据此解析自己的命令行选项，
        // 传空数组在部分 GLib 版本上会被当成 argc=0 处理，行为随版本而异。
        try { application.Run(new[] { Environment.ProcessPath ?? "mxui-gtk4" }); }
        finally
        {
            _running = false; _mainWindow = null;
            if (held) application.Release();
        }

        // 这里不再调 RemoveWindow()：g_application_run 返回时 shutdown 信号已发出，
        // 生命周期已经结束，此时再改窗口列表没有意义；随后 OnStopped 会直接释放 application。
        return Task.FromResult(true);
    }

    Task<bool> IApplicationLifeCycle.OnStopping() => Task.FromResult(true);

    private void StartNativeTheme(IMxuiApplication app, Gtk.Settings settings)
    {
        if (_modernTheme is not null || _theme is not null) return;
        if (Gtk.Functions.GetMajorVersion() > 4 || Gtk.Functions.GetMinorVersion() >= 20)
        {
            _modernTheme = new(app, settings);
            return;
        }

        _themeSettings = settings;
        _theme = new(app, 4, () => settings.GtkThemeName ?? "Adwaita", () => settings.GtkApplicationPreferDarkTheme,
            (name, dark) => { if (settings.GtkThemeName != name) settings.GtkThemeName = name; if (settings.GtkApplicationPreferDarkTheme != dark) settings.GtkApplicationPreferDarkTheme = dark; });
        _themeNotify = (_, args) => { if (args.Pspec?.GetName() is "gtk-theme-name" or "gtk-application-prefer-dark-theme") _theme?.SettingsChanged(); };
        settings.OnNotify += _themeNotify;
    }

    Task<bool> IApplicationLifeCycle.OnStopped()
    {
        if (_themeNotify is { } notify && _themeSettings is { } settings) settings.OnNotify -= notify;
        _themeNotify = null; _themeSettings = null;
        _theme?.Dispose(); _theme = null;
        _modernTheme?.Dispose(); _modernTheme = null;
        // 主循环已退出，此时释放 Gtk.Application 是安全的。
        _application?.Dispose();
        _application = null;
        if (_ownsMainContext)
        {
            _ownsMainContext = false;
            GLib.MainContext.Default().Release();
        }
        return Task.FromResult(true);
    }

    /// <summary>
    /// 请求 Gtk.Application 退出。由窗口登记册在"按 <see cref="AppExitMode"/> 该收摊了"时调用。
    /// </summary>
    /// <remarks>
    /// <para>
    /// GTK4 是阻塞式平台，但入口比 GTK3 重一层：主循环由 <c>Gtk.Application</c>
    /// <b>实例</b>驱动（<c>Gio.Application.Run</c>），所以退出也必须找那个实例，
    /// 不能用静态入口。<c>Gtk.Application.Quit()</c> 会让 <c>Run()</c> 返回，
    /// 于是 <c>RunMessageLoop</c> 返回，关闭序列在调用方线性走完。
    /// </para>
    /// <para>
    /// <b>本方法的调用时机保证 <c>_application</c> 非空</b>：登记册只在窗口真的关掉之后
    /// 才请求退出，而那时 <c>RunMessageLoop</c> 必然已经跑过（它才是真正持有窗口的地方），
    /// 也就必然经过 <c>OnStarting</c> 创建过实例。所以这里的 null 判断是防御性的，
    /// 覆盖"启动还没走到 RunMessageLoop 就被请求关闭"这一种边界。
    /// </para>
    /// <para>
    /// 容器 / 无 session bus 环境下 <c>Run()</c> 可能已经因注册失败提前返回，
    /// 此时 <c>Quit()</c> 是空操作 —— 符合幂等要求，不需要额外检测。
    /// </para>
    /// </remarks>
    void IApplicationLifeCycle.RequestShutdown()
    {
        _application?.Quit();
    }
}
