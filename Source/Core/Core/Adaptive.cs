using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

/// <summary>Inherited, optional selection overrides. Clear a local value to restore
/// inheritance; a local null blocks that inherited override and uses the environment.
/// ViewportWidth is an external logical container width, never DPI, screen pixels or DesiredSize.
/// Drawing hosts supply their observed allocation; explicit local values remain authoritative.</summary>
public static class Adaptive
{
    public static readonly BindableProperty<BindableObject, IAdaptiveEnvironment?> EnvironmentProperty =
        BindableProperty<BindableObject, IAdaptiveEnvironment?>.CreateAttached(typeof(Adaptive), "AdaptiveEnvironment", null, inherits: true);
    public static readonly BindableProperty<BindableObject, AdaptivePlatform?> PlatformProperty =
        BindableProperty<BindableObject, AdaptivePlatform?>.CreateAttached(typeof(Adaptive), "AdaptivePlatform", null, inherits: true,
            validateValue: static (_, value) => value is null || value >= AdaptivePlatform.Unknown && value <= AdaptivePlatform.HarmonyOS);
    public static readonly BindableProperty<BindableObject, AdaptiveIdiom?> IdiomProperty =
        BindableProperty<BindableObject, AdaptiveIdiom?>.CreateAttached(typeof(Adaptive), "AdaptiveIdiom", null, inherits: true,
            validateValue: static (_, value) => value is null || value >= AdaptiveIdiom.Unknown && value <= AdaptiveIdiom.TV);
    public static readonly BindableProperty<BindableObject, AdaptiveInteraction?> InteractionProperty =
        BindableProperty<BindableObject, AdaptiveInteraction?>.CreateAttached(typeof(Adaptive), "AdaptiveInteraction", null, inherits: true,
            validateValue: static (_, value) => value is null || value >= AdaptiveInteraction.Unknown && value <= AdaptiveInteraction.Touch);
    public static readonly BindableProperty<BindableObject, double?> ViewportWidthProperty =
        BindableProperty<BindableObject, double?>.CreateAttached(typeof(Adaptive), "AdaptiveViewportWidth", null, inherits: true,
            validateValue: static (_, value) => value is null || Finite(value.Value) && value >= 0);

    public static IAdaptiveEnvironment? GetEnvironment(BindableObject target) => target.GetValue(EnvironmentProperty);
    public static void SetEnvironment(BindableObject target, IAdaptiveEnvironment? value) => target.SetValue(EnvironmentProperty, value);
    public static AdaptivePlatform? GetPlatform(BindableObject target) => target.GetValue(PlatformProperty);
    public static void SetPlatform(BindableObject target, AdaptivePlatform? value) => target.SetValue(PlatformProperty, value);
    public static AdaptiveIdiom? GetIdiom(BindableObject target) => target.GetValue(IdiomProperty);
    public static void SetIdiom(BindableObject target, AdaptiveIdiom? value) => target.SetValue(IdiomProperty, value);
    public static AdaptiveInteraction? GetInteraction(BindableObject target) => target.GetValue(InteractionProperty);
    public static void SetInteraction(BindableObject target, AdaptiveInteraction? value) => target.SetValue(InteractionProperty, value);
    public static double? GetViewportWidth(BindableObject target) => target.GetValue(ViewportWidthProperty);
    public static void SetViewportWidth(BindableObject target, double? value) => target.SetValue(ViewportWidthProperty, value);

    public static AdaptiveEnvironmentSnapshot Resolve(BindableObject target)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        var snapshot = Source(target).Current;
        return new(GetPlatform(target) ?? snapshot.Platform, GetIdiom(target) ?? snapshot.Idiom,
            GetInteraction(target) ?? snapshot.Interaction, snapshot.Host);
    }
    internal static IAdaptiveEnvironment Source(BindableObject target)
        => GetEnvironment(target) ?? AdaptiveEnvironment.ForApplication();
    internal static bool IsInput(BindableProperty property) => ReferenceEquals(property, EnvironmentProperty) ||
        ReferenceEquals(property, PlatformProperty) || ReferenceEquals(property, IdiomProperty) ||
        ReferenceEquals(property, InteractionProperty) || ReferenceEquals(property, ViewportWidthProperty);
    internal static bool IsInput(string? property) => string.IsNullOrEmpty(property) || property is
        "AdaptiveEnvironment" or "AdaptivePlatform" or "AdaptiveIdiom" or "AdaptiveInteraction" or "AdaptiveViewportWidth";
    internal static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
