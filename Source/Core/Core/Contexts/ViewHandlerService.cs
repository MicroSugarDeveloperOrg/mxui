namespace MicroSugar.Mxui.Contexts;

/// <summary>
/// 应用的主 Handler 容器 —— 全框架<b>唯一</b>可以挂接子 Provider 的类型。
///
/// <para>
/// <b>为什么只有它能挂</b>（2026-09-23 重构）：子链曾写在
/// <see cref="ViewHandlerProviderBase"/> 上，于是每个 Provider 都能长自己的链；
/// 而只要能长链，环就可能形成，环会让一次解析变成无限递归、
/// 把进程交给不可捕获的 <c>StackOverflowException</c>。
/// 把 <see cref="AppendViewHandlerProvider"/> 搬到这里之后，八个桥与其它扩展 Provider
/// <b>结构上就没有子链</b>（基类上根本没有那个方法）——
/// 「链是扁平的」由类型系统保证，不再依赖运行期断言。
/// "多个容器互挂成环"是唯一残留的路径，由基类的解析深度守卫兜成一条可诊断的异常。
/// </para>
///
/// <para>
/// <b>应用怎么拿到它</b>：<c>MxuiApplication.ViewHandlerProvider</c> 暴露的正是本类型的实例
/// （对外只读，装配用的 <c>AppendViewHandlerProvider</c> 不通过那个属性暴露）。
/// <c>ApplicationBuilder.Build()</c> 把 <c>UseViewHandler&lt;T&gt;()</c> 收集到的子 Provider
/// 挂到这里，装配点只有那一处。
/// </para>
/// </summary>
public class ViewHandlerService : ViewHandlerProviderBase, IViewHandlerProvider
{
    /// <summary>
    /// 追加的子 Provider 链。由 <see cref="AppendViewHandlerProvider"/> 注册，
    /// 在本容器的主链路（平台分发 → 登记表）都未命中时<b>按追加顺序</b>依次询问 ——
    /// 让 WebView 这类"主桥不认识、但子 Provider 认识"的类型仍能被解析出来。
    ///
    /// <para>
    /// <b>只增不减</b>：它是装配期累积的产物。"回到干净状态"的正确做法是换一个新容器
    /// （见 <c>MxuiApplication.ReplaceViewHandlerService</c>），
    /// 而不是逆向拆一个已经装配好的链。
    /// </para>
    /// </summary>
    readonly List<IViewHandlerProvider> _subProviders = new();

    /// <summary>
    /// 容器自己不做平台分发 —— 分发是八个桥的 <c>ViewHandlerProvider</c> 的职责。
    /// 容器只认自己的登记表（<see cref="ViewHandlerProviderBase.AppendViewHandler{T}"/> 登记的）
    /// 与自己的子链。
    /// </summary>
    protected override IViewHandler? OnCreateViewHandler(Type virtualViewType) => default;

    /// <summary>
    /// 注册一个子 Provider，扩充本应用能解析的虚拟视图类型。
    /// 解析顺序见 <c>ViewHandlerProviderBase.CreateViewHandler</c>：主链路优先，子 Provider 只兜底。
    ///
    /// <para><b>这是全框架唯一能装配子链的入口。</b>要加新的 Handler Provider，请挂到同一个主容器上
    /// （<c>ApplicationBuilder.UseViewHandler&lt;T&gt;()</c> 就是它的装配糖），
    /// 不要在某个子 Provider 上再挂一层 —— 基类上根本没有那个方法。</para>
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="viewHandlerProvider"/> 为 null。</exception>
    /// <exception cref="InvalidOperationException"><paramref name="viewHandlerProvider"/> 就是本容器自己。</exception>
    public bool AppendViewHandlerProvider(IViewHandlerProvider? viewHandlerProvider)
    {
        // 与 AppendViewHandler 的既有姿态一致：装配期的错误要响亮，
        // 不要留一个"追加了但什么都没发生"的黑洞。
        if (viewHandlerProvider is null)
            throw new ArgumentNullException(nameof(viewHandlerProvider));

        // 自引用 = 解析任何未登记类型时无限递归。类型上拦不住（参数是接口，而对方多半也是本类型），
        // 所以在装配点显式拦下 —— 深度守卫也能兜住，但报出来的位置会离装配点很远、含糊得多。
        if (ReferenceEquals(viewHandlerProvider, this))
            throw new InvalidOperationException(
                "A view handler service cannot append itself as a sub provider; "
                + "resolving any unregistered type would recurse forever.");

        _subProviders.Add(viewHandlerProvider);
        return true;
    }

    /// <summary>
    /// 子链就是容器对"主链路没命中"的回答：按追加顺序问一遍，谁先给出 handler 就归谁。
    /// 顺序确定才有"谁兜底"可言 —— 换成无序容器会让"同一个类型由哪个子桥接管"
    /// 随运行环境漂移，且不抛任何异常。
    /// </summary>
    protected override IViewHandler? CreateViewHandlerFallback(Type virtualViewType)
    {
        foreach (var sub in _subProviders)
        {
            var fromSub = sub.CreateViewHandler(virtualViewType);
            if (fromSub is not null) return fromSub;
        }

        return null;
    }
}
