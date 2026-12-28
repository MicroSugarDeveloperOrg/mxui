namespace MicroSugar.Mxui.DrawControls;

public enum SegmentedSize { Small, Medium, Large }

/// <summary>Single selection without page content. Presentation is supplied by a template.</summary>
public interface IDrawingSegmented : IDrawingListBox
{
    object? SelectedValue { get; set; }
    Orientation Orientation { get; set; }
    bool IsBlock { get; set; }
    bool IsRound { get; set; }
    SegmentedSize Size { get; set; }
}

/// <summary>Generic template layout; a theme may decorate the selected bounds with its own visual and motion.</summary>
public interface IDrawingSegmentedPresenter : IDrawingListBoxPresenter
{
    Rect? SelectedBounds { get; }
    event EventHandler? SelectedBoundsChanged;
}
