using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
public enum CollapseSize { Small, Medium, Large }
public enum CollapseVariant { Outlined, Borderless, Ghost }
public static class CollapseAssist
{
    public static readonly BindableProperty<DrawingElement, CollapseSize> SizeProperty = BindableProperty<DrawingElement, CollapseSize>.CreateAttached("CollapseSize", CollapseSize.Medium);
    public static CollapseSize GetSize(DrawingElement owner) => owner.GetValue(SizeProperty);
    public static void SetSize(DrawingElement owner, CollapseSize value) => owner.SetValue(SizeProperty, value);
    public static readonly BindableProperty<DrawingElement, CollapseVariant> VariantProperty = BindableProperty<DrawingElement, CollapseVariant>.CreateAttached("CollapseVariant", CollapseVariant.Outlined);
    public static CollapseVariant GetVariant(DrawingElement owner) => owner.GetValue(VariantProperty);
    public static void SetVariant(DrawingElement owner, CollapseVariant value) => owner.SetValue(VariantProperty, value);
}
