using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using MicroSugar.Mxui.ColorSyntax;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>CSS paint literals lowered to typed size-aware drawing expressions.</summary>
internal static partial class DrawingCssPaintCompiler
{
    private const string Paint = "global::MicroSugar.Mxui.DrawControls.DrawingCssPaint";
    private const string Stop = "global::MicroSugar.Mxui.DrawControls.DrawingCssGradientStop";
    private static readonly Regex Dimension = new(@"^([+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?)(%|px)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal static bool IsGradient(string value) => Regex.IsMatch(value.Trim(), @"^(?:repeating-)?(?:linear|radial|conic)-gradient\(", RegexOptions.IgnoreCase);
    internal static bool IsMix(string value) => value.TrimStart().StartsWith("color-mix(", StringComparison.OrdinalIgnoreCase);
    internal static bool HasLayers(string value) => CssColorSyntax.SplitArguments(value).Count > 1;
    internal static bool NeedsFactory(string value) => IsGradient(value) || HasLayers(value) || IsMix(value) && Contextual(value);
    private static bool Contextual(string value) => Regex.IsMatch(value, @"\b(?:var|resource)\(|\bcurrentColor\b", RegexOptions.IgnoreCase);

    internal static string Compile(string value, bool brush, int depth = 0)
    {
        if (depth > 32) throw new DrawingCssValueCompiler.ValueException("CSS paint nesting exceeds 32 levels.", 0);
        value = value.Trim();
        try
        {
            var layers = CssColorSyntax.SplitArguments(value);
            if (layers.Count > 1)
            {
                if (!brush || layers.Count > 17 || layers.Count == 17 && (IsGradient(layers[^1].Text) || layers[^1].Text.Equals("none", StringComparison.OrdinalIgnoreCase))) throw new FormatException("A brush background supports at most 16 image layers plus its color.");
                var values = new List<string>();
                for (var index = 0; index < layers.Count; index++)
                {
                    var text = layers[index].Text;
                    if (text.Equals("none", StringComparison.OrdinalIgnoreCase)) values.Add($"{Paint}.Solid(global::MicroSugar.Mxui.Media.Colors.Transparent)");
                    else if (IsGradient(text)) values.Add(Compile(text, true, depth + 1));
                    else if (index == layers.Count - 1) values.Add($"{Paint}.Solid({Color(text, depth + 1)})");
                    else throw new FormatException("A background color is allowed only in the final layer.");
                }
                return $"{Paint}.Layers(" + string.Join(", ", values) + ")";
            }
            if (IsMix(value)) return CompileMix(value, brush, depth);
            if (!IsGradient(value)) return Color(value, depth);
            if (!brush) throw new FormatException("CSS gradients require a Brush property.");
            var repeating = value.StartsWith("repeating-", StringComparison.OrdinalIgnoreCase);
            if (repeating) value = value[10..];
            var conic = value.StartsWith("conic-", StringComparison.OrdinalIgnoreCase);
            var open = value.IndexOf('(');
            if (!value.EndsWith(')')) throw new FormatException("Unclosed CSS gradient.");
            var parts = CssColorSyntax.SplitArguments(value[(open + 1)..^1]);
            if (parts.Count is < 2 or > 512) throw new FormatException("CSS gradients require 2–256 color stops with optional hints.");
            var first = parts[0].Text.ToLowerInvariant(); var begin = 0; string prefix;
            var space = "Srgb"; var hue = "Shorter";
            var interpolation = Regex.Match(first, @"(?:^|\s)in\s+(srgb-linear|srgb|oklab|oklch|lab|lch|hsl|hwb|xyz-d50|xyz-d65|xyz)(?:\s+(shorter|longer|increasing|decreasing)\s+hue)?(?=\s|$)");
            if (interpolation.Success)
            {
                var method = interpolation.Value.Trim()[3..].Trim(); CssColorSyntax.ValidateMixSpace(method);
                (space, hue) = Interpolation(method);
                first = (first[..interpolation.Index] + first[(interpolation.Index + interpolation.Length)..]).Trim(); begin = 1;
            }
            if (conic)
            {
                var angle = 0d; var cx = Length("50%", out _, out _); var cy = cx;
                if (first.StartsWith("from ", StringComparison.Ordinal) || first.StartsWith("at ", StringComparison.Ordinal) || first.Length == 0)
                {
                    begin = 1; var words = DrawingCssLengthCompiler.Words(first).ToList();
                    if (words[0] == "from") { if (words.Count < 2) throw new FormatException("Conic 'from' needs an angle."); angle = Angle(words[1]); words.RemoveRange(0, 2); }
                    if (words.Count > 0 && words[0] == "at") { (cx, cy) = Position(words.Skip(1).ToArray()); words.Clear(); }
                    if (words.Any(word => word.Length > 0)) throw new FormatException("Invalid conic gradient prelude.");
                }
                prefix = $"{Paint}.Conic({Literal(angle)}, {cx}, {cy}, ";
            }
            else if (value.StartsWith("linear-", StringComparison.OrdinalIgnoreCase))
            {
                var angle = 180d; var x = 0; var y = 0;
                if (first.StartsWith("to ", StringComparison.Ordinal))
                {
                    begin = 1;
                    var sides = first[3..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (sides.Length is < 1 or > 2) throw new FormatException("A linear gradient direction needs one side or one corner.");
                    foreach (var side in sides)
                        switch (side)
                        {
                            case "left" when x == 0: x = -1; break;
                            case "right" when x == 0: x = 1; break;
                            case "top" when y == 0: y = -1; break;
                            case "bottom" when y == 0: y = 1; break;
                            default: throw new FormatException("Invalid or repeated linear gradient side.");
                        }
                    if (x == 0) angle = y < 0 ? 0 : 180;
                    else if (y == 0) angle = x < 0 ? 270 : 90;
                }
                else if (Regex.IsMatch(first, @"^[+-]?(?:\d|\.)"))
                {
                    begin = 1;
                    var match = Regex.Match(first, @"^([+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?)(deg|grad|rad|turn)?$");
                    if (!match.Success) throw new FormatException("A gradient angle uses deg, grad, rad or turn.");
                    angle = Number(match.Groups[1].Value);
                    angle *= match.Groups[2].Value switch { "deg" => 1, "grad" => .9, "rad" => 180 / Math.PI, "turn" => 360, "" when angle == 0 => 1, _ => throw new FormatException("A nonzero angle needs a unit.") };
                    if (!double.IsFinite(angle)) throw new FormatException("A gradient angle must be finite.");
                    angle %= 360;
                }
                prefix = $"{Paint}.Linear({Literal(angle)}, {x}, {y}, ";
            }
            else
            {
                var shape = "ellipse"; var extent = "farthest-corner"; string rx = "null", ry = "null";
                var cx = Length("50%", out _, out _); var cy = cx;
                if (Regex.IsMatch(first, @"^(?:(?:circle|ellipse|closest-side|farthest-side|closest-corner|farthest-corner|at|calc)\b|[+-]?(?:\d|\.))"))
                {
                    begin = 1;
                    var words = DrawingCssLengthCompiler.Words(first);
                    var at = Array.IndexOf(words, "at");
                    var geometry = at < 0 ? words : words.Take(at).ToArray();
                    if (at >= 0) (cx, cy) = Position(words.Skip(at + 1).ToArray());
                    var shapeSet = false; var extentSet = false; var radii = new List<string>();
                    foreach (var word in geometry)
                        if (word is "circle" or "ellipse")
                        { if (shapeSet) throw new FormatException("A radial gradient has only one shape."); shapeSet = true; shape = word; }
                        else if (word is "closest-side" or "farthest-side" or "closest-corner" or "farthest-corner")
                        { if (extentSet) throw new FormatException("A radial gradient has only one extent."); extentSet = true; extent = word; }
                        else radii.Add(word);
                    if (radii.Count > 0)
                    {
                        if (extentSet || radii.Count > 2) throw new FormatException("Use radial extent keywords or explicit radii, not both.");
                        if (!shapeSet) shape = radii.Count == 1 ? "circle" : "ellipse";
                        if (radii.Count != (shape == "circle" ? 1 : 2)) throw new FormatException("A circle needs one length; an ellipse needs two length/percentage radii.");
                        rx = Length(radii[0], out var radius, out var percentage);
                        if (radius < 0 && !radii[0].StartsWith("calc(") || shape == "circle" && percentage) throw new FormatException("Circle radii require nonnegative lengths; ellipse radii may use percentages.");
                        ry = shape == "circle" ? rx : Length(radii[1], out radius, out _);
                        if (radius < 0 && !radii[^1].StartsWith("calc(")) throw new FormatException("Radial radii cannot be negative.");
                        extent = "explicit";
                    }
                }
                prefix = $"{Paint}.Radial({DrawingCssCompiler.Quote(shape)}, {DrawingCssCompiler.Quote(extent)}, {cx}, {cy}, {rx}, {ry}, ";
            }
            var stops = new List<string>(); var hints = new List<string>(); var lastHint = false;
            for (var index = begin; index < parts.Count; index++)
            {
                var text = parts[index].Text; var end = ColorEnd(text);
                if (Regex.IsMatch(text, @"^(?:calc\(|[+-]?(?:\d|\.))", RegexOptions.IgnoreCase))
                {
                    if (stops.Count == 0 || index == parts.Count - 1 || lastHint) throw new FormatException("A single transition hint must separate two color stops.");
                    hints.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingCssGradientHint({stops.Count - 1}, {StopPosition(text, conic)})");
                    lastHint = true; continue;
                }
                lastHint = false;
                var color = Color(text[..end], depth + 1);
                var positions = DrawingCssLengthCompiler.Words(text[end..]);
                if (positions.Length > 2) throw new FormatException("A color stop has at most two positions.");
                if (positions.Length == 0) stops.Add($"new {Stop}({color})");
                else foreach (var position in positions) stops.Add($"new {Stop}({color}, {StopPosition(position, conic)})");
            }
            if (stops.Count is < 2 or > 256) throw new FormatException("CSS gradients require 2–256 expanded color stops.");
            var result = prefix + string.Join(", ", stops) + ")";
            return !repeating && space == "Srgb" && hints.Count == 0 ? result : result + $".WithInterpolation({(repeating ? "true" : "false")}, global::MicroSugar.Mxui.Media.ColorInterpolationSpace.{space}, global::MicroSugar.Mxui.Media.HueInterpolationMethod.{hue}" + (hints.Count > 0 ? ", " + string.Join(", ", hints) : "") + ")";
        }
        catch (CssColorException error) { throw new DrawingCssValueCompiler.ValueException(error.Message, error.Offset); }
        catch (FormatException error) when (error is not DrawingCssValueCompiler.ValueException) { throw new DrawingCssValueCompiler.ValueException(error.Message, 0); }
    }

    private static string CompileMix(string value, bool brush, int depth)
    {
        if (!value.EndsWith(')')) throw new FormatException("Unclosed color-mix.");
        var parts = CssColorSyntax.SplitArguments(value[10..^1]);
        if (parts.Count != 3 || !parts[0].Text.StartsWith("in ", StringComparison.OrdinalIgnoreCase)) throw new FormatException("color-mix requires 'in <space>' and two colors.");
        var space = parts[0].Text[3..].Trim().ToLowerInvariant(); CssColorSyntax.ValidateMixSpace(space);
        var first = CssColorSyntax.MixOperand(parts[1].Text); var second = CssColorSyntax.MixOperand(parts[2].Text);
        if (Regex.IsMatch(first.Color + " " + second.Color, @"(?<![-\w])none(?![-\w])", RegexOptions.IgnoreCase))
            throw new FormatException("Missing-channel interpolation (none) is not supported in color-mix operands.");
        _ = CssColorSyntax.MixWeights(first.Percent, second.Percent);
        if (!Contextual(value)) return DrawingCssValueCompiler.CompileColor(value, brush);
        var (kind, hue) = Interpolation(space);
        return $"{Paint}.Mix({Color(first.Color, depth + 1)}, {Color(second.Color, depth + 1)}, {Optional(first.Percent)}, {Optional(second.Percent)}, global::MicroSugar.Mxui.Media.ColorInterpolationSpace.{kind}, {(brush ? "true" : "false")}, global::MicroSugar.Mxui.Media.HueInterpolationMethod.{hue})";
    }
    private static (string Space, string Hue) Interpolation(string value)
    {
        var parsed = CssColorSyntax.Interpolation(value);
        var space = parsed.Space switch
        {
            "srgb" => "Srgb", "srgb-linear" => "SrgbLinear", "oklab" => "Oklab", "lab" => "Lab", "lch" => "Lch",
            "oklch" => "Oklch", "hsl" => "Hsl", "hwb" => "Hwb", "xyz-d50" => "XyzD50", _ => "XyzD65"
        };
        return (space, parsed.Hue switch { "longer" => "Longer", "increasing" => "Increasing", "decreasing" => "Decreasing", _ => "Shorter" });
    }

    private static string Color(string value, int depth)
    {
        if (depth > 32) throw new FormatException("CSS paint nesting exceeds 32 levels.");
        value = value.Trim();
        if (CssColorSyntax.IsCurrent(value)) return "global::MicroSugar.Mxui.DrawControls.DrawingCurrentColor.Instance";
        if (value.StartsWith("var(", StringComparison.OrdinalIgnoreCase) && value.EndsWith(')'))
        {
            var parts = CssColorSyntax.SplitArguments(value[4..^1]);
            if (parts.Count is < 1 or > 2 || !Regex.IsMatch(parts[0].Text, @"^--[A-Za-z_][A-Za-z0-9_-]*$")) throw new FormatException("Invalid CSS color variable reference.");
            return "new global::MicroSugar.Mxui.DrawControls.DrawingStyleVariableReference(" + DrawingCssCompiler.Quote(parts[0].Text) +
                (parts.Count == 2 ? ", " + Color(parts[1].Text, depth + 1) : "") + ")";
        }
        if (value.StartsWith("resource(", StringComparison.Ordinal) && value.EndsWith(')'))
        {
            var key = value[9..^1].Trim();
            if (key.StartsWith('"')) key = JsonSerializer.Deserialize<string>(key)!;
            return DrawingCssCompiler.CompileResourceReference(key);
        }
        if (IsMix(value)) return Compile(value, false, depth + 1);
        return DrawingCssValueCompiler.CompileColor(value, false);
    }

    private static int ColorEnd(string text)
    {
        var depth = 0; char quote = '\0';
        for (var index = 0; index < text.Length; index++)
        {
            var ch = text[index];
            if (quote != '\0') { if (ch == '\\') index++; else if (ch == quote) quote = '\0'; continue; }
            if (ch is '\'' or '"') quote = ch;
            else if (ch == '(') depth++;
            else if (ch == ')') depth--;
            else if (char.IsWhiteSpace(ch) && depth == 0) return index;
        }
        return text.Length;
    }

    private static (string X, string Y) Position(string[] tokens)
    {
        if (tokens.Length is 3 or 4) return EdgePosition(tokens);
        if (tokens.Length is < 1 or > 2) throw new FormatException("Gradient positions support one or two side/center/length/percentage components.");
        if (tokens.Length == 1) tokens = tokens[0] is "top" or "bottom" ? ["center", tokens[0]] : [tokens[0], "center"];
        else if (tokens[0] is "top" or "bottom" || tokens[1] is "left" or "right") tokens = [tokens[1], tokens[0]];
        string Axis(string token, bool horizontal) => token switch
        {
            "center" => Length("50%", out _, out _),
            "left" when horizontal => Length("0%", out _, out _), "right" when horizontal => Length("100%", out _, out _),
            "top" when !horizontal => Length("0%", out _, out _), "bottom" when !horizontal => Length("100%", out _, out _),
            _ => Length(token, out _, out _)
        };
        return (Axis(tokens[0], true), Axis(tokens[1], false));
    }
    private static string Length(string text, out double number, out bool percent)
    {
        if (text.StartsWith("calc(", StringComparison.OrdinalIgnoreCase) || DrawingCssLengthCompiler.IsRelative(text))
        {
            var value = DrawingCssLengthCompiler.Parse(text);
            percent = value.Percent != 0;
            number = percent ? value.Percent : value.Pixels != 0 ? value.Pixels : value.Em != 0 ? value.Em : value.Rem;
            return value.Code;
        }
        var match = Dimension.Match(text);
        if (!match.Success) throw new FormatException("CSS gradient lengths support px, percentages and unitless zero.");
        number = Number(match.Groups[1].Value); percent = match.Groups[2].Value == "%";
        if (match.Groups[2].Value.Length == 0 && number != 0) throw new FormatException("A nonzero gradient length needs px or %.");
        if (percent) number /= 100;
        return $"new global::MicroSugar.Mxui.DrawControls.DrawingLength({Literal(number)}, {(percent ? "true" : "false")})";
    }
    private static double Number(string value) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) ? number : throw new FormatException("CSS paint numbers must be finite.");
    private static string Literal(double value) => value.ToString("R", CultureInfo.InvariantCulture) + "d";
    private static string Optional(double? value) => value.HasValue ? Literal(value.Value) : "null";
}
