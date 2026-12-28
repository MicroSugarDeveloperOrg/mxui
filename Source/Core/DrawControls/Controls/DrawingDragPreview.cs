using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Replaceable drag appearance. Data and editor operations never depend on
/// this template. Native APIs receive a snapshot, not a retained drawing element.</summary>
public class DrawingDragPreview : DrawingContentControl
{
    static DrawingDragPreview()
    {
        IsHitTestVisibleProperty.OverrideMetadata<DrawingDragPreview, bool>(false);
        FocusableProperty.OverrideMetadata<DrawingDragPreview, bool>(false);
        ZIndexProperty.OverrideMetadata<DrawingDragPreview, int>(int.MaxValue);
    }
    public SystemDragPreview CreateNativePreview(ClipboardImage? image = null) => new(
        Content as string ?? "Copy", (Foreground as SolidColorBrush)?.Color,
        (Background as SolidColorBrush)?.Color, (BorderBrush as SolidColorBrush)?.Color, image);
}
