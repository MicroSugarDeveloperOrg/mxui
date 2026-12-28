using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

internal static partial class DrawingCssPaintCompiler
{
    private static double Angle(string value)
    {
        var match = Regex.Match(value, @"^([+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?)(deg|grad|rad|turn)?$", RegexOptions.IgnoreCase);
        if (!match.Success) throw new FormatException("Gradient angles use deg, grad, rad, turn or unitless zero.");
        var number = Number(match.Groups[1].Value);
        number *= match.Groups[2].Value.ToLowerInvariant() switch { "deg" => 1, "grad" => .9, "rad" => 180 / Math.PI, "turn" => 360, "" when number == 0 => 1, _ => throw new FormatException("A nonzero angle needs a unit.") };
        if (!double.IsFinite(number)) throw new FormatException("Gradient angles must be finite.");
        return number;
    }
    private static string StopPosition(string text, bool conic)
    {
        if (!conic) return Length(text, out _, out _);
        var fraction = text.EndsWith('%') ? Number(text[..^1]) / 100 : Angle(text) / 360;
        return $"new global::MicroSugar.Mxui.DrawControls.DrawingLength({Literal(fraction)}, true)";
    }
    private static (string X, string Y) EdgePosition(string[] tokens)
    {
        string? x = null, y = null; var centers = 0;
        for (var index = 0; index < tokens.Length; index++)
        {
            var side = tokens[index];
            if (side == "center") { centers++; continue; }
            var horizontal = side is "left" or "right";
            if (!horizontal && side is not ("top" or "bottom")) throw new FormatException("Three/four-component positions require explicit sides.");
            var far = side is "right" or "bottom"; var value = Length(far ? "100%" : "0%", out _, out _);
            if (index + 1 < tokens.Length && (Dimension.IsMatch(tokens[index + 1]) || tokens[index + 1].StartsWith("calc(") || DrawingCssLengthCompiler.IsRelative(tokens[index + 1])))
            {
                if (tokens[index + 1].StartsWith("calc(") || DrawingCssLengthCompiler.IsRelative(tokens[index + 1]))
                {
                    var length = DrawingCssLengthCompiler.Parse(tokens[++index]);
                    if (far) length = length.Scale(-1).Add(new(0, 1, 0, 0, true));
                    value = length.Code;
                }
                else
                {
                    _ = Length(tokens[++index], out var offset, out var percent);
                    if (!far) value = $"new global::MicroSugar.Mxui.DrawControls.DrawingLength({Literal(offset)}, {(percent ? "true" : "false")})";
                    else value = percent ? $"new global::MicroSugar.Mxui.DrawControls.DrawingLength({Literal(1 - offset)}, true)" :
                        $"new global::MicroSugar.Mxui.DrawControls.DrawingLength(1d, true, {Literal(-offset)})";
                }
            }
            if (horizontal) { if (x is not null) throw new FormatException("Repeated horizontal gradient position."); x = value; }
            else { if (y is not null) throw new FormatException("Repeated vertical gradient position."); y = value; }
        }
        if (centers > 1 || centers == 1 && x is not null && y is not null || centers == 0 && (x is null || y is null))
            throw new FormatException("A gradient position must specify both axes once.");
        var center = Length("50%", out _, out _);
        return (x ?? center, y ?? center);
    }
}
