using MicroSugar.Mxui.Contexts;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui;

public abstract partial class MxuiApplication : IMxuiApplication, IFontRegistryProvider, IApplicationStateHost, ISystemUiPreferencesHost, IApplicationMainViewHost, IExternalOpenHost, IDrawingUiPreferencePolicyHost, IDrawingMotionPolicyHost, IPickedFileBookmarkHost
{
    /// <summary>Configure shared application services before service creation and startup.
    /// Use extension methods such as UseLocalization here, once for every platform.
    /// Host UseExtension callbacks run afterwards and can override individual options.
    /// Do not create views, start native work, or call Build from this hook.</summary>
    protected virtual void OnConfigureApplication(ApplicationBuilder builder) { }
    internal void ConfigureApplication(ApplicationBuilder builder) => OnConfigureApplication(builder);

    public FontRegistry Fonts { get; } = new();
    public DrawingResourceDictionary Resources { get; } = new();
    public DrawingStyleCollection Styles { get; } = new();
    public DrawingDataTemplateCollection DataTemplates { get; } = new();
    private ThemeVariant _requestedThemeVariant = ThemeVariant.Default;
    public event EventHandler? RequestedThemeVariantChanged;
    /// <summary>Requests the application theme. Default follows the system light or dark setting.</summary>
    /// <remarks>Read <see cref="ActualThemeVariant"/> for the resolved value. A subtree may override this request.</remarks>
    public ThemeVariant RequestedThemeVariant
    {
        get => _requestedThemeVariant;
        set
        {
            if (value is null) throw new ArgumentNullException(nameof(value));
            if (_requestedThemeVariant.Equals(value)) return;
            _requestedThemeVariant = value;
            RequestedThemeVariantChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    public ThemeVariant ActualThemeVariant => RequestedThemeVariant.Equals(ThemeVariant.Default)
        ? SystemTheme.GetCurrentTheme() == MicroSugar.Mxui.SystemTheme.Dark ? ThemeVariant.Dark : ThemeVariant.Light
        : RequestedThemeVariant;

    public bool TryFindResource(object key, out object? value)
    {
        if (Resources.TryFindResource(key, ActualThemeVariant.Key, out value)) return true;
        for (var index = Styles.Count - 1; index >= 0; index--)
            if (Styles[index].Resources?.TryFindResource(key, ActualThemeVariant.Key, out value) == true) return true;
        value = null; return false;
    }
    public MxuiApplication()
    {
        // 指针监控服务要往指针快照服务里写读数，所以在这里接线而不是字段初始化器里 ——
        // 依赖关系写在构造体里一眼能看见，不依赖字段声明顺序。
        //
        // 这里**不再**下发 Mxui 兜底 SynchronizationContext：兜底归 dispatcher 自带
        // （见 SynchronizationContextDispatcher 的注入构造）。应用构造时写一个全局单例
        // 会让"线程上装着的兜底"与"当前的 Default"分家，也会给 dispatcher 强加一条
        // "必须先构造 MxuiApplication"的隐式前提。
        _pointerMonitor = new PointerMonitorService(_pointerState);
        _applicationState = new ApplicationStateService(OnError);
        _systemUiPreferences = new SystemUiPreferencesService(OnError);
        _externalOpen = new ExternalOpenService(() => Dispatcher.IsInvokeRequired);
        FileDialogs = new ApplicationFileDialogService(this);
        MessageBoxes = new ApplicationMessageBoxService(this);
        StopPlatformServices();
    }

    /// <summary>
    /// 全局共享应用上下文，借鉴 Android Application.Context / iOS UIApplication.Shared 模式。
    /// 由 ApplicationBuilder.Build() 设置。MxObject 构造函数从这里取 ViewHandlerProvider
    /// 装配 Handler，从而支持 new Window()/new Button() 直接产出已绑定平台控件的实例。
    /// </summary>
    public static IMxuiApplication SharedApplication { get; internal set; } = default!;

    /// <summary>
    /// SharedApplication 是否已就绪（非 null 且 ViewHandlerProvider 已装配）。
    /// 用于库代码 / 设计器 / 单元测试在不确定初始化状态时安全探测，避免抛异常。
    /// 注意：在并发场景下存在 TOCTOU（check-then-act），UI 框架单线程初始化路径下无影响。
    /// </summary>
    public static bool IsInitialized => SharedApplication?.ViewHandlerProvider is not null;

    // Handler 容器：应用级唯一，且是全框架唯一能挂接子 Provider 的类型
    // （见 MicroSugar.Mxui.Contexts.ViewHandlerService 的类型注释）。
    // 所以这里有两个面：对外只读的 ViewHandlerProvider（解析用），
    // 对内的 ViewHandlerService（装配子链用）。
    // 不加 readonly 是给 ReplaceViewHandlerService 留的 —— 换容器是宿主/测试的合法动作，
    // 而"从链上摘子项"不是（子链只增不减，要回到干净状态就换一个新容器）。
    ViewHandlerService _viewHandler = new();
    public IViewHandlerProvider ViewHandlerProvider => _viewHandler;

    /// <summary>
    /// 应用的主 Handler 容器。<b>只有它</b>能挂接子 Provider（<c>AppendViewHandlerProvider</c>）。
    /// 之所以不公开：往链上挂东西应当只发生在装配点
    /// （<c>ApplicationBuilder.Build()</c> 与宿主 / 测试夹具）。
    /// </summary>
    internal ViewHandlerService ViewHandlerService => _viewHandler;

    private IApplicationLifeCycle _lifeCycle = default!;
    private readonly ApplicationStateService _applicationState;
    private readonly SystemUiPreferencesService _systemUiPreferences;
    private readonly ExternalOpenService _externalOpen;
    public IExternalOpen ExternalOpen => _externalOpen;
    public IPickedFileBookmarkProvider? PickedFileBookmarks { get; internal set; }
    private DrawingUiPreferencePolicy _drawingUiPreferencePolicy;
    private bool _drawingAnimationsEnabled = true;
    public event EventHandler? DrawingAnimationsEnabledChanged;
    public bool DrawingAnimationsEnabled
    {
        get => _drawingAnimationsEnabled;
        set { if (_drawingAnimationsEnabled == value) return; _drawingAnimationsEnabled = value; DrawingAnimationsEnabledChanged?.Invoke(this, EventArgs.Empty); }
    }
    public event EventHandler? DrawingUiPreferencePolicyChanged;
    public DrawingUiPreferencePolicy DrawingUiPreferencePolicy
    {
        get => _drawingUiPreferencePolicy;
        set { if ((value & ~DrawingUiPreferencePolicy.All) != 0) throw new ArgumentOutOfRangeException(nameof(value));
            if (value == _drawingUiPreferencePolicy) return; _drawingUiPreferencePolicy = value; DrawingUiPreferencePolicyChanged?.Invoke(this, EventArgs.Empty); }
    }
    internal void AttachExternalOpenProvider(IExternalOpenProvider? provider) => _externalOpen.Provider = provider;
    public ISystemUiPreferences SystemUiPreferences => _systemUiPreferences;
    internal void AttachSystemUiPreferencesProvider(ISystemUiPreferencesProvider? provider) => _systemUiPreferences.Attach(provider);
    public IApplicationState ApplicationState => _applicationState;
    public IApplicationLifeCycle LifeCycle
    {
        get => _lifeCycle;
        internal set
        {
            if (_runActive != 0) throw new InvalidOperationException("Cannot replace LifeCycle while the application is running.");
            _applicationState.Attach((value as IApplicationStateLifeCycle)?.ApplicationStateSource);
            _lifeCycle = value;
        }
    }

    readonly MxuiDispatcherService _dispatcher = new();
    public IMxuiDispatcher Dispatcher => _dispatcher;

    // 屏幕服务：实例从构造起就存在（永不 null），桥接层的实现由 Build() 挂进来。
    // 这样"还没 Build()" / "忘了 UseDisplays" 都只表现为 IsSupported=false + 空列表，
    // 而不是调用点上的 NullReferenceException。
    readonly DisplayService _displays = new();

    /// <inheritdoc />
    public IDisplayProvider Displays => _displays;

    // 系统主题服务：与 _displays 同一条兜底规则。
    readonly ThemeService _systemTheme = new();

    /// <inheritdoc />
    public ISystemThemeProvider SystemTheme => _systemTheme;

    // 系统剪切板服务：与 _displays 同一条兜底规则 —— 实例从构造起就存在（永不 null）。
    // 没接上时 IsSupported=false、读写返回 false/null（不抛）。
    // 虚拟对象旧入口（Clipboard.Shared）已于 2026-09-29 移除 —— 本属性是唯一入口。
    readonly ClipboardService _clipboard = new();

    /// <inheritdoc />
    public IClipboardProvider Clipboard => _clipboard;

    // OS 级拖放服务：与 _clipboard 同一条兜底规则 —— 不注册 Provider 时 IsSupported=false，桥不接原生拖放。
    readonly DragDropService _dragDrop = new();

    /// <inheritdoc />
    public IDragDropProvider DragDrop => _dragDrop;

    // 键盘查询服务：与 _displays 同一条兜底规则 —— 实例从构造起就存在（永不 null）。
    // 无事件、无监听器生命周期（查询是纯读数；按键事件走 Window.OnKeyDown 路由通道），
    // 所以 KeyboardService 没有 SyncWatching 那套东西，只剩兜底。
    readonly KeyboardService _keyboard = new();

    /// <inheritdoc />
    public IKeyboardProvider Keyboard => _keyboard;

    // 全局指针状态服务：与 _displays 同一条兜底规则 —— 实例从构造起就存在（永不 null）。
    // 事件通道（视图本地坐标）不需要桥接层挂任何实现：平台侧的指针事件转发由各 PanelHandler
    // 直接调用 UpdateFromPointerEvent / UpdateFromGestureEvent。
    readonly PointerStateService _pointerState = new();

    /// <inheritdoc />
    public IPointerStateProvider PointerState => _pointerState;

    // 全局指针监控服务（跨应用持续监控）：与 _systemTheme 同一条兜底规则。
    // 平台实现由 ApplicationBuilder.UsePointerMonitor<T>() 注册，Build() 时挂进来。
    // 做不到的平台也注册一个 Mode = None 的实现 —— "写出来"表示这一位被审过。
    readonly PointerMonitorService _pointerMonitor;

    /// <inheritdoc />
    public IPointerMonitorProvider PointerMonitor => _pointerMonitor;

    // 窗口登记册：与 _displays 同一条兜底规则 —— 实例从构造起就存在（永不 null）。
    // 注意它**不需要**桥接层挂任何实现（登记册全是 Core 自己的策略，见 WindowManager 的注释），
    // 所以这里没有对应的"AttachProvider"，唯一需要外部告知的是"本平台支不支持多窗口"。
    readonly WindowManager _windows = new();

    /// <inheritdoc />
    public IWindowManager Windows => _windows;

    // 控件族能力注册表：与 _displays 同一条兜底规则 —— 实例从构造起就存在（永不 null）。
    // 表在构造时就由 CapabilityDefaults 铺满兜底，宿主注册只是替换其中某个键的值；
    // 于是"没注册"表现为 IsSupported=false + 安全返回值，而不是调用点上的 NRE。
    // 注册只发生在 Build() 内；Build() 之后本表只读（见 CapabilityRegistry 的时序说明）。
    //
    // 装配点刻意是 CapabilityRegistry 而不是 ICapabilityRegistry：
    // Register 是 internal 的装配入口，不该从对外只读的属性暴露出去。
    readonly CapabilityRegistry _capabilities = new();

    /// <inheritdoc />
    public ICapabilityRegistry Capabilities => _capabilities;

    /// <summary>
    /// 装配用的注册表本体。<c>ApplicationBuilder.Build()</c> 是唯一的调用点。
    /// 之所以不公开：往表里写应当只发生在装配期（同 <see cref="ViewHandlerService"/> 的立场）。
    /// </summary>
    internal CapabilityRegistry CapabilityRegistry => _capabilities;

    /// <summary>
    /// 窗口全部关闭时的自动退出策略。
    ///
    /// <para>
    /// 默认 <see cref="AppExitMode.OnMainWindowClosed"/>：主窗口关闭即收尾 ——
    /// 这是绝大多数桌面应用的心智模型。想改成"活到最后一个窗口关闭"
    /// （常驻挂件等）或"永不自动退出"（托盘应用）就改写这个属性。
    /// 见 <see cref="AppExitMode"/> 各取值的适用场景。
    /// </para>
    ///
    /// <para>
    /// <b>取值随时可改</b>：判定发生在"窗口关闭之后"那一刻，读的是当时的值，
    /// 所以在运行时动态切换是生效的（比如"进入设置向导期间临时改为不退"）。
    /// </para>
    /// </summary>
    public AppExitMode ExitMode
    {
        get => _windows.ExitMode;
        set
        {
            if (_windows.ExitMode == value) return;
            _windows.ExitMode = value;
            if (_mainViewReady) _windows.EvaluateExit();
        }
    }

    /// <inheritdoc />
    public void Shutdown()
    {
        if (!_mainViewReady) return;
        var version = _runVersion;
        void Close()
        {
            if (_mainViewReady && version == _runVersion) _windows.Shutdown(force: true);
        }
        if (System.Threading.Thread.CurrentThread.ManagedThreadId == _mainViewThread) Close();
        else _ = RequestExitAsync();

        async Task RequestExitAsync()
        {
            // OnStopping may join the caller. Never wait for the UI queue on that thread.
            try { await Dispatcher.InvokeAsync(Close).ConfigureAwait(false); }
            catch (Exception error) { OnError(error); }
        }
    }

    /// <inheritdoc />
    public bool TryShutdown()
    {
        if (!_mainViewReady) return false;
        if (System.Threading.Thread.CurrentThread.ManagedThreadId != _mainViewThread)
            throw new InvalidOperationException("TryShutdown requires the UI thread. Use Dispatcher.InvokeAsync.");
        return _windows.Shutdown(force: false);
    }

    /// <summary>
    /// 挂上 / 摘下桥接层的屏幕实现。只由 <c>ApplicationBuilder.Build()</c> 调用。
    /// </summary>
    internal void AttachDisplayProvider(IDisplayProvider? provider) => _displays.Attach(provider);
    internal void AttachSystemThemeProvider(ISystemThemeProvider? provider) => _systemTheme.Attach(provider);
    internal void AttachClipboardProvider(IClipboardProvider? provider) => _clipboard.Attach(provider);
    internal void AttachDragDropProvider(IDragDropProvider? provider) => _dragDrop.Attach(provider);
    internal void AttachKeyboardProvider(IKeyboardProvider? provider) => _keyboard.Attach(provider);
    internal void AttachPointerMonitorProvider(IPointerMonitorProvider? provider) => _pointerMonitor.Attach(provider);
    internal void AttachDispatcherProvider(IMxuiDispatcher? provider) => _dispatcher.Attach(provider);

    /// <summary>
    /// 换掉整个 Handler 容器，返回被换下的那个。只由 <c>ApplicationBuilder</c> 的装配路径
    /// 与宿主 / 测试夹具调用。
    ///
    /// <para>
    /// <b>为什么是"换容器"而不是"从链上摘子项"</b>：容器的子链只增不减 ——
    /// 它是装配期累积的产物，"回到干净状态"的正确做法是换一个新容器，
    /// 而不是逆向拆一个已经装配好的链。这也正是调用方需要的语义：
    /// 它们要的是"还原成应用本来的解析器"，而不是"摘掉某一个子桥"。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不接受 <c>null</c></b>（与上面那批 <c>Attach*</c> 不同，它们的 <c>null</c>
    /// 表示"摘掉"）：它是 <see cref="MxObject"/> 构造的硬依赖，
    /// <see cref="IsInitialized"/> 也依赖它恒非 null —— "没有容器"不是一个合法状态。
    /// </para>
    /// </summary>
    internal ViewHandlerService ReplaceViewHandlerService(ViewHandlerService service)
    {
        var previous = _viewHandler;
        _viewHandler = service ?? throw new ArgumentNullException(nameof(service));
        return previous;
    }

    /// <summary>
    /// 装配窗口登记册的收尾动作。只由 <c>ApplicationBuilder.Build()</c> 调用。
    ///
    /// <para>
    /// 只告知一件事：本平台支不支持多窗口（Core 自己判断不了，只有平台宿主知道）。
    /// "该退出了"时调什么<b>不在这里接</b> —— 那要等 <see cref="RunAsync()"/>，
    /// 因为此刻 <c>LifeCycle</c> 虽然已赋值，但启动流程还没走，接上去没有意义。
    /// </para>
    /// </summary>
    internal void AttachWindowManager(bool multiWindowSupported)
        => _windows.MultiWindowSupported = multiWindowSupported;


    private IVirtualView _mainView = default!;
    public IVirtualView MainView
    {
        get => _mainView;
        set
        {
            if (_runActive != 0 && !ReferenceEquals(value, _mainView))
                throw new InvalidOperationException("Use TryReplaceMainWindow or ReplaceMainContent while the application is running.");
            _mainView = value;
        }
    }
    public ITrayIcon? TrayIcon { get; private set; }
    int _runActive;
    private long _runVersion;
    private ApplicationInitializationPlan _initializations = ApplicationInitializationPlan.Empty();
    internal void AttachInitializationPlan(ApplicationInitializationPlan plan)
    {
        if (_runActive != 0) throw new InvalidOperationException("Cannot replace initialization while the application is running.");
        _initializations = plan;
    }

    protected abstract Task<bool> OnStarting();

    /// <summary>
    /// 创建主程序入口
    /// </summary>
    /// <returns></returns>
    protected abstract Task<IVirtualView?> OnCreating();

    /// <summary>
    /// 创建应用级托盘图标。返回 null 表示此应用不使用托盘。
    /// 托盘不属于主窗口，因此主窗口隐藏时仍会继续存在。
    /// </summary>
    protected virtual ITrayIcon? OnCreatingTray() => null;

    protected abstract Task<bool> OnStopping();
    protected abstract Task<bool> OnStopped();

    /// <summary>
    /// 消息队列已开始运转后触发（运行在 UI 线程）。
    /// 默认空实现。子类可重写以启动后台服务、托盘图标、首屏预加载等。
    /// </summary>
    protected virtual void OnRunning() { }

    /// <summary>
    /// 平台运行过程中抛出未捕获异常时触发。
    /// 默认空实现（吞掉异常，由平台自身后续处理）。
    /// 子类可重写以做集中日志 / 上报 / 决定是否传播。
    /// </summary>
    protected virtual void OnError(Exception ex) { }


    public Task<bool> RunAsync() => RunAsync(CancellationToken.None);

    /// <summary>Cancellation applies to initialization/startup, not to an already running native application.</summary>
    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        if (System.Threading.Interlocked.CompareExchange(ref _runActive, 1, 0) != 0)
            throw new InvalidOperationException("The application is already running.");
        var runVersion = System.Threading.Interlocked.Increment(ref _runVersion);
        _mainViewReady = false;
        _windows.BeginRun();
        var hostedRunning = false;
        var hostedStopping = Task.CompletedTask;
        var stoppingRequested = false;
        var stoppedRequested = false;
        async Task StopHostedAsync()
        {
            try
            {
                try { await OnStopping(); }
                finally { _initializations.Release(OnError); }
                if (LifeCycle is not null) await LifeCycle.OnStopping();
            }
            catch (Exception error) { OnError(error); }
        }
        try
        {
            await _initializations.ExecuteAsync(this, ApplicationInitializationStage.BeforePlatform, cancellationToken);
            // Platform preparation precedes optional feature initialization and application callbacks.
            if (LifeCycle is not null)
                if (!await ApplicationInitializationExecution.ExecuteResultAsync(LifeCycle is IBlockingLifeCycle, LifeCycle.OnStarting, Dispatcher)) return false;

            await _initializations.ExecuteAsync(this, ApplicationInitializationStage.AfterPlatform, cancellationToken);
            ActivatePlatformServices();
            var result = await ApplicationInitializationExecution.ExecuteResultAsync(LifeCycle is IBlockingLifeCycle, OnStarting, Dispatcher);
            if (!result) return false;
            cancellationToken.ThrowIfCancellationRequested();

            // 创建主视图
            var mainView = await ApplicationInitializationExecution.ExecuteResultAsync(LifeCycle is IBlockingLifeCycle, OnCreating, Dispatcher);
            if (mainView is null) return false;

            _mainView = mainView;
            TrayIcon = OnCreatingTray();

            // 窗口登记册接管生命周期收尾：把"该退出了"的动作接到生命周期的 RequestShutdown 上。
            // 在这里接（而不是 Build() 里）是因为此刻启动流程才真的走到"即将进入消息循环"，
            // 平台侧也才具备退出的条件。
            // 登记册只负责判定，真正让进程退出是生命周期的职责 —— 保持这条边界，
            // 换平台时只需要各桥实现 RequestShutdown，登记册一行都不用改。
            bool? shutdownResult = null;
            _windows.RequestShutdown = () =>
            {
                EndNestedWaits();
                // AppKit termination can end the process without returning from the native loop.
                // Complete managed cleanup first, and reuse its result if the loop does return.
                if (LifeCycle is IBlockingLifeCycle && System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX))
                {
                    _mainViewReady = false;
                    try
                    {
                        shutdownResult = ApplicationInitializationExecution.ExecuteResultAsync(true, RunShutdownSequence, Dispatcher)
                            .GetAwaiter().GetResult();
                    }
                    catch (Exception error) { shutdownResult = false; OnError(error); }
                }
                LifeCycle?.RequestShutdown();
            };

            // 主窗口如果是 Window（桌面平台都是），此刻登记进册。
            // 注意**不**在这里调 Show() —— 那是平台宿主的职责（各生命周期实现里自己做），
            // 这里只是"如果它已经是窗口，就先记上"；真正的登记主要发生在 Window.Show() 里。
            // 之所以还要这一下：某些平台的主窗口是由平台自己显示的（不走 Window.Show），
            // 不补这一下它就会缺席登记册，导致"关闭主窗口"判定不到。
            if (mainView is IWindow mainWindow)
            {
                // 先告知身份再登记：Register 需要据此记下"主窗口露过面了"。
                _windows.SetMainWindow(mainWindow);
                _windows.Register(mainWindow);
            }

            // 只恢复订阅者或显式请求需要的监听，不强制启动全部服务。

            // 按平台生命周期模型分支：
            //   IBlockingLifeCycle —— RunMessageLoop 阻塞直至消息队列退出，返回后做线性清理
            //   IHostedLifeCycle   —— StartApplication 立即返回，控制权交给平台，
            //                          应用层关闭序列通过 callbacks 在平台触发时回调
            switch (LifeCycle)
            {
                case IBlockingLifeCycle blocking:
                    {
                        result = await blocking.RunMessageLoop(mainView, () => RunMainViewReady(runVersion));
                        _mainViewReady = false;
                        if (!result)
                        {
                            DisposeTrayIcon();
                            return false;
                        }
                        // The native loop has exited: file I/O in OnStopping/OnStopped must
                        // resume on this UI thread without relying on that stopped loop.
                        return shutdownResult ?? await ApplicationInitializationExecution.ExecuteResultAsync(true, RunShutdownSequence, Dispatcher);
                    }
                case IHostedLifeCycle hosted:
                    var started = await hosted.StartApplication(mainView, new ApplicationShutdownCallbacks
                    {
                        OnRunning = () => { if (!stoppingRequested && !stoppedRequested) RunMainViewReady(runVersion); },
                        OnError = OnError,
                        // 保持与 RunShutdownSequence 相同的调用顺序：
                        // app 层 OnStopping → 平台层 OnStopping → 平台层 OnStopped → app 层 OnStopped
                        OnStopping = () =>
                        {
                            if (_runVersion != runVersion || _runActive == 0 || stoppingRequested || stoppedRequested) return;
                            stoppingRequested = true;
                            _mainViewReady = false;
                            // 必须在第一个 await 之前解除原生监听：平台可能紧接着发送 OnStopped。
                            StopPlatformServices();
                            hostedStopping = StopHostedAsync();
                        },
                        OnStopped = async () =>
                        {
                            if (_runVersion != runVersion || _runActive == 0 || stoppedRequested) return;
                            stoppedRequested = true;
                            _mainViewReady = false;
                            StopPlatformServices();
                            if (!stoppingRequested) _initializations.Release(OnError);
                            try
                            {
                                await hostedStopping;
                                if (LifeCycle is not null)
                                    await LifeCycle.OnStopped();

                                await OnStopped();
                            }
                            catch (Exception error) { OnError(error); }
                            finally
                            {
                                try { DisposeTrayIcon(); }
                                finally { System.Threading.Interlocked.Exchange(ref _runActive, 0); }
                            }
                        }
                    });
                    hostedRunning = started;
                    return started;

                default:
                    throw new InvalidOperationException($"Unsupported lifecycle type: {LifeCycle?.GetType().FullName}. Lifecycle must implement IBlockingLifeCycle or IHostedLifeCycle.");
            }
        }
        finally
        {
            if (!hostedRunning)
            {
                _mainViewReady = false;
                try { StopPlatformServices(); _initializations.Release(OnError); DisposeTrayIcon(); }
                finally { System.Threading.Interlocked.Exchange(ref _runActive, 0); }
            }
        }
    }

    // 阻塞式平台的关闭序列：在线性流程里依次触发 app / platform 两层的 OnStopping、OnStopped。
    private async Task<bool> RunShutdownSequence()
    {
        try
        {
            if (!await OnStopping()) return false;

            if (LifeCycle is not null)
            {
                StopPlatformServices();
                _initializations.Release(OnError);
                if (!await LifeCycle.OnStopping()) return false;
                if (!await LifeCycle.OnStopped()) return false;
            }

            return await OnStopped();
        }
        finally { StopPlatformServices(); DisposeTrayIcon(); }
    }

    internal void ActivatePlatformServices()
    {
        StartDialogSession();
        _externalOpen.Active = true;
        _applicationState.SetListeningEnabled(true);
        _systemUiPreferences.SetListeningEnabled(true);
        _displays.SetListeningEnabled(true);
        _systemTheme.SetListeningEnabled(true);
        _clipboard.SetListeningEnabled(true);
        _pointerMonitor.SetListeningEnabled(true);
    }

    // Dialogs still open when the application ends finish without a result, and waits inside events return.
    private void EndNestedWaits()
    {
        _windows.Modal.EndAll();
        (_dispatcher.NativeDispatcher as MxuiDispatcherBase)?.EndFrames();
    }

    private void StopPlatformServices()
    {
        _externalOpen.Active = false;
        // 一个 Provider 清理失败也要继续释放其他监听；不销毁注册方持有的 Provider。
        List<Exception>? errors = null;
        void Stop(Action action)
        {
            try { action(); }
            catch (Exception error) { (errors ??= new()).Add(error); }
        }
        Stop(StopDialogSession);
        Stop(EndNestedWaits);
        Stop(() => _pointerMonitor.SetListeningEnabled(false));
        Stop(() => _applicationState.SetListeningEnabled(false));
        Stop(() => _systemUiPreferences.SetListeningEnabled(false));
        Stop(() => _clipboard.SetListeningEnabled(false));
        Stop(() => _systemTheme.SetListeningEnabled(false));
        Stop(() => _displays.SetListeningEnabled(false));
        if (errors is not null)
        {
            try { OnError(new AggregateException("Platform service listener cleanup failed.", errors)); }
            catch { /* 错误报告不得掩盖启动异常或阻断清理。 */ }
        }
    }

    private void DisposeTrayIcon()
    {
        var tray = TrayIcon;
        TrayIcon = null;
        tray?.Dispose();
    }
}
