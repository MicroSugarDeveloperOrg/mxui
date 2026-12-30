namespace MicroSugar.Mxui.GallerySample.ViewModels.Pages;

public sealed class FrozenTablePageViewModel() : PageViewModelBase("冻结表格", "点按单元格编辑，离开时保存。移动一行可查看冻结的表头。")
{
    internal Dictionary<(int Row, int Column), string> Values { get; } = new();

    internal string Label(int row, int column) => Values.TryGetValue((row, column), out var text)
        ? text : row == 0 ? column == 0 ? "编号" : $"第 {column} 列" : column == 0 ? row.ToString() : $"R{row} C{column}";
}
