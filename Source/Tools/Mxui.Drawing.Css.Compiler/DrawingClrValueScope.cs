using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Compilation-local CLR identities. Numeric kinds are internal to one discovery manifest,
/// never persisted in runtime code or used as a cross-assembly serialization format.</summary>
internal static class DrawingClrValueScope
{
    private static readonly AsyncLocal<JsonObject?> current = new();
    private static readonly HashSet<string> reserved = new("var resource rgb rgba integer decimal date-time time-span orientation horizontal-alignment vertical-alignment image-stretch image-sampling text-layout-wrapping text-layout-alignment text-layout-trimming text-layout-direction brush image-source font-family font-weight font-style thickness corner-radius grid-length transform effects box-shadow opacity translate scale matrix".Split(' '), StringComparer.Ordinal);
    internal static IDisposable Enter(JsonObject? catalog)
    {
        var previous = current.Value;
        if (catalog is not null)
        {
            if (catalog.Count > MxuiTypeDiscovery.MaxValueContracts) throw new FormatException($"At most {MxuiTypeDiscovery.MaxValueContracts} custom XAML value contracts are supported.");
            var functions = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (id, value) in catalog)
            {
                if (!int.TryParse(id, out var number) || number < 1000 || value is not JsonObject spec ||
                    !(spec["bindingOnly"]?.GetValue<bool>() == true
                        ? DrawingBindingPathSyntax.ValidType(spec["type"]!.GetValue<string>())
                        : DrawingCssCompiler.IsValidQualifiedType(spec["type"]!.GetValue<string>())) ||
                    !ValidFunction(spec["css"]!.GetValue<string>()) || !functions.Add(spec["css"]!.GetValue<string>()))
                    throw new FormatException("Invalid or duplicate custom XAML value contract.");
            }
        }
        current.Value = catalog;
        return new Restore(previous);
    }
    internal static bool ValidFunction(string name) => Regex.IsMatch(name, "^[a-z][a-z0-9-]*$", RegexOptions.CultureInvariant) && !reserved.Contains(name);
    private sealed class Restore(JsonObject? previous) : IDisposable { public void Dispose() => current.Value = previous; }
    internal static JsonObject? Get(DrawingCssValueKind kind) => current.Value?[((int)kind).ToString(System.Globalization.CultureInfo.InvariantCulture)] as JsonObject;
    internal static bool IsCustom(DrawingCssValueKind kind) => Get(kind) is not null;
    internal static bool IsCollection(DrawingCssValueKind kind) => Get(kind)?["elementKind"] is not null;
    internal static bool TryFunction(string function, out DrawingCssValueKind kind)
    {
        var entry = current.Value?.FirstOrDefault(entry => entry.Value?["css"]?.GetValue<string>() == function);
        kind = entry?.Value is null ? default : (DrawingCssValueKind)int.Parse(entry.Value.Key, System.Globalization.CultureInfo.InvariantCulture);
        return entry?.Value is not null;
    }
    internal static bool TryResource(XName name, out DrawingCssValueKind kind)
    {
        DrawingCssValueKind? match = null;
        foreach (var entry in current.Value ?? new JsonObject())
            if (entry.Value?["xmlNames"] is JsonArray names && names.Any(value => value?.GetValue<string>() == name.ToString()))
            {
                if (match.HasValue) throw new FormatException($"Ambiguous XAML value type '{name}'; use an explicit using: namespace.");
                match = (DrawingCssValueKind)int.Parse(entry.Key, System.Globalization.CultureInfo.InvariantCulture);
            }
        kind = match ?? default; return match.HasValue;
    }
    internal static string Type(DrawingCssValueKind kind, bool nullable)
    {
        var spec = Get(kind)!;
        return spec["type"]!.GetValue<string>() + (nullable && spec["valueType"]!.GetValue<bool>() ? "?" : "");
    }
    internal static string Literal(string text, DrawingCssValueKind kind, bool xaml)
    {
        var spec = Get(kind)!;
        if (spec["bindingOnly"]?.GetValue<bool>() == true)
            throw new FormatException($"{Type(kind, false)} requires a typed Binding or resource; text literals are not supported.");
        if (text.Length > 4096) throw new FormatException("A custom value literal supports at most 4096 characters.");
        var raw = text.Trim();
        var function = spec["css"]!.GetValue<string>();
        // A property supplies an unambiguous enum type. Allow named members directly,
        // while retaining the existing typed wrapper for variables/explicit contracts.
        if (!xaml && (spec["members"] is not JsonArray || raw.StartsWith(function + "(", StringComparison.Ordinal)))
        {
            if (!raw.StartsWith(function + "(", StringComparison.Ordinal) || !raw.EndsWith(')'))
                throw new FormatException($"Expected {function}(...) for {Type(kind, false)}.");
            ValidateFunction(raw, function.Length);
            raw = raw[(function.Length + 1)..^1].Trim();
        }
        if (spec["elementKind"] is { } element)
        {
            var elementKind = Enum.Parse<DrawingCssValueKind>(element.GetValue<string>());
            var entries = raw.Length == 0 ? [] : Split(raw, xaml ? ';' : ',');
            return Collection(kind, entries.Select(entry => DrawingCssCompiler.CompileLiteral(entry, elementKind, xaml)));
        }
        if (spec["members"] is JsonArray members)
        {
            var tokens = spec["flags"]?.GetValue<bool>() == true ? Split(raw, ',', 16) : new[] { raw };
            if (tokens.Length == 0) throw new FormatException("An enum value requires a named member.");
            return string.Join(" | ", tokens.Select(token =>
            {
                var matches = members.Select(value => value!.GetValue<string>()).Where(member => member.Equals(token.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    Regex.Replace(member, "([a-z])([A-Z])", "$1-$2").Equals(token.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
                if (matches.Length != 1) throw new FormatException($"Invalid or ambiguous enum member '{token}' for {Type(kind, false)}.");
                return Type(kind, false) + "." + Identifier(matches[0]);
            }));
        }
        if (spec["arguments"] is JsonArray arguments)
        {
            var tokens = raw.Length == 0 ? [] : Split(raw, ',', 16);
            if (tokens.Length != arguments.Count)
                throw new FormatException($"{Type(kind, false)} requires {arguments.Count} positional arguments; received {tokens.Length}.");
            var expressions = tokens.Select((token, index) => Argument(token, (JsonObject)arguments[index]!, kind));
            return Construct(kind, expressions);
        }
        if (!DrawingCssCompiler.IsValidIdentifier(spec["factory"]!.GetValue<string>())) throw new FormatException("Invalid custom value factory.");
        // A quoted CSS payload is a string argument, not text containing quote characters.
        // Reuse the existing restricted string compiler; XAML text remains literal text.
        var payload = !xaml && raw.StartsWith('"')
            ? DrawingCssCompiler.CompileLiteral(raw, DrawingCssValueKind.String, stringAttribute: false)
            : DrawingCssCompiler.Quote(raw);
        return Type(kind, false) + "." + Identifier(spec["factory"]!.GetValue<string>()) + "(" + payload + ")";
    }
    private static string Construct(DrawingCssValueKind kind, IEnumerable<string> arguments)
    {
        var spec = Get(kind)!;
        var target = spec["constructor"]!.GetValue<bool>() ? "new " + Type(kind, false) :
            Type(kind, false) + "." + Identifier(spec["factory"]!.GetValue<string>());
        return target + "(" + string.Join(", ", arguments) + ")";
    }
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static void Whitespace(XElement element)
    {
        if (element.Nodes().Any(node => node is not (XElement or XComment or XText)) ||
            element.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
            throw new FormatException("A constructed value cannot mix arguments with scalar text.");
    }
    private static string Typed(string expression, DrawingCssValueKind kind, bool nullable)
        => "(" + DrawingCssCompiler.ScalarType(kind, nullable) + ")(" + expression + ")";
    private static string Null(DrawingCssValueKind kind, bool nullable)
    {
        if (!nullable) throw new FormatException("x:Null requires a nullable value.");
        return "default(" + DrawingCssCompiler.ScalarType(kind, true) + ")";
    }
    private static bool IsNull(XElement element)
    {
        if (element.Name != XamlNs + "Null") return false;
        if (element.HasElements || element.Attributes().Any(a => !a.IsNamespaceDeclaration))
            throw new FormatException("x:Null cannot have attributes or children.");
        Whitespace(element);
        return true;
    }
    // These are constructor arguments, not writable CLR properties or visual children.
    internal static string Element(XElement element, bool allowKey = false)
    {
        if (DrawingXamlGeometryCompiler.IsGeometry(element.Name)) return DrawingXamlGeometryCompiler.Compile(element, allowKey);
        try
        {
            if (!TryResource(element.Name, out var kind)) throw new FormatException($"Unknown custom value '{element.Name}'.");
            var spec = Get(kind)!;
            if (spec["elementKind"] is not null)
            {
                TryCollectionResource(element, out _, out var collection, allowKey);
                return collection;
            }
            var attributes = element.Attributes().Where(a => !a.IsNamespaceDeclaration && !(allowKey && a.Name == XamlNs + "Key")).ToArray();
            if (attributes.Length == 0 && !element.HasElements)
            {
                var raw = element.Value.Trim();
                if (raw == "{x:Null}") throw new FormatException("A typed resource/value element cannot contain x:Null text; use an x:Null element in a nullable slot.");
                return DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(raw, kind, out var literal)
                    ? literal : Literal(raw, kind, true);
            }
            if (spec["arguments"] is not JsonArray arguments)
                throw new FormatException($"Named value arguments require XamlConstructor on {Type(kind, false)}.");
            Whitespace(element);
            var declarations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            JsonObject Parameter(string name) => arguments.OfType<JsonObject>().FirstOrDefault(p =>
                p["name"]!.GetValue<string>().Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? throw new FormatException($"Unknown constructor argument '{name}' for {Type(kind, false)}.");
            void Add(string name, Func<JsonObject, string> compile)
            {
                var parameter = Parameter(name);
                if (declarations.ContainsKey(name)) throw new FormatException($"Duplicate constructor argument '{name}'.");
                declarations.Add(name, compile(parameter));
            }
            foreach (var attribute in attributes)
            {
                if (attribute.Name.Namespace != XNamespace.None) throw new FormatException($"Unsupported value attribute '{attribute.Name}'.");
                Add(attribute.Name.LocalName, parameter => NamedArgument(attribute.Value, parameter));
            }
            foreach (var section in element.Elements())
            {
                var prefix = element.Name.LocalName + ".";
                if (section.Name.Namespace != element.Name.Namespace || !section.Name.LocalName.StartsWith(prefix, StringComparison.Ordinal) ||
                    section.Attributes().Any(a => !a.IsNamespaceDeclaration))
                    throw new FormatException("Value children must be argument property elements of their declaring value type.");
                Add(section.Name.LocalName[prefix.Length..], parameter =>
                {
                    if (!section.HasElements) return NamedArgument(section.Value, parameter);
                    Whitespace(section);
                    var children = section.Elements().Take(2).ToArray();
                    if (children.Length != 1) throw new FormatException("An argument property requires exactly one typed value.");
                    var expected = Enum.Parse<DrawingCssValueKind>(parameter["kind"]!.GetValue<string>());
                    var nullable = parameter["nullable"]!.GetValue<bool>();
                    var child = children[0];
                    if (IsNull(child)) return Null(expected, nullable);
                    if (!(expected == DrawingCssValueKind.Brush && DrawingXamlBrushCompiler.IsBrushElement(child)) &&
                        (!DrawingXamlObjectCompiler.TryResourceKind(child.Name, out var actual) || actual != expected))
                        throw new FormatException("Wrong constructor argument value type or structure.");
                    return Typed(DrawingXamlValueCompiler.Element(child, expected, nullable, allowStatic: false), expected, nullable);
                });
            }
            return Construct(kind, arguments.OfType<JsonObject>().Select(parameter =>
                declarations.TryGetValue(parameter["name"]!.GetValue<string>(), out var expression) ? expression :
                throw new FormatException($"Missing constructor argument '{parameter["name"]!.GetValue<string>()}' for {Type(kind, false)}.")));
        }
        catch (FormatException error)
        {
            if (DrawingXamlObjectCompiler.IsLocated(error)) throw;
            throw DrawingXamlObjectCompiler.WithLocation(element, error, "XAML", $"<{element.Name.LocalName}>");
        }
    }
    private static string NamedArgument(string text, JsonObject parameter)
    {
        if (text.Length > 4096) throw new FormatException("A value argument supports at most 4096 characters.");
        var kind = Enum.Parse<DrawingCssValueKind>(parameter["kind"]!.GetValue<string>());
        var nullable = parameter["nullable"]!.GetValue<bool>();
        if (text.Trim() == "{x:Null}") return Null(kind, nullable);
        if (text.StartsWith("{}", StringComparison.Ordinal)) text = text[2..];
        else if (text.TrimStart().StartsWith('{')) throw new FormatException("Constructor arguments do not support binding/resource/static markup expressions.");
        if (kind == DrawingCssValueKind.String) return Typed(JsonSerializer.Serialize(text), kind, nullable);
        var raw = text.Trim();
        if (DrawingCssCompiler.ConstructorArgumentFunction(kind) is { } function && raw.StartsWith(function + "(", StringComparison.Ordinal))
        {
            if (!raw.EndsWith(')')) throw new FormatException("Unbalanced framework argument.");
            ValidateFunction(raw, function.Length);
            return Typed(DrawingCssCompiler.CompileCssLiteral(raw[(function.Length + 1)..^1].Trim(), kind), kind, nullable);
        }
        return Typed(DrawingCssCompiler.CompileLiteral(raw, kind, stringAttribute: true), kind, nullable);
    }
    internal static bool TryPropertyValue(XElement section, DrawingCssValueKind expected, bool nullable, out string expression)
    {
        expression = "";
        if (!IsCustom(expected) || !section.HasElements) return false;
        if (section.Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new FormatException("A value property element cannot have attributes.");
        Whitespace(section);
        var children = section.Elements().Take(2).ToArray();
        if (children.Length != 1) throw new FormatException("A value property requires exactly one typed value.");
        if (IsNull(children[0])) { expression = Null(expected, nullable); return true; }
        if (DrawingXamlGeometryCompiler.IsGeometry(children[0].Name)) return false; // geometry objects take the typed object path
        if (!TryResource(children[0].Name, out var actual) || actual != expected) throw new FormatException("Wrong property value type.");
        expression = Element(children[0]);
        return true;
    }
    private static string Argument(string token, JsonObject parameter, DrawingCssValueKind owner)
    {
        var kind = Enum.Parse<DrawingCssValueKind>(parameter["kind"]!.GetValue<string>());
        try
        {
            if (token == "null")
            {
                if (!parameter["nullable"]!.GetValue<bool>()) throw new FormatException("null requires a nullable parameter.");
                // Keep overload resolution tied to the explicitly selected signature.
                return "default(" + DrawingCssCompiler.ScalarType(kind, true) + ")";
            }
            if (kind == DrawingCssValueKind.String)
            {
                if (!token.StartsWith('"') || !token.EndsWith('"')) throw new FormatException("String arguments must be double-quoted JSON strings.");
                return DrawingCssCompiler.CanonicalString(token);
            }
            string expression;
            if (DrawingCssCompiler.ConstructorArgumentFunction(kind) is { } function)
            {
                if (kind is DrawingCssValueKind.FontWeight or DrawingCssValueKind.FontStyle && !token.StartsWith(function + "(", StringComparison.Ordinal))
                    expression = DrawingCssCompiler.CompileLiteral(token, kind, stringAttribute: true); // Retain bare enum arguments.
                else
                {
                    if (!token.StartsWith(function + "(", StringComparison.Ordinal) || !token.EndsWith(')'))
                        throw new FormatException($"Expected {function}(...) for this parameter.");
                    ValidateFunction(token, function.Length);
                    expression = DrawingCssCompiler.CompileCssLiteral(token[(function.Length + 1)..^1].Trim(), kind);
                }
            }
            else expression = DrawingCssCompiler.CompileLiteral(token, kind, stringAttribute: true);
            return "(" + DrawingCssCompiler.ScalarType(kind, parameter["nullable"]!.GetValue<bool>()) + ")(" + expression + ")";
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            throw new FormatException($"Invalid argument '{parameter["name"]!.GetValue<string>()}' for {Type(owner, false)}: {exception.Message}", exception);
        }
    }
    private static string Identifier(string name) => SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;
    private static void ValidateFunction(string text, int start)
    {
        var depth = 0; var quoted = false;
        for (var index = start; index < text.Length; index++)
        {
            if (quoted && text[index] == '\\') { index++; continue; }
            if (text[index] == '"') { quoted = !quoted; continue; }
            if (quoted) continue;
            if (text[index] == '(') depth++;
            if (text[index] == ')' && (--depth < 0 || depth == 0 && index != text.Length - 1))
                throw new FormatException("A custom value requires exactly one balanced function call.");
        }
        if (quoted || depth != 0) throw new FormatException("Unbalanced custom value function.");
    }
    private static string Collection(DrawingCssValueKind kind, IEnumerable<string> values)
        => "new " + Type(kind, false) + " { " + string.Join(", ", values) + " }";
    internal static bool TryCollectionResource(XElement element, out DrawingCssValueKind kind, out string expression, bool allowKey = true)
    {
        expression = "";
        if (!TryResource(element.Name, out kind) || Get(kind)?["elementKind"] is not { } childKind) return false;
        if (element.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration && !(allowKey && attribute.Name == XamlNs + "Key")) ||
            element.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))) throw new FormatException("A custom collection contains only typed value elements.");
        var expected = Enum.Parse<DrawingCssValueKind>(childKind.GetValue<string>());
        var children = element.Elements().Take(129).ToArray();
        if (children.Length > 128) throw new FormatException("A custom collection supports at most 128 entries.");
        expression = Collection(kind, children.Select(child =>
        {
            if (IsCustom(expected))
            {
                if (!TryResource(child.Name, out var actual) || actual != expected) throw new FormatException("Wrong custom collection element type.");
                return Element(child);
            }
            if (!(expected == DrawingCssValueKind.Brush && DrawingXamlBrushCompiler.IsBrushElement(child)) &&
                (!DrawingXamlObjectCompiler.TryResourceKind(child.Name, out var primitiveKind) || primitiveKind != expected))
                throw new FormatException("Wrong custom collection element type.");
            return DrawingXamlValueCompiler.Element(child, expected);
        }));
        return true;
    }
    private static string[] Split(string text, char delimiter, int limit = 128)
    {
        var items = new List<string>(); var start = 0; var depth = 0; var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\' && quoted) { i++; continue; }
            if (text[i] == '"') { quoted = !quoted; continue; }
            if (quoted) continue;
            if (text[i] == '(') depth++;
            if (text[i] == ')' && --depth < 0) throw new FormatException("Unbalanced custom value literal.");
            if (text[i] == delimiter && depth == 0) { items.Add(text[start..i].Trim()); start = i + 1; }
        }
        items.Add(text[start..].Trim());
        if (depth != 0 || quoted || items.Count > limit || items.Any(string.IsNullOrWhiteSpace)) throw new FormatException($"Invalid custom value argument list (at most {limit} entries).");
        return items.ToArray();
    }
}
