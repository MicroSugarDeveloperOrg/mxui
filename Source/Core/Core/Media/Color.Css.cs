using System;
using System.Collections.Generic;
using MicroSugar.Mxui.ColorSyntax;

namespace MicroSugar.Mxui.Media;

public readonly partial struct Color
{
    public static IReadOnlyList<string> CssNamedColors => CssColorSyntax.Names;
    /// <summary>Parse an absolute CSS color to the framework's SDR sRGB8 used color.</summary>
    public static Color ParseCss(string value)
    {
        try { var color = CssColorSyntax.Parse(value); return new(color.A, color.R, color.G, color.B); }
        catch (CssColorException error) { throw new FormatException(error.Message, error); }
    }
    public static Color ParseCss(string value, Color currentColor)
        => value is null ? throw new ArgumentNullException(nameof(value)) : CssColorSyntax.IsCurrent(value) ? currentColor : ParseCss(value);
    public static bool TryParseCss(string? value, out Color color)
    {
        color = default; if (value is null) return false;
        try { color = ParseCss(value); return true; } catch (FormatException) { return false; }
    }
    public static bool TryParseCss(string? value, Color currentColor, out Color color)
    {
        color = default; if (value is null) return false;
        try { color = ParseCss(value, currentColor); return true; } catch (FormatException) { return false; }
    }
    /// <summary>CSS hex serialization (#RRGGBB or #RRGGBBAA); FromHtml/ToHtml keep their ARGB contract.</summary>
    public string ToCss() => A == 255 ? $"#{R:X2}{G:X2}{B:X2}" : $"#{R:X2}{G:X2}{B:X2}{A:X2}";
}
