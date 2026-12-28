using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingRange : IDrawingTemplatedControl, IRangeValue
{
    double RangeFraction { get; }
}

public interface IDrawingSlider : IDrawingRange
{
    Orientation Orientation { get; set; }
    bool IsDirectionReversed { get; set; }
    double SmallChange { get; set; }
    double LargeChange { get; set; }
    double TickFrequency { get; set; }
    bool IsSnapToTickEnabled { get; set; }
    bool IsMoveToPointEnabled { get; set; }
    bool IsDragging { get; }
}

public interface IDrawingProgressBar : IDrawingRange
{
    Orientation Orientation { get; set; }
    bool IsIndeterminate { get; set; }
    bool ShowProgressText { get; set; }
    string ProgressTextFormat { get; set; }
    string ProgressText { get; }
}

public interface IDrawingExpander : IDrawingContentControl
{
    object? Header { get; set; }
    IDrawingDataTemplate? HeaderTemplate { get; set; }
    bool IsExpanded { get; set; }
    ExpandDirection ExpandDirection { get; set; }
    event EventHandler? Expanded;
    event EventHandler? Collapsed;
}

public enum DisclosureTrigger { Header, Icon, Disabled }
public enum DisclosureIconPlacement { Start, End }

public interface IDrawingComboBox : IDrawingListBox
{
    bool IsDropDownOpen { get; set; }
    double MaxDropDownHeight { get; set; }
    object? SelectionBoxItem { get; }
    string? PlaceholderText { get; set; }
    Brush? Foreground { get; set; }
    event EventHandler? DropDownOpened;
    event EventHandler? DropDownClosed;
}

public interface IDrawingTabControl : IDrawingListBox
{
    Dock TabStripPlacement { get; set; }
    IDrawingDataTemplate? HeaderTemplate { get; set; }
    object? SelectedContent { get; }
    IDrawingDataTemplate? ContentTemplate { get; set; }
}

public interface IDrawingTabItem : IDrawingContentControl
{
    object? Header { get; set; }
    IDrawingDataTemplate? HeaderTemplate { get; set; }
}

public enum DrawingSliderThumb { Lower, Upper }
/// <summary>Optional two-end range capability. Value remains the lower endpoint for existing bindings.</summary>
public interface IDrawingRangeSlider : IDrawingSlider
{
    bool IsRangeEnabled { get; set; }
    double UpperValue { get; set; }
    double UpperRangeFraction { get; }
    DrawingSliderThumb ActiveThumb { get; set; }
    bool IsRangeDragEnabled { get; set; }
}
