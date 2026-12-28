using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using MicroSugar.Mxui.ColorSyntax;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time-only conversion of the deliberately context-free CSS value subset.</summary>
internal static class DrawingCssValueCompiler
{
    internal sealed class ValueException(string message, int offset) : FormatException(message)
    {
        internal int Offset { get; } = offset;
    }

    private static readonly Regex Number = new(@"\G(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?",
        RegexOptions.CultureInvariant);

    private static readonly string[] PaletteColors =
        "Transparent Black White Gray DarkGray LightGray Silver Red DarkRed Crimson Green DarkGreen LightGreen Lime Blue DarkBlue LightBlue DodgerBlue Navy Yellow Gold Orange DarkOrange Purple Magenta Indigo Pink Cyan Brown Olive Teal Maroon Ivory Snow Azure AliceBlue AntiqueWhite Aqua Aquamarine Beige Bisque BlanchedAlmond BlueViolet BurlyWood CadetBlue Chartreuse Chocolate Coral CornflowerBlue Cornsilk DarkCyan DarkGoldenrod DarkKhaki DarkMagenta DarkOliveGreen DarkOrchid DarkSalmon DarkSeaGreen DarkSlateBlue DarkSlateGray DarkTurquoise DarkViolet DeepPink DeepSkyBlue DimGray Firebrick FloralWhite ForestGreen Fuchsia Gainsboro GhostWhite Goldenrod GreenYellow Honeydew HotPink IndianRed Khaki Lavender LavenderBlush LawnGreen LemonChiffon LightCoral LightCyan LightGoldenrodYellow LightPink LightSalmon LightSeaGreen LightSkyBlue LightSlateGray LightSteelBlue LightYellow LimeGreen Linen MediumAquamarine MediumBlue MediumOrchid MediumPurple MediumSeaGreen MediumSlateBlue MediumSpringGreen MediumTurquoise MediumVioletRed MidnightBlue MintCream MistyRose Moccasin NavajoWhite OldLace OliveDrab OrangeRed Orchid PaleGoldenrod PaleGreen PaleTurquoise PaleVioletRed PapayaWhip PeachPuff Peru Plum PowderBlue RosyBrown RoyalBlue SaddleBrown Salmon SandyBrown SeaGreen SeaShell Sienna SkyBlue SlateBlue SlateGray SpringGreen SteelBlue Tan Thistle Tomato Turquoise Violet Wheat WhiteSmoke YellowGreen".Split(' '); // Colors fields (the standard named colours)

    internal static readonly string[] NamedColors = CssColorSyntax.Names.ToArray();

    internal static string? FindNamedColor(string value)
        => NamedColors.FirstOrDefault(name => name.Equals(value, StringComparison.OrdinalIgnoreCase));

    internal static bool LooksLikeColor(string value)
        => CssColorSyntax.LooksLike(value);

    internal static string CompileColor(string value, bool brush)
    {
        var named = FindNamedColor(value);
        string color;
        if (named is not null && PaletteColors.Contains(named)) color = $"global::MicroSugar.Mxui.Media.Colors.{named}";
        else
        {
            var (a, r, g, b) = ParseColor(value);
            color = $"global::MicroSugar.Mxui.Media.Color.FromArgb({a}, {r}, {g}, {b})";
        }
        return brush ? $"new global::MicroSugar.Mxui.Media.SolidColorBrush({color})" : color;
    }

    internal static string CompilePaint(string value, bool brush)
        => DrawingCssPaintCompiler.IsGradient(value) || DrawingCssPaintCompiler.IsMix(value) || DrawingCssPaintCompiler.HasLayers(value)
            ? DrawingCssPaintCompiler.Compile(value, brush) : CompileColor(value, brush);

    internal static (byte A, byte R, byte G, byte B) ParseColor(string value)
    {
        try { return CssColorSyntax.Parse(value); }
        catch (CssColorException error) { throw new ValueException(error.Message, error.Offset); }
    }
    private static int ComponentOffset(int index, string[] parts)
    {
        var offset = 0;
        for (var i = 0; i < index; i++) offset += parts[i].Length + 1;
        return offset;
    }
    internal static string CompileNumber(string value)
    {
        var parser = new NumericParser(value);
        var result = parser.Parse();
        if (!double.IsFinite(result)) throw new ValueException("CSS number must be finite.", 0);
        return result.ToString("R", CultureInfo.InvariantCulture) + "d";
    }

    internal static string CompileOpacity(string value)
    {
        var percent = value.EndsWith('%');
        var token = percent ? value[..^1] : value;
        if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
            !double.IsFinite(number) || number < 0 || number > (percent ? 100 : 1))
            throw new ValueException("CSS opacity must be a number from 0 to 1 or a percentage from 0% to 100%.", 0);
        if (percent) number /= 100;
        return number.ToString("R", CultureInfo.InvariantCulture) + "d";
    }

    internal static string CompileTransform(string value)
    {
        var components = ParseTransformComponents(value);
        var trimmed = value.Trim();
        // Preserve previous single-function output contracts.
        var simple = Regex.Match(trimmed, @"^(translate|scale)\([^()]*\)$");
        if (simple.Success)
        {
            var name = simple.Groups[1].Value;
            var args = name == "translate" ? new[] { components[4], components[5] } : new[] { components[0], components[3] };
            return "global::MicroSugar.Mxui.Rendering.DrawingTransform." + (name == "translate" ? "Translation" : "Scaling") + "(" + string.Join(", ", args.Select(Literal)) + ")";
        }
        return "new global::MicroSugar.Mxui.Rendering.DrawingTransform(" + string.Join(", ", components.Select(Literal)) + ")";
    }
    private static string Literal(double value) => value.ToString("R", CultureInfo.InvariantCulture) + "d";
    internal static double[] ParseTransformComponents(string value)
    {
        try { return global::MicroSugar.Mxui.Drawing.Syntax.MotionTransformSyntax.Parse(value); }
        catch (FormatException error) { throw new ValueException(error.Message, 0); }
    }
    internal static string CompileRelativePoint(string value)
    {
        var parts = value.Trim().Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || parts[0].EndsWith('%') != parts[1].EndsWith('%')) throw new ValueException("Origin needs two pixel coordinates or two percentages.", 0);
        var relative = parts[0].EndsWith('%');
        var values = parts.Select(p => double.Parse(CompileNumber(relative ? p[..^1] : p)[..^1], CultureInfo.InvariantCulture) / (relative ? 100 : 1));
        return "new global::MicroSugar.Mxui.Rendering.RelativePoint(" + string.Join(", ", values.Select(Literal)) +
            ", global::MicroSugar.Mxui.Rendering.RelativeUnit." + (relative ? "Relative" : "Absolute") + ")";
    }
    internal static string CompileTransformSource(string value)
        => "new global::MicroSugar.Mxui.Rendering.MatrixTransform { Matrix = " + CompileTransform(value) + " }";

    internal static string CompilePointOrSize(string value, bool size)
    {
        var parts = value.Trim().Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2) throw new ValueException("Point/Size needs two numeric components.", 0);
        var numbers = parts.Select(CompileNumber).ToArray();
        if (size && numbers.Any(p => double.Parse(p[..^1], CultureInfo.InvariantCulture) < 0)) throw new ValueException("Size cannot be negative.", 0);
        return "new global::MicroSugar.Mxui." + (size ? "Size" : "Point") + "(" + string.Join(", ", numbers) + ")";
    }

    /// <summary>Compile the bounded effect-chain literal shared by CSS and XAML.</summary>
    internal static string CompileEffects(string value)
    {
        value = value.Trim();
        if (value == "none") return "global::MicroSugar.Mxui.Rendering.DrawingEffectChain.Empty";
        var effects = new System.Collections.Generic.List<string>();
        var hasCustomEffect = false;
        var offset = 0;
        while (offset < value.Length)
        {
            while (offset < value.Length && char.IsWhiteSpace(value[offset])) offset++;
            if (offset == value.Length) break;
            var start = offset;
            while (offset < value.Length && (char.IsLetterOrDigit(value[offset]) || value[offset] is '-' or '_')) offset++;
            if (start == offset || offset >= value.Length || value[offset] != '(')
                throw new ValueException("Expected a drawing effect function.", start);
            var name = value[start..offset++];
            var argumentStart = offset;
            var depth = 0;
            char quote = '\0';
            while (offset < value.Length)
            {
                if (quote != '\0')
                {
                    if (value[offset] == '\\' && offset + 1 < value.Length) { offset += 2; continue; }
                    if (value[offset] == quote) quote = '\0';
                    offset++;
                    continue;
                }
                if (value[offset] is '\'' or '"') { quote = value[offset++]; continue; }
                if (value[offset] == '(') depth++;
                else if (value[offset] == ')')
                {
                    if (depth == 0) break;
                    depth--;
                }
                offset++;
            }
            if (offset == value.Length) throw new ValueException("Unclosed drawing effect.", start);
            var argument = value[argumentStart..offset++].Trim();
            switch (name)
            {
                case "opacity":
                    try
                    {
                        effects.Add("new global::MicroSugar.Mxui.Rendering.DrawingOpacityEffect(" +
                            CompileOpacity(argument) + ")");
                    }
                    catch (ValueException error)
                    { throw new ValueException(error.Message, argumentStart + error.Offset); }
                    break;
                case "clip":
                    var parts = argument.Split(',');
                    if (parts.Length != 4)
                        throw new ValueException("clip(...) requires x, y, width, height.", argumentStart);
                    var numbers = new double[4];
                    for (var i = 0; i < 4; i++)
                        if (!double.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture,
                                out numbers[i]) || !double.IsFinite(numbers[i]))
                            throw new ValueException("clip(...) requires finite numeric coordinates.",
                                argumentStart + ComponentOffset(i, parts));
                    if (numbers[2] < 0 || numbers[3] < 0 ||
                        !double.IsFinite(numbers[0] + numbers[2]) || !double.IsFinite(numbers[1] + numbers[3]))
                        throw new ValueException("clip(...) requires nonnegative finite bounds.", argumentStart);
                    effects.Add("new global::MicroSugar.Mxui.Rendering.DrawingClipEffect(new global::MicroSugar.Mxui.Rect(" +
                        string.Join(", ", Array.ConvertAll(numbers,
                            number => number.ToString("R", CultureInfo.InvariantCulture) + "d")) + "))");
                    break;
                case "blur":
                    var sigma = EffectNumber(argument, argumentStart);
                    if (sigma < 0 || sigma > 64)
                        throw new ValueException("blur sigma must be between 0 and 64 logical pixels.", argumentStart);
                    effects.Add("new global::MicroSugar.Mxui.Rendering.DrawingBlurEffect(" +
                        sigma.ToString("R", CultureInfo.InvariantCulture) + "d)");
                    break;
                case "drop-shadow":
                    var shadowParts = argument.Split(new[] { ',' }, 4);
                    if (shadowParts.Length != 4)
                        throw new ValueException("drop-shadow(...) requires sigma, x, y, color.", argumentStart);
                    var shadowSigma = EffectNumber(shadowParts[0], argumentStart);
                    if (shadowSigma < 0 || shadowSigma > 64)
                        throw new ValueException("drop-shadow sigma must be between 0 and 64 logical pixels.", argumentStart);
                    var dx = EffectNumber(shadowParts[1], argumentStart + ComponentOffset(1, shadowParts));
                    var dy = EffectNumber(shadowParts[2], argumentStart + ComponentOffset(2, shadowParts));
                    string shadowColor;
                    try { shadowColor = CompileColor(shadowParts[3].Trim(), brush: false); }
                    catch (ValueException error)
                    { throw new ValueException(error.Message,
                        argumentStart + ComponentOffset(3, shadowParts) + error.Offset); }
                    effects.Add("new global::MicroSugar.Mxui.Rendering.DrawingDropShadowEffect(" +
                        string.Join(", ", new[] { shadowSigma, dx, dy }.Select(n =>
                            n.ToString("R", CultureInfo.InvariantCulture) + "d")) + ", " + shadowColor + ")");
                    break;
                default:
                    var registeredEffects = DrawingEffectSymbolScope.Current;
                    if (registeredEffects is null || !registeredEffects.TryGetValue(name, out var symbol))
                        throw new ValueException($"Unsupported drawing effect '{name}'.", start);
                    effects.Add(CompileCustomEffect(argument, argumentStart, symbol));
                    hasCustomEffect = true;
                    break;
            }
            if (offset < value.Length && !char.IsWhiteSpace(value[offset]))
                throw new ValueException("Separate drawing effects with whitespace.", offset);
        }
        if (effects.Count == 0) throw new ValueException("Drawing effects cannot be empty; use none.", 0);
        return hasCustomEffect
            ? "global::MicroSugar.Mxui.Rendering.DrawingEffectChain.From(new global::MicroSugar.Mxui.Rendering.IDrawingEffect[] { " +
                string.Join(", ", effects) + " })"
            : "new global::MicroSugar.Mxui.Rendering.DrawingEffectChain(" + string.Join(", ", effects) + ")";
    }

    private static string CompileCustomEffect(string argument, int argumentStart, DrawingEffectSymbol symbol)
    {
        var parts = new System.Collections.Generic.List<(string Value, int Offset)>();
        if (argument.Length > 0)
        {
            var start = 0;
            var depth = 0;
            char quote = '\0';
            for (var i = 0; i < argument.Length; i++)
            {
                var c = argument[i];
                if (quote != '\0')
                {
                    if (c == '\\' && i + 1 < argument.Length) { i++; continue; }
                    if (c == quote) quote = '\0';
                    continue;
                }
                if (c is '\'' or '"') { quote = c; continue; }
                if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (c == ',' && depth == 0)
                {
                    parts.Add((argument[start..i].Trim(), start));
                    start = i + 1;
                }
                if (depth < 0) throw new ValueException("Unbalanced custom effect argument.", argumentStart + i);
            }
            if (depth != 0 || quote != '\0')
                throw new ValueException("Unclosed custom effect argument.", argumentStart);
            parts.Add((argument[start..].Trim(), start));
        }
        if (parts.Count != symbol.Arguments.Count)
            throw new ValueException($"Custom drawing effect expects {symbol.Arguments.Count} arguments.", argumentStart);
        var compiled = new string[parts.Count];
        for (var i = 0; i < parts.Count; i++)
        {
            var (token, tokenOffset) = parts[i];
            try
            {
                compiled[i] = symbol.Arguments[i] switch
                {
                    DrawingCssValueKind.Double => CompileNumber(token),
                    DrawingCssValueKind.Opacity => CompileOpacity(token),
                    DrawingCssValueKind.Color => CompileColor(token, brush: false),
                    DrawingCssValueKind.Boolean when token is "true" or "false" => token,
                    DrawingCssValueKind.String when token.Length >= 2 && token[0] == '"' && token[^1] == '"' =>
                        DrawingCssCompiler.CompileLiteral(token, DrawingCssValueKind.String, stringAttribute: false),
                    _ => throw new ValueException($"Invalid {symbol.Arguments[i]} custom effect argument.", 0)
                };
            }
            catch (ValueException error)
            { throw new ValueException(error.Message, argumentStart + tokenOffset + error.Offset); }
            catch (FormatException error)
            { throw new ValueException(error.Message, argumentStart + tokenOffset); }
        }
        var arguments = string.Join(", ", compiled);
        return symbol.FactoryMethod is null
            ? $"new {symbol.TypeName}({arguments})"
            : $"{symbol.FactoryMethod}({arguments})";
    }

    private static double EffectNumber(string token, int offset)
    {
        try
        {
            var compiled = CompileNumber(token.Trim());
            return double.Parse(compiled[..^1], CultureInfo.InvariantCulture);
        }
        catch (ValueException error) { throw new ValueException(error.Message, offset + error.Offset); }
    }

    private sealed class NumericParser(string source)
    {
        private int _position;

        internal double Parse()
        {
            var calc = source.StartsWith("calc(", StringComparison.Ordinal);
            if (calc) _position = "calc(".Length;
            var result = calc ? Expression() : Factor();
            SkipSpace();
            if (calc)
            {
                if (_position >= source.Length || source[_position] != ')')
                    throw Error("Unclosed CSS calc expression.");
                _position++;
            }
            if (_position != source.Length) throw Error("Unsupported CSS number or unit.");
            return result.Value;
        }

        private (double Value, bool Length) Expression()
        {
            var left = Term();
            while (true)
            {
                SkipSpace();
                if (_position >= source.Length || source[_position] is not ('+' or '-')) return left;
                var operation = source[_position++];
                var right = Term();
                if (left.Length != right.Length)
                    throw Error("CSS calc cannot add a number to a length.");
                left = (operation == '+' ? left.Value + right.Value : left.Value - right.Value, left.Length);
                if (!double.IsFinite(left.Value)) throw Error("CSS calc result must be finite.");
            }
        }

        private (double Value, bool Length) Term()
        {
            var left = Factor();
            while (true)
            {
                SkipSpace();
                if (_position >= source.Length || source[_position] is not ('*' or '/')) return left;
                var operation = source[_position++];
                var right = Factor();
                if (operation == '*' && left.Length && right.Length)
                    throw Error("CSS calc cannot multiply two lengths.");
                if (operation == '/' && right.Length)
                    throw Error("CSS calc cannot divide by a length.");
                if (operation == '/' && right.Value == 0) throw Error("CSS calc cannot divide by zero.");
                left = (operation == '*' ? left.Value * right.Value : left.Value / right.Value,
                    left.Length || operation == '*' && right.Length);
                if (!double.IsFinite(left.Value)) throw Error("CSS calc result must be finite.");
            }
        }

        private (double Value, bool Length) Factor()
        {
            SkipSpace();
            if (_position < source.Length && source[_position] is '+' or '-')
            {
                var negative = source[_position++] == '-';
                var factor = Factor();
                return (negative ? -factor.Value : factor.Value, factor.Length);
            }
            if (_position < source.Length && source[_position] == '(')
            {
                _position++;
                var nested = Expression();
                SkipSpace();
                if (_position >= source.Length || source[_position] != ')')
                    throw Error("Unclosed CSS calc group.");
                _position++;
                return nested;
            }
            var start = _position;
            var match = Number.Match(source, _position);
            if (!match.Success || match.Index != _position) throw Error("Expected a CSS number.");
            _position += match.Length;
            if (!double.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                !double.IsFinite(value)) throw new ValueException("CSS number must be finite.", start);
            var unitStart = _position;
            while (_position < source.Length && (char.IsLetter(source[_position]) || source[_position] == '%'))
                _position++;
            var unit = source[unitStart.._position];
            var scale = unit switch
            {
                "" => 1d, "px" or "dp" => 1d, "pt" => 96d / 72d,
                "in" => 96d, "cm" => 96d / 2.54d, "mm" => 96d / 25.4d,
                _ => throw new ValueException($"Unsupported CSS unit '{unit}'.", unitStart)
            };
            return (value * scale, unit.Length > 0);
        }

        private void SkipSpace()
        {
            while (_position < source.Length && char.IsWhiteSpace(source[_position])) _position++;
        }

        private ValueException Error(string message) => new(message, _position);
    }
}
