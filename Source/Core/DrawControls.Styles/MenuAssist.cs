using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls.Styles;
public enum MenuColorScheme { Auto, Light, Dark }
public static class MenuAssist
{
    /// <summary>Inherited menu palette hint. Auto leaves palette selection to the style.</summary>
    /// <remarks>Use <c>MenuAssist.SetColorScheme(menu, MenuColorScheme.Dark)</c> for a dark
    /// menu within a light page. This does not set the application theme. Custom templates
    /// must consume the hint to change their colors.</remarks>
    public static readonly BindableProperty<DrawingElement, MenuColorScheme> ColorSchemeProperty = BindableProperty<DrawingElement, MenuColorScheme>.CreateAttached("MenuColorScheme", MenuColorScheme.Auto,
        validateValue: static (_, value) => value >= MenuColorScheme.Auto && value <= MenuColorScheme.Dark, options: BindablePropertyOptions.Inherits | BindablePropertyOptions.AffectsRender);
    public static MenuColorScheme GetColorScheme(DrawingElement menu) => menu.GetValue(ColorSchemeProperty);
    public static void SetColorScheme(DrawingElement menu, MenuColorScheme value) => menu.SetValue(ColorSchemeProperty, value);
    public static readonly BindableProperty<DrawingMenuItem, bool> IsDangerProperty = BindableProperty<DrawingMenuItem, bool>.CreateAttached("IsDanger", false, options: BindablePropertyOptions.AffectsRender);
    public static bool GetIsDanger(DrawingMenuItem item) => item.GetValue(IsDangerProperty);
    public static void SetIsDanger(DrawingMenuItem item, bool value) => item.SetValue(IsDangerProperty, value);
    public static readonly BindableProperty<DrawingMenu, double> InlineIndentProperty = BindableProperty<DrawingMenu, double>.CreateAttached("InlineIndent", 24d, validateValue: static (_, v) => !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public static double GetInlineIndent(DrawingMenu menu) => menu.GetValue(InlineIndentProperty);
    public static void SetInlineIndent(DrawingMenu menu, double value) => menu.SetValue(InlineIndentProperty, value);
    /// <summary>Extra indentation for each enclosing group in an expanded inline menu; zero aligns group children with the title.</summary>
    public static readonly BindableProperty<DrawingMenu, double> GroupIndentProperty = BindableProperty<DrawingMenu, double>.CreateAttached("GroupIndent", 16d,
        validateValue: static (_, v) => !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public static double GetGroupIndent(DrawingMenu menu) => menu.GetValue(GroupIndentProperty);
    public static void SetGroupIndent(DrawingMenu menu, double value) => menu.SetValue(GroupIndentProperty, value);
}
