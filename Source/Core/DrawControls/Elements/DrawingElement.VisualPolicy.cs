using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    protected static readonly BindablePropertyKey<DrawingElement, bool> AreRoundedCornersEnabledKey =
        BindableProperty<DrawingElement, bool>.CreateReadOnly(nameof(AreRoundedCornersEnabled), true,
            options: BindablePropertyOptions.Inherits | BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, bool> AreRoundedCornersEnabledProperty = AreRoundedCornersEnabledKey.BindableProperty;
    public bool AreRoundedCornersEnabled => GetValue(AreRoundedCornersEnabledProperty);

    protected static readonly BindablePropertyKey<DrawingElement, bool> AreEffectsEnabledKey =
        BindableProperty<DrawingElement, bool>.CreateReadOnly(nameof(AreEffectsEnabled), true,
            options: BindablePropertyOptions.Inherits | BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, bool> AreEffectsEnabledProperty = AreEffectsEnabledKey.BindableProperty;
    public bool AreEffectsEnabled => GetValue(AreEffectsEnabledProperty);

    protected CornerRadius EffectiveChromeCornerRadius => AreRoundedCornersEnabled ? ChromeCornerRadius : CornerRadius.Zero;
}
