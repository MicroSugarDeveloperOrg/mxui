using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;

public enum ButtonSize { Medium, Small, Large }
public enum ButtonShape { Default, Circle, Round, Square }

/// <summary>Optional, bindable Ant Design appearance inputs. Loading and command semantics belong to DrawingButton.</summary>
public static class ButtonAssist
{
    public static readonly BindableProperty<DrawingControl, ButtonSize> SizeProperty = BindableProperty<DrawingControl, ButtonSize>.CreateAttached("ButtonSize", ButtonSize.Medium);
    public static ButtonSize GetSize(DrawingControl owner) => owner.GetValue(SizeProperty);
    public static void SetSize(DrawingControl owner, ButtonSize value) => owner.SetValue(SizeProperty, value);
    public static readonly BindableProperty<DrawingControl, ButtonShape> ShapeProperty = BindableProperty<DrawingControl, ButtonShape>.CreateAttached("ButtonShape", ButtonShape.Default);
    public static ButtonShape GetShape(DrawingControl owner) => owner.GetValue(ShapeProperty);
    public static void SetShape(DrawingControl owner, ButtonShape value) => owner.SetValue(ShapeProperty, value);
    public static readonly BindableProperty<DrawingControl, bool> IsBlockProperty = BindableProperty<DrawingControl, bool>.CreateAttached("ButtonIsBlock", false);
    public static bool GetIsBlock(DrawingControl owner) => owner.GetValue(IsBlockProperty);
    public static void SetIsBlock(DrawingControl owner, bool value) => owner.SetValue(IsBlockProperty, value);
    public static readonly BindableProperty<DrawingControl, bool> IsIconOnlyProperty = BindableProperty<DrawingControl, bool>.CreateAttached("ButtonIsIconOnly", false);
    public static bool GetIsIconOnly(DrawingControl owner) => owner.GetValue(IsIconOnlyProperty);
    public static void SetIsIconOnly(DrawingControl owner, bool value) => owner.SetValue(IsIconOnlyProperty, value);
    public static readonly BindableProperty<DrawingControl, double> IconGapProperty = BindableProperty<DrawingControl, double>.CreateAttached("ButtonIconGap", 8d,
        validateValue: static (_, value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0);
    public static double GetIconGap(DrawingControl owner) => owner.GetValue(IconGapProperty);
    public static void SetIconGap(DrawingControl owner, double value) => owner.SetValue(IconGapProperty, value);
}
