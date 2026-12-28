using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard InputMethod.IsInputMethodEnabled on drawing text editors: false asks the platform for direct character
/// input (input method off, or ASCII-only input sources where that is how the platform expresses it).</summary>
public static class DrawingInputMethod
{
    public static readonly BindableProperty<DrawingElement, bool> IsInputMethodEnabledProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingInputMethod), "IsInputMethodEnabled", true,
            propertyChanged: static (element, _, _) => element.InvalidateVisual());
    public static bool GetIsInputMethodEnabled(DrawingElement element) => element.GetValue(IsInputMethodEnabledProperty);
    public static void SetIsInputMethodEnabled(DrawingElement element, bool value) => element.SetValue(IsInputMethodEnabledProperty, value);
}
