using MicroSugar.Mxui.Contexts;
using System.Reflection;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <b>子 Provider 链</b>与 <b>WebView 模块契约</b>的回归护栏。
///
/// <para>
/// 子 Provider 链是"需要额外包才能承载的控件"（WebView 是第一个）赖以成立的那条机制：
/// 主桥不认识某个虚拟视图类型，由独立的子桥工程提供一个只认识它的 Provider，
/// 经 <c>ApplicationBuilder.UseViewHandler&lt;TViewHandlerProvider&gt;(...)</c> 挂进主容器的子链。
/// </para>
///
/// <para>
/// <b>只有主容器 (<see cref="ViewHandlerService"/>) 能持有子链</b>（2026-09-23 重构）：
/// 链曾经写在 <see cref="ViewHandlerProviderBase"/> 上，于是每个 Provider 都能长链、
/// 环因此可能形成，而环 = 无限递归 = 不可捕获的 <c>StackOverflowException</c>。
/// 现在"链只可能是扁平的"由类型系统保证，唯一残留的成环路径（容器互挂）
/// 由解析深度守卫兜成一条可诊断的异常。这两条都有下面第 1.5 节的护栏钉住。
/// </para>
///
/// <para>
/// <b>这里测的是 Core 层的机制，不是某个平台</b>：下面两个假 Provider 与
/// <see cref="ISubOnlyView"/> / <see cref="ISharedView"/> 都不碰任何原生控件，
/// 所以本文件可以住在不引用任何桥接的测试工程里（同
/// <see cref="MapperContractTests"/> 的立场）。真实平台行为只能上真机验收。
/// </para>
///
/// <para>
/// 锁的是几条"以后不许悄悄改掉"的线：
/// <list type="bullet">
/// <item><b>主链路永远优先</b> —— 子 Provider 只兜底。</item>
/// <item><b>解析不到返回 <c>null</c>，不抛</b> —— 由 <c>MxObject</c> 转成描述性异常。</item>
/// <item>子 Provider 按<b>追加顺序</b>依次询问。</item>
/// <item><b>能挂子链的只有主容器一个类型</b> —— 基类与接口上都不许再有"挂接"成员。</item>
/// <item><b>自环与环都必须响亮地抛</b> —— 绝不能让它们退化成进程崩溃。</item>
/// <item><c>IWebView</c> 的<b>成员集合</b>（新增成员是破坏性变更，八个桥要同步实现）。</item>
/// <item><c>WebViewCommands</c> 的键<b>全部带前缀</b>。</item>
/// <item><c>WebView</c> 上"平台产生的状态"<b>不得有写入口</b>。</item>
/// </list>
/// </para>
/// </summary>
[TestClass]
public partial class SubProviderChainContractTests
{
    // ==================== 测试替身 ====================

    /// <summary>只有子 Provider 认识的虚拟视图契约 —— 模拟 <c>IWebView</c> 那种"主桥不认识"的类型。</summary>
    interface ISubOnlyView : IVirtualView { }

    /// <summary>主链路与子 Provider <b>都</b>认识 —— 用来验证优先级。</summary>
    interface ISharedView : IVirtualView { }

    /// <summary>能报出"谁创建了我"的最小 Handler。</summary>
    sealed class TaggedHandler : IViewHandler
    {
        public TaggedHandler(string tag) => Tag = tag;

        public string Tag { get; }
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => true;
    }

    /// <summary>
    /// 扮演"主容器"的替身：只认识 <see cref="ISharedView"/>。
    /// 必须继承 <see cref="ViewHandlerService"/> —— 只有它才有 <c>AppendViewHandlerProvider</c>，
    /// 这也正是本文件要反复验证的那件事。
    /// </summary>
    sealed class MainProvider : ViewHandlerService
    {
        protected override IViewHandler? OnCreateViewHandler(Type type)
            => typeof(ISharedView).IsAssignableFrom(type) ? new TaggedHandler("main") : null;
    }

    /// <summary>认识两种类型的"子 Provider"，<paramref name="tag"/> 用来区分是哪一个被问到了。</summary>
    sealed class SubProvider(string tag) : ViewHandlerProviderBase
    {
        protected override IViewHandler? OnCreateViewHandler(Type type)
            => typeof(ISubOnlyView).IsAssignableFrom(type) || typeof(ISharedView).IsAssignableFrom(type)
                ? new TaggedHandler(tag)
                : null;
    }

    // ==================== 一、子 Provider 链的解析语义 ====================

    [TestMethod]
    public void 主provider_解析不到时返回null而不是抛异常()
    {
        // 这条是"可选控件"得以成立的前提：主桥不认识 IWebView，必须安静地返回 null，
        // 而不是抛异常 —— 否则任何应用只要没挂 WebView 子 Provider，就会在
        // 解析任何别的类型时被炸掉。
        Assert.IsNull(new MainProvider().CreateViewHandler(typeof(ISubOnlyView)));
    }

    [TestMethod]
    public void 子provider_追加后能解析出主链路不认识的类型()
    {
        var main = new MainProvider();

        Assert.IsTrue(main.AppendViewHandlerProvider(new SubProvider("sub")));

        var handler = main.CreateViewHandler(typeof(ISubOnlyView));
        Assert.IsNotNull(handler);
        Assert.AreEqual("sub", ((TaggedHandler)handler).Tag);
    }

    [TestMethod]
    public void 子provider_主链路永远优先_两者都认识时主链路胜出()
    {
        // 这是设计意图，不是巧合：主桥的分发更具体（IWindow / IPanel / IButton …），
        // 应当先被问到；子 Provider 只是兜底。顺序反过来会让子桥有机会
        // 悄悄劫持主桥本该处理的类型。
        var main = new MainProvider();
        main.AppendViewHandlerProvider(new SubProvider("sub"));

        var handler = main.CreateViewHandler(typeof(ISharedView));
        Assert.IsNotNull(handler);
        Assert.AreEqual("main", ((TaggedHandler)handler).Tag);
    }

    [TestMethod]
    public void 登记表_优先于子provider()
    {
        // 完整解析顺序：① 平台分发 → ② 登记表 → ③ 子 Provider 链。
        // 这条锁住 ② 与 ③ 的相对位置 —— 反过来的话，
        // "外部想自己接管某个类型"这个既有能力就会被子桥架空。
        var main = new MainProvider();
        main.AppendViewHandler<ISubOnlyView>(() => new TaggedHandler("registry"));
        main.AppendViewHandlerProvider(new SubProvider("sub"));

        var handler = main.CreateViewHandler(typeof(ISubOnlyView));
        Assert.IsNotNull(handler);
        Assert.AreEqual("registry", ((TaggedHandler)handler).Tag);
    }

    [TestMethod]
    public void 子provider_多个子provider按追加顺序依次询问()
    {
        // 顺序确定才有"谁兜底"可言。若改成无序容器，"同一个类型由哪个子桥接管"
        // 会随运行环境漂移，且不抛任何异常。
        var main = new MainProvider();
        main.AppendViewHandlerProvider(new SubProvider("first"));
        main.AppendViewHandlerProvider(new SubProvider("second"));

        var handler = main.CreateViewHandler(typeof(ISubOnlyView));
        Assert.IsNotNull(handler);
        Assert.AreEqual("first", ((TaggedHandler)handler).Tag);
    }

    [TestMethod]
    public void 子provider_追加null必须抛异常()
    {
        // 与 AppendViewHandler 的既有姿态一致：装配期的错误要响亮，
        // 不要留一个"追加了但什么都没发生"的黑洞。
        Assert.ThrowsExactly<ArgumentNullException>(() => new MainProvider().AppendViewHandlerProvider(null!));
    }

    // ==================== 一·五、扁平结构与"环必须响亮地抛" ====================
    //
    // 这一节是 2026-09-23 那次修复的直系护栏。背景：链曾经挂在基类上，
    // 于是"把主容器追加到它自己的子链上"这种写法在类型上是合法的，
    // 而它让解析任何未登记类型都无限自调 —— 实测 6873 层后进程被
    // StackOverflowException 带走（不可捕获、没有可读的错误位置）。

    [TestMethod]
    public void 能挂子链的只有主容器_基类与接口上都不许再有这个成员()
    {
        // 这是这次重构的**核心不变式**，用反射钉死。有了它，
        // "链深度恒为 2"就是类型系统保证的，不再需要运行期的结构断言。
        // 谁哪天把 AppendViewHandlerProvider 搬回基类或接口（"顺手统一一下"），
        // 环的入口就会重新打开 —— 那条路会先撞在这条测试上。
        const BindingFlags declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        const string member = nameof(ViewHandlerService.AppendViewHandlerProvider);

        Assert.IsNull(typeof(ViewHandlerProviderBase).GetMethod(member, declared),
            "基类上又长出了 AppendViewHandlerProvider —— 八个桥与其他扩展 Provider 会重新获得长链的能力。");
        Assert.IsNull(typeof(IViewHandlerProvider).GetMethod(member, declared),
            "接口上不该有 AppendViewHandlerProvider —— 那等于向所有实现开放'挂子链'。");
        Assert.IsNotNull(typeof(ViewHandlerService).GetMethod(member, declared),
            "ViewHandlerService 必须保留 AppendViewHandlerProvider —— 否则没有地方能挂子 Provider 了。");
        Assert.IsTrue(typeof(ViewHandlerProviderBase).IsAssignableFrom(typeof(ViewHandlerService)));
    }

    [TestMethod]
    public void 主容器_不允许把自己追加到自己()
    {
        // 自引用在类型上拦不住（参数是接口，而对方多半也是 ViewHandlerService），
        // 所以必须在装配点拦下，而且要在**追加的那一刻**就抛 ——
        // 留到解析时才发现，报出来的位置会离装配点很远。
        var main = new MainProvider();

        Assert.ThrowsExactly<InvalidOperationException>(() => main.AppendViewHandlerProvider(main));

        // 被拒之后结构必须还是干净的：自引用没进链，解析照旧安静地返回 null。
        Assert.IsNull(main.CreateViewHandler(typeof(ISubOnlyView)));
    }

    [TestMethod]
    public void 容器互挂成环必须抛可诊断异常而不是爆栈()
    {
        // 只有容器能挂子项，所以**唯一**残留的成环路径就是"两个容器互挂"。
        // 环让解析深度无限增长，因此深度守卫对任何环都必然生效 ——
        // 关键是它必须表现为一条能读懂、能定位的异常，而不是不可捕获的
        // StackOverflowException（进程直接消失，连日志都留不下）。
        //
        // 这里用 ISubOnlyView（两边都不认识）才走得到"一路问到底"这条路；
        // 换成 ISubOnlyView 之外的、能被命中的类型，环根本不会被走到。
        var a = new MainProvider();
        var b = new MainProvider();
        a.AppendViewHandlerProvider(b);
        b.AppendViewHandlerProvider(a);

        var error = Assert.ThrowsExactly<InvalidOperationException>(
            () => a.CreateViewHandler(typeof(ISubOnlyView)));

        Assert.IsTrue(error.Message.Contains("circular"),
            $"环的错误消息必须点明'可能是环'，实际拿到的是：{error.Message}");
    }
}
