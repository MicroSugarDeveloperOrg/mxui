using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

/// <summary>
/// 「能给自己的平台视图设置背景填充」的能力声明。
///
/// <para>
/// <b>为什么需要它</b>：<see cref="IView.Background"/> 定义在 <see cref="IView"/> 上，
/// 映射注册在全局共享的 <see cref="ViewHandler.ViewMapper"/> 上游，所以八个平台的
/// <b>每一个</b> handler 装配时都会执行到背景映射。但框架侧拿到的平台视图是无类型的
/// （<see cref="IPlatformView.View"/> 是 <c>object?</c>）——
/// <see cref="IViewHandler"/> 这一层根本无法知道平台视图是 <c>Form</c>、<c>Canvas</c>
/// 还是 <c>FrameLayout</c>。
/// </para>
///
/// <para>
/// 于是采用<b>能力查询</b>而不是类型列举：handler 想支持背景，就实现本接口；
/// 框架侧 <c>if (handler is IBackgroundSetter setter)</c> 一判即可。
/// 没实现的 handler 静默不画背景 —— 属于可降级能力，
/// 与 <see cref="LayoutCommands"/> 里"没注册的命令 Invoke 返回 false"是同一种态度。
/// </para>
///
/// <para>
/// 这与 GTK 桥接里 <c>IGtkFrameHost</c> 的做法是同一个思路：
/// <b>把"能不能"做成一次能力查询，而不是把"是哪种"做成一次类型枚举</b>。
/// 差别在于本接口是 <c>public</c> —— 因为各 Bridge 是分开的程序集，
/// 而 <c>IGtkFrameHost</c> 的使用者全在框架源码内。
/// </para>
/// </summary>
public interface IBackgroundSetter
{
    /// <summary>
    /// 设置背景填充。<paramref name="brush"/> 为 <c>null</c> 表示
    /// <b>不干预</b>（撤下框架设过的背景，交还给平台自身的默认外观）。
    ///
    /// <para>
    /// <b>参数为什么是 <see cref="Brush"/> 而不是 <see cref="Color"/></b>
    /// （2026-09 由 <c>Color?</c> 演进而来）：Brush 是本框架里"填充"这一概念的唯一载体，
    /// 形态会不断增加（纯色 → 线性渐变 → 径向渐变 → 贴图）。
    /// 若改成"每种形态一个接口"（<c>ISolidSetter</c> / <c>IGradientSetter</c> …），
    /// 接口数量会随「形态数 × 平台数」膨胀，而且每个 handler 要实现的接口会越来越多。
    /// 收成单一 Brush 入口之后，<b>新增形态只需各 handler 在自己的分支里加一条 <c>case</c>，
    /// 本接口本身不再变化</b>。
    /// </para>
    ///
    /// <para>
    /// <b>分工</b>：框架侧只把用户设的值原样送到平台，
    /// <b>能不能画、画成什么样由平台自己决定</b>。这比在框架侧替所有平台做一次
    /// "统一判定"更诚实 —— 八个平台的支持矩阵本来就不同（CSS 系平台天然会画渐变，
    /// 而 WinForms 的 <c>Panel</c> 连一个"背景画笔"属性都没有，必须自己挂 <c>Paint</c>）。
    /// </para>
    ///
    /// <para>
    /// <b>实现要求</b>：
    /// <list type="number">
    /// <item>平台视图类型不符时静默返回（本方法可能被非目标类型的 handler 调到）。</item>
    /// <item>值未变化时不要写原生属性 —— 那会触发无谓的重绘。</item>
    /// <item>允许被重复调用（同一值重复传入应当是无操作）。</item>
    /// <item>
    /// <b>认不出的 Brush 形态一律降级为"不干预"，绝不抛异常、也绝不硬画一个近似的东西。</b>
    /// 用 <see cref="BrushExtensions.TryGetSolid"/> 可以一次性判定"能不能收敛成纯色"。
    /// 本方法的 XML 注释里请写明<b>本平台支持哪些形态</b>，
    /// 让"这里不支持"是一句有据可查的结论，而不是静默的黑洞。
    /// </item>
    /// <item>
    /// <b>绝不能抛异常 —— 平台表达不了的值由平台自己降级。</b>
    /// 这不是"尽量不要"，而是本接口的硬约束：背景是纯外观属性，
    /// 让它把一个属性赋值变成整个应用的崩溃是不可接受的。
    /// </item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么"绝不能抛"必须写进契约</b>（这不是假想的风险，是真实踩到的）：
    /// WinForms 的 <c>Form.BackColor</c> 拒收任何 alpha &lt; 255 的值 ——
    /// 只要用户把窗口背景设成 <c>Colors.Transparent</c> 或任意半透明色，
    /// 它就抛 <c>ArgumentException: Control does not support transparent background colors.</c>。
    /// 而"设一个透明背景"是完全正常的用户意图。
    /// 各平台的正确做法是：<b>能表达就表达，表达不了就降级，并把降级写进注释</b>。
    /// </para>
    /// </summary>
    void SetBackground(Brush? brush);
}
