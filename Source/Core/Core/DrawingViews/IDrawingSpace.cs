namespace MicroSugar.Mxui.DrawControls;
public enum SpaceAlignment { Auto, Start, Center, End, Baseline, Stretch }
public sealed record DrawingSpaceSeparatorInfo(object? Before, object? After, int Index, Orientation Orientation);
/// <summary>Inline item layout. A custom ItemsPanel replaces the default spacing layout.</summary>
public interface IDrawingSpace : IDrawingItemsControl
{
    DrawingSpacingSize Size { get; set; }
    double? ColumnSpacing { get; set; }
    double? RowSpacing { get; set; }
    bool Wrap { get; set; }
    SpaceAlignment Alignment { get; set; }
    IDrawingDataTemplate? SeparatorTemplate { get; set; }
    Func<object?, string?>? ItemTextSelector { get; set; }
}
/// <summary>Optional first baseline from the content top, in logical pixels; null until metrics are available.</summary>
public interface IDrawingBaselineProvider { double? BaselineOffset { get; } }
