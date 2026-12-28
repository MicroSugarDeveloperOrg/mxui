using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time namespace mapping; symbol manifests still explicitly authorize every generated type.</summary>
public static class XamlNamespaceMappings
{
    internal static bool TryResolveType(XElement element, string token,
        IReadOnlyDictionary<string, string> types, out string typeName)
    {
        token = DrawingXamlInlineThemeCompiler.TypeToken(token.Trim());
        var colon = token.IndexOf(':');
        if (colon < 0) return types.TryGetValue(token, out typeName!);
        if (colon == 0 || colon == token.Length - 1 || colon != token.LastIndexOf(':'))
        { typeName = null!; return false; }
        var ns = element.GetNamespaceOfPrefix(token.Substring(0, colon));
        if (ns is null) { typeName = null!; return false; }
        var local = token.Substring(colon + 1);
        if (types.TryGetValue("{" + ns.NamespaceName + "}" + local, out typeName!)) return true;
        if (ns.NamespaceName == DrawingXamlObjectCompiler.XmlNamespace &&
            types.TryGetValue(local, out typeName!)) return true;
        if (ns.NamespaceName.StartsWith("using:", StringComparison.Ordinal))
        {
            var fullType = "global::" + ns.NamespaceName.Substring("using:".Length) + "." + local;
            if (types.Values.Contains(fullType, StringComparer.Ordinal))
            { typeName = fullType; return true; }
        }
        typeName = null!;
        return false;
    }
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ReadAssemblies(IEnumerable<string> paths)
    {
        var mappings = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            var assembly = Assembly.LoadFrom(Path.GetFullPath(path));
            foreach (var attribute in assembly.GetCustomAttributesData())
            {
                if (attribute.AttributeType.FullName != "MicroSugar.Mxui.Markup.XmlnsDefinitionAttribute" ||
                    attribute.ConstructorArguments.Count != 2) continue;
                var uri = attribute.ConstructorArguments[0].Value as string;
                var clr = attribute.ConstructorArguments[1].Value as string;
                Add(mappings, uri, clr);
            }
        }
        return mappings.ToDictionary(entry => entry.Key,
            entry => (IReadOnlyList<string>)entry.Value, StringComparer.Ordinal);
    }

    public static void Add(IDictionary<string, List<string>> mappings, string? xmlNamespace, string? clrNamespace)
    {
        if (string.IsNullOrWhiteSpace(xmlNamespace) || xmlNamespace.StartsWith("using:", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(clrNamespace) ||
            !DrawingCssCompiler.IsValidQualifiedType("global::" + clrNamespace + ".Type"))
            throw new FormatException("Invalid XmlnsDefinition mapping.");
        if (!mappings.TryGetValue(xmlNamespace, out var namespaces))
            mappings.Add(xmlNamespace, namespaces = new List<string>());
        if (!namespaces.Contains(clrNamespace, StringComparer.Ordinal)) namespaces.Add(clrNamespace);
    }

    internal static bool TryResolveUsing<T>(XName name, IReadOnlyDictionary<string, T> symbols,
        Func<T, string> typeName, out T symbol)
    {
        var uri = name.NamespaceName;
        if (uri.StartsWith("using:", StringComparison.Ordinal))
        {
            var clr = uri.Substring("using:".Length);
            if (DrawingCssCompiler.IsValidQualifiedType("global::" + clr + "." + name.LocalName))
            {
                var fullType = "global::" + clr + "." + name.LocalName;
                foreach (var candidate in symbols.Values)
                    if (typeName(candidate) == fullType) { symbol = candidate; return true; }
            }
        }
        symbol = default!;
        return false;
    }

    public static IReadOnlyDictionary<string, T> Expand<T>(IReadOnlyDictionary<string, T> symbols,
        IReadOnlyDictionary<string, IReadOnlyList<string>> definitions,
        Func<T, string> typeName)
    {
        var expanded = new Dictionary<string, T>(symbols, StringComparer.Ordinal);
        foreach (var definition in definitions)
            foreach (var clr in definition.Value)
                foreach (var symbol in symbols.Values)
                {
                    var fullType = typeName(symbol);
                    var prefix = "global::" + clr + ".";
                    if (!fullType.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    var local = fullType.Substring(prefix.Length);
                    if (local.IndexOf('.') >= 0 || !DrawingCssCompiler.IsValidIdentifier(local)) continue;
                    var key = "{" + definition.Key + "}" + local;
                    if (expanded.TryGetValue(key, out var existing) && typeName(existing) != fullType)
                        throw new FormatException($"XAML namespace mapping is ambiguous for '{key}'.");
                    expanded[key] = symbol;
                }
        return expanded;
    }
}
