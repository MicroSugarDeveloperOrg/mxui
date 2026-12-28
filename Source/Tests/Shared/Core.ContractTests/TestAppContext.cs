using MicroSugar.Mxui.Contexts;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 让 Core 层的测试能够 <c>new</c> 出真实控件的测试夹具。
///
/// <para>
/// <b>为什么需要它</b>：<see cref="MxObject"/> 的构造函数<b>强制</b>要求能从
/// <see cref="MxuiApplication.SharedApplication"/> 的 <see cref="IViewHandlerProvider"/>
/// 解析出一个 Handler，解析不到就直接抛 <see cref="InvalidOperationException"/>。
/// 而真实 Handler 全部住在八个平台桥接里（<c>Mxui.WinForms</c> / <c>Mxui.Android</c> …），
/// 测试工程不引用它们 —— 于是 <c>new Border()</c> 在 Core 层测试里会当场炸掉。
/// </para>
///
/// <para>
/// <b>本夹具怎么解决</b>：装配一个最小的 <see cref="MxuiApplication"/>，
/// 其 <see cref="IViewHandlerProvider"/> 用 <see cref="RecordingHandlerProvider"/> ——
/// 它按<b>接口</b>匹配虚拟视图类型并返回不碰任何原生控件的 <see cref="NoopHandler"/>。
/// 这样 <c>new Border()</c> 能成功，而 <see cref="View.Measure"/> /
/// <see cref="View.Arrange"/> 的<b>布局数学</b>（本文件要测的东西）与 Handler 完全无关。
/// </para>
///
/// <para>
/// <b>为什么按接口匹配而不是按具体类型</b>：这与八个平台的
/// <c>ViewHandlerProviderBase.OnCreateViewHandler</c> 是同一套规则
/// （<c>typeof(IPanel).IsAssignableFrom(type)</c>）。照搬它意味着"<c>Border</c> 能不能拿到
/// PanelHandler"这件事在测试里也成立 —— 若哪天有人把 <c>Border</c> 的基类从
/// <see cref="Panel"/> 改掉，这里的解析会同步失效，而不是被一个写死具体类型的假 provider 掩盖过去。
/// </para>
///
/// <para>
/// <b>注意这不是在测平台行为</b>：<see cref="NoopHandler"/> 什么原生控件都不建，
/// 所以"边框在屏幕上画成什么样"它一概不覆盖。它能覆盖的是：
/// <list type="bullet">
/// <item>Border 的测量/排布数学（内缩量、期望尺寸）。</item>
/// <item>Core 向外<b>发了什么</b>（SetFrame 的坐标、UpdateValue 的通知序列）。</item>
/// <item>属性类型与默认值、<see cref="CornerRadius"/> 的值语义。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>为什么不走 <see cref="ApplicationBuilder"/></b>：那条路要求一个
/// <c>MxuiApplication</c> 子类 + 一个 <see cref="IApplicationLifeCycle"/> 实现，
/// 生命周期回调在本测试里没有一个会被调用；而 <c>SharedApplication</c> 的 setter 是
/// <c>internal</c>，走 <c>ApplicationBuilder.Build()</c> 才能设 —— 为了绕开一个 setter
/// 而去实现一整套生命周期接口，是把简单问题复杂化。
/// 测试程序集已由 <c>Core</c> 的 <c>InternalsVisibleTo</c> 授权直接赋值。
/// </para>
/// </summary>
static class TestAppContext
{
    /// <summary>
    /// 装配测试用的全局应用上下文，返回装配好的应用实例。
    ///
    /// <para>
    /// 幂等：重复调用不会重复装配（<see cref="MxuiApplication.SharedApplication"/> 是进程级单例，
    /// 每个测试方法各装一次只会互相覆盖，没有意义）。
    /// </para>
    ///
    /// <para>
    /// 返回实例是给需要往应用上挂东西的测试用的（例如屏幕服务：
    /// <c>TestAppContext.EnsureInitialized().AttachDisplayProvider(...)</c>）。
    /// </para>
    /// </summary>
    public static MxuiApplication EnsureInitialized()
    {
        if (MxuiApplication.SharedApplication is TestApplication existing)
            return existing;

        var app = new TestApplication();
        // This headless fixture has no UI loop. Do not capture a previous test's
        // SynchronizationContext/thread; dispatcher contracts install their own host.
        app.AttachDispatcherProvider(new InlineTestDispatcher());
        // 无原生宿主的服务测试显式进入平台已初始化阶段。
        app.ActivatePlatformServices();
        app.ViewHandlerService.AppendViewHandlerProvider(new RecordingHandlerProvider());
        MxuiApplication.SharedApplication = app;
        return app;
    }
    private sealed class InlineTestDispatcher : MxuiDispatcherBase
    {
        public override bool IsInvokeRequired => false;
        protected override void Post(Action action) => action();
    }

    /// <summary>
    /// 临时装上 / 摘下<b>文本测量能力</b>；传 <c>null</c> 即还原成"本平台没接上"的兜底实现。
    ///
    /// <para>
    /// 语义与旧的 <c>AttachTextMeasurer(null)</c> 相同。名字变了是因为框架侧把能力从
    /// "应用上的命名属性"改成了"注册表里的一个契约"——
    /// 装 / 摘就是往注册表里<b>替换那个键的值</b>，还原即写回兜底实例。
    /// </para>
    ///
    /// <para>
    /// 注册表与 <c>Register</c> 都是 <c>internal</c>；本测试程序集有 <c>Core</c> 的
    /// <c>InternalsVisibleTo</c> 授权，故可直接调用。
    /// </para>
    /// </summary>
    public static void InstallTextMeasurer(IMeasureCapability<TextLayoutRequest>? measurer)
        => EnsureInitialized().CapabilityRegistry
            .Register<IMeasureCapability<TextLayoutRequest>>(
                measurer ?? new NullMeasureCapability<TextLayoutRequest>());

    /// <summary>
    /// 临时装上 / 摘下<b>图片测量能力</b>。语义见 <see cref="InstallTextMeasurer"/>。
    /// </summary>
    public static void InstallImageMeasurer(IMeasureCapability<ImageSource>? measurer)
        => EnsureInitialized().CapabilityRegistry
            .Register<IMeasureCapability<ImageSource>>(
                measurer ?? new NullMeasureCapability<ImageSource>());

    /// <summary>
    /// 走真实的 <see cref="ApplicationBuilder"/> 装配一条最小启动链，返回那个 builder
    /// （还没 <c>Build()</c>）。用来测"装配通道"本身 ——
    /// 例如 <c>UseCapability</c> 注册的东西是否真的经 <c>Build()</c> 到达应用。
    ///
    /// <para>
    /// 注意 <see cref="ApplicationBuilder.Build"/> 会把结果赋给
    /// <see cref="MxuiApplication.SharedApplication"/>（进程级单例），
    /// 所以调用方用完必须把旧的还回去 —— <c>TestAppContext</c> 不代劳。
    /// </para>
    /// </summary>
    public static ApplicationBuilder CreateBuilder()
        => ApplicationBuilder
            .UseMxuiApp<TestApplication>()
            .Use(static () => new StubLifeCycle());

    /// <summary>
    /// 只满足 <see cref="ApplicationBuilder.Build"/> 的存在性校验，
    /// 没有任何一个回调会在本夹具里被调到（同 <see cref="TestApplication"/> 的立场）。
    /// </summary>
    sealed class StubLifeCycle : IApplicationLifeCycle
    {
        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public void RequestShutdown() { }
    }

    /// <summary>
    /// 临时换掉<b>整个</b> Handler 容器，到期自动换回。
    ///
    /// <para>
    /// <b>为什么是"换容器"而不是"往链上再挂一个、然后摘掉"</b>：容器的子链只增不减
    /// （见 <c>ViewHandlerService</c> 的注释），所以"还原"在旧形态下只能被写成
    /// <c>AppendViewHandlerProvider(previous)</c> —— 而那句的实际含义是
    /// <b>把主容器追加到它自己的子链上</b>，之后解析任何未登记类型都会无限递归
    /// （2026-09-23 修的正是这个：进程级的 <c>StackOverflowException</c>）。
    /// 换容器没有这个歧义：新容器是新的，"还原"就是把旧的那个换回去。
    /// </para>
    ///
    /// <para>
    /// <b>解析顺序</b>：<c>create(previous)</c> 返回的替身在前、<b>旧容器兜底在后</b>。
    /// 所以替身只认识目标类型就够了 —— 它不认识的那些（<c>IPanel</c> / <c>IButton</c> …）
    /// 会自动落到旧容器上，测试不必自己转发。
    /// </para>
    ///
    /// <para>
    /// 用法：<c>using var _ = TestAppContext.OverrideProvider(p =&gt; new MyProvider());</c>
    /// —— <c>using</c> 保证断言失败抛异常时也能还原，不必自己写 <c>try/finally</c>。
    /// </para>
    /// </summary>
    /// <param name="create">用旧容器造一个替身；也可以直接忽略入参返回现成的替身。</param>
    public static IDisposable OverrideProvider(Func<IViewHandlerProvider, IViewHandlerProvider> create)
    {
        if (create is null) throw new ArgumentNullException(nameof(create));

        var app = EnsureInitialized();
        var previous = app.ViewHandlerService;
        var replacement = create(previous);

        var service = new ViewHandlerService();
        // 替身可能与旧容器是同一个对象（"只想临时加一条登记"那类用法）——
        // 那样再挂一次就变成自引用，会被 AppendViewHandlerProvider 拦下。
        if (!ReferenceEquals(replacement, previous))
            service.AppendViewHandlerProvider(replacement);
        service.AppendViewHandlerProvider(previous);

        app.ReplaceViewHandlerService(service);
        return new Restore(app, previous);
    }

    /// <summary>把容器换回原样。换的是应用上的那一格，所以哪个测试换的就哪个测试换回来，不会互相干扰。</summary>
    private sealed class Restore : IDisposable
    {
        private readonly MxuiApplication _app;
        private readonly ViewHandlerService _previous;

        public Restore(MxuiApplication app, ViewHandlerService previous)
        {
            _app = app;
            _previous = previous;
        }

        public void Dispose() => _app.ReplaceViewHandlerService(_previous);
    }

    /// <summary>最小的应用上下文。这里唯一被用到的是它的 <see cref="IViewHandlerProvider"/>。</summary>
    sealed class TestApplication : MxuiApplication
    {
        // 本夹具从不运行应用，以下三个钩子都不会被调到 ——
        // 保持空实现而不是抛异常，是为了万一将来有人顺手跑起来时不至于莫名其妙地炸。
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    /// <summary>
    /// 按<b>接口</b>解析 Handler，规则与八个平台的
    /// <c>ViewHandlerProviderBase.OnCreateViewHandler</c> 一致（见类型注释）。
    ///
    /// <para>
    /// 顺序有讲究，与平台侧同一条警告：接口之间有继承关系
    /// （<c>IPanel</c> 比 <c>IVirtualView</c> 具体），必须<b>先匹配最具体的意图</b>，
    /// 否则会被宽泛的分支先截走。
    /// </para>
    /// </summary>
    sealed class RecordingHandlerProvider : ViewHandlerProviderBase
    {
        protected override IViewHandler? OnCreateViewHandler(Type type)
        {
            if (typeof(ITrayIcon).IsAssignableFrom(type)) return new NoopHandler();
            if (typeof(IWindow).IsAssignableFrom(type)) return new NoopHandler();
            if (typeof(DrawingContentView).IsAssignableFrom(type)) return new NoopHandler();
            // IPopup 排在 IWindow 之后，与八个平台的 ViewHandlerProviderBase 同序
            // （如 Mxui.Wasm/ViewHandlerProvider.cs：先 IWindow 再 IPopup）。
            // Popup 不实现 IPanel/IButton/IPointerTarget，没有这条分支就解析不到 Handler，
            // 而 MxObject 的构造函数强制要求解析成功 —— 于是 `new Popup()` 在 Core 层测试里会当场炸掉。
            if (typeof(IPopup).IsAssignableFrom(type)) return new NoopHandler();
            // IFileDialog 是"虚拟对象"档（同 ITrayIcon）：有 Handler，但不是 IView。
            // 它与 ITrayIcon 无继承关系，放在这里只是按"具体程度"排在宽泛分支之前。
            if (typeof(IFileDialog).IsAssignableFrom(type)) return new NoopHandler();
            // IMessageBox 同属"虚拟对象"档（与 ITrayIcon / IFileDialog 并列，三者互不继承）。
            if (typeof(IMessageBox).IsAssignableFrom(type)) return new NoopHandler();
            // IScrollViewer 继承 IPanel：更具体的意图必须先匹配，否则会被 IPanel 分支截走。
            if (typeof(IScrollViewer).IsAssignableFrom(type)) return new NoopHandler();
            if (typeof(IPanel).IsAssignableFrom(type)) return new NoopHandler();
            if (typeof(IButton).IsAssignableFrom(type)) return new NoopHandler();
            // ITextBlock 是 native 文本控件（View 直继承，不实现 IPanel/IButton/IPointerTarget），
            // 没有这条分支 `new TextBlock()` 就解析不到 Handler，构造函数当场炸。
            if (typeof(ITextBlock).IsAssignableFrom(type)) return new NoopHandler();
            // ITextBox 同为叶子（: IView + IForeground），规则同上。
            if (typeof(ITextBox).IsAssignableFrom(type)) return new NoopHandler();
            // IImage 同为纯展示叶子（: IView），规则同上。
            if (typeof(IImage).IsAssignableFrom(type)) return new NoopHandler();
            // INativeViewHost（① 同进程原生视图托管）同为叶子，规则同上。
            if (typeof(MicroSugar.Mxui.Hosting.INativeViewHost).IsAssignableFrom(type)) return new NoopHandler();
            // IPointerTarget 是 2026-09 新增的"意图声明"接口（见 IPointerTarget.cs）：
            // 只有声明要收指针事件的视图才实现它（Button/Panel/Border/Canvas/Grid/Stack/
            // ScrollViewer 通过 PointerView 间接获得），Window/Popup 不实现。
            // 放在 IButton 之后是因为 Button/Panel 也实现 IPointerTarget ——
            // 更具体的 IButton/IPanel 分支必须先匹配，否则会被 IPointerTarget 截走。
            if (typeof(IPointerTarget).IsAssignableFrom(type)) return new NoopHandler();
#if MXUI_TEST_WEBVIEW
            // IWebView 住在独立的 WebView 工程里，规则同八个平台：
            // 主桥不认识它、由子 Provider 兜底。这里为了能 new 出 WebView 才认识它，
            // 与"主桥不认识"这件事不矛盾 —— 本夹具不是主桥，是测试用的最小 Provider。
            if (typeof(IWebView).IsAssignableFrom(type)) return new NoopHandler();
#endif

            return null;
        }
    }

    /// <summary>
    /// 什么都不做的 Handler：不建原生控件、不记日志、不复用。
    ///
    /// <para>
    /// <b>为什么 <c>Invoke</c> 返回 <c>true</c> 而不是 <c>false</c></b>：
    /// 框架里 <c>false</c> 的含义是"<b>没有注册</b>这个命令，已静默降级"
    /// （见 <see cref="LayoutCommands"/>）。而本夹具是"注册了、收到了、照单执行了"，
    /// 只是执行的效果是空 —— 返回 <c>true</c> 才与真实 handler 的语义一致。
    /// 想观察命令内容的测试请用各自文件里带记录的 Handler，不要改这里。
    /// </para>
    /// </summary>
    sealed class NoopHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => true;
    }
}
