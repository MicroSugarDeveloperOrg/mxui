using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>One build-time resource-key grammar. No key expression parser reaches the runtime.</summary>
internal static class DrawingXamlResourceKeys
{
    internal sealed record Key(string Identity, string Expression);
    private static readonly AsyncLocal<IReadOnlyDictionary<string, string>?> Types = new();
    private static readonly AsyncLocal<XElement?> Location = new();
    internal static IDisposable EnterTypes(IReadOnlyDictionary<string, string> types)
    { var previous = Types.Value; Types.Value = types; return new Lease(() => Types.Value = previous); }
    internal static IDisposable EnterLocation(XObject location)
    {
        var previous = Location.Value;
        Location.Value = location is XElement element ? element : (location as XAttribute)?.Parent;
        return new Lease(() => Location.Value = previous);
    }
    internal static Key Reference(string expression, XElement? location = null)
    {
        var prefix = expression.StartsWith("{StaticResource ", StringComparison.Ordinal) ? "{StaticResource " :
            expression.StartsWith("{DynamicResource ", StringComparison.Ordinal) ? "{DynamicResource " :
            throw new FormatException("A resource reference is required.");
        if (!expression.EndsWith('}')) throw new FormatException("A resource reference needs a closing brace.");
        return Compile(expression[prefix.Length..^1], location);
    }

    internal static IEnumerable<Key> StaticReferences(XElement root)
    {
        foreach (var element in root.DescendantsAndSelf())
        foreach (var value in element.Attributes().Where(a => !a.IsNamespaceDeclaration).Select(a => a.Value)
            .Concat(element.Nodes().OfType<XText>().Select(t => t.Value)))
        {
            if (!value.TrimStart().StartsWith('{') || value.TrimStart().StartsWith("{}", StringComparison.Ordinal)) continue;
            const string prefix = "{StaticResource ";
            var start = 0;
            while ((start = value.IndexOf(prefix, start, StringComparison.Ordinal)) >= 0)
            {
                var depth = 1;
                var end = start + prefix.Length;
                for (; end < value.Length && depth != 0; end++)
                {
                    if (value[end] == '{') depth++;
                    else if (value[end] == '}') depth--;
                }
                if (depth != 0) throw new FormatException("Unclosed StaticResource in reusable object.");
                yield return Reference(value[start..end], element);
                start = end;
            }
        }
    }
    internal static Key Compile(string raw, XElement? location = null, IReadOnlyDictionary<string, string>? fallbackTypes = null)
    {
        raw = raw.Trim(); location ??= Location.Value;
        if (raw.StartsWith("{x:Type ", StringComparison.Ordinal) && raw.EndsWith('}'))
        {
            var token = raw[8..^1].Trim();
            var types = new Dictionary<string, string>(fallbackTypes ?? new Dictionary<string, string>(), StringComparer.Ordinal);
            if (Types.Value is { } discovered) foreach (var entry in discovered) types[entry.Key] = entry.Value;
            string? type = null;
            if (location is not null)
            {
                var colon = token.IndexOf(':');
                var ns = colon < 0 ? location.GetDefaultNamespace() : location.GetNamespaceOfPrefix(token[..colon]);
                if (ns is not null) types.TryGetValue("{" + ns.NamespaceName + "}" + token[(colon + 1)..], out type);
                if (type is null && XamlNamespaceMappings.TryResolveType(location, token, types, out var resolved)) type = resolved;
            }
            else types.TryGetValue(token, out type);
            if (type is null || !DrawingCssCompiler.IsValidQualifiedType(type)) throw new FormatException($"Unknown resource type key: '{token}'.");
            return new("\0type:" + type, $"typeof({type})");
        }
        if (raw.StartsWith("{x:Static ", StringComparison.Ordinal) &&
            DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(raw, DrawingCssValueKind.Object, out var member, true))
            return new("\0static:" + member, member);
        if (raw.Length == 0 || raw.StartsWith('{') || raw.Contains('}')) throw new FormatException($"Invalid resource key: '{raw}'.");
        if (raw.Length > 1 && (raw[0] is '\'' or '"') && raw[^1] == raw[0]) raw = raw[1..^1];
        if (raw.Length == 0) throw new FormatException("A resource key cannot be empty.");
        return new(raw, DrawingCssCompiler.Quote(raw));
    }
    private sealed class Lease(Action restore) : IDisposable { public void Dispose() => restore(); }
}
