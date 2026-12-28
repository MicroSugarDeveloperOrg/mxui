using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
public static class CalendarAssist
{
    public static readonly BindableProperty<DrawingElement, bool> IsFullscreenProperty = BindableProperty<DrawingElement, bool>.CreateAttached("IsFullscreen", true, options: BindablePropertyOptions.Inherits | BindablePropertyOptions.AffectsMeasure);
    public static bool GetIsFullscreen(DrawingElement owner) => owner.GetValue(IsFullscreenProperty);
    public static void SetIsFullscreen(DrawingElement owner, bool value) => owner.SetValue(IsFullscreenProperty, value);
}
