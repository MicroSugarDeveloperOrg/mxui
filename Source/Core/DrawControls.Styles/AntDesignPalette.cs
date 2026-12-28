using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Theme-only colors, independent of control templates. AntDesignTheme already includes these resources.</summary>
public static class AntDesignPalette
{
    /// <summary>Generate swatches from the same semantic snapshot used by live themes.</summary>
    public static ColorPalette CreatePresetPalette(AntDesignSeed seed, string variant = DrawingThemeVariants.Light)
    {
        var tokens = new AntDesignThemeAlgorithm().Generate(seed, new(new ThemeVariant(variant)));
        return new ColorPalette(new[] { AntDesignTokens.Primary, AntDesignTokens.Success, AntDesignTokens.Warning,
            AntDesignTokens.Error, AntDesignTokens.Text, AntDesignTokens.Surface, AntDesignTokens.Border }
            .Select(key => new ColorPaletteEntry(key.Name.Substring(5), tokens.Get(key))));
    }
    public static DrawingResourceDictionary CreateResources() => AntDesignPaletteResources.Create();

    /// <summary>Immutable swatches from the authored theme tokens. A snapshot, not live theme bindings.</summary>
    public static ColorPalette CreatePresetPalette(string variant = "light")
    {
        var resources = CreateResources();
        if (!resources.ThemeDictionaries.TryGetValue(variant, out var colors)) throw new ArgumentException("Unknown palette variant.", nameof(variant));
        return new ColorPalette(new[] { "primary", "success", "warning", "error", "text", "surface", "border" }
            .Select(name => new ColorPaletteEntry(name, ((SolidColorBrush)colors["antd." + name]!).Color)));
    }
}
