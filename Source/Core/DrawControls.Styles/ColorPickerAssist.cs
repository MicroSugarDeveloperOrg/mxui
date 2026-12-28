using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;

public static class ColorPickerAssist
{
    public static readonly BindableProperty<DrawingControl, bool> ShowTextProperty = BindableProperty<DrawingControl, bool>.CreateAttached("ColorPickerShowText", false, options: BindablePropertyOptions.AffectsMeasure);
    public static bool GetShowText(DrawingControl owner) => owner.GetValue(ShowTextProperty);
    public static void SetShowText(DrawingControl owner, bool value) => owner.SetValue(ShowTextProperty, value);
    public static readonly BindableProperty<DrawingControl, object?> TextProperty = BindableProperty<DrawingControl, object?>.CreateAttached("ColorPickerText", null, options: BindablePropertyOptions.AffectsMeasure);
    public static object? GetText(DrawingControl owner) => owner.GetValue(TextProperty);
    public static void SetText(DrawingControl owner, object? value) => owner.SetValue(TextProperty, value);
}
