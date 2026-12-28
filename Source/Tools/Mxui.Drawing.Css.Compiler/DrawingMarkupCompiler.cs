using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using Microsoft.CodeAnalysis.CSharp;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-only extension syntax and direct construction. Runtime code never parses markup.</summary>
internal static class DrawingMarkupCompiler
{
    internal sealed record Argument(string? Name, string Value);
    internal sealed record Node(string Name, IReadOnlyList<Argument> Arguments);
    private static readonly AsyncLocal<JsonObject?> current = new();
    internal static IDisposable Enter(JsonObject? extensions)
    {
        var previous = current.Value; current.Value = extensions; return new Restore(previous);
    }
    private sealed class Restore(JsonObject? previous) : IDisposable { public void Dispose() => current.Value = previous; }
    internal static bool IsBuiltIn(string name) => name is "Binding" or "StaticResource" or "DynamicResource" or
        "TemplateBinding" or "BorrowedObject" or "x:Static" or "x:Null" or "x:Type" or "x:Reference" || DrawingConditionalCompiler.IsBuiltIn(name);

    internal static Node Parse(string raw)
    {
        raw = raw.Trim();
        if (raw.Length > 8192 || !raw.StartsWith('{') || !raw.EndsWith('}')) throw new FormatException("Invalid markup extension expression.");
        var body = raw[1..^1].Trim();
        var end = 0;
        while (end < body.Length && !char.IsWhiteSpace(body[end]) && body[end] != ',') end++;
        if (end == 0) throw new FormatException("A markup extension type is required.");
        var name = body[..end];
        var tail = body[end..].TrimStart();
        if (tail.StartsWith(',')) tail = tail[1..].TrimStart();
        var arguments = new List<Argument>();
        if (tail.Length == 0) return new(name, arguments);
        var start = 0; var depth = 0; var equals = -1; char quote = '\0'; var named = false;
        for (var index = 0; index <= tail.Length; index++)
        {
            var ch = index == tail.Length ? ',' : tail[index];
            if (quote != '\0')
            {
                if (ch == '\\' && index + 1 < tail.Length) { index++; continue; }
                if (ch == quote) quote = '\0';
                continue;
            }
            if (ch is '\'' or '"') { quote = ch; continue; }
            if (ch == '{') { if (++depth > 16) throw new FormatException("Markup nesting exceeds 16 levels."); continue; }
            if (ch == '}') { if (--depth < 0) throw new FormatException("Unbalanced markup braces."); continue; }
            if (depth != 0) continue;
            if (ch == '=' && equals < 0) equals = index;
            if (ch != ',') continue;
            var value = tail[start..index].Trim();
            if (value.Length == 0) throw new FormatException("Empty markup argument.");
            string? property = null;
            if (equals >= 0)
            {
                property = tail[start..equals].Trim(); value = tail[(equals + 1)..index].Trim();
                if (!DrawingCssCompiler.IsValidIdentifier(property) || value.Length == 0 || arguments.Any(arg => arg.Name == property))
                    throw new FormatException("Invalid or duplicate markup property: '" + property + "'.");
                named = true;
            }
            else if (named) throw new FormatException("Positional markup arguments must precede named properties.");
            arguments.Add(new(property, value)); start = index + 1; equals = -1;
        }
        if (depth != 0 || quote != '\0') throw new FormatException("Unbalanced markup braces or quotes.");
        return new(name, arguments);
    }

    internal static bool TryFactory(string value, out string expression)
    {
        expression = "";
        if (!value.TrimStart().StartsWith("{global::", StringComparison.Ordinal)) return false;
        var node = Parse(value);
        expression = "new global::MicroSugar.Mxui.Markups.MarkupValueFactory(services => " + Construct(node) + ")";
        return true;
    }
    internal static string Construct(Node node)
    {
        if (current.Value?[node.Name] is not JsonObject spec || !DrawingCssCompiler.IsValidQualifiedType(node.Name))
            throw new FormatException("Unknown markup extension: '" + node.Name + "'.");
        var positional = node.Arguments.Where(argument => argument.Name is null).ToArray();
        var candidates = (spec["constructors"] as JsonArray)?.OfType<JsonArray>().Where(ctor => ctor.Count == positional.Length).ToArray() ?? [];
        if (candidates.Length != 1) throw new FormatException("Markup constructor must resolve uniquely for '" + node.Name + "'.");
        var args = positional.Select((argument, index) => Value(argument.Value, (JsonObject)candidates[0][index]!));
        var properties = new List<string>();
        foreach (var argument in node.Arguments.Where(argument => argument.Name is not null))
        {
            if (spec["properties"]?[argument.Name!] is not JsonObject property)
                throw new FormatException("Unknown or unsupported writable markup property: '" + argument.Name + "'.");
            var identifier = SyntaxFacts.GetKeywordKind(argument.Name!) == SyntaxKind.None ? argument.Name : "@" + argument.Name;
            properties.Add(identifier + " = " + Value(argument.Value, property));
        }
        return "new " + node.Name + "(" + string.Join(", ", args) + ")" +
            (properties.Count == 0 ? "" : " { " + string.Join(", ", properties) + " }");
    }
    private static string Value(string raw, JsonObject property)
    {
        var kind = Enum.Parse<DrawingCssValueKind>(property["kind"]!.GetValue<string>());
        var type = property["type"]!.GetValue<string>();
        var nullable = property["nullable"]!.GetValue<bool>();
        if (raw.StartsWith("{global::", StringComparison.Ordinal))
            return "global::MicroSugar.Mxui.Markups.MarkupRuntime.Value<" + type + ">(" + Construct(Parse(raw)) + ", services)";
        if (raw.StartsWith("{StaticResource ", StringComparison.Ordinal) && raw.EndsWith('}'))
            return "global::MicroSugar.Mxui.Markups.MarkupRuntime.Resource<" + type + ">(services, " + DrawingXamlResourceKeys.Reference(raw).Expression + ")";
        if (DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(raw, kind, out var literal, nullable)) return literal;
        if (raw.StartsWith('{')) throw new FormatException("Unsupported nested markup argument: '" + raw + "'.");
        if (raw.Length >= 2 && (raw[0] == '\'' && raw[^1] == '\'' || raw[0] == '"' && raw[^1] == '"'))
        {
            var quote = raw[0];
            raw = raw[1..^1].Replace("\\" + quote, quote.ToString(), StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal);
        }
        if (kind == DrawingCssValueKind.Object) return DrawingCssCompiler.Quote(raw);
        return DrawingCssCompiler.CompileLiteral(raw, kind, stringAttribute: true);
    }
}
