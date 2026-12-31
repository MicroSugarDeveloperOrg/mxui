using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

public sealed partial class MxuiTypeDiscovery
{
    private static bool IsMarkupExtension(INamedTypeSymbol type)
        => type.AllInterfaces.Any(contract => Is(contract, "MicroSugar.Mxui.Markups.IMarkupExtension"));

    private void DiscoverMarkups(XDocument? document)
    {
        foreach (var type in types.Values.Where(type => !type.IsAbstract && !type.IsStatic &&
            IsMarkupExtension(type)))
        {
            JsonObject? Argument(ITypeSymbol valueType)
                => Kind(valueType) is { } kind ? new JsonObject
                    { ["kind"] = kind.ToString(), ["type"] = Full(valueType), ["nullable"] = Nullable(valueType) } : null;
            var constructors = new JsonArray();
            foreach (var constructor in type.InstanceConstructors.Where(ctor => ctor.DeclaredAccessibility == Accessibility.Public &&
                ctor.Parameters.Length <= 16 && ctor.Parameters.All(parameter => parameter.RefKind == RefKind.None && !parameter.IsParams)))
            {
                var parameters = constructor.Parameters.Select(parameter => Argument(parameter.Type)).ToArray();
                if (parameters.All(parameter => parameter is not null))
                    constructors.Add(new JsonArray(parameters.Select(parameter => (JsonNode?)parameter).ToArray()));
            }
            var properties = new JsonObject();
            foreach (var property in Members(type).OfType<IPropertySymbol>().Where(property => !property.IsStatic && !property.IsIndexer &&
                !property.IsRequired && property.SetMethod is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false }))
                if (Argument(property.Type) is { } argument) properties[property.Name] = argument;
            Table("markupExtensions")[Full(type)] = new JsonObject { ["constructors"] = constructors, ["properties"] = properties };
        }
        if (document?.Root is not { } root) return;
        // The markup names differ from the runtime class names. Say so before any attribute of the element is read.
        foreach (var element in root.DescendantsAndSelf().Where(element => element.Name.LocalName is
            "DrawingBinding" or "DrawingMultiBinding" or "DrawingMultiBindingChild"))
        {
            // An application may own a type with one of these names.
            if (ElementType(element) is { } owned && owned.ContainingNamespace?.ToDisplayString() != "MicroSugar.Mxui.DrawControls") continue;
            throw DrawingXamlObjectCompiler.WithLocation(element, new FormatException(
                $"<{element.Name.LocalName}> is not a markup element. Use <MultiBinding> and <Binding>."),
                "Binding", "<" + element.Name.LocalName + ">", DrawingCompilerDiagnostics.Binding);
        }
        foreach (var element in root.Descendants().Reverse().ToArray())
        {
            var extensionType = ElementType(element);
            if (extensionType is null || !IsMarkupExtension(extensionType)) continue;
            var parent = element.Parent!;
            if (!parent.Name.LocalName.Contains('.') || parent.Elements().Count() != 1 || element.HasElements ||
                element.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.NamespaceName.Length > 0) ||
                element.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
                throw DrawingXamlObjectCompiler.WithLocation(element, new FormatException("A markup object requires one property slot and named scalar arguments."), "XAML", "<" + element.Name.LocalName + ">");
            var expression = "{" + Full(extensionType) + " " + string.Join(", ", element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration)
                .Select(attribute => attribute.Name.LocalName + "=" + (attribute.Value.StartsWith('{') ? Normalize(attribute.Value, element, 0) :
                    "\"" + attribute.Value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\""))) + "}";
            if (parent.Name.LocalName == "Setter.Value" && parent.Parent is { } setter)
            {
                if (setter.Attribute("Value") is not null) throw new FormatException("Duplicate Setter.Value.");
                setter.SetAttributeValue("Value", expression); parent.Remove();
            }
            else { parent.RemoveNodes(); parent.Value = expression; }
        }
        foreach (var element in root.DescendantsAndSelf())
        {
            try
            {
                foreach (var attribute in element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration).ToArray())
                {
                    if (element.Name.LocalName == "Binding" && attribute.Name.LocalName == "RelativeSource") continue;
                    try { attribute.Value = Normalize(attribute.Value, element, 0); }
                    catch (FormatException error)
                    {
                        throw DrawingXamlObjectCompiler.WithLocation(attribute, error, "XAML",
                            $"<{element.Name.LocalName}>.{attribute.Name.LocalName}", DrawingCompilerDiagnostics.Property);
                    }
                }
                if (!element.HasElements && element.Value.TrimStart().StartsWith('{'))
                {
                    var normalized = Normalize(element.Value, element, 0);
                    if (normalized != element.Value) element.Value = normalized;
                }
            }
            catch (FormatException error)
            { throw DrawingXamlObjectCompiler.WithLocation(element, error, "XAML", "<" + element.Name.LocalName + ">", DrawingCompilerDiagnostics.Property); }
        }
    }

    private string Normalize(string value, XElement element, int depth)
    {
        if (value.TrimStart().StartsWith("{global::", StringComparison.Ordinal)) return value;
        if (value.StartsWith("{}", StringComparison.Ordinal) || !value.TrimStart().StartsWith('{')) return value;
        if (depth > 16) throw new FormatException("Markup nesting exceeds 16 levels.");
        var head = value.TrimStart()[1..].TrimStart();
        var tokenEnd = 0;
        while (tokenEnd < head.Length && !char.IsWhiteSpace(head[tokenEnd]) && head[tokenEnd] is not ('}' or ',')) tokenEnd++;
        // Binding owns its clause syntax. Normalize nested extensions only in the
        // value slots so the existing path, converter and source grammars stay intact.
        if (head[..tokenEnd] == "Binding" && value.TrimEnd().EndsWith('}'))
        {
            var changed = false;
            var clauses = DrawingXamlObjectCompiler.SplitBindingClauses(head[tokenEnd..].TrimEnd()[..^1]);
            for (var i = 0; i < clauses.Count; i++)
            {
                var equals = clauses[i].IndexOf('=');
                if (equals < 0 || clauses[i][..equals].Trim() is not ("FallbackValue" or "TargetNullValue" or "StringFormat")) continue;
                var argument = clauses[i][(equals + 1)..].TrimStart();
                if (clauses[i][..equals].Trim() == "StringFormat" &&
                    (!argument.StartsWith("{", StringComparison.Ordinal) || argument.Length < 2 || char.IsDigit(argument[1]))) continue;
                var normalized = Normalize(argument, element, depth + 1);
                if (normalized == argument) continue;
                changed = true;
                clauses[i] = clauses[i][..(equals + 1)] + normalized.TrimEnd();
            }
            return changed ? "{Binding " + string.Join(", ", clauses) + "}" : value;
        }
        // Existing frontends own other built-ins, including multi-expression collection slots.
        if (DrawingMarkupCompiler.IsBuiltIn(head[..tokenEnd])) return value;
        var node = DrawingMarkupCompiler.Parse(value);
        if (DrawingMarkupCompiler.IsBuiltIn(node.Name)) return value;
        var colon = node.Name.IndexOf(':');
        if (colon > 0 && element.GetNamespaceOfPrefix(node.Name[..colon]) is null)
            throw new FormatException("Unknown markup namespace prefix: '" + node.Name[..colon] + "'.");
        var type = ResolveMarkupType(element, node.Name);
        if (!IsMarkupExtension(type) || !Table("markupExtensions").ContainsKey(Full(type)))
            throw new FormatException($"'{node.Name}' is not a public concrete IMarkupExtension implementation.");
        return "{" + Full(type) + (node.Arguments.Count == 0 ? "" : " " + string.Join(", ", node.Arguments.Select(argument =>
            (argument.Name is null ? "" : argument.Name + "=") + Normalize(argument.Value, element, depth + 1)))) + "}";
    }
    private INamedTypeSymbol? ElementType(XElement element)
    {
        var token = element.GetPrefixOfNamespace(element.Name.Namespace) is { Length: > 0 } prefix
            ? prefix + ":" + element.Name.LocalName : element.Name.LocalName;
        try { return ResolveMarkupType(element, token); }
        catch (FormatException) { return null; }
    }
    private INamedTypeSymbol ResolveMarkupType(XElement element, string token)
    {
        try { return Resolve(element, token); }
        catch (FormatException) { return Resolve(element, token + "Extension"); }
    }
}
