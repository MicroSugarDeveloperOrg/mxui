using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls.Styles.Assists;

/// <summary>Optional template inputs for Ant Design button appearance; not control behavior.</summary>
public static class ControlAssist
{
    public static readonly BindableProperty<DrawingControl, object?> InnerLeftContentProperty =
        BindableProperty<DrawingControl, object?>.CreateAttached("InnerLeftContent", null,
            options: BindablePropertyOptions.AffectsMeasure);
    public static object? GetInnerLeftContent(DrawingControl control) => control.GetValue(InnerLeftContentProperty);
    public static void SetInnerLeftContent(DrawingControl control, object? value) => control.SetValue(InnerLeftContentProperty, value);

    public static readonly BindableProperty<DrawingControl, object?> InnerRightContentProperty =
        BindableProperty<DrawingControl, object?>.CreateAttached("InnerRightContent", null,
            options: BindablePropertyOptions.AffectsMeasure);
    public static object? GetInnerRightContent(DrawingControl control) => control.GetValue(InnerRightContentProperty);
    public static void SetInnerRightContent(DrawingControl control, object? value) => control.SetValue(InnerRightContentProperty, value);

    public static readonly BindableProperty<DrawingControl, Brush?> PointerOverBackgroundProperty =
        BindableProperty<DrawingControl, Brush?>.CreateAttached("PointerOverBackground", null,
            options: BindablePropertyOptions.AffectsRender);
    public static Brush? GetPointerOverBackground(DrawingControl control) => control.GetValue(PointerOverBackgroundProperty);
    public static void SetPointerOverBackground(DrawingControl control, Brush? value) => control.SetValue(PointerOverBackgroundProperty, value);

    public static readonly BindableProperty<DrawingControl, Brush?> PointerOverBorderBrushProperty =
        BindableProperty<DrawingControl, Brush?>.CreateAttached("PointerOverBorderBrush", null,
            options: BindablePropertyOptions.AffectsRender);
    public static Brush? GetPointerOverBorderBrush(DrawingControl control) => control.GetValue(PointerOverBorderBrushProperty);
    public static void SetPointerOverBorderBrush(DrawingControl control, Brush? value) => control.SetValue(PointerOverBorderBrushProperty, value);

    public static readonly BindableProperty<DrawingControl, Brush?> PointerOverForegroundProperty =
        BindableProperty<DrawingControl, Brush?>.CreateAttached("PointerOverForeground", null,
            options: BindablePropertyOptions.AffectsRender);
    public static Brush? GetPointerOverForeground(DrawingControl control) => control.GetValue(PointerOverForegroundProperty);
    public static void SetPointerOverForeground(DrawingControl control, Brush? value) => control.SetValue(PointerOverForegroundProperty, value);

    public static readonly BindableProperty<DrawingControl, Brush?> PressedBackgroundProperty =
        BindableProperty<DrawingControl, Brush?>.CreateAttached("PressedBackground", null,
            options: BindablePropertyOptions.AffectsRender);
    public static Brush? GetPressedBackground(DrawingControl control) => control.GetValue(PressedBackgroundProperty);
    public static void SetPressedBackground(DrawingControl control, Brush? value) => control.SetValue(PressedBackgroundProperty, value);

    public static readonly BindableProperty<DrawingControl, Brush?> PressedBorderBrushProperty =
        BindableProperty<DrawingControl, Brush?>.CreateAttached("PressedBorderBrush", null,
            options: BindablePropertyOptions.AffectsRender);
    public static Brush? GetPressedBorderBrush(DrawingControl control) => control.GetValue(PressedBorderBrushProperty);
    public static void SetPressedBorderBrush(DrawingControl control, Brush? value) => control.SetValue(PressedBorderBrushProperty, value);

    public static readonly BindableProperty<DrawingControl, Brush?> PressedForegroundProperty =
        BindableProperty<DrawingControl, Brush?>.CreateAttached("PressedForeground", null,
            options: BindablePropertyOptions.AffectsRender);
    public static Brush? GetPressedForeground(DrawingControl control) => control.GetValue(PressedForegroundProperty);
    public static void SetPressedForeground(DrawingControl control, Brush? value) => control.SetValue(PressedForegroundProperty, value);

    public static readonly BindableProperty<DrawingControl, Brush?> DisabledBackgroundProperty =
        BindableProperty<DrawingControl, Brush?>.CreateAttached("DisabledBackground", null,
            options: BindablePropertyOptions.AffectsRender);
    public static Brush? GetDisabledBackground(DrawingControl control) => control.GetValue(DisabledBackgroundProperty);
    public static void SetDisabledBackground(DrawingControl control, Brush? value) => control.SetValue(DisabledBackgroundProperty, value);

    public static readonly BindableProperty<DrawingControl, Brush?> DisabledBorderBrushProperty =
        BindableProperty<DrawingControl, Brush?>.CreateAttached("DisabledBorderBrush", null,
            options: BindablePropertyOptions.AffectsRender);
    public static Brush? GetDisabledBorderBrush(DrawingControl control) => control.GetValue(DisabledBorderBrushProperty);
    public static void SetDisabledBorderBrush(DrawingControl control, Brush? value) => control.SetValue(DisabledBorderBrushProperty, value);

    public static readonly BindableProperty<DrawingControl, Brush?> DisabledForegroundProperty =
        BindableProperty<DrawingControl, Brush?>.CreateAttached("DisabledForeground", null,
            options: BindablePropertyOptions.AffectsRender);
    public static Brush? GetDisabledForeground(DrawingControl control) => control.GetValue(DisabledForegroundProperty);
    public static void SetDisabledForeground(DrawingControl control, Brush? value) => control.SetValue(DisabledForegroundProperty, value);

}
