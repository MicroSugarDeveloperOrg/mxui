using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

public enum InputSize { Medium, Small, Large }
public enum InputVariant { Outlined, Borderless, Filled, Underlined }
public enum InputStatus { None, Error, Warning }

/// <summary>Ant Design Input appearance (Size, Variant, Status). Prefix/Suffix/AllowClear/ShowCount/CountLimit/ShowPasswordToggle
/// are the core DrawingTextBox properties (InnerLeftContent, InnerRightContent, …), kept here as aliases for existing code.</summary>
public static class InputAssist
{
    public static readonly BindableProperty<DrawingTextBox, InputSize> SizeProperty = BindableProperty<DrawingTextBox, InputSize>.CreateAttached("InputSize", InputSize.Medium);
    public static InputSize GetSize(DrawingTextBox owner) => owner.GetValue(SizeProperty);
    public static void SetSize(DrawingTextBox owner, InputSize value) => owner.SetValue(SizeProperty, value);
    public static readonly BindableProperty<DrawingTextBox, InputVariant> VariantProperty = BindableProperty<DrawingTextBox, InputVariant>.CreateAttached("InputVariant", InputVariant.Outlined);
    public static InputVariant GetVariant(DrawingTextBox owner) => owner.GetValue(VariantProperty);
    public static void SetVariant(DrawingTextBox owner, InputVariant value) => owner.SetValue(VariantProperty, value);
    public static readonly BindableProperty<DrawingTextBox, InputStatus> StatusProperty = BindableProperty<DrawingTextBox, InputStatus>.CreateAttached("InputStatus", InputStatus.None);
    public static InputStatus GetStatus(DrawingTextBox owner) => owner.GetValue(StatusProperty);
    public static void SetStatus(DrawingTextBox owner, InputStatus value) => owner.SetValue(StatusProperty, value);
    public static readonly BindableProperty<DrawingTextBox, object?> PrefixProperty = DrawingTextBox.InnerLeftContentProperty;
    public static object? GetPrefix(DrawingTextBox owner) => owner.GetValue(PrefixProperty);
    public static void SetPrefix(DrawingTextBox owner, object? value) => owner.SetValue(PrefixProperty, value);
    public static readonly BindableProperty<DrawingTextBox, object?> SuffixProperty = DrawingTextBox.InnerRightContentProperty;
    public static object? GetSuffix(DrawingTextBox owner) => owner.GetValue(SuffixProperty);
    public static void SetSuffix(DrawingTextBox owner, object? value) => owner.SetValue(SuffixProperty, value);
    public static readonly BindableProperty<DrawingTextBox, bool> AllowClearProperty = DrawingTextBox.AllowClearProperty;
    public static bool GetAllowClear(DrawingTextBox owner) => owner.GetValue(AllowClearProperty);
    public static void SetAllowClear(DrawingTextBox owner, bool value) => owner.SetValue(AllowClearProperty, value);
    public static readonly BindableProperty<DrawingTextBox, bool> ShowCountProperty = DrawingTextBox.ShowCountProperty;
    public static bool GetShowCount(DrawingTextBox owner) => owner.GetValue(ShowCountProperty);
    public static void SetShowCount(DrawingTextBox owner, bool value) => owner.SetValue(ShowCountProperty, value);
    public static readonly BindableProperty<DrawingTextBox, int?> CountLimitProperty = DrawingTextBox.CountLimitProperty;
    public static int? GetCountLimit(DrawingTextBox owner) => owner.GetValue(CountLimitProperty);
    public static void SetCountLimit(DrawingTextBox owner, int? value) => owner.SetValue(CountLimitProperty, value);
    public static readonly BindableProperty<DrawingTextBox, bool> ShowPasswordToggleProperty = DrawingTextBox.ShowPasswordToggleProperty;
    public static bool GetShowPasswordToggle(DrawingTextBox owner) => owner.GetValue(ShowPasswordToggleProperty);
    public static void SetShowPasswordToggle(DrawingTextBox owner, bool value) => owner.SetValue(ShowPasswordToggleProperty, value);
}
