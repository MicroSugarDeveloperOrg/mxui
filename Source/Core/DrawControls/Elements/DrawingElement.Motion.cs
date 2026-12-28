using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    protected static readonly BindablePropertyKey<DrawingElement, bool> AreAnimationsEnabledKey =
        BindableProperty<DrawingElement, bool>.CreateReadOnly(nameof(AreAnimationsEnabled), true,
            options: BindablePropertyOptions.Inherits | BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, bool> AreAnimationsEnabledProperty = AreAnimationsEnabledKey.BindableProperty;
    /// <summary>Read-only inherited application/scene gate. A child cannot override a disabled scope.</summary>
    public bool AreAnimationsEnabled => GetValue(AreAnimationsEnabledProperty);
    /// <summary>Effective visual motion policy, including the existing reduced-motion preference.</summary>
    public bool IsMotionEnabled => AreAnimationsEnabled && !IsReducedMotionPreferred;
}
