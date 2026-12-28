using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
public static class PickerAssist
{
    public static readonly BindableProperty<DrawingPickerBase, InputSize> SizeProperty = BindableProperty<DrawingPickerBase, InputSize>.CreateAttached("PickerSize", InputSize.Medium);
    public static InputSize GetSize(DrawingPickerBase owner) => owner.GetValue(SizeProperty);
    public static void SetSize(DrawingPickerBase owner, InputSize value) => owner.SetValue(SizeProperty, value);
    public static readonly BindableProperty<DrawingPickerBase, InputVariant> VariantProperty = BindableProperty<DrawingPickerBase, InputVariant>.CreateAttached("PickerVariant", InputVariant.Outlined);
    public static InputVariant GetVariant(DrawingPickerBase owner) => owner.GetValue(VariantProperty);
    public static void SetVariant(DrawingPickerBase owner, InputVariant value) => owner.SetValue(VariantProperty, value);
    public static readonly BindableProperty<DrawingPickerBase, InputStatus> StatusProperty = BindableProperty<DrawingPickerBase, InputStatus>.CreateAttached("PickerStatus", InputStatus.None);
    public static InputStatus GetStatus(DrawingPickerBase owner) => owner.GetValue(StatusProperty);
    public static void SetStatus(DrawingPickerBase owner, InputStatus value) => owner.SetValue(StatusProperty, value);
    public static readonly BindableProperty<DrawingPickerBase, bool> AllowClearProperty = DrawingPickerBase.AllowClearProperty;
    public static bool GetAllowClear(DrawingPickerBase owner) => owner.GetValue(AllowClearProperty);
    public static void SetAllowClear(DrawingPickerBase owner, bool value) => owner.SetValue(AllowClearProperty, value);
    public static readonly BindableProperty<DrawingPickerBase, object?> PrefixProperty = DrawingPickerBase.InnerLeftContentProperty;
    public static object? GetPrefix(DrawingPickerBase owner) => owner.GetValue(PrefixProperty);
    public static void SetPrefix(DrawingPickerBase owner, object? value) => owner.SetValue(PrefixProperty, value);
    public static readonly BindableProperty<DrawingPickerBase, object?> SuffixProperty = DrawingPickerBase.InnerRightContentProperty;
    public static object? GetSuffix(DrawingPickerBase owner) => owner.GetValue(SuffixProperty);
    public static void SetSuffix(DrawingPickerBase owner, object? value) => owner.SetValue(SuffixProperty, value);
}
