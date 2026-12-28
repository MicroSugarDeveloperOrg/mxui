namespace MicroSugar.Mxui.DrawControls;

/// <summary>Handler-free row/column layout; definitions use the shared Core GridLength contract.</summary>
public interface IDrawingGrid : IDrawingControl, IDrawingContainer
{
    IList<RowDefinition> RowDefinitions { get; set; }
    IList<ColumnDefinition> ColumnDefinitions { get; set; }
    double RowSpacing { get; set; }
    double ColumnSpacing { get; set; }
}
