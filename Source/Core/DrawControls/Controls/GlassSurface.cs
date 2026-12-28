using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A single-child material over the preceding drawing scene. Blur is opt-in.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Child))]
public sealed partial class GlassSurface : DrawingBorder
{
    public static readonly BindableProperty<GlassSurface, bool> IsGlassEnabledProperty =
        BindableProperty<GlassSurface, bool>.Create(nameof(IsGlassEnabled), false,
            propertyChanged: static (glass, _, enabled) => { if (!enabled) glass.ReleaseBackdrop(); },
            options: BindablePropertyOptions.AffectsRender);

    /// <summary>Enables sampling behind this surface. The default is false.</summary>
    public bool IsGlassEnabled
    {
        get => GetValue(IsGlassEnabledProperty);
        set => SetValue(IsGlassEnabledProperty, value);
    }

    public static readonly BindableProperty<GlassSurface, double> BlurSigmaProperty =
        BindableProperty<GlassSurface, double>.Create(nameof(BlurSigma), 6,
            validateValue: static (_, value) => value >= 0 && value <= 32,
            options: BindablePropertyOptions.AffectsRender);

    public double BlurSigma
    {
        get => GetValue(BlurSigmaProperty);
        set => SetValue(BlurSigmaProperty, value);
    }

    public static readonly BindableProperty<GlassSurface, double> RefractionStrengthProperty =
        BindableProperty<GlassSurface, double>.Create(nameof(RefractionStrength), 0d,
            validateValue: static (_, value) => value >= 0 && value <= 1,
            options: BindablePropertyOptions.AffectsRender);

    /// <summary>Adds edge refraction and reflected highlights to an enabled glass surface. Zero uses frosted glass.</summary>
    public double RefractionStrength
    {
        get => GetValue(RefractionStrengthProperty);
        set => SetValue(RefractionStrengthProperty, value);
    }

    /// <summary>Optional material tint. Its alpha controls how much of the blurred scene shows through.</summary>
    public static readonly BindableProperty<GlassSurface, Color?> TintColorProperty =
        BindableProperty<GlassSurface, Color?>.Create(nameof(TintColor), null,
            options: BindablePropertyOptions.AffectsRender);

    public Color? TintColor
    {
        get => GetValue(TintColorProperty);
        set => SetValue(TintColorProperty, value);
    }

    private void ReleaseBackdrop()
    {
        CachedBackdrop = null;
        _map = null;
        if (VisualRoot is DrawingScene scene) scene.RemoveGlass(this);
    }

    internal DrawingImage? CachedBackdrop;
    internal (DrawingTransform Transform, Rect Sample, double Scale, double Sigma, double Refraction, double Radius, long Generation) CacheKey;

    internal void FillMaterial(IDrawingContext context, Rect bounds, bool translucent, bool liquid)
    {
        var opacity = liquid ? (byte)50 : (byte)100;
        var color = TintColor ?? (ActualThemeVariant.Equals(MicroSugar.Mxui.ThemeVariant.Dark)
            ? Color.FromArgb(opacity, 39, 42, 48) : Color.FromArgb(opacity, 245, 247, 251));
        context.FillRectangle(bounds, translucent ? color : Color.FromRgb(color.R, color.G, color.B));
    }

    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    {
        CachedBackdrop = null;
        _map = null;
        if (e.OldRoot is DrawingScene oldScene) oldScene.RemoveGlass(this);
        base.OnVisualRootChanged(e);
    }
}
