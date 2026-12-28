namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「能力接口闸门」在 <see cref="IView.ClipToBounds"/> 上的回归护栏 ——
/// 与 <c>BackgroundGateContractTests</c> 完全同形，锁的是同两条边。
///
/// <para>
/// <b>为什么这么一件小事要单独立一个文件</b>：这套闸门（映射键在全局上游、
/// 平台侧用 <c>if (handler is IXxxSetter s)</c> 早退）在框架里出现了三次
/// （背景、前景、裁剪），而它的失效形态是<b>读代码看不出、运行也不报错</b>的：
/// 键一定在链上（全局上游），属性一定写得进去，只是目标 handler 没声明接口时
/// 那句早退把它整个吃掉。三处各钉一遍，是因为它们的三条边各自会被人"顺手改掉"。
/// </para>
///
/// <para>
/// <b>本文件为什么不需要加载平台程序集</b>：闸门在 Core 里，用假 handler 就能验。
/// "八个平台的容器 handler 各自有没有声明 <see cref="IClipBoundsSetter"/>"是桥接层的
/// review 项（Core 测试看不见平台程序集），不是本文件能覆盖的 —— 两件事别混。
/// </para>
/// </summary>
[TestClass]
public class ClipToBoundsGateContractTests
{
    /// <summary>没声明 <see cref="IClipBoundsSetter"/> 的假 handler —— 模拟"接线到一半的桥"。</summary>
    sealed class IncapableHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => true;
        public void DisconnectHandler() { }
    }

    /// <summary>声明了 <see cref="IClipBoundsSetter"/> 的假 handler，把每次收到的值记下来。</summary>
    sealed class CapableHandler : IViewHandler, IClipBoundsSetter
    {
        public List<bool> Received { get; } = new();

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => true;
        public void DisconnectHandler() { }

        public void SetClipToBounds(bool clipToBounds) => Received.Add(clipToBounds);
    }

    /// <summary>
    /// 只实现 <see cref="IVirtualView"/>、<b>不</b>实现 <see cref="IView"/> 的假视图。
    /// 用来验"裁剪是 <see cref="IView"/> 上的概念，转不过去就跳过"。
    /// </summary>
    sealed class BareVirtualView : IVirtualView
    {
        public IViewHandler? Handler { get; set; }
        public IVirtualView? Parent { get; set; }
    }

    /// <summary>
    /// 取全局上游的 <c>ClipToBounds</c> 映射动作。<b>刻意走 <see cref="ViewHandler.ViewMapper"/></b>
    /// 而不是某个平台的 PanelMapper —— 后者在桥接程序集里，Core 测试看不见；
    /// 而八个平台真正共享的正是这一份上游，取它才能验到"所有 handler 都会执行到"的那条路径。
    /// </summary>
    static Action<IViewHandler, IVirtualView> ClipAction()
    {
        var action = ViewHandler.ViewMapper.GetProperty(nameof(IView.ClipToBounds));
        Assert.IsNotNull(action,
            "全局上游里必须有 ClipToBounds 键 —— 这是'八个平台一次到位'的注册点（见 MapperContractTests 的键空间闸门）。");
        return action;
    }

    // —— 1. 默认值本身：这是个"主张"，不是"不干预" ——

    [TestMethod]
    public void 视图的_ClipToBounds_默认必须是_true()
    {
        TestAppContext.EnsureInitialized();

        // 这条钉的是**产品级决定**。
        // 谁想改成 false，会先在这里红掉，而不是在八个平台上悄悄改变行为。
        Assert.IsTrue(new Button { Content = "b" }.ClipToBounds,
            "默认必须是 true：false（让越界可见）在 WinForms 上物理上做不到、在 GTK3 上没有已验证路径，" +
            "两个平台付不起 ⇒ true 是唯一能让八平台语义一致的选择。见 IView.ClipToBounds 的说明。");
    }

    // —— 2. 闸门的两条边 ——

    [TestMethod]
    public void 未声明能力接口的_handler_收到裁剪时必须静默无操作()
    {
        TestAppContext.EnsureInitialized();

        var view = new Button { Content = "b", ClipToBounds = false };
        var handler = new IncapableHandler();

        // 关键断言是"不抛"，这一点由测试框架的异常传播负责 —— 本行不抛即通过。
        // 它锁的是闸门的**可降级**语义：没声明能力不构成错误。
        ClipAction()(handler, view);

        Assert.IsNull(handler.PlatformView,
            "未声明能力的 handler 什么都不该发生 —— 尤其不该被框架补一个平台视图出来。");
    }

    [TestMethod]
    public void 声明能力接口的_handler_必须收到_false()
    {
        TestAppContext.EnsureInitialized();

        var view = new Button { Content = "b", ClipToBounds = false };
        var handler = new CapableHandler();

        ClipAction()(handler, view);

        Assert.AreEqual(1, handler.Received.Count, "裁剪变更必须恰好送一次。");
        Assert.IsFalse(handler.Received[0], "框架侧不得替平台改写值 —— 职责只有'取值 + 转交'。");
    }

    [TestMethod]
    public void 声明能力接口的_handler_必须收到默认的_true()
    {
        TestAppContext.EnsureInitialized();

        // 用户从没设过 ClipToBounds —— 它仍是 true，而且**必须送出去**。
        // 这不是"多余的一次调用"：GTK4 / WinUI / iOS / macOS 四桥的原生默认值在
        // "不裁"那一侧，收到这个 true 才是它们打开裁剪的时机。
        // 若哪天有人加上"值等于默认值就不送"的优化，本测试会先红。
        var view = new Button { Content = "b" };
        var handler = new CapableHandler();

        ClipAction()(handler, view);

        Assert.AreEqual(1, handler.Received.Count,
            "默认值不是 null（不像 Background），所以它必须作为一次真实的动作送到平台。");
        Assert.IsTrue(handler.Received[0]);
    }

    [TestMethod]
    public void 先关再开必须各送一次()
    {
        TestAppContext.EnsureInitialized();

        var view = new Button { Content = "b" };
        var handler = new CapableHandler();
        var map = ClipAction();

        map(handler, view);              // 默认 true
        view.ClipToBounds = false;
        map(handler, view);
        view.ClipToBounds = true;
        map(handler, view);

        Assert.AreEqual(3, handler.Received.Count,
            "true → false → true 三个状态都必须被送到 —— 平台要的是'当前值'，省掉中间那次会让裁剪停在错误状态。");
        CollectionAssert.AreEqual(new[] { true, false, true }, handler.Received);
    }

    // —— 3. 不是 IView 的虚拟视图要跳过 ——

    [TestMethod]
    public void 虚拟视图不是_IView_时裁剪映射必须跳过()
    {
        var handler = new CapableHandler();

        // 不抛即可（IVirtualView 只承诺 Handler / Parent，ClipToBounds 在 IView 上）。
        ClipAction()(handler, new BareVirtualView());

        Assert.AreEqual(0, handler.Received.Count,
            "不含布局语义的虚拟视图连 LayoutRect 都没有，谈不上'裁到自己的边界'；" +
            "必须整个跳过，而不是送一个兜底值 —— 那会凭空产生一次平台副作用。");
    }
}
