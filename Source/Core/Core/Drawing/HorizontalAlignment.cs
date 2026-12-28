namespace MicroSugar.Mxui;

/// <summary>
/// 水平方向对齐方式：决定子视图在父容器给的"槽位"（Grid 单元格 / Panel 整块 / Window 客户区）里
/// 横向怎么放、占多宽。
///
/// <para>
/// 它<b>只影响 Arrange，不影响 Measure</b> —— 槽位是父容器按测量结算出来的，
/// 对齐只是在槽位内做收缩和偏移。所以改对齐不会改变任何 <c>DesiredSize</c>，
/// 也不需要重跑测量（失效走 <see cref="IView.InvalidateArrange"/>）。
/// </para>
///
/// <para>
/// 结算规则（见 <see cref="View.Arrange"/>）：
/// <list type="bullet">
/// <item>子视图显式设了 <c>Width</c> —— 用设定值（槽位退化为上限），优先级高于本属性。</item>
/// <item><see cref="Stretch"/> —— 填满槽位（默认）。</item>
/// <item>其余 —— 取 <c>min(槽位, DesiredSize)</c>，再按取值靠左 / 居中 / 靠右。</item>
/// </list>
/// </para>
/// </summary>
public enum HorizontalAlignment
{
    /// <summary>靠槽位左边，宽度取自身期望值。</summary>
    Left,

    /// <summary>在槽位里水平居中，宽度取自身期望值。</summary>
    Center,

    /// <summary>靠槽位右边，宽度取自身期望值。</summary>
    Right,

    /// <summary>拉伸填满整个槽位宽度（默认，与 WPF / MAUI 一致）。</summary>
    Stretch
}
