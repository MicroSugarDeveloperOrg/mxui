namespace MicroSugar.Mxui.Input;

/// <summary>
/// 一次指针上报所处的阶段。
///
/// <para>
/// <b>必须支持的三段</b>（<see cref="Pressed"/> / <see cref="Moved"/> / <see cref="Released"/>）
/// 是"指针"在所有平台上的最小完整闭环 —— 按下、移动、抬起。八平台都给得出。
/// </para>
///
/// <para>
/// <b>扩展点</b>：其余各阶段是"平台给得出就报、给不出就不报"的可降级能力
/// （与 <see cref="ClickEventArgs"/> 的"不补全"立场一致）：
/// <list type="bullet">
/// <item><see cref="Entered"/> / <see cref="Exited"/> —— hover 能力。iOS 桥<b>永不</b>上报，
/// 与 <c>ClickEventArgs</c> 注释里"iOS 不报坐标"是同一种诚实降级。</item>
/// <item><see cref="WheelChanged"/> —— 滚轮。移动端无此信号。</item>
/// <item><see cref="Cancelled"/> —— 系统打断（来电、手柄接管、view 卸载）。
/// 平台不分"抬起 vs 取消"时一律走 <see cref="Released"/>，<b>不猜</b>。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>为什么不用 <see cref="System.FlagsAttribute"/></b>：阶段是互斥的，一次上报只处在一个相位上。
/// </para>
/// </summary>
public enum PointerPhase
{
    /// <summary>按下。鼠标键压下、触摸开始、笔尖落地。</summary>
    Pressed,

    /// <summary>移动。指针位置变化（含按住拖动期间）。</summary>
    Moved,

    /// <summary>抬起。鼠标键释放、触摸结束、笔尖离屏。</summary>
    Released,

    /// <summary>进入视图边界。hover 能力 —— 平台不支持就不报。</summary>
    Entered,

    /// <summary>离开视图边界。hover 能力 —— 平台不支持就不报。</summary>
    Exited,

    /// <summary>滚轮滚动。移动端无此信号。</summary>
    WheelChanged,

    /// <summary>系统打断。平台分不出"抬起 vs 取消"时一律走 Released，不猜。</summary>
    Cancelled,
}
