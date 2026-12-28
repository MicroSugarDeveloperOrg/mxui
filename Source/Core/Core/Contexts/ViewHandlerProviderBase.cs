namespace MicroSugar.Mxui;

/// <summary>
/// <see cref="IViewHandlerProvider"/> 的骨架实现：把"虚拟视图类型 → Handler"的解析
/// 拆成三步，先问平台、再查登记表、最后走兜底 hook。
///
/// <para>
/// <b>解析顺序</b>：
/// <list type="number">
/// <item>
/// <see cref="OnCreateViewHandler(Type)"/> —— 平台侧的类型分发。这一步是<b>唯一</b>
/// 让桥接层表达"这个平台用什么原生控件承载这个虚拟视图"的地方，
/// 因此它是 <c>abstract</c>：平台必须正面回答，不能靠继承基类蒙混过去。
/// </item>
/// <item>
/// <see cref="_mapViewHandler"/> —— <see cref="AppendViewHandler{TVirtualView,TPlatformView}"/>
/// 登记的工厂表。给"平台分发没覆盖、但外部想自己接管"的类型留的兜底入口。
/// </item>
/// <item>
/// <see cref="CreateViewHandlerFallback(Type)"/> —— 基类默认返回 <c>null</c> 的兜底 hook。
/// 只有主容器 <c>ViewHandlerService</c> 重写它去问自己的子 Provider 链，
/// 理由见下面的「为什么子 Provider 链不在这里」。
/// </item>
/// </list>
/// 三步都没命中就返回 <c>null</c>（而不是抛异常）：由调用方决定这是不是错误 ——
/// <c>MxObject</c> 的构造函数会把它转成一个指明根因的
/// <see cref="InvalidOperationException"/>。
/// </para>
///
/// <para>
/// <b>为什么只有一个抽象 hook</b>：这里曾经有一对
/// <c>OnCreateViewHandler&lt;T&gt;()</c> / <c>OnCreateViewHandler(Type)</c> 重载，
/// 而九个桥的泛型版实现清一色是 <c>=&gt; CreateViewHandler(typeof(T))</c> ——
/// 绕一圈回到基类的同名 <c>Type</c> 重载，什么信息都没多。既然泛型版没有独立的
/// 扩展语义，就把它收成基类里的 <c>=&gt; CreateViewHandler(typeof(T))</c>，
/// 抽象面从 2 个降到 1 个（九个桥各少一个 override）。
/// </para>
///
/// <para>
/// <b>为什么子 Provider 链不在这里</b>（2026-09-23 重构）：链曾经是本基类的一个
/// <c>List&lt;IViewHandlerProvider&gt;</c> 加一个 <c>AppendViewHandlerProvider</c>，
/// 于是"每个 Provider 都能长自己的链"在类型上是允许的 —— 而只要链上的某个节点
/// 也能长链，环就可能形成；环的后果是 <see cref="CreateViewHandler(Type)"/> 无限自调，
/// 在 .NET 上是 <c>StackOverflowException</c>：<b>不可捕获</b>，进程直接消失。
/// 现在链只活在 <c>ViewHandlerService</c> 里 —— 八个桥与其他扩展 Provider
/// <b>结构上就没有</b>子链（基类上根本没有那个方法），
/// 所以"链是扁平的"这件事由类型系统保证，不靠运行期断言。
/// 至于"多个容器互挂成环"这条路，由 <see cref="CreateViewHandler(Type)"/> 里的深度守卫兜住。
/// </para>
/// </summary>
public abstract class ViewHandlerProviderBase : IViewHandlerProvider
{
    /// <summary>Optional native focus integration; shared and drawing-only providers leave it null.</summary>
    protected virtual IViewFocusAdapter? FocusAdapter => null;
    /// <summary>
    /// 解析链的深度上限。正常装配是 2~3 层（主容器 → 子桥 Provider → WebView Provider），
    /// 撞到 16 层只可能是链被接成了环。
    /// </summary>
    private const int MaxResolutionDepth = 16;

    /// <summary>
    /// 当前线程正在解析的层数。
    ///
    /// <para>
    /// <b>为什么需要它</b>：链可以跨多个 Provider 实例、被接成任意环
    /// （<c>ViewHandlerService</c> 之间互挂就是一条类型上完全合法的环），
    /// 而环必须变成一条可诊断的异常，不能变成进程崩溃。
    /// 守卫因此放在<strong>统一入口</strong>上，不能下沉到某个实现里 ——
    /// 接口的任何实现都可能被挂进链。
    /// </para>
    ///
    /// <para>
    /// <c>[ThreadStatic]</c>：解析只在装配期发生、各线程各问各的；
    /// 进程级共享会让两个并发装配互相抬高计数、把正常装配误报成环。
    /// </para>
    /// </summary>
    [ThreadStatic] private static int _resolveDepth;

    Dictionary<Type, Func<IViewHandler>> _mapViewHandler = new();

    /// <summary>
    /// 登记一个 Handler 工厂，键是<b>虚拟视图类型</b>。
    /// 同类型重复登记会覆盖（幂等语义，便于重复装配）。
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="viewHandlerFactory"/> 为 null。</exception>
    public bool AppendViewHandler<TVirtualView, TPlatformView>(Func<IViewHandler<TVirtualView, TPlatformView>>? viewHandlerFactory)
        where TVirtualView : IVirtualView
        where TPlatformView : IPlatformView
    {
        if (viewHandlerFactory is null) return false;
        var type = typeof(TVirtualView);
        _mapViewHandler[type] = viewHandlerFactory;
        return true;
    }

    /// <summary>
    /// 登记一个 Handler 工厂，键是<b>虚拟视图类型</b>。
    /// 同上，同类型重复登记会覆盖。
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="viewHandlerFactory"/> 为 null。</exception>
    public bool AppendViewHandler<T>(Func<IViewHandler>? viewHandlerFactory) where T : IVirtualView
    {
        if (viewHandlerFactory is null) return false;
        var type = typeof(T);
        _mapViewHandler[type] = viewHandlerFactory;
        return true;
    }


    /// <summary>
    /// 泛型便利重载，语义与 <see cref="CreateViewHandler(Type)"/> 完全一致 ——
    /// 只是为了调用点能写成 <c>CreateViewHandler&lt;Button&gt;()</c>，
    /// 不再有任何按类型参数分派的额外语义。
    /// </summary>
    public IViewHandler? CreateViewHandler<T>() where T : IVirtualView => CreateViewHandler(typeof(T));

    /// <summary>
    /// 解析虚拟视图类型对应的 Handler：顺序见类型注释（平台分发 → 登记表 → 兜底 hook），
    /// 都没命中返回 <c>null</c>。
    ///
    /// <para>
    /// <paramref name="virtualViewType"/> 在这里挡住为 null，是为了让
    /// <see cref="OnCreateViewHandler(Type)"/> 的实现<b>不必</b>重复写空值检查 ——
    /// 抽象成员的契约由基类保证，派生类只管分发。
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="virtualViewType"/> 为 null。</exception>
    /// <exception cref="InvalidOperationException">解析链超过 <see cref="MaxResolutionDepth"/> 层（环）。</exception>
    public IViewHandler? CreateViewHandler(Type virtualViewType)
    {
        if (virtualViewType is null)
            throw new ArgumentNullException(nameof(virtualViewType));

        // 深度守卫放在入口：环会让深度无限增长，所以对任何环都必然生效；
        // 正常装配永远碰不到（见 MaxResolutionDepth 的注释），是零成本的那一侧。
        if (_resolveDepth >= MaxResolutionDepth)
            throw new InvalidOperationException(
                $"The view handler provider chain exceeded {MaxResolutionDepth} levels while resolving "
                + $"'{virtualViewType.FullName}'. It is probably circular: a provider reaches itself, "
                + "directly or indirectly, through its sub provider chain.");

        _resolveDepth++;
        try
        {
            var viewHandler = OnCreateViewHandler(virtualViewType);
            if (viewHandler is null)
            {
                _mapViewHandler.TryGetValue(virtualViewType, out var factory);
                viewHandler = factory is null ? CreateViewHandlerFallback(virtualViewType) : factory.Invoke();
            }
            if (viewHandler is ViewHandler handler) handler.FocusAdapter ??= FocusAdapter;
            return viewHandler;
        }
        finally { _resolveDepth--; }
    }

    /// <summary>
    /// 主链路（平台分发 → 登记表）都没命中时的兜底 hook，基类默认返回 <c>null</c>。
    ///
    /// <para>
    /// <b>为什么是虚方法而不是基类自己持有子链</b>："还有什么别的解析器可以问"
    /// 只有主容器知道 —— 子 Provider 链活在 <c>ViewHandlerService</c> 里、
    /// 由它重写本方法。八个桥与其它扩展 Provider 因此没有任何"长链"的能力，
    /// 见类型注释的「为什么子 Provider 链不在这里」。
    /// </para>
    /// </summary>
    protected virtual IViewHandler? CreateViewHandlerFallback(Type virtualViewType) => null;

    /// <summary>
    /// 平台侧的类型分发：给定虚拟视图类型，返回该平台用来承载它的 Handler；
    /// 本平台不认识这个类型就返回 <c>null</c>，交由登记表兜底。
    ///
    /// <para>
    /// 参数保证非 null（由 <see cref="CreateViewHandler(Type)"/> 拦下），
    /// 因此实现里不需要再写 <c>if (type is null) return default;</c>。
    /// </para>
    ///
    /// <para>
    /// <b>匹配顺序有讲究</b>：接口之间可能互相继承（例如 <c>ICanvas : IPanel</c>、
    /// <c>IStackPanel : IPanel</c>），所以必须<b>先匹配最具体的意图</b>，
    /// 否则会被宽泛的那个分支先截走。
    /// </para>
    /// </summary>
    protected abstract IViewHandler? OnCreateViewHandler(Type virtualViewType);
}
