namespace MicroSugar.Mxui;

/// <summary>
/// 网格容器：把 <see cref="IPanel.Children"/> 按行 / 列布局到 <see cref="GridLength"/>
/// 描述的单元格中。
///
/// <para>
/// 行 / 列定义：
/// <code>
/// var grid = new Grid();
/// grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
/// grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(1d)));
/// grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(1d)));
/// </code>
/// 没显式加行列时，Grid 会按子视图出现的 Row/Column 自动扩展定义。
/// </para>
///
/// <para>
/// 子视图位置通过附加属性挂载：
/// <code>
/// var btn = new Button();
/// Grid.SetRow(btn, 1);
/// Grid.SetColumn(btn, 0);
/// Grid.SetRowSpan(btn, 2);
/// grid.Children.Add(btn);
/// </code>
/// 未设置时默认 Row=0、Column=0、RowSpan=1、ColumnSpan=1。
/// </para>
///
/// <para>
/// 与 <see cref="IStackPanel"/> 同理，桥接侧不拆 <c>IGridHandler</c> —— 布局算法全在 Core，
/// 8 个平台的 Grid 容器跟 StackPanel/Panel 共用 <c>PanelHandler</c>。
/// </para>
/// </summary>
public interface IGrid : IPanel
{
    /// <summary>行定义集合（每行一个 <see cref="RowDefinition"/>）。</summary>
    IList<RowDefinition> RowDefinitions { get; set; }

    /// <summary>列定义集合（每列一个 <see cref="ColumnDefinition"/>）。</summary>
    IList<ColumnDefinition> ColumnDefinitions { get; set; }

    /// <summary>相邻行 / 列之间的间距。</summary>
    double RowSpacing { get; set; }

    /// <summary>相邻列之间的间距。</summary>
    double ColumnSpacing { get; set; }
}
