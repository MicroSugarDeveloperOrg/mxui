using System.Runtime.CompilerServices;
using Gtk;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// 「能接纳一个子元素帧」的 GTK4 容器能力。
///
/// <para>
/// <b>为什么要这个接口？</b> 因为 GTK 的定位模型是「<b>父容器决定子元素位置</b>」——
/// 两版 GTK 都没有 <c>child.SetPosition(x, y)</c> 这样的 API（对照：WinForms 有
/// <c>Control.Location</c>、WinUI 有 <c>Canvas.SetLeft/SetTop</c>、iOS 有 <c>UIView.Frame</c>、
/// Wasm 有 CSS <c>left/top</c>）。GTK4 尤其明显：位置只能作为
/// <c>child.Allocate(width, height, -1, Gsk.Transform.Translate(point))</c> 的第四个参数
/// 传下去，而<b>谁来调 <c>Allocate</c></b> 由父容器的 layout manager 决定。
/// 于是"把布局结果落到原生控件"这件事，在这些平台上写一行就够了，
/// 在 GTK 上却必须交给父容器去做。
/// </para>
///
/// <para>
/// <b>不用这个接口会怎样？</b> 控件 handler 只能反过来问"我的父是谁"，
/// 写成 <c>if (parent is Fixed) … else if (parent is Box &amp;&amp; Layout.From(...)) …</c>
/// 这种类型嗅探。那样一来：① 每加一种容器就要改所有控件 handler；② <c>else</c> 分支没有兜底，
/// 新容器会<b>静默</b>拿到"不定位"（控件停在 (0,0)）—— 最难查的那类坏法。
/// 把"接纳帧"从<b>容器类型列举</b>改成<b>容器能力查询</b>后，新增容器只需"实现本接口 + 登记"，
/// 三个控件 handler 一行都不用动。
/// </para>
///
/// <para>
/// <b>语义</b>：传入的 frame 必须是<b>相对本容器</b>的坐标 ——
/// 与 <c>IView.LayoutRect</c> 的注释一致，也正是 Core 的 <c>SetFrame</c> 传下来的那份。
/// 容器负责在 <c>Allocate</c> 结算时把<b>自己的分配原点</b>加回去
/// （GTK4 的 <c>Allocate</c> 收到的已是最终尺寸，位置全靠 translate 表达）。
/// </para>
///
/// <para>
/// <b>谁实现了它</b>：<see cref="Layout"/>（Core 的 Panel / StackPanel / Grid 宿主）与
/// <c>CanvasHost.CanvasFixedHost</c>（Canvas 宿主，包一个原生 <see cref="Fixed"/>）。
/// </para>
///
/// <para>
/// <b>为什么是 <c>internal</c>（这是刻意的，不是疏漏）</b>：本接口是<b>框架内部的容器/控件分工约定</b>，
/// 不是对外扩展点。第三方要自己加一个容器，光实现本接口是<b>不够</b>的 ——
/// 上游还差两步：① <see cref="ViewHandlerProvider.OnCreateViewHandler(Type)"/> 的类型分发不会认识
/// 这个新容器（它是 <c>abstract</c> 成员，外部只能整体重写，无法追加分支）；
/// ② <c>ViewHandler</c> 的三个抽象成员是 <c>private protected</c>，外部程序集连派生都做不到。
/// 既然完整扩展路径必须改框架源码，把本接口单独 <c>public</c> 只会造出一个<b>看似可用实则走不通</b>的契约。
/// 将来若真要开放插件能力，这三层必须<b>一起</b>规划。
/// </para>
///
/// <para>
/// <b>为什么对 child 类型泛型？</b> 生产代码一律用 <c>IGtkFrameHost&lt;Widget&gt;</c>
/// （见 <see cref="GtkFrameHosts"/> 的门面），但这样验证代码可以用
/// <c>IGtkFrameHost&lt;object&gt;</c> 覆盖同一份登记逻辑，
/// 而不必为了构造一个 <see cref="Widget"/> 去加载原生 GTK 动态库 ——
/// 后者在无人值守环境里加载不了。类型参数对调用方是透明的。
/// </para>
/// </summary>
/// <typeparam name="TChild">子元素类型；生产代码固定为 <see cref="Widget"/>。</typeparam>
internal interface IGtkFrameHost<in TChild>
{
    /// <summary>
    /// 记下 <paramref name="child"/> 相对本容器的帧。
    /// 允许被重复调用（同一帧重复传入应当是无操作）。
    /// </summary>
    void SetChildFrame(TChild child, Rect frame);
}

/// <summary>
/// 生产代码使用的 <see cref="IGtkFrameHost{TChild}"/> 特化：子元素就是 <see cref="Widget"/>。
/// 单独留一个非泛型的名字，是为了让 <see cref="Layout"/>、<c>CanvasHost</c>
/// 以及三个 handler 的签名读起来跟以前一样。
/// </summary>
internal interface IGtkFrameHost : IGtkFrameHost<Widget>
{
}

/// <summary>
/// <see cref="IGtkFrameHost"/> 的登记表：把原生 <see cref="Widget"/> 映射到它的宿主实现。
///
/// <para>
/// 此处登记的都是**宿主 widget 自身**（<see cref="Layout"/> 登记它的
/// <c>Widget</c>、<c>CanvasHost.CanvasFixedHost</c> 登记它包的 <see cref="Fixed"/>），
/// 而控件 handler 是从子元素的 <c>child.Parent</c> 拿到这个 widget 的 ——
/// 两者是同一个对象，所以查表就直接命中了。
/// </para>
///
/// <para>
/// <b>为什么不直接把 <see cref="Widget"/> 和接口做成一个字典？</b> 因为必须用
/// <see cref="ConditionalWeakTable{TKey,TValue}"/>：宿主随控件销毁时就该被回收，
/// 换成强引用字典会把整棵控件树钉在内存里。这与 <c>Layout.Hosts</c>、
/// <c>CanvasHost.Hosts</c> 用的是同一条理由。
/// </para>
///
/// <para>
/// <b>新增容器时的接法</b>（框架内实现）：
/// <code>
/// var host = new MyContainerHost();      // 实现 IGtkFrameHost
/// GtkFrameHosts.Register(myWidget, host);
/// </code>
/// 登记之后，<c>ButtonHandler</c> / <c>PanelHandler</c> / <c>CanvasPanelHandler</c>
/// 不需要任何改动就能把子元素摆进 <c>MyContainerHost</c>。
/// 注意这只是"让已有 handler 认识新容器"的那一步，分发与 handler 派生另见
/// <see cref="IGtkFrameHost{TChild}"/> 的可见性说明。
/// </para>
///
/// <para>
/// <b>内部结构说明</b>：真正的表在 <c>FrameHostRegistry&lt;TKey, THost&gt;</c> ——
/// 它对键类型泛型，因此可以在没有原生 GTK 库的环境里单独验证登记语义
/// （原生 GTK 在无人值守 CI 里加载不了，而本类的方法签名绑死 <see cref="Widget"/>，
/// 会连带把测试拖进 native 依赖）。这里保留强类型的 <see cref="Widget"/> 门面，
/// 让调用点读起来仍然一目了然。
/// </para>
/// </summary>
internal static class GtkFrameHosts
{
    private static readonly FrameHostRegistry<Widget, IGtkFrameHost> Registry = new();

    /// <summary>登记一个宿主。键是它承载子元素时所用的那个 widget。</summary>
    internal static void Register(Widget widget, IGtkFrameHost host) => Registry.Register(widget, host);

    /// <summary>注销（宿主销毁时调用，避免表里留悬挂项）。</summary>
    internal static void Unregister(Widget widget) => Registry.Unregister(widget);

    /// <summary>
    /// 查 widget 对应的宿主。返回 null 表示"这个容器不接纳帧"
    /// —— 调用方应当<b>什么都不做</b>，而不是回退到某个猜测行为。
    /// </summary>
    internal static IGtkFrameHost? From(Widget? widget) => Registry.From(widget);
}

/// <summary>
/// <see cref="GtkFrameHosts"/> 的实际存储。
///
/// <para>
/// 两个类型参数都是泛型，便于脱离原生 GTK 单独验证：
/// 生产代码用 <c>FrameHostRegistry&lt;Widget, IGtkFrameHost&gt;</c>，
/// 验证代码用 <c>FrameHostRegistry&lt;object, IGtkFrameHost&lt;object&gt;&gt;</c>
/// 就能覆盖**完全相同**的那份登记逻辑（GtkFrameHosts 内部就是前者）。
/// </para>
/// </summary>
internal sealed class FrameHostRegistry<TKey, THost>
    where TKey : class
    where THost : class
{
    // CWT's TValue carries a public parameterless constructor annotation for
    // GetOrCreateValue. Hosts are supplied by callers and may be interfaces or
    // require constructor arguments; keep that annotation off the host contract.
    private sealed class Registration(THost host)
    {
        internal THost Host { get; } = host;
    }
    private readonly ConditionalWeakTable<TKey, Registration> _registry = new();

    /// <summary>登记一个宿主。同键重复登记会被覆盖（handler 复用时会走到这里）。</summary>
    internal void Register(TKey key, THost host)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(host);
        // ConditionalWeakTable.Add 在同键已存在时会抛，所以先 Remove 再 Add。
        _registry.Remove(key);
        _registry.Add(key, new Registration(host));
    }

    /// <summary>注销。键不存在时静默返回（幂等）。</summary>
    internal void Unregister(TKey key) => _registry.Remove(key);

    /// <summary>查宿主；未登记返回 null（"这个容器不接纳帧"）。</summary>
    internal THost? From(TKey? key)
        => key is not null && _registry.TryGetValue(key, out var entry) ? entry.Host : null;
}
