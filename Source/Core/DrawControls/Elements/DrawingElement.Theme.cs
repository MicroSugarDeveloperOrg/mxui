using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement : IThemeVariantProvider
{
    /// <summary>Gets or sets the local theme request for this subtree.</summary>
    /// <remarks>Set Light or Dark to select coordinated theme resources. Default clears the
    /// local override. Read <see cref="ActualThemeVariant"/> for the effective theme.
    /// Setting a background alone does not change foreground or separator resources.
    /// For a menu-specific palette, use MenuAssist.SetColorScheme from the styles package.</remarks>
    public MicroSugar.Mxui.ThemeVariant RequestedThemeVariant
    {
        get => GetValueSource(ThemeVariantProperty) == ValueSource.Local && ThemeVariant is { } value
            ? ResolveNamedThemeVariant(value) : MicroSugar.Mxui.ThemeVariant.Default;
        set
        {
            if (value is null) throw new ArgumentNullException(nameof(value));
            if (value.Equals(MicroSugar.Mxui.ThemeVariant.Default)) ClearValue(ThemeVariantProperty);
            else ThemeVariant = value.Key;
        }
    }
    public MicroSugar.Mxui.ThemeVariant ActualThemeVariant => ThemeVariant is { } value
        ? ResolveNamedThemeVariant(value) : MicroSugar.Mxui.ThemeVariant.Light;

    // Resource and style evaluation repeatedly read the same built-in names.
    // Their immutable values already exist; custom names retain constructor validation.
    private static MicroSugar.Mxui.ThemeVariant ResolveNamedThemeVariant(string key) => key switch
    {
        DrawingThemeVariants.Light => MicroSugar.Mxui.ThemeVariant.Light,
        DrawingThemeVariants.Dark => MicroSugar.Mxui.ThemeVariant.Dark,
        "default" => MicroSugar.Mxui.ThemeVariant.Default,
        _ => new MicroSugar.Mxui.ThemeVariant(key)
    };
    /// <summary>Resource theme variant inherited through logical, then templated ancestry.</summary>
    public static readonly BindableProperty<DrawingElement, string?> ThemeVariantProperty =
        BindableProperty<DrawingElement, string?>.Create(nameof(ThemeVariant), defaultValue: null,
            inherits: true, propertyChanged: (element, _, _) =>
            {
                if (element is DrawingControl control) control.RefreshThemeVariant();
                element.RaiseActualThemeVariantChanged();
                (element as DrawingNativeViewHost)?.RefreshNativeThemeScope();
            });

    public string? ThemeVariant
    {
        get => GetValue(ThemeVariantProperty);
        set => SetValue(ThemeVariantProperty, value);
    }
}
