namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「平台已就绪」契约（<see cref="IPlatformInitialized"/>）的回归护栏。
///
/// <para>
/// <b>测什么</b>：这条契约的<b>形状与语义</b> —— 一次性、单调、幂等、可事后查询，
/// 以及"它只挂在<b>窗口</b>上（<see cref="Window"/> / <see cref="IWindow"/>），
/// <b>不</b>挂到 <see cref="View"/> 或 <see cref="IView"/> 上"这条设计决定。
/// </para>
///
/// <para>
/// <b>不测什么</b>：哪个桥在什么时刻报它（WinUI 报的是内容根 <c>FrameworkElement.Loaded</c>）
/// 不在本文件射程内 —— 那是各桥自己的事，且需要真机。这里用<b>直接调
/// <see cref="IPlatformInitialized.OnPlatformInitialized"/></b> 把 Core 这一侧的规则钉死。
/// </para>
///
/// <para>
/// <b>为什么"等不到事件"必须是正常状态</b>：不是每个视图都有这个时刻 —— 控件族根本没有它
/// （见下），应用也可能跑在"平台在 <c>Shown</c> 时就已经答得出固有尺寸"的桥上。所以
/// "从不触发"必须是一种<b>安静的正常</b>，不能是错误、也不能挂起谁 —— 第 1 条就是这个前提的护栏。
/// </para>
///
/// <para>
/// ★ <b>为什么这个事实只属于窗口</b>（2026-09-30 收窄，本文件的核心护栏就是它）：
/// 八个桥的上报点<b>全部</b>是窗口视图 —— 五个 handler 的虚视图类型本来就是 <c>IWindow</c>，
/// 三个移动端本来就用 <c>mainView is IWindow windowView</c>。没有任何一个平台会为"某个控件"
/// 报这件事。它一度挂在 <see cref="View"/> 上、靠 Core 顺虚拟树<b>级联</b>下发给全部控件；
/// 级联确实能让控件收到事件，但那是 Core 单方面推销下去的假象，平台侧并没有对应的时刻 ——
/// 于是还得在文档里为"浮层是级联的例外"写一整节。收窄到 <see cref="Window"/> 之后：
/// 级联、级联的例外、以及"控件级会不会被谎报成就绪"这一整类问题<b>在结构上消失</b>。
/// </para>
/// </summary>
[TestClass]
public class PlatformInitializedContractTests
{
    /// <summary>取一个真实的窗口。它是这条契约<b>唯一</b>的实现者。</summary>
    static Window NewWindow()
    {
        TestAppContext.EnsureInitialized();
        return new Window();
    }

    [TestMethod]
    public void 未上报时就绪查询为假且不触发事件()
    {
        var window = NewWindow();

        int fired = 0;
        window.PlatformInitialized += (_, _) => fired++;

        Assert.IsFalse(window.IsPlatformInitialized, "没有任何桥上报过 ⇒ 还没就绪。");
        Assert.AreEqual(0, fired,
            "没上报就不该有事件 —— “等不到本事件是正常状态”，不是缺陷，更不该被谁合成一次。");
    }

    [TestMethod]
    public void 上报后就绪查询置位且事件触发一次()
    {
        var window = NewWindow();

        int fired = 0;
        window.PlatformInitialized += (_, _) => fired++;

        window.OnPlatformInitialized();

        Assert.IsTrue(window.IsPlatformInitialized);
        Assert.AreEqual(1, fired);
    }

    [TestMethod]
    public void 重复上报是幂等的()
    {
        var window = NewWindow();

        int fired = 0;
        window.PlatformInitialized += (_, _) => fired++;

        window.OnPlatformInitialized();
        window.OnPlatformInitialized();
        window.OnPlatformInitialized();

        Assert.AreEqual(1, fired,
            "就绪是单调的：报了不回退，也不能重复通知 —— 重复触发会让订阅方重复执行"
            + "“开始加载首页”这类动作（与 WebView 那条 Initialized 同一条理由）。");
        Assert.IsTrue(window.IsPlatformInitialized);
    }

    [TestMethod]
    public void 晚订阅者事后仍能查到已就绪()
    {
        var window = NewWindow();
        window.OnPlatformInitialized();

        int fired = 0;
        window.PlatformInitialized += (_, _) => fired++;   // 挂晚了：那一刻已经过去了

        Assert.AreEqual(0, fired, "一次性事件不补发 —— 这是刻意的，不欠账。");
        Assert.IsTrue(window.IsPlatformInitialized,
            "这正是“事件之外还要一个只读属性”的全部理由：晚订阅者（先 Open、后 +=）只能靠它。");
    }

    /// <summary>
    /// ★ 本类的核心护栏：契约只挂在<b>窗口</b>上 —— <see cref="Window"/> / <see cref="IWindow"/>
    /// 提供它，<see cref="View"/> / <see cref="IView"/> / 控件族 / 浮层<b>都不</b>提供。
    ///
    /// <para>
    /// 两个方向都拦：
    /// <list type="bullet">
    /// <item><b>往下跑</b>：谁把接口挪回 <see cref="View"/>（或挪到 <see cref="IView"/>），
    /// 下面第一条 <c>IsFalse</c> 立刻变红 —— 那会让每个控件都长出一个永不触发的成员，
    /// 并且重新打开"控件级被谎报成就绪"这个洞。</item>
    /// <item><b>往上丢</b>：谁把接口从窗口挪走，<c>IsTrue</c> 立刻变红。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <see cref="Popup"/> 那条断言是<b>浮层偏差的防腐剂</b>：浮层的原生宿主是独立顶层、
    /// 弹出前根本不存在，它一旦重新具备这个能力，"宿主窗口就绪 ≠ 浮层就绪"那个已经被结构性
    /// 消灭的问题就会再次出现。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 契约只挂在窗口上_View与控件族与浮层都不具备()
    {
        Assert.IsTrue(typeof(IPlatformInitialized).IsAssignableFrom(typeof(Window)),
            "窗口是这条契约唯一的实现者 —— 八个桥的上报点全是窗口视图。");
        Assert.IsTrue(typeof(IPlatformInitialized).IsAssignableFrom(typeof(IWindow)),
            "IWindow 型引用要直接可用 —— 桥侧因此一行都不用改。");

        Assert.IsFalse(typeof(IPlatformInitialized).IsAssignableFrom(typeof(View)),
            "View 不该承载它 —— 平台侧没有“这个控件活了”这个时刻。");
        Assert.IsFalse(typeof(IPlatformInitialized).IsAssignableFrom(typeof(Button)),
            "具体控件也不能有 —— 它只会在文档里欠一笔“本事件何时触发”的账。");
        Assert.IsFalse(typeof(IPlatformInitialized).IsAssignableFrom(typeof(Popup)),
            "浮层也不能有 —— 它的原生宿主弹出前不存在，具备它等于把“宿主窗口就绪”谎报成“浮层就绪”。");
        Assert.IsFalse(typeof(IPlatformInitialized).IsAssignableFrom(typeof(IView)),
            "IView 更不该承载它 —— 自绘控件（IDrawingElement）也继承 IView，却根本没有这个时刻。");
    }

    /// <summary>
    /// 命名护栏：三个成员<b>保持</b>带 <c>Platform</c> 限定词。
    ///
    /// <para>
    /// ✅ <b>诚实说明（2026-09-30）</b>：这条护栏<b>原先</b>的理由是硬的 —— 契约挂在
    /// <see cref="View"/> 上就必然与 <c>WebView</c> 已有的 <c>Initialized</c> /
    /// <c>IsInitialized</c> / <c>OnInitialized</c>（报的是 WebView2 <b>引擎</b>起来了）撞名。
    /// <b>收窄到 <see cref="Window"/> 之后，那个冲突已经不存在</b>（<c>Window</c> 不是
    /// <c>WebView</c>，两者只是同属 <c>View</c> 族）。所以保留前缀现在是为了另外两件事：
    /// </para>
    ///
    /// <list type="bullet">
    /// <item><b>别名成本</b>：八个桥的上报点、样例、设计文档都已按 <c>OnPlatformInitialized</c>
    /// 调用。改名是一次纯改名的破坏性变更，换不来任何行为。</item>
    /// <item><b>避免"就绪"这个词在同一族里被读成同一件事</b>：<c>Window</c> 与 <c>WebView</c>
    /// 同属 <see cref="View"/> 族，两边各有一个"就绪"（窗口侧 vs 引擎侧）——
    /// 裸名会让它们在阅读时、以及在将来若有共同基类收拢时再次被合并，
    /// 而那是两个不同的事实。</item>
    /// </list>
    ///
    /// <para>
    /// 谁把这个名字改成裸 <c>Initialized</c>，这里立刻变红。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 成员名必须带Platform限定()
    {
        Assert.IsNotNull(typeof(Window).GetEvent("PlatformInitialized"),
            "事件名要带 Platform 限定。");
        Assert.IsNotNull(typeof(Window).GetProperty("IsPlatformInitialized"),
            "只读查询名要带 Platform 限定。");
        Assert.IsNotNull(typeof(Window).GetMethod("OnPlatformInitialized", Type.EmptyTypes),
            "触发方法名要带 Platform 限定。");

        // 窗口自己**不许**出现裸 `Initialized` 一族：那个写法会被读成"和 WebView 的引擎就绪
        // 是同一件事"，而这两件事的时点与失败语义都不同（见接口注释）。
        Assert.IsNull(typeof(Window).GetEvent("Initialized"),
            "Window 上不得出现裸 Initialized —— 勿与 WebView 的引擎就绪事件混同。");
        Assert.IsNull(typeof(Window).GetProperty("IsInitialized"),
            "Window 上不得出现裸 IsInitialized —— 理由同上。");
        Assert.IsNull(typeof(Window).GetMethod("OnInitialized", Type.EmptyTypes),
            "Window 上不得出现裸 OnInitialized —— 理由同上。");
    }
}
