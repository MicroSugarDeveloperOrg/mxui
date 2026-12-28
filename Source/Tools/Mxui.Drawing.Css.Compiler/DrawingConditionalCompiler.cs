using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Typed, build-only conditional values. Branch expressions remain lazy at runtime.</summary>
internal static class DrawingConditionalCompiler
{
    internal static bool IsBuiltIn(string name) => name is "OnPlatform" or "OnIdiom" or "OnFormFactor" or "OnInteraction" or "OnWidth";

    internal static bool TryFactory(string value, DrawingCssValueKind kind, bool nullable, out string expression,
        string? root = null)
    {
        expression = "";
        var raw = value.Trim();
        if (!raw.StartsWith('{')) return false;
        var header = raw[1..].TrimStart();
        var end = 0;
        while (end < header.Length && !char.IsWhiteSpace(header[end]) && header[end] is not (',' or '}')) end++;
        if (!IsBuiltIn(header[..end])) return false;
        var node = DrawingMarkupCompiler.Parse(raw);
        if (node.Arguments.Any(argument => argument.Name is null))
            throw new FormatException(node.Name + " requires named arguments and an explicit Default.");
        var arguments = node.Arguments.ToDictionary(argument => argument.Name!, argument => argument.Value, StringComparer.Ordinal);
        if (!arguments.TryGetValue("Default", out var fallback))
            throw new FormatException(node.Name + " requires an explicit Default value.");
        var type = DrawingCssCompiler.ScalarType(kind, nullable, referenceAnnotations: true);
        var cases = new List<string>();
        double breakpoint = 0;
        if (node.Name == "OnWidth")
        {
            if (!arguments.TryGetValue("Breakpoint", out var threshold) ||
                !double.TryParse(Unquote(threshold), NumberStyles.Float, CultureInfo.InvariantCulture, out breakpoint) ||
                !double.IsFinite(breakpoint) || breakpoint <= 0)
                throw new FormatException("OnWidth requires a finite positive Breakpoint in logical pixels.");
        }
        foreach (var argument in node.Arguments)
        {
            var name = argument.Name!;
            if (name == "Default" || node.Name == "OnWidth" && name == "Breakpoint") continue;
            // Standard XAML OnFormFactor (Desktop / Mobile / TV) is the idiom axis: Mobile covers phones and tablets.
            if (node.Name == "OnFormFactor")
            {
                var idioms = name switch { "Desktop" => new[] { "Desktop" }, "Mobile" => new[] { "Phone", "Tablet" }, "TV" => new[] { "TV" },
                    _ => throw new FormatException("OnFormFactor has an unknown branch '" + name + "'. Expected Desktop, Mobile, TV or Default.") };
                foreach (var idiom in idioms)
                    cases.Add("new global::MicroSugar.Mxui.AdaptiveCase<" + type + ">(" + Condition("OnIdiom", idiom, 0) + ", " + Branch(argument.Value, kind, nullable, root) + ")");
                continue;
            }
            var condition = Condition(node.Name, name, breakpoint);
            cases.Add("new global::MicroSugar.Mxui.AdaptiveCase<" + type + ">(" + condition + ", " +
                Branch(argument.Value, kind, nullable, root) + ")");
        }
        expression = "new global::MicroSugar.Mxui.AdaptiveValue<" + type + ">(" +
            Branch(fallback, kind, nullable, root) + (cases.Count == 0 ? "" : ", " + string.Join(", ", cases)) + ")";
        return true;
    }

    private static string Condition(string extension, string key, double breakpoint)
    {
        string axis;
        string[] allowed;
        switch (extension)
        {
            case "OnPlatform":
                axis = "Platform"; allowed = ["Windows", "Linux", "MacOS", "Android", "IOS", "Browser"]; break;
            case "OnIdiom":
                axis = "Idiom"; allowed = ["Phone", "Tablet", "Desktop", "TV"]; break;
            case "OnInteraction":
                axis = "Interaction"; allowed = ["Pointer", "Touch"]; break;
            default:
                if (key is not ("Below" or "AtOrAbove"))
                    throw new FormatException("OnWidth supports Default, Breakpoint, Below and AtOrAbove only.");
                return "new global::MicroSugar.Mxui.AdaptiveCondition(" +
                    (key == "Below" ? "maxWidth: " : "minWidth: ") + breakpoint.ToString("R", CultureInfo.InvariantCulture) + ")";
        }
        if (!allowed.Contains(key, StringComparer.Ordinal))
            throw new FormatException(extension + " has an unknown branch '" + key + "'. Expected " + string.Join(", ", allowed) + " or Default.");
        return "new global::MicroSugar.Mxui.AdaptiveCondition(" + char.ToLowerInvariant(axis[0]) + axis[1..] +
            ": global::MicroSugar.Mxui.Adaptive" + axis + "." + key + ")";
    }

    private static string Branch(string raw, DrawingCssValueKind kind, bool nullable, string? root)
    {
        if ((raw.StartsWith("{StaticResource ", StringComparison.Ordinal) || raw.StartsWith("{DynamicResource ", StringComparison.Ordinal)) && raw.EndsWith('}'))
        {
            var key = DrawingXamlResourceKeys.Reference(raw).Expression;
            if (root is null)
                return "global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory." +
                    (raw.StartsWith("{DynamicResource ", StringComparison.Ordinal) ? "DynamicResource(" : "StaticResource(") + key + ")";
            var factory = "new global::MicroSugar.Mxui.Markups.MarkupValueFactory(services => new global::MicroSugar.Mxui.Markups.ResourceExtension { ResourceKey = " + key +
                (raw.StartsWith("{DynamicResource ", StringComparison.Ordinal) ? ", IsDynamic = true" : "") + " })";
            return factory + ".WithRoot(" + root + ")";
        }
        if (DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(raw, kind, out var literal, nullable))
            return "() => " + literal;
        if (raw.StartsWith('{'))
            throw new FormatException("Conditional branches support typed literals, x:Null, x:Static and scoped resources; nested conditions or Binding expressions are not supported.");
        return "() => " + DrawingXamlValueCompiler.CompileLiteral(Unquote(raw), kind, stringAttribute: true);
    }

    private static string Unquote(string value)
    {
        if (value.Length < 2 || !(value[0] == '\'' && value[^1] == '\'' || value[0] == '"' && value[^1] == '"')) return value;
        var quote = value[0];
        return value[1..^1].Replace("\\" + quote, quote.ToString(), StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal);
    }
}
