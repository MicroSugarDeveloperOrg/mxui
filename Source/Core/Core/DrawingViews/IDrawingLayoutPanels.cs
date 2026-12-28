using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingDockPanel : IDrawingContainer { bool LastChildFill { get; set; } }
public interface IDrawingWrapPanel : IDrawingContainer
{
    Orientation Orientation { get; set; }
    double ItemWidth { get; set; }
    double ItemHeight { get; set; }
    double ItemSpacing { get; set; }
    double LineSpacing { get; set; }
}
public interface IDrawingUniformGrid : IDrawingContainer
{
    int Rows { get; set; }
    int Columns { get; set; }
    int FirstColumn { get; set; }
}
public interface IDrawingViewbox : IDrawingDecorator
{
    ImageStretch Stretch { get; set; }
    StretchDirection StretchDirection { get; set; }
}
