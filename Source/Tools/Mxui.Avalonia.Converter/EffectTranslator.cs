using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MicroSugar.Mxui.AvaloniaConverter;

/// <summary>
/// Avalonia <c>Effect</c> (string or effect object) → Mxui <c>Effects</c> chain. Blur radii become sigmas (radius / 2,
/// the CSS convention); DropShadowDirectionEffect's Direction (degrees counter-clockwise from +X) and ShadowDepth
/// become offsets; Opacity folds into the shadow color's alpha.
/// </summary>
internal static partial class EffectTranslator
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>The Mxui chain for an Avalonia effect string ("blur(6)", "drop-shadow(x y blur color)"), or null.</summary>
    public static string? FromString(string value)
    {
        var effects = new List<string>();
        foreach (Match match in EffectFunction().Matches(value))
        {
            var args = match.Groups["args"].Value.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
            switch (match.Groups["name"].Value)
            {
                case "blur" when args.Length == 1 && Number(args[0]) is { } radius: effects.Add(Blur(radius)); break;
                case "drop-shadow" when args.Length is 3 or 4 && Number(args[0]) is { } x && Number(args[1]) is { } y && Number(args[2]) is { } blur:
                    effects.Add(Shadow(x, y, blur, args.Length == 4 ? args[3] : "Black", 1)); break;
                default: return null;
            }
        }
        return effects.Count == 0 ? null : string.Join(" ", effects);
    }

    /// <summary>The Mxui chain for an Avalonia effect object (DropShadowEffect, DropShadowDirectionEffect, BlurEffect), or null.</summary>
    public static string? FromElement(XElement effect)
    {
        double Read(string name, double fallback) => (string?)effect.Attribute(name) is { } text && Number(text) is { } value ? value : fallback;
        var color = (string?)effect.Attribute("Color") ?? "Black";
        var opacity = Read("Opacity", 1);
        return effect.Name.LocalName switch
        {
            "BlurEffect" => Blur(Read("Radius", 5)),
            "DropShadowEffect" => Shadow(Read("OffsetX", 3.5), Read("OffsetY", 3.5), Read("BlurRadius", 5), color, opacity),
            "DropShadowDirectionEffect" => Direction(Read("Direction", 315), Read("ShadowDepth", 5), Read("BlurRadius", 5), color, opacity),
            _ => null,
        };
    }

    /// <summary>The background for an ExperimentalAcrylicMaterial: FallbackColor when given, else TintColor at TintOpacity.</summary>
    public static string? AcrylicTint(XElement material)
    {
        if ((string?)material.Attribute("FallbackColor") is { Length: > 0 } fallback) return fallback;
        if ((string?)material.Attribute("TintColor") is not { Length: > 0 } tint) return null;
        var opacity = (string?)material.Attribute("TintOpacity") is { } text && Number(text) is { } value ? value : 0.8;
        return WithOpacity(tint, opacity);
    }

    private static string Direction(double degrees, double depth, double blur, string color, double opacity)
    {
        var radians = degrees * Math.PI / 180;
        return Shadow(Round(depth * Math.Cos(radians)), Round(-depth * Math.Sin(radians)), blur, color, opacity);
    }

    private static string Blur(double radius) => $"blur({Format(Math.Max(0, radius) / 2)})";
    private static string Shadow(double x, double y, double blur, string color, double opacity) =>
        $"drop-shadow({Format(Math.Max(0, blur) / 2)}, {Format(x)}, {Format(y)}, {WithOpacity(color, opacity)})";

    /// <summary>Folds Opacity into the color as #AARRGGBB (named colors resolve through the known color table).</summary>
    private static string WithOpacity(string color, double opacity)
    {
        color = color.Trim();
        if (opacity >= 1) return color;
        uint argb;
        if (color.StartsWith('#'))
        {
            var hex = color[1..];
            if (hex.Length is 3 or 4) hex = string.Concat(hex.Select(c => new string(c, 2)));
            if (hex.Length == 6) hex = "FF" + hex;
            if (hex.Length != 8 || !uint.TryParse(hex, NumberStyles.HexNumber, Invariant, out argb)) return color;
        }
        else
        {
            var known = System.Drawing.Color.FromName(color);
            if (!known.IsKnownColor) return color;
            argb = (uint)known.ToArgb();
        }
        var alpha = (uint)Math.Round(((argb >> 24) & 0xFF) * Math.Clamp(opacity, 0, 1));
        return "#" + ((alpha << 24) | (argb & 0xFFFFFF)).ToString("X8", Invariant);
    }

    private static double? Number(string text) =>
        double.TryParse(text.Trim(), NumberStyles.Float, Invariant, out var value) && double.IsFinite(value) ? value : null;
    private static double Round(double value) => Math.Round(value, 3);
    private static string Format(double value) => value.ToString("0.###", Invariant);

    [GeneratedRegex(@"(?<name>[a-z-]+)\((?<args>[^)]*)\)")]
    private static partial Regex EffectFunction();
}
