using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
public enum CardSize { Medium, Small }
public enum CardVariant { Outlined, Borderless }
/// <summary>Optional Ant Design Card appearance inputs; the generic header/content control has no Card dependency.</summary>
public static class CardAssist
{
    public static readonly BindableProperty<DrawingControl, CardSize> SizeProperty = BindableProperty<DrawingControl, CardSize>.CreateAttached("CardSize", CardSize.Medium, options: BindablePropertyOptions.AffectsRender);
    public static CardSize GetSize(DrawingControl control) => control.GetValue(SizeProperty);
    public static void SetSize(DrawingControl control, CardSize value) => control.SetValue(SizeProperty, value);
    public static readonly BindableProperty<DrawingControl, CardVariant> VariantProperty = BindableProperty<DrawingControl, CardVariant>.CreateAttached("CardVariant", CardVariant.Outlined, options: BindablePropertyOptions.AffectsRender);
    public static CardVariant GetVariant(DrawingControl control) => control.GetValue(VariantProperty);
    public static void SetVariant(DrawingControl control, CardVariant value) => control.SetValue(VariantProperty, value);
    public static readonly BindableProperty<DrawingControl, bool> IsInnerProperty = BindableProperty<DrawingControl, bool>.CreateAttached("CardIsInner", false, options: BindablePropertyOptions.AffectsRender);
    public static bool GetIsInner(DrawingControl control) => control.GetValue(IsInnerProperty);
    public static void SetIsInner(DrawingControl control, bool value) => control.SetValue(IsInnerProperty, value);
    public static readonly BindableProperty<DrawingControl, bool> IsHoverableProperty = BindableProperty<DrawingControl, bool>.CreateAttached("CardIsHoverable", false, options: BindablePropertyOptions.AffectsRender);
    public static bool GetIsHoverable(DrawingControl control) => control.GetValue(IsHoverableProperty);
    public static void SetIsHoverable(DrawingControl control, bool value) => control.SetValue(IsHoverableProperty, value);
    public static readonly BindableProperty<DrawingControl, bool> IsLoadingProperty = BindableProperty<DrawingControl, bool>.CreateAttached("CardIsLoading", false, options: BindablePropertyOptions.AffectsRender);
    public static bool GetIsLoading(DrawingControl control) => control.GetValue(IsLoadingProperty);
    public static void SetIsLoading(DrawingControl control, bool value) => control.SetValue(IsLoadingProperty, value);
}
