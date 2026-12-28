namespace MicroSugar.Mxui.Wasm;

// WASM 是接管式生命周期平台（IHostedLifeCycle）：
// Use/Build 声明 mxui.js 依赖，RunAsync 自动等待模块加载后，
// StartApplication() 创建 DOM 元素并激活主视图，
// 应用绑定文档的生命周期。最终 pagehide 触发关闭序列，浏览器负责销毁运行时。
// 文档关闭时仍保持 Main 挂起，避免 .NET 退出与尚在排队的原生回调竞争。
public class ApplicationLifeCycle : IHostedLifeCycle, IApplicationStateLifeCycle, IApplicationInitializationProvider
{
    private readonly string _moduleUrl;
    public ApplicationLifeCycle(string moduleUrl = "/Mxui.Wasm/mxui.js") => _moduleUrl = moduleUrl;
    public IEnumerable<ApplicationInitialization> GetInitializations()
    { yield return WasmApplicationRegistration.CoreInitialization(_moduleUrl); }
    public IApplicationStateSource ApplicationStateSource { get; } = new WasmApplicationStateSource();
    /// <summary>
    /// 持续承载 Main；文档丢弃时由浏览器整体释放该运行时。
    /// </summary>
    /// <remarks>
    /// <b>为什么不能按 IHostedLifeCycle 的字面"启动后立即返回"来实现</b>：
    /// WASM 没有自己的消息队列 —— 消息循环就是浏览器的事件循环，平台"接管"的
    /// 唯一表现是"Main 别返回"。而 .NET WASM 里 Main 一返回，运行时立刻退出
    /// （dotnet.run() 的语义，退出码 0），此后 JS 再回调进 C# 一律抛
    /// "Assert failed: .NET runtime already exited with 0" —— 窗口 resize 之类的
    /// 事件回调全部变成死代码，表现就是"浏览器怎么缩放，布局都不动"。
    /// 所以 Main 必须保持挂起。文档丢弃时只执行同步关闭回调，不再完成这个 Task：
    /// Main 的异步退出会把 Emscripten keepalive 计数清零，而排队的 safeSetTimeout
    /// 仍可能执行并触发 runtimeKeepalivePop 断言。浏览器销毁文档即可释放整个运行时。
    /// </remarks>
    readonly TaskCompletionSource<bool> _documentLifetime =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    Action? _onDocumentDiscard;
    IMxuiApplication? _themeApplication;
    EventHandler? _onThemeChanged;
    int _themeLease;

    public Task<bool> OnStarting()
    {
        if (_themeLease == 0 && MxuiApplication.SharedApplication is { } app)
        {
            _themeApplication = app;
            try
            {
                _themeLease = DomApiInterop.BeginApplicationColorScheme(ColorScheme(app));
                _onThemeChanged = (_, _) =>
                {
                    void Apply()
                    {
                        if (ReferenceEquals(_themeApplication, app) && _themeLease != 0)
                            DomApiInterop.SetApplicationColorScheme(_themeLease, ColorScheme(app));
                    }
                    if (app.Dispatcher.IsInvokeRequired) app.Dispatcher.Invoke(Apply); else Apply();
                };
                app.RequestedThemeVariantChanged += _onThemeChanged;
            }
            catch { ReleaseTheme(); throw; }
        }
        return Task.FromResult(true);
    }

    // CSS resolves light/dark against the live browser preference for Default;
    // manual app overrides do not alter the system preference provider.
    static string ColorScheme(IMxuiApplication app) => Equals(app.RequestedThemeVariant, ThemeVariant.Default)
        ? "light dark" : Equals(app.ActualThemeVariant, ThemeVariant.Dark) ? "dark" : "light";
    void ReleaseTheme()
    {
        var app = _themeApplication; _themeApplication = null;
        if (app is not null && _onThemeChanged is not null) app.RequestedThemeVariantChanged -= _onThemeChanged;
        _onThemeChanged = null;
        var lease = _themeLease; _themeLease = 0;
        if (lease != 0) DomApiInterop.EndApplicationColorScheme(lease);
    }
    public Task<bool> OnStopped() { ReleaseTheme(); return Task.FromResult(true); }

    public Task<bool> OnStopping() => Task.FromResult(true);

    /// <summary>
    /// 空实现 —— 浏览器里没有"由应用发起的退出"这回事。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 契约文档里说的"单窗口平台实现成空方法是正确的"，最纯粹的例子就是这里：
    /// 页面的生命周期掌握在用户手里（关标签页 / 导航走 / 刷新），JS 侧除了
    /// <c>window.close()</c>（只能关脚本自己开的窗口）之外<b>没有任何</b>请求退出的手段，
    /// 所以没有可写的实现。
    /// </para>
    /// <para>
    /// 登记册的判定在 Wasm 上也近乎不会走到这里：单窗口平台上
    /// <c>IsMultiWindowSupported</c> 为 false，主窗口一关就等于应用结束，
    /// 浏览器最终发非缓存的 pagehide —— 那条路径（见 <c>StartApplication</c> 里的注册）
    /// 已经把关闭序列走完了，这里再做事反而会重复。
    /// </para>
    /// <para>
    /// 保持成有名字的空方法而不是删掉，是为了让"这个平台就是这样"这件事可读 ——
    /// 缺方法看起来像忘了写，空方法看起来像想过了。
    /// </para>
    /// </remarks>
    void IApplicationLifeCycle.RequestShutdown()
    {
        // 浏览器负责结束文档；最终 pagehide 执行关闭序列。
    }

    public async Task<bool> StartApplication(IVirtualView mainView, ApplicationShutdownCallbacks callbacks)
    {
        if (mainView is null) return false;

        // 主窗口使用 document.body 作为根容器
        var body = DomApiInterop.Body;
        WasmContext.MainWindowElement = body;
        WasmContext.ShutdownCallbacks = callbacks;

        // The window handler owns title/body hosting. Replacing body here after
        // handler construction would detach its live containers and canvases.
        if (mainView is IWindow iw)
        {
            iw.Handler?.UpdateValue(nameof(IWindow.Content));
        }

        // 触发 OnShown / OnLoaded
        if (mainView is IWindow windowView)
        {
            windowView.OnShown(EventArgs.Empty);
            windowView.OnLoaded();

            // 平台就绪（契约见 IPlatformInitialized）：内容已 AppendChild 进 document.body，
            // DOM 元素自此 isConnected（浏览器量得出尺寸的前提）。
            // **先补一次失效、再报** —— 顺序是契约的一半：InvalidateMeasure() 会当场跑完
            // 一整趟布局，所以处理器里读到的 DesiredSize / LayoutRect 已是新值；先报后测等于白报。
            windowView.InvalidateMeasure();
            windowView.OnPlatformInitialized();
        }

        // pagehide 不可取消。进入往返缓存时不停止应用；真正丢弃文档时
        // 释放应用资源，但让浏览器销毁运行时，不在关闭中异步退出 Main。
        _onDocumentDiscard = () =>
        {
            try { callbacks.OnStopping?.Invoke(); }
            finally { callbacks.OnStopped?.Invoke(); }
        };
        DomApiInterop.OnDocumentDiscard(_onDocumentDiscard);

        // 消息循环已运转（浏览器事件循环）—— 触发 OnRunning
        callbacks.OnRunning?.Invoke();
        DomApiInterop.NotifyApplicationReady();

        // 交回生命周期句柄而不是 Task.FromResult(true)：见字段注释。
        return await _documentLifetime.Task;
    }
}
