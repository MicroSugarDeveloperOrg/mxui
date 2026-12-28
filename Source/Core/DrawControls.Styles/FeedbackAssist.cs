using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

public enum EmptyIllustration { Default, Simple, None }

/// <summary>Optional Ant Design empty-state appearance, independent of the empty control's data slots.</summary>
public static class EmptyAssist
{
    public static readonly BindableProperty<DrawingEmpty, EmptyIllustration> IllustrationProperty = BindableProperty<DrawingEmpty, EmptyIllustration>.CreateAttached("EmptyIllustration", EmptyIllustration.Default,
        validateValue: static (_, value) => value is >= EmptyIllustration.Default and <= EmptyIllustration.None, options: BindablePropertyOptions.AffectsMeasure);
    public static EmptyIllustration GetIllustration(DrawingEmpty control) => control.GetValue(IllustrationProperty);
    public static void SetIllustration(DrawingEmpty control, EmptyIllustration value) => control.SetValue(IllustrationProperty, value);
}

/// <summary>Optional Ant Design icon and banner choices; third-party templates need neither.</summary>
public static class AlertAssist
{
    public static readonly BindableProperty<DrawingAlert, bool> ShowIconProperty = BindableProperty<DrawingAlert, bool>.CreateAttached("AlertShowIcon", false, options: BindablePropertyOptions.AffectsMeasure);
    public static bool GetShowIcon(DrawingAlert control) => control.GetValue(ShowIconProperty);
    public static void SetShowIcon(DrawingAlert control, bool value) => control.SetValue(ShowIconProperty, value);
    public static readonly BindableProperty<DrawingAlert, bool> IsBannerProperty = BindableProperty<DrawingAlert, bool>.CreateAttached("AlertIsBanner", false, options: BindablePropertyOptions.AffectsMeasure);
    public static bool GetIsBanner(DrawingAlert control) => control.GetValue(IsBannerProperty);
    public static void SetIsBanner(DrawingAlert control, bool value) => control.SetValue(IsBannerProperty, value);
}
