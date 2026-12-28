using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MicroSugar.Mxui.Drawing.Syntax;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

internal static class DrawingCssTransformCompiler
{
    private const string Prefix = "global::MicroSugar.Mxui.DrawControls.";
    internal static string Compile(string value)
    {
        value = value.Trim();
        if (value.Equals("none", StringComparison.OrdinalIgnoreCase)) return "new " + Prefix + "DrawingCssTransformValue()";
        var functions = new List<string>(); var validation = new List<string>(); var at = 0;
        while (at < value.Length)
        {
            while (at < value.Length && char.IsWhiteSpace(value[at])) at++;
            if (at == value.Length) break;
            var start = at;
            while (at < value.Length && (char.IsLetter(value[at]) || value[at] == '-')) at++;
            var name = value[start..at].ToLowerInvariant();
            while (at < value.Length && char.IsWhiteSpace(value[at])) at++;
            if (name.Length == 0 || at == value.Length || value[at++] != '(' || functions.Count == 256)
                throw new FormatException("Invalid transform function list.");
            var content = at; var depth = 1; var quote = '\0';
            for (; at < value.Length; at++)
            {
                var c = value[at];
                if (quote != '\0') { if (c == quote && (at == 0 || value[at - 1] != '\\')) quote = '\0'; continue; }
                if (c is '\'' or '"') { quote = c; continue; }
                if (c == '(' && ++depth > 64) throw new FormatException("Excessive transform nesting.");
                if (c == ')' && --depth == 0) break;
            }
            if (at == value.Length) throw new FormatException("Unclosed transform function.");
            var args = value[content..at++]; var call = name + "(" + args + ")";
            if (name is "translate" or "translatex" or "translatey")
            {
                var tokens = Arguments(args);
                if (tokens.Length < 1 || tokens.Length > (name == "translate" ? 2 : 1)) throw new FormatException("Invalid translation arity.");
                var x = DrawingCssLengthCompiler.ParseCompatible(tokens[0]);
                var y = tokens.Length == 2 ? DrawingCssLengthCompiler.ParseCompatible(tokens[1]) : default;
                if (name == "translatey") { y = x; x = default; }
                functions.Add(x.Percent == 0 && x.Em == 0 && x.Rem == 0 && y.Percent == 0 && y.Em == 0 && y.Rem == 0
                    ? Function("Translate", new[] { x.Pixels, y.Pixels })
                    : Prefix + "DrawingCssTransformFunction.Translate(" + x.Code + ", " + y.Code + ")");
                validation.Add("translate(0,0)");
                continue;
            }
            var matrix = MotionTransformSyntax.Parse(name == "motion-path" ? call : call.ToLowerInvariant());
            validation.Add(name == "motion-path" ? call : call.ToLowerInvariant());
            if (name is "matrix" or "motion-path")
            { functions.Add(Function("Matrix", matrix)); continue; }
            var words = Arguments(args);
            double Number(string text) => double.Parse(text.EndsWith("px", StringComparison.OrdinalIgnoreCase) ? text[..^2] : text, CultureInfo.InvariantCulture);
            double Angle(string text)
            {
                text = text.ToLowerInvariant();
                return text.EndsWith("deg", StringComparison.Ordinal) ? Number(text[..^3]) * Math.PI / 180 :
                    text.EndsWith("turn", StringComparison.Ordinal) ? Number(text[..^4]) * 2 * Math.PI :
                    text.EndsWith("rad", StringComparison.Ordinal) ? Number(text[..^3]) : Number(text);
            }
            var kind = name.StartsWith("scale", StringComparison.Ordinal) ? "Scale" : name == "rotate" ? "Rotate" : "Skew";
            var numbers = words.Select(word => kind is "Rotate" or "Skew" ? Angle(word) : Number(word)).ToArray();
            if (kind is "Scale" or "Skew")
            {
                var identity = kind == "Scale" ? 1d : 0;
                numbers = name.EndsWith("y", StringComparison.Ordinal) ? new[] { identity, numbers[0] } :
                    name.EndsWith("x", StringComparison.Ordinal) ? new[] { numbers[0], identity } :
                    new[] { numbers[0], numbers.Length == 2 ? numbers[1] : kind == "Scale" ? numbers[0] : 0 };
            }
            functions.Add(Function(kind, numbers));
        }
        if (functions.Count == 0) throw new FormatException("Empty transform.");
        MotionTransformSyntax.Parse(string.Join(" ", validation));
        return "new " + Prefix + "DrawingCssTransformValue(" + string.Join(", ", functions) + ")";
    }
    private static string Function(string kind, double[] values) => "new " + Prefix + "DrawingCssTransformFunction(" + Prefix +
        "DrawingCssTransformKind." + kind + ", " + string.Join(", ", values.Select(value => value.ToString("R", CultureInfo.InvariantCulture) + "d")) + ")";
    private static string[] Arguments(string text)
    {
        var depth = 0; var comma = false;
        foreach (var c in text) { if (c == '(') depth++; else if (c == ')') depth--; else if (c == ',' && depth == 0) comma = true; }
        return comma ? DrawingBoxShadowCompiler.Split(text, true).Select(part => part.Text).ToArray() : DrawingCssLengthCompiler.Words(text);
    }
}
