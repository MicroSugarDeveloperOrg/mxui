using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Standard container queries in Mxui CSS: <c>@container [name] (max-width: 400px) [and (...)] { rules }</c> blocks
/// become their rules with a <c>:container(...)</c> condition, compiled to DrawingStyleSelector.ContainerQuery.</summary>
internal static class DrawingCssContainerCompiler
{
    private const string Selector = "global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector";
    private const string Operator = "global::MicroSugar.Mxui.DrawControls.StyleQueryComparisonOperator";

    /// <summary>One condition, <c>[name,] feature: value</c>, as a selector expression.</summary>
    internal static string Query(string argument)
    {
        var parts = argument.Split(',');
        if (parts.Length > 2) throw new FormatException(":container takes an optional container name and one size condition.");
        var name = parts.Length == 2 ? parts[0].Trim() : null;
        if (name is { Length: 0 } || name is not null && !IsName(name)) throw new FormatException("A container name is an identifier.");
        var condition = parts[^1].Trim().TrimStart('(').TrimEnd(')');
        var colon = condition.IndexOf(':');
        if (colon < 0) throw new FormatException("A container condition is feature: value.");
        var feature = condition[..colon].Trim();
        var text = condition[(colon + 1)..].Trim();
        if (text.EndsWith("px", StringComparison.Ordinal)) text = text[..^2].Trim();
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || double.IsNaN(value) || double.IsInfinity(value))
            throw new FormatException("A container condition needs a finite number of pixels.");
        var (height, comparison) = feature switch
        {
            "width" => (false, "Equals"), "min-width" => (false, "GreaterThanOrEquals"), "max-width" => (false, "LessThanOrEquals"),
            "height" => (true, "Equals"), "min-height" => (true, "GreaterThanOrEquals"), "max-height" => (true, "LessThanOrEquals"),
            _ => throw new FormatException("Container features are width, height and their min-/max- forms.")
        };
        var quotedName = name is null ? "null" : "\"" + name + "\"";
        return $"{Selector}.ContainerQuery({quotedName}, {(height ? "true" : "false")}, {Operator}.{comparison}, {value.ToString("R", CultureInfo.InvariantCulture)})";
    }

    /// <summary>Flattens @container blocks into plain rules carrying :container conditions.</summary>
    internal static void Expand(ref string source)
    {
        var at = source.IndexOf("@container", StringComparison.Ordinal);
        if (at < 0) return;
        var result = new StringBuilder(source.Length);
        var position = 0;
        while (at >= 0)
        {
            result.Append(source, position, at - position);
            var open = source.IndexOf('{', at);
            if (open < 0) throw new FormatException("An @container block needs a body.");
            var prelude = source[(at + "@container".Length)..open].Trim();
            var conditions = new List<string>();
            var name = "";
            var firstParen = prelude.IndexOf('(');
            if (firstParen < 0) throw new FormatException("@container needs at least one (feature: value) condition.");
            name = prelude[..firstParen].Trim();
            if (name.Length > 0 && !IsName(name)) throw new FormatException("A container name is an identifier.");
            foreach (var piece in prelude[firstParen..].Split(new[] { " and " }, StringSplitOptions.None))
            {
                var condition = piece.Trim();
                if (!condition.StartsWith("(", StringComparison.Ordinal) || !condition.EndsWith(")", StringComparison.Ordinal))
                    throw new FormatException("@container conditions are (feature: value) joined by 'and'.");
                conditions.Add(":container(" + (name.Length > 0 ? name + ", " : "") + condition[1..^1].Trim() + ")");
            }
            var suffix = string.Concat(conditions);
            // The body holds ordinary rules: append the conditions to every selector of every rule.
            var depth = 1; var cursor = open + 1; var ruleStart = cursor;
            while (cursor < source.Length && depth > 0)
            {
                var ch = source[cursor];
                if (ch == '{')
                {
                    if (depth == 1)
                    {
                        var selectors = source[ruleStart..cursor];
                        result.Append(string.Join(",", SplitTop(selectors).ConvertAll(s => s.TrimEnd() + suffix + " ")));
                        result.Append('{');
                    }
                    else result.Append(ch);
                    depth++;
                }
                else if (ch == '}')
                {
                    depth--;
                    if (depth == 0) break;
                    result.Append('}');
                    if (depth == 1) ruleStart = cursor + 1;
                }
                else if (depth > 1) result.Append(ch);
                cursor++;
            }
            if (depth != 0) throw new FormatException("Unterminated @container block.");
            position = cursor + 1;
            at = source.IndexOf("@container", position, StringComparison.Ordinal);
        }
        result.Append(source, position, source.Length - position);
        source = result.ToString();
    }

    private static List<string> SplitTop(string selectors)
    {
        var parts = new List<string>(); var depth = 0; var start = 0;
        for (var i = 0; i < selectors.Length; i++)
        {
            if (selectors[i] == '(') depth++;
            else if (selectors[i] == ')') depth--;
            else if (selectors[i] == ',' && depth == 0) { parts.Add(selectors[start..i]); start = i + 1; }
        }
        parts.Add(selectors[start..]);
        return parts;
    }

    private static bool IsName(string value)
    {
        if (value.Length == 0 || !(char.IsLetter(value[0]) || value[0] == '_')) return false;
        foreach (var ch in value) if (!(char.IsLetterOrDigit(ch) || ch is '_' or '-')) return false;
        return true;
    }
}
