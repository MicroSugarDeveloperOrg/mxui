namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingToolBar : IDrawingTemplatedControl
{
    IDrawingElementCollection Items { get; }
    Orientation Orientation { get; set; }
    double Spacing { get; set; }
    System.Collections.IEnumerable? ItemsSource { get; set; }
    IDrawingDataTemplate? ItemTemplate { get; set; }
    bool HasOverflowItems { get; }
    bool IsOverflowOpen { get; set; }
    double OverflowButtonExtent { get; set; }
    System.Collections.Generic.IReadOnlyList<IDrawingElement> OverflowItems { get; }
    void RefreshItems();
}
