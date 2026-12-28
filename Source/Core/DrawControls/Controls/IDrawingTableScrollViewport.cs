namespace MicroSugar.Mxui.DrawControls;

/// <summary>Table-specific interaction state for the hosting scroll viewer.</summary>
internal interface IDrawingTableScrollViewport
{
    bool TryGetTableScrollState(DrawingScrollViewer viewer, out DrawingTableScrollState state);
    double GetEditingColumnOffset(double offset, double viewportWidth);
}

internal readonly record struct DrawingTableScrollState(object Source, long Version, bool AllowsInput);
