using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

internal sealed record CustomTransitionPropertySpec(string Kind, string? EnumType, IReadOnlySet<string>? EnumMembers);

internal sealed record CustomTransitionSpec(
    string TypeName,
    DrawingCssValueKind ValueKind,
    IReadOnlyDictionary<string, CustomTransitionPropertySpec> Properties);

/// <summary>Build-time constructor and property contracts for public, parameterless <c>TransitionBase</c> subclasses.</summary>
internal static class DrawingXamlTransitionScope
{
    private static readonly AsyncLocal<JsonObject?> Types = new();

    internal static IDisposable Enter(JsonObject? types)
    {
        var previous = Types.Value;
        Types.Value = types;
        return new Lease(() => Types.Value = previous);
    }

    internal static bool TryGet(XName name, out CustomTransitionSpec spec)
    {
        spec = null!;
        if (Types.Value?[name.ToString()] is not JsonObject entry) return false;
        var typeName = entry["type"]?.GetValue<string>();
        var kindText = entry["valueKind"]?.GetValue<string>();
        if (string.IsNullOrEmpty(typeName) || !DrawingCssCompiler.IsValidQualifiedType(typeName) ||
            string.IsNullOrEmpty(kindText) || !Enum.TryParse<DrawingCssValueKind>(kindText, out var valueKind))
            return false;

        var props = new Dictionary<string, CustomTransitionPropertySpec>(StringComparer.Ordinal);
        if (entry["properties"] is JsonObject propObj)
        {
            foreach (var (propName, node) in propObj)
            {
                if (node is not JsonObject p) continue;
                var pk = p["kind"]?.GetValue<string>();
                if (string.IsNullOrEmpty(pk)) continue;
                var enumType = p["enumType"]?.GetValue<string>();
                HashSet<string>? members = null;
                if (p["members"] is JsonArray arr)
                    members = new HashSet<string>(arr.Select(m => m!.GetValue<string>()), StringComparer.Ordinal);
                props[propName] = new CustomTransitionPropertySpec(pk, enumType, members);
            }
        }

        spec = new CustomTransitionSpec(typeName, valueKind, props);
        return true;
    }

    internal static string CompilePropertyValue(string propName, CustomTransitionPropertySpec spec, string raw)
    {
        var trimmed = raw.Trim();
        switch (spec.Kind)
        {
            case "Double":
                if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || !double.IsFinite(d))
                    throw new FormatException($"Invalid double value '{raw}' for transition property '{propName}'.");
                return d.ToString("R", CultureInfo.InvariantCulture) + "d";
            case "Int32":
                if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i))
                    throw new FormatException($"Invalid integer value '{raw}' for transition property '{propName}'.");
                return i.ToString(CultureInfo.InvariantCulture);
            case "Boolean":
                if (!bool.TryParse(trimmed, out var b))
                    throw new FormatException($"Invalid boolean value '{raw}' for transition property '{propName}'.");
                return b ? "true" : "false";
            case "String":
                return DrawingCssCompiler.Quote(raw);
            case "TimeSpan":
                if (!TimeSpan.TryParse(trimmed, CultureInfo.InvariantCulture, out var ts) || ts < TimeSpan.Zero)
                    throw new FormatException($"Invalid TimeSpan value '{raw}' for transition property '{propName}'.");
                return "global::System.TimeSpan.FromTicks(" + ts.Ticks.ToString(CultureInfo.InvariantCulture) + "L)";
            case "Enum":
                if (string.IsNullOrEmpty(spec.EnumType) || !DrawingCssCompiler.IsValidQualifiedType(spec.EnumType) ||
                    spec.EnumMembers is null || !spec.EnumMembers.Contains(trimmed))
                    throw new FormatException($"Invalid enum value '{raw}' for transition property '{propName}'.");
                return $"{Qualify(spec.EnumType)}.{trimmed}";
            default:
                throw new FormatException($"Unsupported custom transition property kind '{spec.Kind}' on '{propName}'.");
        }
    }

    internal static string Qualify(string typeName) =>
        typeName.StartsWith("global::", StringComparison.Ordinal) ? typeName : "global::" + typeName;

    private sealed class Lease(Action restore) : IDisposable { public void Dispose() => restore(); }
}
