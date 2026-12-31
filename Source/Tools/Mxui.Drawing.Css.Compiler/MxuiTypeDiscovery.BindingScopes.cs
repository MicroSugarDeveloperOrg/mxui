using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

public sealed partial class MxuiTypeDiscovery
{
    private INamedTypeSymbol? BindingTarget(XElement element, bool templateOwner = false)
    {
        var template = element.AncestorsAndSelf().FirstOrDefault(node => node.Name.LocalName == "ControlTemplate");
        if (templateOwner && template is not null)
        {
            if (template.Attribute("TargetType") is { } target) return Resolve(template, target.Value);
            if (template.Parent is { Parent: { } control } section &&
                section.Name == control.Name.Namespace + (control.Name.LocalName + ".Template"))
                return BindingElementType(control);
            return BindingTarget(template.Parent ?? template);
        }

        var theme = element.AncestorsAndSelf().FirstOrDefault(node => node.Name.LocalName == "ControlTheme");
        var owner = theme?.Attribute("TargetType") is { } ownerTarget ? Resolve(theme, ownerTarget.Value) : null;
        var styles = element.AncestorsAndSelf().Where(node => node.Name.LocalName == "Style").Reverse().ToArray();
        if (styles.Length == 0) return owner;
        var selectorTypes = Table("types").ToDictionary(entry => entry.Key, entry => entry.Value!.GetValue<string>(), StringComparer.Ordinal);
        if (catalog["xmlnsDefinitions"] is JsonArray definitions)
        {
            var mappings = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var mapping in definitions.OfType<JsonObject>())
                XamlNamespaceMappings.Add(mappings, mapping["xmlNamespace"]!.GetValue<string>(), mapping["clrNamespace"]!.GetValue<string>());
            selectorTypes = new(XamlNamespaceMappings.Expand(selectorTypes,
                mappings.ToDictionary(entry => entry.Key, entry => (IReadOnlyList<string>)entry.Value), value => value), StringComparer.Ordinal);
        }
        string? selector = owner is not null ? "^" : null;
        foreach (var style in styles)
            selector = string.Join(",", DrawingXamlStyleCompiler.ExpandSelectors(
                DrawingXamlStyleCompiler.NormalizeSelector(style, style.Attribute("Selector")?.Value ?? "", selectorTypes), selector));
        var selected = DrawingCssCompiler.SplitSelectorList(selector!).Select(part => templateOwner
            ? DrawingCssCompiler.TemplateOwnerSelectorType(part, selectorTypes, owner is null ? null : Full(owner))
            : DrawingCssCompiler.TerminalSelectorType(part, selectorTypes, owner is null ? null : Full(owner))).Distinct().ToArray();
        if (selected.Length != 1 || selected[0] is not { } fullType) return null;
        return types.GetValueOrDefault(fullType.Replace("global::", "", StringComparison.Ordinal));
    }

    private INamedTypeSymbol NamedBindingType(XElement element, string name)
        => BindingElementType(NamedBindingElement(element, name), name);

    private INamedTypeSymbol BindingElementType(XElement match, string? name = null)
    {
        if (ReferenceEquals(match, match.Document?.Root) && match.Attribute(Xaml + "Class") is { } generatedClass)
        {
            if (compilation.GetTypeByMetadataName(generatedClass.Value.Trim()) is { } page) return page;
            if (name is not null)
                throw new FormatException($"Cannot resolve x:Class '{generatedClass.Value}' for ElementName '{name}'.");
            // A page without code-behind can still match its declared base tag.
        }
        return Resolve(match, match.GetPrefixOfNamespace(match.Name.Namespace) is { Length: > 0 } prefix
            ? prefix + ":" + match.Name.LocalName : match.Name.LocalName);
    }

    private XElement NamedBindingElement(XElement element, string name)
    {
        var boundary = element.AncestorsAndSelf().FirstOrDefault(IsBindingScope) ?? element.Document!.Root!;
        // A template-part Style can refer to names in its own inline template, never another theme/page.
        if (element.Name.LocalName == "Setter" && element.Ancestors().Any(node => node.Name.LocalName == "Style"))
        {
            var templates = element.Ancestors().Where(node => node.Name.LocalName is "Style" or "ControlTheme")
                .Select(node => node.Elements().Where(child => child.Name.LocalName == "Setter" &&
                    (string?)child.Attribute("Property") == "Template").SelectMany(child => child.Descendants()
                        .Where(child => child.Name.LocalName == "ControlTemplate")).ToArray())
                .FirstOrDefault(nodes => nodes.Length != 0);
            if (templates is { Length: 1 }) boundary = templates[0];
        }
        IEnumerable<XElement> Nodes(XElement node)
        {
            yield return node;
            foreach (var child in node.Elements().Where(child => !IsBindingScope(child)))
                foreach (var descendant in Nodes(child)) yield return descendant;
        }
        var matches = Nodes(boundary).Where(node =>
            (node.Attribute(Xaml + "Name")?.Value ?? node.Attribute("Name")?.Value) == name).ToArray();
        if (matches.Length != 1)
            throw new FormatException($"ElementName '{name}' must identify exactly one element in this page/template name scope; names in other templates are private.");
        return matches[0];
    }

    private sealed record BindingDataType(INamedTypeSymbol Type);

    private XElement? AncestorBindingElement(XElement element, INamedTypeSymbol type, int level)
    {
        foreach (var parent in element.Ancestors())
        {
            if (parent.Name.LocalName.Contains('.')) continue;
            INamedTypeSymbol candidate;
            try { candidate = BindingElementType(parent); }
            catch (FormatException) { continue; }
            if (Derives(candidate, type.ToDisplayString()) && --level == 0) return parent;
        }
        return null;
    }

    private INamedTypeSymbol? SourceDataType(XElement? element)
    {
        foreach (var node in element?.AncestorsAndSelf() ?? Enumerable.Empty<XElement>())
        {
            if (node.Annotation<BindingDataType>() is { } annotation) return annotation.Type;
            if (node.Attribute(Xaml + "DataType") is { } dataType)
                return Resolve(node, DrawingXamlInlineThemeCompiler.TypeToken(dataType.Value));
        }
        return null;
    }

    private INamedTypeSymbol? PlacementTargetDataType(XElement? popup, string member)
    {
        // A ContextMenu property element exposes the attached control's DataContext
        // scope even when the menu has its own scope describing the target's Tag.
        if (member == "DataContext" && popup?.Parent is { } slot &&
            slot.Name.LocalName.EndsWith(".ContextMenu", StringComparison.Ordinal))
            return SourceDataType(slot.Parent);
        return SourceDataType(popup);
    }

    private static bool IsBindingScope(XElement node)
        => node.Name.LocalName is "ControlTemplate" or "DataTemplate" or "TreeDataTemplate" or "DrawingUserControl" or "DrawingContentView" or "DrawingScene";

    private static DrawingCssValueKind? ConfiguredBindingKind(JsonObject? configured,
        INamedTypeSymbol source, DrawingXamlBindingExpression binding, bool templateBinding)
    {
        JsonNode? contract = null;
        var type = Full(source);
        // Named/relative single-property bindings are lowered through the declared bindable
        // field. Their public alias and value projection need not match the CLR property.
        if (templateBinding || binding.ElementName is not null || binding.RelativeSource is not null)
        {
            if (configured?["objects"] is JsonObject objects && objects.Any(entry =>
                entry.Value?["type"]?.GetValue<string>() == type &&
                entry.Value?["properties"] is JsonArray properties &&
                properties.Any(property => property?.GetValue<string>() == binding.Path)))
                contract = configured["properties"]?[binding.Path];
        }
        if (contract is null && !templateBinding && configured?["bindingSources"]?[binding.Path] is { } path &&
            (binding.ElementName is null && binding.RelativeSource is null || path["segments"] is JsonArray))
        {
            var rootType = path["segments"] is JsonArray { Count: > 0 } segments
                ? segments[0]?["type"]?.GetValue<string>() : path["type"]?.GetValue<string>();
            if (rootType == type) contract = path;
        }
        return contract?["kind"]?.GetValue<string>() is { } kind &&
            Enum.TryParse<DrawingCssValueKind>(kind, out var value) ? value : null;
    }

    private string AncestorAlias(INamedTypeSymbol type, JsonObject? configured)
    {
        var alias = "MxuiAncestor" + Table("objects").Count;
        var key = "{using:" + type.ContainingNamespace.ToDisplayString() + "}" + type.Name;
        var description = (configured?["objects"] as JsonObject)?.FirstOrDefault(entry =>
            entry.Value?["type"]?.GetValue<string>() == Full(type)).Value ?? Table("objects")[key];
        if (description is null && (Is(type, "MicroSugar.Mxui.DrawControls.DrawingElement") ||
            Derives(type, "MicroSugar.Mxui.DrawControls.DrawingItemContainer")))
            description = new JsonObject { ["type"] = Full(type), ["content"] = "None", ["properties"] = new JsonArray(
                Members(type).OfType<IPropertySymbol>().Where(property => !property.IsStatic && !property.IsIndexer &&
                    property.GetMethod?.DeclaredAccessibility == Accessibility.Public && Kind(property.Type) is not null)
                    .Select(property => (JsonNode?)JsonValue.Create(property.Name)).ToArray()) };
        if (description is null)
            throw new FormatException($"RelativeSource ancestor '{type}' is not a discoverable drawing element.");
        Table("objects")[alias] = description.DeepClone();
        return alias;
    }
}
