namespace MicroSugar.Mxui.Typography;

/// <summary>Ordered candidate selection; a backend must not silently substitute the first missing name.</summary>
public static class FontFamilyResolver
{
    /// <summary>Expand the startup default once. Explicit system and installed/embedded requests remain explicit.</summary>
    public static FontFamily ResolveFamily(FontFamily family, FontRegistry? registry = null)
    {
        if (family is null) throw new ArgumentNullException(nameof(family));
        if (!family.IsApplication) return family;
        return family.ExpandApplication((registry ?? FontRegistry.Current).DefaultFamily);
    }

    /// <summary>Whether native controls should leave their theme font and size unset.</summary>
    public static bool UsesNativeDefault(FontDescriptor descriptor, FontRegistry? registry = null)
        => descriptor is not null && descriptor.FontSize == 14 && descriptor.Weight == FontWeight.Normal &&
           descriptor.Style == FontStyle.Normal && ResolveFamily(descriptor.Family, registry).IsSystem;

    public static IEnumerable<(FontFamilySource Source, FontAsset? Asset)> Candidates(
        FontDescriptor descriptor, FontRegistry? registry = null)
    {
        if (descriptor is null) throw new ArgumentNullException(nameof(descriptor));
        registry ??= FontRegistry.Current;
        var family = ResolveFamily(descriptor.Family, registry);
        var assets = family.AssetScope ?? registry;
        foreach (var source in family.Sources)
            if (source.Kind == FontFamilySourceKind.Installed) yield return (source, null);
            else if (assets.TryGet(source.Identifier, descriptor.Weight, descriptor.Style, out var asset) || !ReferenceEquals(assets, registry) && registry.TryGet(source.Identifier, descriptor.Weight, descriptor.Style, out asset))
                yield return (source, asset);
    }
    /// <summary>Application fallback families (in order) whose Unicode range contains <paramref name="codepoint"/>.</summary>
    public static IEnumerable<FontFamily> Fallbacks(int codepoint, FontRegistry? registry = null)
    {
        foreach (var fallback in (registry ?? FontRegistry.Current).Fallbacks)
            if (fallback.UnicodeRange.Contains(codepoint)) yield return fallback.FontFamily;
    }
    /// <summary>The requested candidates followed by the application fallback families' candidates, for platforms whose text engine
    /// takes an ordered family list and falls back per character itself (Unicode ranges cannot be expressed there).</summary>
    public static IEnumerable<(FontFamilySource Source, FontAsset? Asset)> CandidatesWithFallbacks(FontDescriptor descriptor, FontRegistry? registry = null)
    {
        if (descriptor is null) throw new ArgumentNullException(nameof(descriptor));
        registry ??= FontRegistry.Current;
        foreach (var candidate in Candidates(descriptor, registry)) yield return candidate;
        foreach (var fallback in registry.Fallbacks)
            foreach (var candidate in Candidates(descriptor.WithFamily(fallback.FontFamily), registry)) yield return candidate;
    }
    /// <summary>Every application fallback family, in order (for platforms that take a family list rather than ranges).</summary>
    public static IEnumerable<FontFamily> AllFallbacks(FontRegistry? registry = null) => (registry ?? FontRegistry.Current).Fallbacks.Select(fallback => fallback.FontFamily);

    public static T? ResolveFirst<T>(FontDescriptor descriptor, Func<string, T?> installed,
        Func<FontAsset, T?> embedded, FontRegistry? registry = null) where T : class
    {
        if (installed is null) throw new ArgumentNullException(nameof(installed));
        if (embedded is null) throw new ArgumentNullException(nameof(embedded));
        foreach (var candidate in Candidates(descriptor, registry))
        {
            var result = candidate.Asset is { } asset ? embedded(asset) : installed(candidate.Source.Identifier);
            if (result is not null) return result;
        }
        return null; // Caller uses its genuine system/UI default and glyph fallback.
    }
}
