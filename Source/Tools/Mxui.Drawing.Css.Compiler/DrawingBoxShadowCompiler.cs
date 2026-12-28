using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

internal static class DrawingBoxShadowCompiler
{
    internal static string Compile(string value, bool contextual = false)
    {
        if (value.Trim().Equals("none", StringComparison.OrdinalIgnoreCase)) return "global::MicroSugar.Mxui.Rendering.DrawingBoxShadowCollection.Empty";
        var shadows = new List<(DrawingCssLengthCompiler.Coefficients[] Lengths, string Color, bool Inset)>();
        foreach (var (part, start) in Split(value, comma: true))
        {
            var lengths = new List<DrawingCssLengthCompiler.Coefficients>(); string? color = null; bool inset = false, calculatedBlur = false;
            foreach (var (token, offset) in Split(part, comma: false))
            {
                if (token.Equals("inset", StringComparison.OrdinalIgnoreCase))
                {
                    if (inset) throw Error("Duplicate inset keyword.", start + offset);
                    inset = true; continue;
                }
                if (token.Equals("currentColor", StringComparison.OrdinalIgnoreCase) || DrawingCssValueCompiler.LooksLikeColor(token.ToLowerInvariant()))
                {
                    if (color is not null) throw Error("A box shadow has one color.", start + offset);
                    color = token.Equals("currentColor", StringComparison.OrdinalIgnoreCase) ? "null" : DrawingCssValueCompiler.CompileColor(token, false);
                    continue;
                }
                if (token.Contains('%')) throw Error("CSS box-shadow does not accept percentages.", start + offset);
                if (lengths.Count == 2) calculatedBlur = token.StartsWith("calc(", StringComparison.OrdinalIgnoreCase);
                try { lengths.Add(DrawingCssLengthCompiler.ParseCompatible(token)); }
                catch (FormatException error) { throw Error(error.Message, start + offset); }
            }
            if (lengths.Count is < 2 or > 4) throw Error("A box shadow requires x, y and optional blur and spread lengths.", start);
            if (lengths.Count >= 3)
            {
                var blur = lengths[2];
                if (!calculatedBlur && (blur.Pixels < 0 || blur.Em < 0 || blur.Rem < 0)) throw Error("Box shadow blur cannot be negative.", start);
                // CSS math is range-checked at computed-value time; constant expressions can be folded now.
                if (calculatedBlur && blur.Em == 0 && blur.Rem == 0) lengths[2] = blur with { Pixels = Math.Max(0, blur.Pixels) };
            }
            while (lengths.Count < 4) lengths.Add(default);
            shadows.Add((lengths.ToArray(), color ?? "null", inset));
        }
        if (shadows.Count == 0) throw Error("Box shadow cannot be empty; use none.", 0);
        var dynamic = shadows.Any(shadow => shadow.Lengths.Any(length => length.Em != 0 || length.Rem != 0));
        if (dynamic && !contextual) throw Error("Relative shadows require a CSS consumer context.", 0);
        var prefix = dynamic ? "global::MicroSugar.Mxui.DrawControls." : "global::MicroSugar.Mxui.Rendering.";
        return "new " + prefix + (dynamic ? "DrawingCssShadowValue(" : "DrawingBoxShadowCollection(") + string.Join(", ", shadows.Select(shadow =>
            "new " + prefix + (dynamic ? "DrawingCssShadow(" : "DrawingBoxShadow(") + string.Join(", ", shadow.Lengths.Select(length => dynamic ? length.Code : length.Pixels.ToString("R", CultureInfo.InvariantCulture) + "d")) +
            ", " + shadow.Color + ", " + (shadow.Inset ? "true" : "false") + ")")) + ")";
    }
    private static DrawingCssValueCompiler.ValueException Error(string message, int offset) => new(message, offset);
    internal static IEnumerable<(string Text, int Offset)> Split(string text, bool comma)
    {
        var depth = 0; var start = 0;
        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length)
            {
                if (text[i] == '(') depth++;
                if (text[i] == ')' && --depth < 0) throw Error("Unbalanced box shadow color function.", i);
                if (depth != 0 || (comma ? text[i] is not (',' or '|') : !char.IsWhiteSpace(text[i]))) continue;
            }
            if (depth != 0) throw Error("Unclosed box shadow color function.", start);
            var part = text[start..i]; var token = part.Trim();
            if (token.Length > 0) yield return (token, start + part.Length - part.TrimStart().Length);
            else if (comma) throw Error("Missing box shadow between commas.", i);
            start = i + 1;
        }
    }
}
