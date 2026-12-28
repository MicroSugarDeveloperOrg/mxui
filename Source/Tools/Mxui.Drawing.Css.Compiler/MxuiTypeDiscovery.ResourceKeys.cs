using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

public sealed partial class MxuiTypeDiscovery
{
    private void ResourceKeyTypes(XElement root)
    {
        foreach (var element in root.DescendantsAndSelf())
            foreach (var value in element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).Select(attribute => attribute.Value)
                .Concat(element.HasElements ? [] : new[] { element.Value })
                .Concat(element.Name.LocalName is "DataTemplate" or "TreeDataTemplate" && (element.Attribute("DataType") ?? element.Attribute(Xaml + "DataType")) is { } dataType && !dataType.Value.StartsWith('{')
                    ? new[] { "{x:Type " + dataType.Value + "}" } : []))
                foreach (Match match in Regex.Matches(value, @"\{x:Type\s+([^}]+)\}"))
                {
                    var token = match.Groups[1].Value.Trim();
                    var type = Resolve(element, token);
                    if (type.Arity != 0 || type.DeclaredAccessibility != Accessibility.Public)
                        throw new FormatException($"x:Type requires an accessible non-generic type: '{token}'.");
                    var full = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers));
                    var table = Table("resourceKeyTypes");
                    table["{using:" + type.ContainingNamespace.ToDisplayString() + "}" + type.Name] = full;
                    var colon = token.IndexOf(':');
                    var ns = colon < 0 ? element.GetDefaultNamespace() : element.GetNamespaceOfPrefix(token[..colon]);
                    if (ns is not null) table["{" + ns.NamespaceName + "}" + type.Name] = full;
                }
    }
}
