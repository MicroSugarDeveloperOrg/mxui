namespace MicroSugar.Mxui;

/// <summary>
/// 垂直方向对齐方式：决定子视图在父容器给的"槽位"（Grid 单元格 / Panel 整块 / Window 客户区）里
/// 纵向怎么放、占多高。
///
/// <para>
/// 与 <see cref="HorizontalAlignment"/> 完全对称：<b>只影响 Arrange，不影响 Measure</b>，
/// 显式设定的 <c>Height</c> 优先级高于本属性。
/// </para>
/// </summary>
public enum VerticalAlignment
{
    /// <summary>靠槽位顶部，高度取自身期望值。</summary>
    Top,

    /// <summary>在槽位里垂直居中，高度取自身期望值。</summary>
    Center,

    /// <summary>靠槽位底部，高度取自身期望值。</summary>
    Bottom,

    /// <summary>拉伸填满整个槽位高度（默认，与 WPF / MAUI 一致）。</summary>
    Stretch
}
