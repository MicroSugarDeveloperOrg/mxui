using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

/// <summary>The light or dark variant of the area a native view is in. It is null while no area asks for one, and the
/// platform then follows the application as always.</summary>
internal static class NativeThemeScope
{
    internal static readonly BindableProperty<BindableObject, ThemeVariant?> VariantProperty =
        BindableProperty<BindableObject, ThemeVariant?>.CreateAttached(typeof(NativeThemeScope), "NativeThemeScope", null, inherits: true,
            propertyChanged: static (target, _, _) => Apply(target as View));

    /// <summary>Tells the platform. Views without a handler get it when one is attached.</summary>
    internal static void Apply(View? view)
    {
        if (view is not { IsDisposed: false, Handler: { } handler }) return;
        // Content of a window, a popup or a drawing scene starts a native tree of its own.
        var declares = !view.RequestedThemeVariant.Equals(ThemeVariant.Default) || view.Parent is not View or IWindow or IPopup;
        var variant = view.GetValue(VariantProperty);
        if (handler is INativeThemeScope colors) colors.SetThemeScope(variant);
        else MxuiApplication.SharedApplication?.Capabilities.Get<INativeThemeScopePlatform>().SetThemeScope(handler, declares ? variant : null);
    }

    internal static void Set(BindableObject target, ThemeVariant? variant)
    {
        target.CaptureInheritedValue(VariantProperty);
        if (variant is null || variant.Equals(ThemeVariant.Default)) target.ClearValue(VariantProperty);
        else target.SetValue(VariantProperty, variant);
    }
}

/// <summary>For platforms without areas of their own: a handler gives its native view the default colors of the variant.</summary>
internal interface INativeThemeScope
{
    /// <param name="variant">Light or dark, or null to follow the application.</param>
    /// <remarks>Never called before an area asks for a variant. Colors that the application sets keep priority.</remarks>
    void SetThemeScope(ThemeVariant? variant);
}

/// <summary>For platforms that hand a variant down their native tree: one implementation serves all views.</summary>
internal interface INativeThemeScopePlatform : ICapability
{
    /// <param name="handler">The handler of a view in the tree.</param>
    /// <param name="variant">The variant of the area that starts at this view, or null when it starts none.</param>
    /// <remarks>Never called before an area asks for a variant. Do not touch a native view that never started one.</remarks>
    void SetThemeScope(IViewHandler handler, ThemeVariant? variant);
}

/// <summary>Platforms whose controls have colors of their own implement <see cref="INativeThemeScope"/> instead.</summary>
internal sealed class NoNativeThemeScope : INativeThemeScopePlatform
{
    public bool IsSupported => false;
    public void SetThemeScope(IViewHandler handler, ThemeVariant? variant) { }
}
