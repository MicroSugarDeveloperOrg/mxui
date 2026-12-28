using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Optional Ant Design InputNumber appearance, separate from decimal editing.</summary>
public static class InputNumberAssist
{
    public static readonly BindableProperty<DrawingNumericUpDown, InputSize> SizeProperty = BindableProperty<DrawingNumericUpDown, InputSize>.CreateAttached("NumberSize", InputSize.Medium);
    public static InputSize GetSize(DrawingNumericUpDown owner) => owner.GetValue(SizeProperty);
    public static void SetSize(DrawingNumericUpDown owner, InputSize value) => owner.SetValue(SizeProperty, value);
    public static readonly BindableProperty<DrawingNumericUpDown, InputVariant> VariantProperty = BindableProperty<DrawingNumericUpDown, InputVariant>.CreateAttached("NumberVariant", InputVariant.Outlined);
    public static InputVariant GetVariant(DrawingNumericUpDown owner) => owner.GetValue(VariantProperty);
    public static void SetVariant(DrawingNumericUpDown owner, InputVariant value) => owner.SetValue(VariantProperty, value);
    public static readonly BindableProperty<DrawingNumericUpDown, InputStatus> StatusProperty = BindableProperty<DrawingNumericUpDown, InputStatus>.CreateAttached("NumberStatus", InputStatus.None);
    public static InputStatus GetStatus(DrawingNumericUpDown owner) => owner.GetValue(StatusProperty);
    public static void SetStatus(DrawingNumericUpDown owner, InputStatus value) => owner.SetValue(StatusProperty, value);
    public static readonly BindableProperty<DrawingNumericUpDown, object?> PrefixProperty = DrawingNumericUpDown.InnerLeftContentProperty;
    public static object? GetPrefix(DrawingNumericUpDown owner) => owner.GetValue(PrefixProperty);
    public static void SetPrefix(DrawingNumericUpDown owner, object? value) => owner.SetValue(PrefixProperty, value);
    public static readonly BindableProperty<DrawingNumericUpDown, object?> SuffixProperty = DrawingNumericUpDown.InnerRightContentProperty;
    public static object? GetSuffix(DrawingNumericUpDown owner) => owner.GetValue(SuffixProperty);
    public static void SetSuffix(DrawingNumericUpDown owner, object? value) => owner.SetValue(SuffixProperty, value);
    public static readonly BindableProperty<DrawingNumericUpDown, bool> ShowControlsProperty = DrawingNumericUpDown.ShowButtonSpinnerProperty;
    public static bool GetShowControls(DrawingNumericUpDown owner) => owner.GetValue(ShowControlsProperty);
    public static void SetShowControls(DrawingNumericUpDown owner, bool value) => owner.SetValue(ShowControlsProperty, value);
    /// <summary>Keep handles visible at rest. Otherwise they reveal on hover or focus.</summary>
    public static readonly BindableProperty<DrawingNumericUpDown, bool> AlwaysShowControlsProperty = BindableProperty<DrawingNumericUpDown, bool>.CreateAttached("NumberAlwaysShowControls", false);
    public static bool GetAlwaysShowControls(DrawingNumericUpDown owner) => owner.GetValue(AlwaysShowControlsProperty);
    public static void SetAlwaysShowControls(DrawingNumericUpDown owner, bool value) => owner.SetValue(AlwaysShowControlsProperty, value);
}
