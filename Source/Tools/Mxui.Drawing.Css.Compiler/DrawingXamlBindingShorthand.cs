using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time sugar lowered to the existing static source-binding contract.</summary>
internal static class DrawingXamlBindingShorthand
{
    internal static string Normalize(string value)
    {
        if (Regex.IsMatch(value, @"^\{Binding\s*\}$")) value = "{Binding .}";
        if (value.StartsWith("{Binding,", StringComparison.Ordinal)) value = "{Binding ., " + value[9..];
        if (!value.StartsWith("{Binding ", StringComparison.Ordinal) || !value.EndsWith('}')) return value;
        var clauses = DrawingXamlObjectCompiler.SplitBindingClauses(value[9..^1]);
        var paths = clauses.Select((clause, index) => (Clause: clause.Trim(), Index: index))
            .Where(item => Regex.IsMatch(item.Clause, @"^Path\s*=") || item.Index == 0 && !Regex.IsMatch(item.Clause, @"^[A-Za-z_][A-Za-z0-9_]*\s*="))
            .ToArray();
        if (paths.Length == 0) return Normalize("{Binding Path=., " + string.Join(", ", clauses) + "}");
        if (paths.Length != 1) return value; // The normal parser diagnoses duplicate paths.
        var pathClause = paths[0]; var equals = pathClause.Clause.IndexOf('=');
        var path = equals < 0 ? pathClause.Clause : pathClause.Clause[(equals + 1)..].Trim();
        var negations = 0;
        while (path.StartsWith('!')) { negations++; path = path[1..]; }
        if (negations > 0)
        {
            if (path.Length == 0 || clauses.Any(clause => Regex.IsMatch(clause, @"^\s*Negate\s*=")))
                throw new FormatException("Boolean negation requires a path and cannot combine with Negate=.");
            clauses[pathClause.Index] = "Path=" + path;
            if (negations % 2 != 0) clauses.Add("Negate=True");
            return Normalize("{Binding " + string.Join(", ", clauses) + "}");
        }
        if (clauses.Count(clause => Regex.IsMatch(clause, @"^\s*Mode\s*=")) > 1)
            throw new FormatException("Duplicate Binding Mode option.");
        var options = clauses.Where((clause, index) => index != pathClause.Index && !Regex.IsMatch(clause, @"^\s*Mode\s*=\s*Default\s*$")).ToList();
        if (!(path.StartsWith('$') || path.StartsWith('#')))
            return "{Binding " + pathClause.Clause + (options.Count > 0 ? ", " + string.Join(", ", options) : "") + "}";
        if (options.Any(clause => Regex.IsMatch(clause, @"^\s*(Source|ElementName|RelativeSource|AncestorType|AncestorLevel|Tree)\s*=")))
            throw new FormatException("Binding source shorthand cannot be combined with explicit source or ancestor options.");
        var match = Regex.Match(path, @"^(?<root>\$self|#[A-Za-z_][A-Za-z0-9_]*|\$parent(?:\[(?<ancestor>[^\[\]]*)\])?)(?:\.(?<path>.+))?$");
        if (!match.Success) throw new FormatException($"Invalid Binding source shorthand: '{path}'.");
        var root = match.Groups["root"].Value;
        var source = new List<string>();
        if (root == "$self") source.Add("RelativeSource=Self");
        else if (root[0] == '#') source.Add("ElementName=" + root[1..]);
        else
        {
            var type = "DrawingElement"; var index = 0;
            if (match.Groups["ancestor"].Success)
            {
                var parts = match.Groups["ancestor"].Value.Split(';').Select(part => part.Trim()).ToArray();
                if (parts.Length == 1 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var number)) index = number;
                else
                {
                    if (parts.Length is < 1 or > 2 || !Regex.IsMatch(parts[0], @"^(?:[A-Za-z_][A-Za-z0-9_]*:)?[A-Za-z_][A-Za-z0-9_]*$"))
                        throw new FormatException($"Invalid $parent ancestor: '{path}'.");
                    type = parts[0];
                    if (parts.Length == 2 && !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out index))
                        throw new FormatException($"Invalid $parent ancestor index: '{path}'.");
                }
            }
            if (index < 0 || index == int.MaxValue) throw new FormatException("$parent indices must be nonnegative and representable.");
            source.AddRange(new[] { "RelativeSource=Ancestor", "AncestorType=" + type,
                "AncestorLevel=" + (index + 1).ToString(CultureInfo.InvariantCulture), "Tree=Logical" });
        }
        var member = match.Groups["path"].Success ? match.Groups["path"].Value : ".";
        return "{Binding Path=" + member + ", " + string.Join(", ", source.Concat(options)) + "}";
    }
}
