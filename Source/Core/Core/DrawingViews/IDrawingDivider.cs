namespace MicroSugar.Mxui.DrawControls;
public enum DrawingSpacingSize { Small, Medium, Large }
public enum DividerVariant { Solid, Dashed, Dotted }
public enum DividerTitlePlacement { Start, Center, End }
/// <summary>Theme-independent section/inline separator; content may use any data template.</summary>
public interface IDrawingDivider : IDrawingContentControl
{
    Orientation Orientation { get; set; }
    DividerVariant Variant { get; set; }
    DividerTitlePlacement TitlePlacement { get; set; }
    double? TitleMargin { get; set; }
    bool IsPlain { get; set; }
    DrawingSpacingSize Size { get; set; }
    bool HasTitle { get; }
}
