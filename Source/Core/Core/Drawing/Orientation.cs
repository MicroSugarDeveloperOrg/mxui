namespace MicroSugar.Mxui;

/// <summary>
/// 线性堆叠方向。Stack 用它决定主轴是纵向还是横向。
/// </summary>
public enum Orientation
{
    /// <summary>纵向：子视图从上到下排列，主轴是高度。</summary>
    Vertical,

    /// <summary>横向：子视图从左到右排列，主轴是宽度。</summary>
    Horizontal
}
