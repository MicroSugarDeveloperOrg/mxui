namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless content control accepting text, a borrowed drawing element or data with a template.</summary>
public interface IDrawingContentControl : IDrawingTemplatedControl
{
    object? Content { get; set; }
    IDrawingDataTemplate? ContentTemplate { get; set; }
    MicroSugar.Mxui.Media.Brush? Foreground { get; set; }
    Thickness Padding { get; set; }
}
