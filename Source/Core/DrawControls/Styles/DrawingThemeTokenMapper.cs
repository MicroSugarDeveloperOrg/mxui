using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Default static mapping for third-party themes: colors become brushes; typed metrics stay typed.</summary>
public sealed class DrawingThemeTokenMapper : IThemeResourceMapper
{
    public DrawingResourceDictionary Map(ThemeTokenSnapshot tokens, ThemeVariant variant)
    {
        if (tokens is null) throw new ArgumentNullException(nameof(tokens));
        var resources = new DrawingResourceDictionary();
        foreach (var entry in tokens.Entries.Values) resources.Add(entry.Key.Name, ResourceValue(entry.Value));
        return resources;
    }
    internal static object? ResourceValue(object? value) => value is Color color ? new SolidColorBrush(color) : value;
}

public static class DrawingThemeTokenResources
{
    /// <summary>Typed local override using the same representation as the default mapper.</summary>
    public static void SetToken<T>(this DrawingResourceDictionary resources, ThemeTokenKey<T> key, T value)
    {
        if (resources is null) throw new ArgumentNullException(nameof(resources));
        if (key is null) throw new ArgumentNullException(nameof(key));
        key.Validate(value);
        resources[key.Name] = DrawingThemeTokenMapper.ResourceValue(value);
    }
    public static bool RemoveToken<T>(this DrawingResourceDictionary resources, ThemeTokenKey<T> key)
    {
        if (resources is null) throw new ArgumentNullException(nameof(resources));
        if (key is null) throw new ArgumentNullException(nameof(key));
        return resources.Remove(key.Name);
    }
}
