using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「能力接口闸门」在<b>前景</b>（<see cref="IButton.Foreground"/> /
/// <see cref="IForeground.Foreground"/>，公共取值通道 <see cref="IForeground"/>）这一侧的契约回归护栏。
///
/// <para>
/// <b>为什么与背景分开立一个文件</b>：这两个属性看起来只是"另一个外观属性"，
/// 但有三处结构性差别，每一条都是刻意的设计决定，值得各自钉住：
/// <list type="number">
/// <item>
/// <b>键的注册位置不同</b>。<see cref="IView.Background"/> 的键在全局共享的
/// <see cref="ViewHandler.ViewMapper"/> 上（八个平台的所有 handler 都会执行到）；
/// 而 <c>Foreground</c> 的键在各桥<b>自己的 <c>ButtonMapper</c></b> 上，
/// <b>刻意不进全局上游</b> —— 因为"前景"只对能画内容的控件成立，
/// 八个平台里有一半（UIKit / AppKit / Android 的视图基类）根本没有"视图级前景色"。
/// 往全局上游加键等于宣称"所有视图都有它"，那是一句不成立的话。
/// </item>
/// <item>
/// <b>值的类型不同</b>：背景是 <see cref="Brush"/>（有形态，画不了的要判要降级），
/// 前景是 <see cref="Color"/>（无形态，八平台全部能落地）。
/// 于是<b>前景没有降级分支</b>，测试里也没有"认不出的形态"要验。
/// </item>
/// <item>
/// <b>属性住在哪一层不同</b>：背景在 <see cref="IView"/> 上，前景在
/// <see cref="IButton"/> 上 —— 所以框架侧不存在"转不成 <see cref="IView"/> 就跳过"
/// 那条分支（映射体拿到的就是 <see cref="IButton"/>）。
/// </item>
/// </list>
/// </para>
///
/// <para>
/// <b>本文件同样验不到的那件事</b>（与背景侧一样，必须说清）：
/// "八个平台的 <c>ButtonHandler</c> 各自<b>有没有声明</b> <see cref="IForegroundSetter"/>
/// 与<b>有没有注册那个键</b>"是桥接层的 review 项，Core 测试看不见它们
/// （各桥是分开的程序集）。这两条漏掉的表现都是<b>静默无操作</b>，
/// 所以它们同时写在 skill 的能力接口清单里，改 handler 时回头对那行清单。
/// </para>
/// </summary>
[TestClass]
public class ForegroundGateContractTests
{
    /// <summary>没声明 <see cref="IForegroundSetter"/> 的假 handler —— 模拟"接线到一半的桥"。</summary>
    internal sealed class IncapableHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => true;
        public void DisconnectHandler() { }
    }

    /// <summary>声明了 <see cref="IForegroundSetter"/> 的假 handler，把每次收到的值记下来。
    /// internal：TextBlockContractTests 复用它验证 <see cref="ITextBlock"/> 走同一份闸门。</summary>
    internal sealed class CapableHandler : IViewHandler, IForegroundSetter
    {
        public List<Color?> Received { get; } = new();

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => true;
        public void DisconnectHandler() { }

        public void SetForeground(Color? color) => Received.Add(color);
    }

    [TestMethod]
    public void 未声明能力接口的_handler_收到前景时必须静默无操作()
    {
        TestAppContext.EnsureInitialized();

        var view = new Button { Content = "b", Foreground = Colors.Red };
        var handler = new IncapableHandler();

        // 关键断言是"不抛"，这一点由测试框架的异常传播负责 —— 本行不抛即通过。
        // 它锁的是闸门的**可降级**语义：没声明能力不构成错误。
        ForegroundMapping.Map(handler, view);

        Assert.IsNull(handler.PlatformView,
            "未声明能力的 handler 什么都不该发生 —— 尤其不该被框架补一个平台视图出来。");
    }

    [TestMethod]
    public void 声明能力接口的_handler_必须原样收到颜色()
    {
        TestAppContext.EnsureInitialized();

        var view = new Button { Content = "b", Foreground = Colors.DodgerBlue };
        var handler = new CapableHandler();

        ForegroundMapping.Map(handler, view);

        Assert.AreEqual(1, handler.Received.Count, "前景变更必须恰好送一次。");
        // 背景那边要断"同一个 Brush 实例"，这里断的是"同一个值" ——
        // Color 是**结构体**且实现了值相等（IEquatable），所以值相等就是"原样"，
        // 不存在"框架悄悄换了个近似颜色"这种可能（换了一定不等）。
        Assert.AreEqual(Colors.DodgerBlue, handler.Received[0],
            "框架侧不得替换或近似这个颜色 —— 职责只有'取值 + 转交'（见 ForegroundMapping.Map）。");
    }

    [TestMethod]
    public void 前景设成_null_也必须送到平台一次()
    {
        TestAppContext.EnsureInitialized();

        // 先设色后清空 —— 平台需要知道"该撤下我设过的文字色了"。
        var view = new Button { Content = "b" };
        view.Foreground = Colors.Red;

        var handler = new CapableHandler();

        ForegroundMapping.Map(handler, view);
        view.Foreground = null;
        ForegroundMapping.Map(handler, view);

        Assert.AreEqual(2, handler.Received.Count,
            "null 是'不干预'这个**动作**，不是'没有值可以省一次调用' —— " +
            "省掉会让控件停在上一轮的颜色上（背景侧同一条）。");
        Assert.AreEqual(Colors.Red, handler.Received[0]);
        Assert.IsNull(handler.Received[1]);
    }

    [TestMethod]
    public void 前景的默认值必须是不干预_null_而不是某个具体颜色()
    {
        TestAppContext.EnsureInitialized();

        var view = new Button { Content = "b" };

        Assert.IsNull(view.Foreground,
            "默认值必须是 null（不干预）。若默认成某个具体颜色，框架就会在每个按钮上" +
            "都写一遍文字色，把平台原生控件自带的主题前景色覆盖掉 —— " +
            "这与'原生映射保留原生观感'的立场冲突（与 Background 同一条理由）。");
    }

    [TestMethod]
    public void 前景的键_刻意不在全局上游里()
    {
        // 这条是**设计决定的可执行记录**，不是可选项：
        // 前景只对内容型控件成立（UIKit 的 UIView / AppKit 的 NSView / Android 的 View
        // 都没有"文字颜色"这个概念），所以它不该出现在八个平台所有 handler 的共同上游里。
        // 若哪天有人"顺手"把它挪进 ViewMapper，那条键空间闸门测试会红 ——
        // 有人可能只是去改那个数组；本测试的存在是为了让那次修改前先读到这段理由。
        Assert.IsNull(ViewHandler.ViewMapper.GetProperty(nameof(IButton.Foreground)),
            "IButton.Foreground 的键必须注册在各桥自己的 ButtonMapper 上，不进全局 ViewMapper —— " +
            "理由见 IForegroundSetter 的类型注释（前景不是所有视图都有的概念）。");

        // 反过来确认它确实还有一个"归属地"：这个键名在 Core 侧是可用的常量名，
        // 八个桥按同一个 nameof 注册（名字若被改动，八个桥的注册会集体静默失效）。
        Assert.AreEqual(typeof(Color?), typeof(IButton).GetProperty("Foreground")!.PropertyType);
    }
}
