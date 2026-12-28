using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「能力接口闸门」的框架侧契约回归护栏。
///
/// <para>
/// <b>为什么单独立一个文件</b>：2026-09-16 的 Button 背景审计暴露了一种
/// 读代码看不出、运行也不报错的失效形态 ——
/// <see cref="IView.Background"/> <b>有映射键</b>（注册在全局共享的
/// <see cref="ViewHandler.ViewMapper"/> 上游）、<b>能写、能进通道</b>，
/// 但 <c>ViewHandler.MapBackground</c> 第一句
/// <c>if (handler is not IBackgroundSetter setter) return;</c> 直接早退，
/// 而不抛、不警告、不记日志。当时八个 <c>ButtonHandler</c> 无一实现该接口，
/// 于是"设了背景完全没反应"。
/// </para>
///
/// <para>
/// 这条闸门本身是<b>对的</b>（可降级能力，与 <c>LayoutCommands</c> 里
/// "没注册的命令 Invoke 返回 false"同一种态度），所以不该改。
/// 但它的两条边必须被钉住，因为它们决定了排查方向：
/// <list type="number">
/// <item><b>没声明接口 ⇒ 静默无操作</b>。这条决定了排查时的判据 ——
/// 遇到"属性写了没效果"，<b>先查目标 handler 有没有声明接口，而不是去查映射键</b>。
/// 若哪天有人把早退改成抛异常，本测试会先红掉。</item>
/// <item><b>声明了接口 ⇒ 原样收到值，且 <c>null</c> 也必须送一次</b>。
/// <c>null</c> 的语义是"不干预"（撤下框架设过的背景），是平台需要<b>执行的动作</b>，
/// 不是"没有值、可以省掉一次调用" —— 后者会让"先设红再清空"卡在红色上。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>本文件为什么不需要加载平台程序集</b>：闸门在 Core 里，用假 handler 就能验。
/// "八个平台的 ButtonHandler 各自有没有声明这个接口"是桥接层的 review 项
/// （见 skill 的能力接口现状清单），不是 Core 测试能覆盖的 —— 别把这两件事混起来。
/// </para>
/// </summary>
[TestClass]
public class BackgroundGateContractTests
{
    /// <summary>没声明 <see cref="IBackgroundSetter"/> 的假 handler —— 模拟"接线到一半的桥"。</summary>
    sealed class IncapableHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => true;
        public void DisconnectHandler() { }
    }

    /// <summary>声明了 <see cref="IBackgroundSetter"/> 的假 handler，把每次收到的值记下来。</summary>
    sealed class CapableHandler : IViewHandler, IBackgroundSetter
    {
        public List<Brush?> Received { get; } = new();

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => true;
        public void DisconnectHandler() { }

        public void SetBackground(Brush? brush) => Received.Add(brush);
    }

    /// <summary>
    /// 只实现 <see cref="IVirtualView"/>、<b>不</b>实现 <see cref="IView"/> 的假视图。
    /// 用来验"背景是 <see cref="IView"/> 上的概念，转不过去就跳过"。
    /// </summary>
    sealed class BareVirtualView : IVirtualView
    {
        public IViewHandler? Handler { get; set; }
        public IVirtualView? Parent { get; set; }
    }

    /// <summary>
    /// 取全局上游的 <c>Background</c> 映射动作。<b>刻意走 <see cref="ViewHandler.ViewMapper"/></b>
    /// 而不是某个平台的 ButtonMapper —— 后者在桥接程序集里，Core 测试看不见；
    /// 而八个平台真正共享的正是这一份上游，取它才能验到"所有 handler 都会执行到"的那条路径。
    /// </summary>
    static Action<IViewHandler, IVirtualView> BackgroundAction()
    {
        var action = ViewHandler.ViewMapper.GetProperty(nameof(IView.Background));
        Assert.IsNotNull(action,
            "全局上游里必须有 Background 键 —— 这是'八个平台一次到位'的注册点（见 MapperContractTests 的键空间闸门）。");
        return action;
    }

    [TestMethod]
    public void 未声明能力接口的_handler_收到背景时必须静默无操作()
    {
        TestAppContext.EnsureInitialized();

        var view = new Button { Content = "b", Background = new SolidColorBrush(Colors.Red) };
        var handler = new IncapableHandler();

        // 关键断言是"不抛"，这一点由测试框架的异常传播负责 —— 本行不抛即通过。
        // 它锁的是闸门的**可降级**语义：没声明能力不构成错误。
        BackgroundAction()(handler, view);

        Assert.IsNull(handler.PlatformView,
            "未声明能力的 handler 什么都不该发生 —— 尤其不该被框架补一个平台视图出来。");
    }

    [TestMethod]
    public void 声明能力接口的_handler_必须原样收到_Brush_实例()
    {
        TestAppContext.EnsureInitialized();

        var brush = new SolidColorBrush(Colors.DodgerBlue);
        var view = new Button { Content = "b", Background = brush };
        var handler = new CapableHandler();

        BackgroundAction()(handler, view);

        Assert.AreEqual(1, handler.Received.Count, "背景变更必须恰好送一次。");
        // 断言**同一个实例**而不是"颜色相等"：框架侧的职责只有"取值 + 转交"，
        // 任何克隆/近似都会让平台拿到的不是用户设的那个对象（渐变/贴图尤其致命）。
        Assert.AreSame(brush, handler.Received[0],
            "框架侧不得替换或重建 Brush —— 职责只有'取值 + 转交'（见 ViewHandler.MapBackground）。");
    }

    [TestMethod]
    public void 背景设成_null_也必须送到平台一次()
    {
        TestAppContext.EnsureInitialized();

        // 先红后清空 —— 平台需要知道"该撤下底色了"。
        var view = new Button { Content = "b" };
        view.Background = new SolidColorBrush(Colors.Red);

        var handler = new CapableHandler();
        var map = BackgroundAction();

        map(handler, view);
        view.Background = null;
        map(handler, view);

        Assert.AreEqual(2, handler.Received.Count,
            "null 是'不干预'这个**动作**，不是'没有值可以省一次调用' —— 省掉会让控件停在上一轮的颜色上。");
        Assert.IsNotNull(handler.Received[0]);
        Assert.IsNull(handler.Received[1]);
    }

    [TestMethod]
    public void 虚拟视图不是_IView_时背景映射必须跳过()
    {
        var handler = new CapableHandler();

        // 不抛即可（IVirtualView 只承诺 Handler / Parent，Background 在 IView 上）。
        BackgroundAction()(handler, new BareVirtualView());

        Assert.AreEqual(0, handler.Received.Count,
            "不含布局/外观语义的虚拟视图没有 Background 可言，必须跳过而不是送 null —— " +
            "送 null 会被平台解释成'撤下底色'，凭空产生一次副作用。");
    }
}
