using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Typography;
namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    public static readonly BindableProperty<DrawingElement, bool> IsReducedMotionPreferredProperty = BindableProperty<DrawingElement, bool>.Create(nameof(IsReducedMotionPreferred), false,
        inherits: true, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, bool> IsHighContrastPreferredProperty = BindableProperty<DrawingElement, bool>.Create(nameof(IsHighContrastPreferred), false,
        inherits: true, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, bool> IsForcedColorsPreferredProperty = BindableProperty<DrawingElement, bool>.Create(nameof(IsForcedColorsPreferred), false,
        inherits: true, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, double> SystemTextScaleProperty = BindableProperty<DrawingElement, double>.Create(nameof(SystemTextScale), 1d,
        validateValue: static (_, scale) => scale > 0 && !double.IsNaN(scale) && !double.IsInfinity(scale), inherits: true,
        options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsRender);
    public bool IsReducedMotionPreferred { get => GetValue(IsReducedMotionPreferredProperty); set => SetValue(IsReducedMotionPreferredProperty, value); }
    public bool IsHighContrastPreferred { get => GetValue(IsHighContrastPreferredProperty); set => SetValue(IsHighContrastPreferredProperty, value); }
    public bool IsForcedColorsPreferred { get => GetValue(IsForcedColorsPreferredProperty); set => SetValue(IsForcedColorsPreferredProperty, value); }
    public double SystemTextScale { get => GetValue(SystemTextScaleProperty); set => SetValue(SystemTextScaleProperty, value); }
    protected FontDescriptor ScaleTextStyle(FontDescriptor font) => SystemTextScale == 1 ? font :
        font.Scale(SystemTextScale);
}
