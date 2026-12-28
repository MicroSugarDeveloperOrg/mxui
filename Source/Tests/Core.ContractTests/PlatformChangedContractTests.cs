namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「原生平台元素绑定变化」契约（<see cref="View.PlatformChanged"/>）的回归护栏。
///
/// <para>
/// <b>它与 <see cref="Window.PlatformInitialized"/> 是两件事</b>，本文件的第一条就是钉这个的：
/// <list type="bullet">
/// <item><c>PlatformChanged</c>：原生元素<b>已经产生并绑好</b> —— 构造期就发生，<b>可重复</b>、
/// 不去重，报的是"发生变化"。<b>每个视图都有它</b>（<c>ViewHandler.SetVirtualView</c> 对
/// 每一个元素触发）。</item>
/// <item><c>PlatformInitialized</c>：原生元素<b>活了</b>（进了活着的原生树）—— <b>一次性</b>、
/// 单调、幂等，报的是"此后平台答得出问题"。<b>只有窗口有它</b>（见
/// <see cref="IPlatformInitialized"/>）。</item>
/// </list>
/// 用一句话区分：前者是"元素<b>存在</b>"，后者是"元素<b>活了</b>"。
/// </para>
///
/// <para>
/// ★ 两个"平台"前缀的事件<b>射程不同</b>，这是刻意的、不是遗漏：绑定变化是 per-element 的
/// 客观事实（每个原生元素都有），而"平台就绪"只有窗口才有那个时刻。所以前者留在
/// <see cref="View"/>，后者只挂在 <see cref="Window"/> 上 —— 下面第一条与本文件末尾各钉一半。
/// </para>
///
/// <para>
/// <b>不测什么</b>：<b>哪条路径上报它</b>（<c>ViewHandler.SetVirtualView</c> 映射之后 /
/// <c>DisconnectHandler</c> 摘绑之后）需要真实的 <c>ViewHandler</c>，而它的三个抽象成员是
/// <c>private protected</c> —— 本测试程序集实现不了，所以那条链只能由桥侧与真机行为覆盖。
/// 这里把 Core 这一侧的规则（可重复、名字、与就绪是两件事）钉死。
/// </para>
/// </summary>
[TestClass]
public class PlatformChangedContractTests
{
    static Button NewButton()
    {
        TestAppContext.EnsureInitialized();
        return new Button { Content = "确定" };
    }

    /// <summary>
    /// ★ 本类的核心护栏：<b>不去重</b> —— 每次调用都报一次。
    ///
    /// <para>
    /// 这不是"忘了加幂等"。<c>SizeChanged</c> / <c>LocationChanged</c> / <c>ParentChanged</c>
    /// 同一族都是这个约定：报的是<b>一个发生过的变化</b>，每次变化都该报；"现在是什么状态"
    /// 另外查（这里查 <c>Handler?.PlatformView</c>）。给它加幂等会漏掉第二次绑定。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 每次调用都报不去重()
    {
        var button = NewButton();

        int fired = 0;
        button.PlatformChanged += (_, _) => fired++;

        button.OnPlatformChanged();
        button.OnPlatformChanged();
        button.OnPlatformChanged();

        Assert.AreEqual(3, fired,
            "“变化”每次都要报 —— 与 PlatformInitialized 的幂等正好相对（那个报的是“时点”）。");
    }

    /// <summary>
    /// 没绑过就没人报（与"等不到事件是正常状态"同一条前提）：<c>PlatformChanged</c> 的首次
    /// 必然发生在<b>构造期</b>（原生元素由 <c>MxObject</c> 构造函数里的 <c>SetVirtualView</c>
    /// 创建），那一刻订阅者还不存在 —— 所以"一次都收不到"是正常状态。
    /// </summary>
    [TestMethod]
    public void 构造期已过去所以订阅不到首次绑定()
    {
        var button = NewButton();

        int fired = 0;
        button.PlatformChanged += (_, _) => fired++;   // 挂上时构造早已完成

        Assert.AreEqual(0, fired,
            "首次绑定发生在构造期，订阅者那时还不存在 —— 这是刻意的，不是缺陷。"
            + "要拿“现在的原生元素”请读 Handler / Handler.PlatformView。");
    }

    /// <summary>
    /// 命名护栏：<c>PlatformChanged</c> 同样要带 <c>Platform</c> 限定 ——
    /// 防"以后有人把它简写成 <c>Changed</c>"：那个名字太泛（什么变了？），
    /// 且与 <c>ParentChanged</c> / <c>SizeChanged</c> 一族无从区分是什么变了。
    ///
    /// <para>
    /// 本用例顺带钉住两个 <c>Platform*</c> 事件的<b>射程差异</b>：绑定变化留在
    /// <see cref="View"/>（per-element 的客观事实），平台就绪只在 <see cref="Window"/> 上
    /// （只有窗口才有那个时刻）。谁把就绪挪回 <see cref="View"/>，这里变红。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 事件名带Platform限定()
    {
        Assert.IsNotNull(typeof(View).GetEvent("PlatformChanged"));
        Assert.IsNull(typeof(View).GetEvent("Changed"),
            "裸 Changed 太泛（什么变了？），且会与各控件的既有事件抢名字。");

        // 射程差异：绑定变化在每个视图上，就绪只在窗口上。
        Assert.IsNotNull(typeof(Window).GetEvent("PlatformChanged"),
            "窗口也继承到绑定变化事件 —— 窗口的原生元素同样存在/被摘掉。");
        Assert.IsNull(typeof(View).GetEvent("PlatformInitialized"),
            "就绪不该出现在 View 上 —— 那是窗口独有的事实，见 IPlatformInitialized。");
    }
}
