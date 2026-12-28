namespace MicroSugar.Mxui;

public class ApplicationBuilder
{
    private string? _platformKey;
    /// <summary>Compose a platform's native defaults once. Individual Use registrations after
    /// this call can override a service; another platform must use another builder.</summary>
    public ApplicationBuilder UsePlatform(string key, Action<ApplicationBuilder> configure)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Platform key is required.", nameof(key));
        if (configure is null) throw new ArgumentNullException(nameof(configure));
        if (_platformKey == key) return this;
        if (_platformKey is not null) throw new InvalidOperationException($"Platform '{_platformKey}' is already registered; cannot also register '{key}'.");
        configure(this);
        _platformKey = key;
        return this;
    }
    private readonly List<Action<Dictionary<Type, IApplicationBuilderExtension>>> _extensionRegistrations = new();
    private bool _building, _configurationScope;
    /// <summary>Record a statically typed configuration callback. At Build, application defaults
    /// run before these callbacks, in call order. Each Build uses fresh extension options;
    /// callbacks should only configure options, not perform startup or native work.</summary>
    public ApplicationBuilder UseExtension<TExtension>(Action<TExtension> configure)
        where TExtension : class, IApplicationBuilderExtension, new()
    {
        if (configure is null) throw new ArgumentNullException(nameof(configure));
        _extensionRegistrations.Add(extensions =>
        {
            if (!extensions.TryGetValue(typeof(TExtension), out var extension))
                extensions.Add(typeof(TExtension), extension = new TExtension());
            configure((TExtension)extension);
        });
        return this;
    }
    private Func<Localization.IPlatformSystemLanguageSource>? _systemLanguageFactory;
    public ApplicationBuilder UseSystemLanguage<T>() where T : Localization.IPlatformSystemLanguageSource, new()
        => UseSystemLanguage(static () => new T());
    public ApplicationBuilder UseSystemLanguage(Func<Localization.IPlatformSystemLanguageSource> factory)
    { _systemLanguageFactory = factory ?? throw new ArgumentNullException(nameof(factory)); return this; }
    private Func<MxuiApplication>? _appFactory;
    private Func<IApplicationLifeCycle>? _applicationLifeCycleFactory;
    private readonly List<ApplicationInitialization> _initializations = new();
    private Func<IMxuiDispatcher>? _dispatcherFactory;
    private Func<IDisplayProvider>? _displayProviderFactory;
    private Func<IClipboardProvider>? _clipboardProviderFactory;
    private Func<IFileDialogService>? _fileDialogServiceFactory;
    private Func<IMessageBoxService>? _messageBoxServiceFactory;
    private Func<IDragDropProvider>? _dragDropProviderFactory;
    private Func<IKeyboardProvider>? _keyboardProviderFactory;
    private Func<ISystemThemeProvider>? _themeProviderFactory;
    private Func<ISystemUiPreferencesProvider>? _uiPreferencesProviderFactory;
    private Func<IExternalOpenProvider>? _externalOpenProviderFactory;
    private Func<IPickedFileBookmarkProvider>? _bookmarkProviderFactory;
    public ApplicationBuilder UsePickedFileBookmarks(Func<IPickedFileBookmarkProvider> factory)
    { _bookmarkProviderFactory = factory ?? throw new ArgumentNullException(nameof(factory)); return this; }
    public ApplicationBuilder UsePickedFileBookmarks<T>() where T : IPickedFileBookmarkProvider, new()
        => UsePickedFileBookmarks(static () => new T());
    private DrawingUiPreferencePolicy _drawingUiPreferencePolicy;
    public ApplicationBuilder UseDrawingAnimations(bool enabled = true) => UseExtension<DrawingMotionConfiguration>(options => options.Enabled = enabled);
    public ApplicationBuilder UseDrawingRoundedCorners(bool enabled = true) => UseExtension<DrawingVisualConfiguration>(options => options.RoundedCornersEnabled = enabled);
    public ApplicationBuilder UseDrawingEffects(bool enabled = true) => UseExtension<DrawingVisualConfiguration>(options => options.EffectsEnabled = enabled);
    public ApplicationBuilder UseDrawingUiPreferences(DrawingUiPreferencePolicy policy = DrawingUiPreferencePolicy.All)
    { if ((policy & ~DrawingUiPreferencePolicy.All) != 0) throw new ArgumentOutOfRangeException(nameof(policy)); _drawingUiPreferencePolicy = policy; return this; }
    public ApplicationBuilder UseExternalOpen(Func<IExternalOpenProvider> factory)
    { _externalOpenProviderFactory = factory ?? throw new ArgumentNullException(nameof(factory)); return this; }
    public ApplicationBuilder UseExternalOpen<T>() where T : IExternalOpenProvider, new()
        => UseExternalOpen(static () => new T());
    private Func<IPointerMonitorProvider>? _pointerMonitorProviderFactory;
    /// <summary>
    /// 控件族能力的注册动作。由 <c>UseCapability&lt;TCapability&gt;(...)</c> 收集，
    /// 在 <see cref="Build"/> 里逐个执行到应用的注册表上。
    ///
    /// <para>
    /// <b>为什么存"动作"而不是"类型 → 工厂"的字典</b>：存动作时闭包自带静态类型，
    /// 注册走 <c>CapabilityRegistry.Register&lt;TCapability&gt;</c> 的泛型入口、
    /// 键在内部由 <c>typeof</c> 推导 —— 全程没有 <c>object</c> 转换，
    /// 也就没有"存进去的类型与取出来的类型对不上"这条失败面。
    /// </para>
    ///
    /// <para>
    /// <b>为什么延后到 <see cref="Build"/> 才执行</b>：与 <c>_subProviderFactories</c> 同因 ——
    /// <c>UseCapability</c> 的调用顺序与应用的创建顺序无关，只有到 <see cref="Build"/>
    /// 两者才都就位。副作用同样是"工厂里抛的异常推迟到 Build 暴露"，这是有意的取舍。
    /// </para>
    /// </summary>
    private readonly Dictionary<Type, Action<CapabilityRegistry, Action<object>>> _capabilityRegistrations = new();

    /// <summary>
    /// 本平台是否支持多窗口。默认 <c>true</c> —— 八个平台里只有三个是单窗口的
    /// （Android / iOS / Wasm），让少数派显式声明、多数派什么都不写，调用点最干净。
    /// </summary>
    private bool _multiWindowSupported = true;

    /// <summary>
    /// 追加的<b>子</b> Handler Provider 工厂。由 <c>UseViewHandler&lt;TViewHandlerProvider&gt;(...)</c>
    /// 收集，在 <see cref="Build"/> 里统一挂到主容器
    /// （<c>MxuiApplication.ViewHandlerService</c>）上（见该方法的注释）。
    ///
    /// <para>
    /// <b>为什么先存工厂、到 Build 才挂</b>：调用顺序不固定 ——
    /// 使用者完全可能先写 <c>.UseViewHandler&lt;WebViewHandlerProvider&gt;(...)</c>
    /// 再写 <c>.Use&lt;AppLifeCycle&gt;(...)</c>。若在 <c>Use</c> 里就地挂载，
    /// 容器还没就位，这次追加就静默丢了。存成工厂、延后到 <see cref="Build"/>
    /// 统一处理，顺序就无关紧要了。
    /// </para>
    /// </summary>
    private readonly List<Func<IViewHandlerProvider>> _subProviderFactories = new();
    private readonly List<Action<MicroSugar.Mxui.Typography.FontRegistry>> _fontRegistrations = new();

    /// <summary>Register application font faces before the registry is sealed at Build.</summary>
    public ApplicationBuilder UseFonts(Action<MicroSugar.Mxui.Typography.FontRegistry> configure)
    {
        _fontRegistrations.Add(configure ?? throw new ArgumentNullException(nameof(configure)));
        return this;
    }


    public static ApplicationBuilder UseMxuiApp<TApp>() where TApp : MxuiApplication, new()
    {
        return new ApplicationBuilder()
        {
            _appFactory = () => new TApp()
        };
    }

    /// <summary>Creates an application through a factory when its shared type needs startup options.</summary>
    public static ApplicationBuilder UseMxuiApp<TApp>(Func<TApp> factory) where TApp : MxuiApplication
    {
        if (factory is null) throw new ArgumentNullException(nameof(factory));
        return new ApplicationBuilder { _appFactory = () => factory() };
    }

    /// <summary>Register a deferred startup operation. Use extensions normally register this internally.</summary>
    public ApplicationBuilder UseInitialization(ApplicationInitialization initialization)
    {
        _initializations.Add(initialization ?? throw new ArgumentNullException(nameof(initialization)));
        return this;
    }

    public ApplicationBuilder Use<TApplicationLifeCycle>(Func<TApplicationLifeCycle> factory)
        where TApplicationLifeCycle : IApplicationLifeCycle 
    {
        if (factory is null) throw new ArgumentNullException(nameof(factory));
        _applicationLifeCycleFactory = () => factory();
        return this;
    }

    /// <summary>
    /// 追加一个<b>子</b> Handler Provider，扩充本应用能解析的虚拟视图类型。
    ///
    /// <para>
    /// <b>为什么需要"子 Provider"而不是把 Handler 直接登记到主 Provider</b>：
    /// 像 WebView 这类控件，主桥（<c>Mxui.WinForms</c>）<b>不认识</b>它 ——
    /// 承载它的原生控件（<c>Microsoft.Web.WebView2.WinForms.WebView2</c>）来自一个额外的包，
    /// 而主桥不该为了一个可选控件就把那个包拖进依赖。
    /// 于是它被拆到独立工程 <c>Mxui.WinForms.WebView</c>，并自带一个只认识
    /// <c>IWebView</c> 的 Provider；本方法负责把它挂进应用。
    /// （<c>IWebView</c> 不在 Core 里，所以这里只能写文字，不能用 cref 引用它。）
    /// </para>
    ///
    /// <para>
    /// <b>解析顺序</b>：主容器先走自己的类型分发与登记表，
    /// <b>都没命中</b>时才依次询问子 Provider（见 <c>ViewHandlerService.CreateViewHandlerFallback</c>）。
    /// 所以主桥认识得越多，子 Provider 被问到的机会越少 —— 这是有意的：
    /// 主桥的分发更具体，应当优先。
    /// </para>
    ///
    /// <para>
    /// <b>只能挂一层</b>：子 Provider 自己不能再挂子 Provider ——
    /// 能持有子链的只有主容器一个类型（<c>ViewHandlerService</c>），
    /// 所以"链是扁平的"由类型系统保证。要加新的 Provider，就在这里再写一个 <c>UseViewHandler</c>。
    /// </para>
    ///
    /// <para>
    /// <b>工厂在 <see cref="Build"/> 里才被调用</b>（不是在这里），因此
    /// 本方法与主 Provider 的注册顺序无关 —— 见 <c>_subProviderFactories</c> 的注释。
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> 为 null。</exception>
    public ApplicationBuilder UseViewHandler<TViewHandlerProvider>(Func<TViewHandlerProvider> factory) where TViewHandlerProvider : IViewHandlerProvider
    {
        if (factory is null)
            throw new ArgumentNullException(nameof(factory));

        // 外面再包一层 lambda：Func<T> 的协变要求 T 之间存在引用转换，
        // 而 TViewHandlerProvider 只是个受约束的类型参数（可能是值类型），
        // 编译器不认这层转换。包一层就退化成普通的隐式转换，且不必给
        // UseViewHandler<TViewHandlerProvider> 加 class 约束 —— 那个签名不该被这里的存储细节绑架。
        _subProviderFactories.Add(() => factory());
        return this;
    }

    /// <summary>
    /// 注册平台专属 Dispatcher。
    /// <para>
    /// <b>工厂必须在 UI 线程上被调用</b>：工厂在 <see cref="Build"/> 内立即执行，而部分平台的
    /// dispatcher 需要在构造时捕获 UI 线程上下文（如 WinForms 的 Control、WinUI 的
    /// DispatcherQueue.GetForCurrentThread），因此请确保 <see cref="Build"/> 本身运行在
    /// 即将运行消息循环的那个线程上（各平台示例均为如此）。
    /// </para>
    /// <para>
    /// 未注册时 <see cref="IMxuiApplication.Dispatcher"/> 保持为 null —— 不做隐式兜底，
    /// 因为在 <see cref="Build"/> 阶段平台的 SynchronizationContext 往往尚未建立，
    /// 隐式构造 SynchronizationContextDispatcher 会过早安装 Mxui 兜底上下文，
    /// 从而错过平台稍后安装的真正 UI 上下文。
    /// </para>
    /// </summary>
    public ApplicationBuilder UseDispatcher(Func<IMxuiDispatcher> dispatcherFactory)
    {
        _dispatcherFactory = dispatcherFactory ?? throw new ArgumentNullException(nameof(dispatcherFactory));
        return this;
    }

    /// <summary>
    /// 注册平台专属 Dispatcher（要求类型具备无参构造）。
    /// <para>
    /// 各平台桥接的实现类名统一为 <c>MxuiDispatcher</c>，由命名空间区分平台，
    /// 因此调用点通常写作 <c>.UseDispatcher&lt;MxuiDispatcher&gt;()</c>（配合该平台桥接的 using）。
    /// </para>
    /// </summary>
    public ApplicationBuilder UseDispatcher<TDispatcher>() where TDispatcher : IMxuiDispatcher, new()
        => UseDispatcher(static () => new TDispatcher());

    /// <summary>
    /// 注册平台专属的屏幕服务。
    ///
    /// <para>
    /// <b>为什么需要单独注册</b>：屏幕枚举 / 点查询 / 变化通知是<b>操作系统自身的能力</b>，
    /// 与有没有窗口无关，因此它们不走"handler + mapper 键"那条通道
    /// （那条通道要求有一个虚拟视图实例），而是由桥接层实现 <see cref="IDisplayProvider"/>、
    /// 在这里挂到 <see cref="IMxuiApplication.Displays"/> 上。各平台的实现类名统一为
    /// <c>DisplayProvider</c>，由命名空间区分平台，因此调用点通常写作
    /// <c>.UseDisplays&lt;DisplayProvider&gt;()</c>（配合该平台桥接的 using）。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="UseDispatcher{TDispatcher}"/> 同为可选</b>：不注册时
    /// <see cref="IDisplayProvider.IsSupported"/> 为 <c>false</c>、
    /// <see cref="IDisplayProvider.GetAllDisplays"/> 返回空列表（不抛）—— 与"平台没有这个概念"
    /// 是同一个姿态。但<b>别把"没注册"当成"机器上没有显示器"</b>：
    /// <see cref="IDisplayProvider.IsSupported"/> 就是给你区分这两种情况用的。
    /// </para>
    ///
    /// <para>
    /// 工厂在 <see cref="Build"/> 内立即执行一次，全局只保留一个实例。
    /// 不需要在 UI 线程上构造（与 <see cref="UseDispatcher{TDispatcher}"/> 不同）——
    /// 但实现里<b>不要</b>在构造函数中订阅平台事件，那属于
    /// <see cref="IDisplayProvider.StartWatching"/> 的职责（有人订阅了才会被调用）。
    /// </para>
    /// </summary>
    public ApplicationBuilder UseDisplays(Func<IDisplayProvider> displayProviderFactory)
    {
        _displayProviderFactory = displayProviderFactory ?? throw new ArgumentNullException(nameof(displayProviderFactory));
        return this;
    }

    /// <summary>
    /// 注册平台专属的屏幕服务（要求类型具备无参构造）。
    /// 语义见 <see cref="UseDisplays(Func{IDisplayProvider})"/>。
    /// </summary>
    public ApplicationBuilder UseDisplays<TDisplayProvider>() where TDisplayProvider : IDisplayProvider, new()
        => UseDisplays(static () => new TDisplayProvider());

    /// <summary>
    /// 注册平台专属的系统剪切板服务。
    ///
    /// <para>
    /// <b>为什么需要单独注册</b>：剪切板是<b>操作系统级的单一事实</b>（进程里只有一块），
    /// 与有没有窗口无关，因此它不走"handler + mapper 键"那条通道（那条通道要求有一个
    /// 虚拟视图实例；剪贴板曾借道于此，该入口已于 2026-09-29 移除），而是由桥接层实现
    /// <see cref="IClipboardProvider"/>、在这里挂到 <see cref="IMxuiApplication.Clipboard"/> 上。
    /// 各平台的实现类名统一为 <c>ClipboardProvider</c>（或复用各桥已有的
    /// <c>*ClipboardPlatform</c>），由命名空间区分平台，因此调用点通常写作
    /// <c>.UseClipboard&lt;ClipboardProvider&gt;()</c>（配合该平台桥接的 using）。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="UseDisplays{TDisplayProvider}"/> 同为可选</b>：不注册时
    /// <see cref="IClipboardProvider.IsSupported"/> 为 <c>false</c>、读写一律返回
    /// <c>false</c> / <c>null</c>（不抛）—— 与"平台没有这个概念"是同一个姿态。
    /// </para>
    ///
    /// <para>
    /// 工厂在 <see cref="Build"/> 内立即执行一次，全局只保留一个实例。
    /// 不需要在 UI 线程上构造，但实现里<b>不要</b>在构造函数中订阅平台事件/起轮询定时器 ——
    /// 那属于 <see cref="IClipboardProvider.StartWatching"/> 的职责（有人订阅了才会被调用）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>读写本身仍需在 UI 线程上发生</b>（见 <see cref="IClipboardProvider"/> 的硬约束）——
    /// 注册这件事不改变那条要求。
    /// </para>
    /// </summary>
    public ApplicationBuilder UseClipboard(Func<IClipboardProvider> clipboardProviderFactory)
    {
        _clipboardProviderFactory = clipboardProviderFactory ?? throw new ArgumentNullException(nameof(clipboardProviderFactory));
        return this;
    }

    /// <summary>
    /// 注册平台专属的系统剪切板服务（要求类型具备无参构造）。
    /// 语义见 <see cref="UseClipboard(Func{IClipboardProvider})"/>。
    /// </summary>
    public ApplicationBuilder UseClipboard<TClipboardProvider>() where TClipboardProvider : IClipboardProvider, new()
        => UseClipboard(static () => new TClipboardProvider());

    /// <summary>
    /// 注册平台专属的 OS 级拖放服务（v1 = 接收侧）。
    ///
    /// <para>
    /// <b>注册了才接线</b>：桥接层在窗口表面接原生拖放之前读 <see cref="IDragDropProvider.IsSupported"/>，
    /// 未注册 ⇒ 恒 <c>false</c>、桥完全不碰原生拖放 API —— 应用内拖拽（纯 Core 合成）不受影响。
    /// 注册后，别的应用拖进窗口的内容会流经应用侧 <c>EnableDropTarget</c> 注册的同一套控制器。
    /// </para>
    ///
    /// <para>
    /// 各平台的实现类名统一为 <c>DragDropProvider</c>，由命名空间区分平台，
    /// 调用点通常写作 <c>.UseDragDrop&lt;DragDropProvider&gt;()</c>（配合该平台桥接的 using）。
    /// 工厂在 <see cref="Build"/> 内立即执行一次，全局只保留一个实例。
    /// </para>
    /// </summary>
    public ApplicationBuilder UseDragDrop(Func<IDragDropProvider> dragDropProviderFactory)
    {
        _dragDropProviderFactory = dragDropProviderFactory ?? throw new ArgumentNullException(nameof(dragDropProviderFactory));
        return this;
    }

    /// <summary>
    /// 注册平台专属的 OS 级拖放服务（要求类型具备无参构造）。
    /// 语义见 <see cref="UseDragDrop(Func{IDragDropProvider})"/>。
    /// </summary>
    public ApplicationBuilder UseDragDrop<TDragDropProvider>() where TDragDropProvider : IDragDropProvider, new()
        => UseDragDrop(static () => new TDragDropProvider());

    /// <summary>
    /// 注册平台专属的键盘查询服务（"此刻某个键按着没有"）。
    ///
    /// <para>
    /// 与 <see cref="UseDisplays(Func{IDisplayProvider})"/> 完全同构：键盘全局态是
    /// <b>操作系统自身的事实</b>，与有没有窗口无关，不走"handler + mapper 键"通道；
    /// 桥接层实现 <see cref="IKeyboardProvider"/>，各平台实现类名统一为
    /// <c>KeyboardProvider</c>，由命名空间区分平台，调用点通常写作
    /// <c>.UseKeyboard&lt;KeyboardProvider&gt;()</c>（配合该平台桥接的 using）。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="UseDisplays{TDisplayProvider}"/> 同为可选</b>：不注册（或该平台
    /// 没有查询语义，如 Android / iOS / GTK4 / WinUI）时
    /// <see cref="IKeyboardProvider.IsSupported"/> 为 <c>false</c>、
    /// <see cref="IKeyboardProvider.IsKeyDown"/> 恒 <c>false</c>（不抛）。
    /// 按键<b>事件</b>（KeyDown / KeyUp 路由）不经过本接口，不需要注册。
    /// </para>
    ///
    /// <para>
    /// 工厂在 <see cref="Build"/> 内立即执行一次，全局只保留一个实例。
    /// 不需要在 UI 线程上构造；实现里不要缓存读数（键盘态是瞬时事实，见
    /// <see cref="IKeyboardProvider.IsKeyDown"/> 的注释）。
    /// </para>
    /// </summary>
    public ApplicationBuilder UseKeyboard(Func<IKeyboardProvider> keyboardProviderFactory)
    {
        _keyboardProviderFactory = keyboardProviderFactory ?? throw new ArgumentNullException(nameof(keyboardProviderFactory));
        return this;
    }

    /// <summary>
    /// 注册平台专属的键盘查询服务（要求类型具备无参构造）。
    /// 语义见 <see cref="UseKeyboard(Func{IKeyboardProvider})"/>。
    /// </summary>
    public ApplicationBuilder UseKeyboard<TKeyboardProvider>() where TKeyboardProvider : IKeyboardProvider, new()
        => UseKeyboard(static () => new TKeyboardProvider());

    /// <summary>
    /// 注册平台专属的系统主题服务（深浅色感知与变化通知）。
    ///
    /// <para>
    /// 与 <see cref="UseDisplays(Func{IDisplayProvider})"/> 完全同构：系统主题是
    /// <b>操作系统自身的事实</b>，与有没有窗口无关，不走"handler + mapper 键"通道；
    /// 桥接层实现 <see cref="ISystemThemeProvider"/>，各平台实现类名统一为
    /// <c>SystemThemeProvider</c>，由命名空间区分平台，调用点通常写作
    /// <c>.UseSystemTheme&lt;SystemThemeProvider&gt;()</c>（配合该平台桥接的 using）。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="UseDisplays{TDisplayProvider}"/> 同为可选</b>：不注册时
    /// <see cref="ISystemThemeProvider.IsSupported"/> 为 <c>false</c>、
    /// <see cref="ISystemThemeProvider.GetCurrentTheme"/> 返回 <c>null</c>（不抛）。
    /// </para>
    ///
    /// <para>
    /// 工厂在 <see cref="Build"/> 内立即执行一次，全局只保留一个实例。
    /// 实现里<b>不要</b>在构造函数中订阅平台事件，那属于
    /// <see cref="ISystemThemeProvider.StartWatching"/> 的职责（有人订阅了才会被调用）。
    /// </para>
    /// </summary>
    public ApplicationBuilder UseSystemTheme(Func<ISystemThemeProvider> themeProviderFactory)
    {
        _themeProviderFactory = themeProviderFactory ?? throw new ArgumentNullException(nameof(themeProviderFactory));
        return this;
    }

    /// <summary>
    /// 注册平台专属的系统主题服务（要求类型具备无参构造）。
    /// 语义见 <see cref="UseSystemTheme(Func{ISystemThemeProvider})"/>。
    /// </summary>
    public ApplicationBuilder UseSystemTheme<TThemeProvider>() where TThemeProvider : ISystemThemeProvider, new()
        => UseSystemTheme(static () => new TThemeProvider());

    /// <summary>注册系统偏好事实源；工厂构造不得查询原生资源，监听在平台初始化后由运行租期管理。</summary>
    public ApplicationBuilder UseSystemUiPreferences(Func<ISystemUiPreferencesProvider> factory)
    {
        _uiPreferencesProviderFactory = factory ?? throw new ArgumentNullException(nameof(factory));
        return this;
    }
    public ApplicationBuilder UseSystemUiPreferences<TProvider>() where TProvider : ISystemUiPreferencesProvider, new()
        => UseSystemUiPreferences(static () => new TProvider());

    /// <summary>
    /// 注册平台专属的<b>全局指针监控</b>服务（跨应用持续监控指针位置与按键状态）。
    ///
    /// <para>
    /// 与 <see cref="UseDisplays(Func{IDisplayProvider})"/> 完全同构：指针的全局状态是
    /// <b>操作系统自身的事实</b>，与有没有窗口无关，不走"handler + mapper 键"通道；
    /// 桥接层实现 <see cref="IPointerMonitorProvider"/>，各平台实现类名统一为
    /// <c>PointerMonitorProvider</c>，由命名空间区分平台，调用点通常写作
    /// <c>.UsePointerMonitor&lt;PointerMonitorProvider&gt;()</c>（配合该平台桥接的 using）。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="UseDisplays{TDisplayProvider}"/> 同为可选</b>：不注册时
    /// <see cref="IPointerMonitorProvider.IsSupported"/> 为 <c>false</c>、
    /// <see cref="IPointerMonitorProvider.Poll"/> 返回 <c>null</c>（不抛）。
    /// 但<b>做不到的平台也应当注册</b> —— 各桥都提供一个
    /// <see cref="PointerMonitorMode.None"/> 的空实现，把"本平台不行"这件事
    /// 写在启动代码里，而不是让应用从"没注册"里去猜。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>各平台实现用哪种机制由桥自己定</b>（见 <see cref="PointerMonitorMode"/>）：
    /// 轮询不碰系统钩子、杀软不会误判；真全局事件源精度更高，但在 Windows 上要靠
    /// <c>WH_MOUSE_LL</c> 这类低级钩子，<b>会被杀软当成可疑行为</b>。
    /// 本框架在 Windows / macOS 上选轮询，理由与取舍写在各桥的注释里。
    /// </para>
    ///
    /// <para>
    /// 工厂在 <see cref="Build"/> 内立即执行一次，全局只保留一个实例。
    /// 实现里<b>不要</b>在构造函数中起定时器 / 装监听器，那属于
    /// <see cref="IPointerMonitorProvider.StartWatching"/> 的职责（有人订阅或应用显式要求时才会被调用）。
    /// </para>
    /// </summary>
    public ApplicationBuilder UsePointerMonitor(Func<IPointerMonitorProvider> pointerMonitorProviderFactory)
    {
        _pointerMonitorProviderFactory = pointerMonitorProviderFactory ?? throw new ArgumentNullException(nameof(pointerMonitorProviderFactory));
        return this;
    }

    /// <summary>
    /// 注册平台专属的全局指针监控服务（要求类型具备无参构造）。
    /// 语义见 <see cref="UsePointerMonitor(Func{IPointerMonitorProvider})"/>。
    /// </summary>
    public ApplicationBuilder UsePointerMonitor<TPointerMonitorProvider>() where TPointerMonitorProvider : IPointerMonitorProvider, new()
        => UsePointerMonitor(static () => new TPointerMonitorProvider());

    /// <summary>
    /// 注册一个<b>控件族能力</b>的平台实现。
    ///
    /// <para>
    /// <b>泛型的理由</b>：控件族能力随控件族增长而增长（每多一种"内容可测量"的控件就多一个），
    /// 而这类接口无法提前穷举。逐个能力配一个 <c>UseXxx</c> 会让本类随控件族数量线性膨胀 ——
    /// 于是收敛成这一个入口：<b>契约类型即键</b>，新增能力不再触碰本类。
    /// </para>
    ///
    /// <para>
    /// <b>契约集是封闭的</b>：能注册什么由框架内的 <c>CapabilityDefaults</c> 清单决定，
    /// 注册清单外的契约会在 <see cref="Build"/> 里<b>当场抛</b> ——
    /// 装配错误集中在一个点报出来，而不是留到运行期变成"查不到"。
    /// 新增契约要落到 Core 并经过评审，这是有意的摩擦。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="UseDisplays{TDisplayProvider}"/> 同为可选</b>：不注册时该契约返回
    /// 框架的兜底实例 —— <c>IsSupported</c> 为 <c>false</c>、查询返回安全值（不抛），
    /// 控件退回"显式尺寸，没设即 0"的旧行为。
    /// </para>
    ///
    /// <para>
    /// 工厂在 <see cref="Build"/> 内立即执行一次，全局只保留一个实例。
    /// 注册顺序不影响结果（同契约以最后一次注册为准）。
    /// </para>
    ///
    /// <para>
    /// <b>命名约定</b>：各平台实现类名统一（如 <c>TextMeasurer</c> / <c>ImageMeasurer</c>），
    /// 由命名空间区分平台，调用点通常写作
    /// <c>.UseCapability&lt;IMeasureCapability&lt;TextLayoutRequest&gt;, TextMeasurer&gt;()</c>
    ///（配合该平台桥接的 using）。
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> 为 <c>null</c>。</exception>
    public ApplicationBuilder UseCapability<TCapability>(Func<TCapability> factory) where TCapability : class
    {
        if (factory is null)
            throw new ArgumentNullException(nameof(factory));

        // 按契约保留最终的强类型注册闭包：避免初始化已经被覆盖、不再使用的实现。
        // 注册仍走 CapabilityRegistry.Register<TCapability>，不反射构造或做 object 类型转换。
        _capabilityRegistrations[typeof(TCapability)] = (registry, track) =>
        {
            var capability = factory();
            track(capability);
            registry.Register(capability);
        };
        return this;
    }

    /// <summary>
    /// 注册一个控件族能力的平台实现（要求实现类具备无参构造）。
    /// 语义见 <see cref="UseCapability{TCapability}(Func{TCapability})"/>。
    /// </summary>
    public ApplicationBuilder UseCapability<TCapability, TImplementation>()
        where TCapability : class
        where TImplementation : TCapability, new()
        => UseCapability<TCapability>(static () => new TImplementation());

    /// <summary>
    /// 告知框架本平台<b>不能</b>同时存在多个窗口。
    ///
    /// <para>
    /// <b>默认是"能"</b>，所以只有单窗口平台需要写这一句：Android（一个 Activity）、
    /// iOS（一个 <c>UIWindow</c> 层次）、Wasm（浏览器一个页面）。
    /// </para>
    ///
    /// <para>
    /// <b>它影响什么</b>：登记册只保留最新一个窗口，且
    /// <see cref="IMxuiApplication.ExitMode"/> 的三档在语义上退化为同一行为 ——
    /// 关掉那唯一的窗口本来就等于应用结束。
    /// 它<b>不影响</b>登记册是否可用：单窗口平台上 <see cref="IWindowManager.All"/>
    /// 照样是那个唯一窗口的列表、<see cref="IWindowManager.Changed"/> 照样触发。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不让框架自己判断</b>："这个平台能不能开第二个顶层窗口"是平台宿主的
    /// <b>结构性事实</b>，运行时探测不出来（探测本身就得先尝试开一个窗口）。
    /// 而在 Core 里写 <c>#if ANDROID</c> 又会让 Core 反过来依赖各平台。
    /// 所以只能由平台侧的启动代码告知。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>不要</b>在桌面平台上用它来"简化问题"：那会让登记册不再跟踪被挤掉的窗口，
    /// 于是"关掉一个窗口"可能触发不了应有的判定。
    /// </para>
    /// </summary>
    public ApplicationBuilder UseSingleWindow()
    {
        _multiWindowSupported = false;
        return this;
    }

    /// <summary>
    /// 显式声明本平台支持多窗口。与 <see cref="UseSingleWindow"/> 相对。
    ///
    /// <para>
    /// 默认值本来就是 <c>true</c>，所以这个方法在功能上是多余的 —— 它存在的意义是让
    /// "我考虑过这件事，答案是支持"能被<b>写出来</b>。默认值读不出"有意为之"，
    /// 而一个平台启动代码里写着 <c>UseMultiWindow()</c>，日后有人读到就知道这一位被审过。
    /// </para>
    /// </summary>
    public ApplicationBuilder UseMultiWindow()
    {
        _multiWindowSupported = true;
        return this;
    }

    /// <summary>Replaces the application's file dialog service. The last factory is called once per application build.</summary>
    public ApplicationBuilder UseFileDialogs(Func<IFileDialogService> factory)
    {
        _fileDialogServiceFactory = factory ?? throw new ArgumentNullException(nameof(factory));
        return this;
    }

    /// <summary>Replaces the application's message box service. The last factory is called once per application build.</summary>
    public ApplicationBuilder UseMessageBoxes(Func<IMessageBoxService> factory)
    {
        _messageBoxServiceFactory = factory ?? throw new ArgumentNullException(nameof(factory));
        return this;
    }

    public IMxuiApplication Build()
    {
        if (_building || _configurationScope) throw new InvalidOperationException("Build cannot run recursively or inside OnConfigureApplication.");
        _building = true;
        try
        {
            var app = _appFactory?.Invoke() ?? throw new InvalidOperationException("Application factory is not set. Please call UseMxuiApp<TApp>() to set the application factory.");
            var configuration = CopyForApplication();
            app.ConfigureApplication(configuration);
            // Host options are explicit overrides of shared application extension defaults.
            configuration._extensionRegistrations.AddRange(_extensionRegistrations);
            return configuration.BuildApplication(app);
        }
        finally { _building = false; }
    }

    private ApplicationBuilder CopyForApplication()
    {
        var copy = new ApplicationBuilder
        {
            _configurationScope = true, _platformKey = _platformKey, _appFactory = _appFactory,
            _applicationLifeCycleFactory = _applicationLifeCycleFactory, _systemLanguageFactory = _systemLanguageFactory,
            _dispatcherFactory = _dispatcherFactory, _displayProviderFactory = _displayProviderFactory,
            _clipboardProviderFactory = _clipboardProviderFactory, _dragDropProviderFactory = _dragDropProviderFactory,
            _fileDialogServiceFactory = _fileDialogServiceFactory, _messageBoxServiceFactory = _messageBoxServiceFactory,
            _keyboardProviderFactory = _keyboardProviderFactory, _themeProviderFactory = _themeProviderFactory,
            _uiPreferencesProviderFactory = _uiPreferencesProviderFactory, _externalOpenProviderFactory = _externalOpenProviderFactory,
            _bookmarkProviderFactory = _bookmarkProviderFactory, _drawingUiPreferencePolicy = _drawingUiPreferencePolicy,
            _pointerMonitorProviderFactory = _pointerMonitorProviderFactory, _multiWindowSupported = _multiWindowSupported
        };
        copy._initializations.AddRange(_initializations);
        copy._subProviderFactories.AddRange(_subProviderFactories);
        copy._fontRegistrations.AddRange(_fontRegistrations);
        foreach (var pair in _capabilityRegistrations) copy._capabilityRegistrations.Add(pair.Key, pair.Value);
        return copy;
    }

    private IMxuiApplication BuildApplication(MxuiApplication app)
    {
        var extensions = new Dictionary<Type, IApplicationBuilderExtension>();
        foreach (var configure in _extensionRegistrations) configure(extensions);
        var extensionPlans = extensions.Values.Select(extension => extension.Compile() ??
            throw new InvalidOperationException("Extension returned a null registration.")).ToArray();
        var initializations = new List<ApplicationInitialization>(_initializations);
        var platform = AdaptiveEnvironment.PlatformSeed(_platformKey);
        app.SetAdaptiveDefaults(platform);
        void Track(object? component)
        {
            if (component is IApplicationInitializationProvider provider)
                initializations.AddRange(provider.GetInitializations() ??
                    throw new InvalidOperationException("Initialization provider returned a null registration sequence."));
        }
        T Collect<T>(T component) { Track(component); return component; }
        _ = _applicationLifeCycleFactory ?? throw new InvalidOperationException("Application life cycle is not set. Please call Use<TApplicationLifeCycle>() to set the application life cycle.");
 
        app.LifeCycle = Collect(_applicationLifeCycleFactory()) ?? throw new InvalidOperationException("Application life cycle factory returned null.");
        Track(app);

        // 把 UseViewHandler<TViewHandlerProvider>(...) 收集到的子 Provider 挂到主容器上。
        //
        // 为什么在这里挂、而不是在 Use<T> 里就地挂：见 _subProviderFactories 的注释 ——
        // UseViewHandler 的调用顺序与容器的注册顺序无关，只有到这里两者才都就位。
        //
        // 为什么工厂在这里才被调用（UseViewHandler 只存不调）：与上一条同因。
        // 副作用是"工厂里抛的异常会推迟到 Build 才暴露"——这是有意的取舍：
        // 装配期的失败集中在一个点报出来，比散落在链式调用中间更好定位。
        //
        // 挂接的入口刻意是 app.ViewHandlerService 而不是 app.ViewHandlerProvider：
        // 只有主容器能持有子链（见 ViewHandlerService 的类型注释），
        // 而工厂返回 null（或抛）都是装配错误，AppendViewHandlerProvider 会当场响亮地报出来 ——
        // 不再像以前那样静默返回 false。
        foreach (var subProviderFactory in _subProviderFactories)
            app.ViewHandlerService.AppendViewHandlerProvider(Collect(subProviderFactory?.Invoke()));

        // Dispatcher 可选：未注册时保持 null，由使用方自行决定是否需要调度能力。
        // 在发布 SharedApplication 之前装配，保证外部拿到 SharedApplication 时其依赖已就绪。
        app.AttachDispatcherProvider(Collect(_dispatcherFactory?.Invoke()));
        // 屏幕能力挂到应用上。与 Dispatcher 一样是可选的：
        // 不注册 => IsSupported 为 false、GetAllDisplays() 返回空列表（不抛）。
        // 放在最后，保证外部拿到 SharedApplication 时依赖已就绪。
        app.AttachDisplayProvider(Collect(_displayProviderFactory?.Invoke()));
        // 系统剪切板能力：不注册 => IsSupported 为 false、读写返回 false/null（不抛）。
        app.AttachClipboardProvider(Collect(_clipboardProviderFactory?.Invoke()));
        var fileDialogs = _fileDialogServiceFactory is null ? null : Collect(_fileDialogServiceFactory()
            ?? throw new InvalidOperationException("File dialog service factory returned null."));
        var messageBoxes = _messageBoxServiceFactory is null ? null : Collect(_messageBoxServiceFactory()
            ?? throw new InvalidOperationException("Message box service factory returned null."));
        // OS 级拖放：不注册 => IsSupported=false，桥不接原生拖放（应用内拖拽照常）。
        app.AttachDragDropProvider(Collect(_dragDropProviderFactory?.Invoke()));
        // 系统主题能力同上：不注册 => IsSupported 为 false、GetCurrentTheme() 返回 null（不抛）。
        app.AttachSystemThemeProvider(Collect(_themeProviderFactory?.Invoke()));
        app.AttachSystemUiPreferencesProvider(Collect(_uiPreferencesProviderFactory?.Invoke()));
        app.AttachExternalOpenProvider(Collect(_externalOpenProviderFactory?.Invoke()));
        app.PickedFileBookmarks = Collect(_bookmarkProviderFactory?.Invoke());
        app.DrawingUiPreferencePolicy = _drawingUiPreferencePolicy;
        // 键盘查询能力同上：不注册 => IsSupported 为 false、IsKeyDown() 恒 false（不抛）。
        // 注意这只覆盖"查询"；按键事件（KeyDown/KeyUp 路由）不需要注册。
        app.AttachKeyboardProvider(Collect(_keyboardProviderFactory?.Invoke()));
        // 全局指针监控能力同上：不注册 => IsSupported 为 false、Poll() 返回 null（不抛）。
        // 事件通道（视图本地坐标）不经过这里，它由各桥的 PanelHandler 直接喂 PointerStateService。
        app.AttachPointerMonitorProvider(Collect(_pointerMonitorProviderFactory?.Invoke()));
        // 控件族能力：把 UseCapability<T>() 收集到的注册动作逐个执行到应用的注册表上。
        //
        // 顺序无关紧要（同一契约以最后一次注册为准）；注册了契约清单外的类型会在这里
        // 当场抛 —— 装配错误集中在这一个点报出来。工厂里抛的异常同样在这里暴露
        //（与上面子 Provider 的处理一致）。
        //
        // 写入点刻意是 app.CapabilityRegistry 而不是 app.Capabilities：
        // Register 是 internal 的装配入口，不通过对外只读的属性暴露。
        foreach (var register in _capabilityRegistrations.Values)
            register(app.CapabilityRegistry, component => Track(component));

        // 窗口登记册的收尾装配。与上面两项不同，这里**没有桥接实现要挂**
        // （登记册全是 Core 自己的策略，见 IWindowManager 的注释），
        // 只需要把"本平台支不支持多窗口"这一位传进去。
        // "该退出了时调什么"不在这里接 —— 那要等 RunAsync（此刻还没进入启动流程）。
        app.AttachWindowManager(_multiWindowSupported);

        foreach (var configure in _fontRegistrations) configure(app.Fonts);
        app.Fonts.Seal();
        if (_systemLanguageFactory is not null)
        {
            var source = _systemLanguageFactory() ?? throw new InvalidOperationException("Language source factory returned null.");
            Localization.SystemLanguages.Register(app, source);
            initializations.Add(new ApplicationInitialization("mxui.platform-language", (init, token) =>
            { init.RegisterCleanup(source); token.ThrowIfCancellationRequested(); source.Start(); return Task.CompletedTask; }));
        }
        var extensionContext = new ApplicationExtensionContext(app,
            provider => app.ViewHandlerService.AppendViewHandlerProvider(Collect(provider)),
            initialization => initializations.Add(initialization));
        try { foreach (var plan in extensionPlans) plan(extensionContext); }
        finally { extensionContext.Complete(); }
        app.AttachInitializationPlan(new MicroSugar.Mxui.Contexts.ApplicationInitializationPlan(initializations));
        app.AttachDialogServices(fileDialogs, messageBoxes, platform.Platform == AdaptivePlatform.Browser);
        return MxuiApplication.SharedApplication = app;
    }
}
