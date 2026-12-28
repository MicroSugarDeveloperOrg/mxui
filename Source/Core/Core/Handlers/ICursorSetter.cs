using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// 「能给自己的平台视图设置鼠标光标」的能力声明。
///
/// <para>
/// <b>为什么需要它</b>：与 <see cref="IBackgroundSetter"/> 同模式 ——
/// <see cref="IView.Cursor"/> 定义在 <see cref="IView"/> 上，映射注册在全局共享的
/// <see cref="ViewHandler.ViewMapper"/> 上游，所以八个平台的<b>每一个</b> handler
/// 装配时都会执行到光标映射。但框架侧拿到的平台视图是无类型的
/// （<see cref="IPlatformView.View"/> 是 <c>object?</c>）——
/// <see cref="IViewHandler"/> 这一层根本无法知道平台视图是 <c>Form</c>、<c>Canvas</c>
/// 还是 <c>FrameLayout</c>。
/// </para>
///
/// <para>
/// 于是采用<b>能力查询</b>而不是类型列举：handler 想支持光标，就实现本接口；
/// 框架侧 <c>if (handler is ICursorSetter setter)</c> 一判即可。
/// 没实现的 handler 静默不设置光标 —— 属于可降级能力，
/// 与 <see cref="IBackgroundSetter"/> / <see cref="IClipBoundsSetter"/> 同一态度。
/// </para>
///
/// <para>
/// <b>平台能力差异（诚实表达）</b>：
/// <list type="bullet">
/// <item><b>桌面五平台</b>（macOS / WinForms / WinUI / GTK3 / GTK4）：完整支持，
/// 通过原生光标 API（NSCursor / Cursors / InputCursor / gdk_cursor_new_from_name）落地。</item>
/// <item><b>Wasm</b>：通过 CSS <c>cursor</c> 关键字落地，支持矩阵最宽。</item>
/// <item><b>iOS / Android</b>：无系统光标概念（手机端默认无鼠标场景）。
/// 这两个平台的 handler <b>不实现</b>本接口 —— <see cref="ViewHandler.MapCursor"/> 静默返回，
/// 与 <c>ClickEventArgs</c> 注释里"iOS 不报坐标"是同一种"能力差异诚实表达"。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>实现要求</b>（与 <see cref="IBackgroundSetter.SetBackground"/> 同立场）：
/// <list type="number">
/// <item>认不出的 <see cref="CursorShape"/> 一律降级为 <see cref="CursorShape.Default"/>，
/// 绝不抛异常、也绝不硬画一个近似的东西。</item>
/// <item>值未变化时不要写原生属性 —— 那会触发无谓的重绘。</item>
/// <item>允许被重复调用（同一值重复传入应当是无操作）。</item>
/// <item><b>绝不能抛异常</b> —— 光标是纯外观属性，让它把一个属性赋值变成整个应用的崩溃是不可接受的。
/// （与 <see cref="IBackgroundSetter"/> 同硬约束，根源同样是"用户设了平台表达不了的值"
/// 不应导致应用挂掉。）</item>
/// </list>
/// </para>
/// </summary>
public interface ICursorSetter
{
    /// <summary>
    /// 设置鼠标光标形状。<paramref name="shape"/> 为 <see cref="CursorShape.Default"/>
    /// 时表示<b>交还平台决定</b>（撤下框架设过的光标，回到平台自身的默认行为）。
    ///
    /// <para>
    /// <b>为什么参数不是可空</b>：与 <see cref="IBackgroundSetter.SetBackground"/> 不同 ——
    /// <see cref="IView.Cursor"/> 在框架侧已经被收敛过：<c>null</c> 在 <see cref="ViewHandler.MapCursor"/>
    /// 里就转成 <see cref="CursorShape.Default"/>，所以平台侧拿到的一定是非空枚举值。
    /// 这与背景"平台侧可能拿到 null"的契约<b>有意区分</b>：背景的 null 是"不干预"语义
    /// 需要平台真的撤下背景；光标的"不干预"等价于"用默认光标"，所以框架侧先收敛再下发。
    /// </para>
    ///
    /// <para>
    /// <b>降级规则</b>：平台原生光标 API 不支持的 <see cref="CursorShape"/> 成员
    /// 一律降级为 <see cref="CursorShape.Default"/>，并在实现里写明降级原因。
    /// 绝不抛异常（见接口注释的实现要求）。
    /// </para>
    /// </summary>
    /// <param name="shape">目标光标形状。</param>
    void SetCursor(CursorShape shape);
}
