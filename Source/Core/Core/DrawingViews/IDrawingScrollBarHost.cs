namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional overlay-chrome policy. Native IScrollViewer remains a separate ViewHandler contract.</summary>
public interface IDrawingScrollBarHost : IDrawingScrollViewer
{
    ScrollBarVisibility VerticalScrollBarVisibility { get; set; }
    ScrollBarVisibility HorizontalScrollBarVisibility { get; set; }
    bool AutoHideScrollBars { get; set; }
    double ScrollBarThickness { get; set; }
}
