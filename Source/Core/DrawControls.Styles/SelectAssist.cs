using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Ant Design Select appearance; selection and search remain in DrawingComboBox.</summary>
public static class SelectAssist
{
    public static readonly BindableProperty<DrawingComboBox, InputSize> SizeProperty = BindableProperty<DrawingComboBox, InputSize>.CreateAttached("SelectSize", InputSize.Medium);
    public static InputSize GetSize(DrawingComboBox c) => c.GetValue(SizeProperty);
    public static void SetSize(DrawingComboBox c, InputSize v) => c.SetValue(SizeProperty, v);
    public static readonly BindableProperty<DrawingComboBox, InputVariant> VariantProperty = BindableProperty<DrawingComboBox, InputVariant>.CreateAttached("SelectVariant", InputVariant.Outlined);
    public static InputVariant GetVariant(DrawingComboBox c) => c.GetValue(VariantProperty);
    public static void SetVariant(DrawingComboBox c, InputVariant v) => c.SetValue(VariantProperty, v);
    public static readonly BindableProperty<DrawingComboBox, InputStatus> StatusProperty = BindableProperty<DrawingComboBox, InputStatus>.CreateAttached("SelectStatus", InputStatus.None);
    public static InputStatus GetStatus(DrawingComboBox c) => c.GetValue(StatusProperty);
    public static void SetStatus(DrawingComboBox c, InputStatus v) => c.SetValue(StatusProperty, v);
    public static readonly BindableProperty<DrawingComboBox, bool> AllowClearProperty = DrawingComboBox.AllowClearProperty;
    public static bool GetAllowClear(DrawingComboBox c) => c.GetValue(AllowClearProperty);
    public static void SetAllowClear(DrawingComboBox c, bool v) => c.SetValue(AllowClearProperty, v);
    public static readonly BindableProperty<DrawingComboBox, bool> IsLoadingProperty = DrawingComboBox.IsLoadingProperty;
    public static bool GetIsLoading(DrawingComboBox c) => c.GetValue(IsLoadingProperty);
    public static void SetIsLoading(DrawingComboBox c, bool v) => c.SetValue(IsLoadingProperty, v);
    public static readonly BindableProperty<DrawingComboBox, object?> PrefixProperty = DrawingComboBox.InnerLeftContentProperty;
    public static object? GetPrefix(DrawingComboBox c) => c.GetValue(PrefixProperty);
    public static void SetPrefix(DrawingComboBox c, object? v) => c.SetValue(PrefixProperty, v);
    public static readonly BindableProperty<DrawingComboBox, object?> SuffixProperty = DrawingComboBox.InnerRightContentProperty;
    public static object? GetSuffix(DrawingComboBox c) => c.GetValue(SuffixProperty);
    public static void SetSuffix(DrawingComboBox c, object? v) => c.SetValue(SuffixProperty, v);
}
