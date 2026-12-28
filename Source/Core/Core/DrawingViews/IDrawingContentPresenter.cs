namespace MicroSugar.Mxui.DrawControls;

/// <summary>Visual placement for content that remains logically owned by a content control.</summary>
public interface IDrawingContentPresenter : IDrawingControl, IDrawingContainer, IContentAlignment
{
    IDrawingElement? PresentedContent { get; }
    object? Content { get; set; }
    IDrawingDataTemplate? ContentTemplate { get; set; }
    MicroSugar.Mxui.Media.Brush? Foreground { get; set; }
    Thickness Padding { get; set; }
    bool RecognizesAccessKey { get; set; }
}
