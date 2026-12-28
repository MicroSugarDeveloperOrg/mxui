using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
public static class SplitButtonAssist
{
    public static readonly BindableProperty<DrawingSplitButton, object?> IconProperty = BindableProperty<DrawingSplitButton, object?>.CreateAttached("SplitButtonIcon", null, options: BindablePropertyOptions.AffectsMeasure);
    public static object? GetIcon(DrawingSplitButton owner) => owner.GetValue(IconProperty);
    public static void SetIcon(DrawingSplitButton owner, object? value) => owner.SetValue(IconProperty, value);
}
