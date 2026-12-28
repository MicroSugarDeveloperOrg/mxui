using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

public static class MultiSelectAssist
{
    public static readonly BindableProperty<DrawingMultiSelect, InputSize> SizeProperty = BindableProperty<DrawingMultiSelect, InputSize>.CreateAttached("MultiSelectSize", InputSize.Medium);
    public static InputSize GetSize(DrawingMultiSelect owner) => owner.GetValue(SizeProperty);
    public static void SetSize(DrawingMultiSelect owner, InputSize value) => owner.SetValue(SizeProperty, value);
    public static readonly BindableProperty<DrawingMultiSelect, InputVariant> VariantProperty = BindableProperty<DrawingMultiSelect, InputVariant>.CreateAttached("MultiSelectVariant", InputVariant.Outlined);
    public static InputVariant GetVariant(DrawingMultiSelect owner) => owner.GetValue(VariantProperty);
    public static void SetVariant(DrawingMultiSelect owner, InputVariant value) => owner.SetValue(VariantProperty, value);
    public static readonly BindableProperty<DrawingMultiSelect, InputStatus> StatusProperty = BindableProperty<DrawingMultiSelect, InputStatus>.CreateAttached("MultiSelectStatus", InputStatus.None);
    public static InputStatus GetStatus(DrawingMultiSelect owner) => owner.GetValue(StatusProperty);
    public static void SetStatus(DrawingMultiSelect owner, InputStatus value) => owner.SetValue(StatusProperty, value);
    public static readonly BindableProperty<DrawingMultiSelect, bool> AllowClearProperty = DrawingMultiSelect.AllowClearProperty;
    public static bool GetAllowClear(DrawingMultiSelect owner) => owner.GetValue(AllowClearProperty);
    public static void SetAllowClear(DrawingMultiSelect owner, bool value) => owner.SetValue(AllowClearProperty, value);
}
