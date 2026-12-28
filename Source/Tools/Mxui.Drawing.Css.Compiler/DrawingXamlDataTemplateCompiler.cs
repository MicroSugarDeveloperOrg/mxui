using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Compiles standard DataTemplate/ItemsPanelTemplate declarations to typed static tree factories.</summary>
internal static class DrawingXamlDataTemplateCompiler
{
    internal sealed record CompiledProperty(string Name, string Factory, DrawingCssValueKind Kind);
    internal sealed class CompiledCollection
    {
        internal List<string> Factories { get; } = new();
    }
    internal static bool TryCollection(XElement section, XElement owner, string variable,
        HashSet<string> seen, List<string> lines)
    {
        if (section.Annotation<CompiledCollection>() is not { } collection) return false;
        if (section.Name != owner.Name.Namespace + (owner.Name.LocalName + ".DataTemplates") || !seen.Add("DataTemplates"))
            throw new FormatException("Invalid or duplicate DataTemplates property element.");
        foreach (var factory in collection.Factories) lines.Add($"{variable}.DataTemplates.Add({factory}({variable}));");
        return true;
    }
    internal static bool IsTemplate(XElement element) => element.Name.LocalName is "DataTemplate" or "TreeDataTemplate" or "ItemsPanelTemplate" &&
        element.Name.NamespaceName is DrawingXamlObjectCompiler.XmlNamespace or "http://www.microsugar.com/mxui" or
            "using:MicroSugar.Mxui.DrawControls" or DrawingXamlTemplateCompiler.XmlNamespace or
            ApplicationXamlCompiler.XmlNamespace or MixedXamlCompiler.XmlNamespace or DrawingXamlResourceCompiler.XmlNamespace;
    /// <summary>The single &lt;Template&gt; a setter holds (directly or in Setter.Value), or null.</summary>
    private static XElement? TemplateValue(XElement setter)
    {
        var content = setter.Elements().ToArray();
        if (content.Length == 1 && content[0].Name.LocalName == "Setter.Value") content = content[0].Elements().ToArray();
        return content.Length == 1 && content[0].Name.LocalName == "Template" &&
            (content[0].Name.NamespaceName is DrawingXamlThemeCompiler.XmlNamespace or DrawingXamlStyleCompiler.XmlNamespace ||
             IsTemplate(new XElement(content[0].Name.Namespace + "DataTemplate"))) ? content[0] : null;
    }
    internal static string TypeName(XElement element) => element.Name.LocalName == "TreeDataTemplate"
        ? "global::MicroSugar.Mxui.DrawControls.DrawingTreeDataTemplate" : element.Name.LocalName == "DataTemplate"
        ? "global::MicroSugar.Mxui.DrawControls.DrawingDataTemplate"
        : "global::MicroSugar.Mxui.DrawControls.DrawingItemsPanelTemplate";

    internal static string PrepareSetters(IEnumerable<XElement> setters, string ns, string name,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? members)
    {
        var declarations = new List<string>();
        foreach (var setter in setters.Where(e => e.HasElements && e.Annotation<DrawingXamlStyleCompiler.CompiledSetter>() is null))
        {
            if (setter.Attribute("Property") is not { } declared || !properties.TryGetValue(declared.Value, out var property)) continue;
            if (property.ValueKind == DrawingCssValueKind.Object && TemplateValue(setter) is { } deferred)
            {
                // Standard Template: a setter value built afresh for every styled target (an element cannot have two parents).
                // It compiles as a data template without DataType; the tree inherits the target's DataContext.
                if (setter.Attribute("Value") is not null || setter.Attributes().Count(a => !a.IsNamespaceDeclaration) != 1 ||
                    deferred.Attributes().Any(a => !a.IsNamespaceDeclaration))
                    throw new FormatException("A Template Setter requires one inline <Template> with one element and no attributes.");
                var deferredName = name + "_SetterTemplate" + declarations.Count;
                var asTemplate = new XElement(XName.Get("DataTemplate", DrawingXamlObjectCompiler.XmlNamespace),
                    deferred.Attributes().Where(a => a.IsNamespaceDeclaration).Select(a => new XAttribute(a)), deferred.Nodes());
                deferred.ReplaceWith(asTemplate);
                var deferredCode = Compile(asTemplate, ns, deferredName, objects, properties, members, DrawingXamlFactoryResource.Current);
                declarations.Add(deferredCode[deferredCode.IndexOf("public static class ", StringComparison.Ordinal)..]);
                setter.RemoveNodes();
                setter.AddAnnotation(new DrawingXamlStyleCompiler.CompiledSetter(property.FieldName,
                    "global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory.Template(static target => global::" + ns + "." + deferredName + ".Create(target))", declared.Value));
                continue;
            }
            if (property.ValueKind is not (DrawingCssValueKind.DataTemplate or DrawingCssValueKind.ItemsPanelTemplate)) continue;
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(setter);
            var content = setter.Elements().ToArray();
            if (content.Length == 1 && content[0].Name.LocalName == "Setter.Value")
            {
                if (content[0].Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new FormatException("Setter.Value accepts no attributes.");
                DrawingXamlStyleCompiler.RequireWhitespaceOnly(content[0]);
                content = content[0].Elements().ToArray();
            }
            if (setter.Attribute("Value") is not null || setter.Attributes().Count(a => !a.IsNamespaceDeclaration) != 1 ||
                content.Length != 1 || !IsTemplate(content[0]) ||
                (content[0].Name.LocalName is "DataTemplate" or "TreeDataTemplate") != (property.ValueKind == DrawingCssValueKind.DataTemplate) ||
                content[0].Attributes().Any(a => a.Name.LocalName == "Key"))
                throw new FormatException("A template Setter requires one inline template of the property's type, without x:Key.");
            var templateName = name + "_SetterTemplate" + declarations.Count;
            var compiled = Compile(content[0], ns, templateName, objects, properties, members, DrawingXamlFactoryResource.Current);
            declarations.Add(compiled[compiled.IndexOf("public static class ", StringComparison.Ordinal)..]);
            setter.RemoveNodes();
            setter.AddAnnotation(new DrawingXamlStyleCompiler.CompiledSetter(property.FieldName,
                "new global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory((target, property) => global::" + ns + "." + templateName + ".Create(target))", declared.Value));
        }
        return string.Join("\n", declarations);
    }

    internal static IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol> Prepare(XDocument document, string ns, string name,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects, IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? members,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? factories, out string declarations)
    {
        var result = new Dictionary<string, DrawingXamlFactoryResourceSymbol>(factories ?? new Dictionary<string, DrawingXamlFactoryResourceSymbol>());
        var code = new List<string>();
        var x = XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml");
        foreach (var section in document.Descendants().Where(e => e.Name.LocalName.EndsWith(".DataTemplates", StringComparison.Ordinal))
            .Where(e => !e.Ancestors().Any(a => IsTemplate(a) ||
                a.Name.LocalName is "ControlTheme" or "ControlTemplate" && !ReferenceEquals(a, document.Root))))
        {
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
            if (section.Attributes().Any(a => !a.IsNamespaceDeclaration) || section.Elements().Any(e =>
                !IsTemplate(e) || e.Name.LocalName is not ("DataTemplate" or "TreeDataTemplate") || e.Attribute(x + "Key") is not null))
                throw new FormatException("DataTemplates accepts unkeyed DataTemplate declarations in declaration order.");
            section.AddAnnotation(new CompiledCollection());
        }
        foreach (var template in document.Descendants().Where(IsTemplate)
            .Where(e => !e.Ancestors().Any(a => IsTemplate(a) ||
                a.Name.LocalName is "ControlTheme" or "ControlTemplate" && !ReferenceEquals(a, document.Root)) && e.Parent is not null).ToArray())
        {
            var assetName = name + "_DataTemplate" + code.Count;
            var compiled = Compile(template, ns, assetName, objects, properties, members, result);
            code.Add(compiled[compiled.IndexOf("public static class ", StringComparison.Ordinal)..]);
            var factory = "global::" + ns + "." + assetName + ".Create";
            result.Add(assetName, new(TypeName(template), factory, RequiresResourceScope: true));
            if (template.Attribute(x + "Key") is { } key)
            {
                if (template.Parent!.Name.LocalName != "ResourceDictionary" && !template.Parent.Name.LocalName.EndsWith(".Resources", StringComparison.Ordinal))
                    throw new FormatException("A keyed template must be declared in Resources or ResourceDictionary.");
                template.ReplaceWith(new XElement(XName.Get("FactoryResource", DrawingXamlObjectCompiler.XmlNamespace),
                    template.Attributes().Where(a => a.IsNamespaceDeclaration).Select(a => new XAttribute(a)),
                    new XAttribute(key), new XAttribute("Factory", assetName)));
            }
            else
            {
                var section = template.Parent!;
                if (section.Annotation<CompiledCollection>() is { } collection)
                {
                    collection.Factories.Add(factory);
                    template.Remove();
                    continue;
                }
                DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
                if (section.Elements().Count() != 1 || section.Attributes().Any(a => !a.IsNamespaceDeclaration) || !section.Name.LocalName.Contains('.'))
                    throw new FormatException("An inline template requires one property element containing only that template.");
                var propertyName = section.Name.LocalName[(section.Name.LocalName.IndexOf('.') + 1)..];
                if (!properties.TryGetValue(propertyName, out var property) ||
                    property.ValueKind != (template.Name.LocalName is "DataTemplate" or "TreeDataTemplate" ? DrawingCssValueKind.DataTemplate : DrawingCssValueKind.ItemsPanelTemplate))
                    throw new FormatException("The inline template does not match its property type: " + propertyName);
                section.AddAnnotation(new CompiledProperty(propertyName, factory, property.ValueKind));
                section.RemoveNodes();
            }
        }
        declarations = string.Join("\n", code);
        return result;
    }

    internal static string Compile(XElement declaration, string ns, string name,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers = null,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? factories = null)
    {
        var x = XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml");
        try
        {
            if (!IsTemplate(declaration)) throw new FormatException("Expected DataTemplate or ItemsPanelTemplate.");
            var isTree = declaration.Name.LocalName == "TreeDataTemplate";
            var isData = declaration.Name.LocalName is "DataTemplate" or "TreeDataTemplate";
            if (declaration.Attributes().Any(a => !a.IsNamespaceDeclaration && a.Name != x + "Key" &&
                !(isData && (a.Name == "DataType" || a.Name == x + "DataType")) && !(isTree && a.Name == "ItemsSource")))
                throw new FormatException("This template accepts x:Key and DataType (DataTemplate only).");
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(declaration);
            var content = declaration.Elements().ToArray();
            if (content.Length == 1 && content[0].Name.LocalName == declaration.Name.LocalName + ".Content")
            {
                DrawingXamlStyleCompiler.RequireWhitespaceOnly(content[0]);
                if (content[0].Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new FormatException("Template.Content accepts no attributes.");
                content = content[0].Elements().ToArray();
            }
            if (content.Length != 1 || !DrawingXamlObjectCompiler.TryResolveObject(content[0].Name, objects, out var rootType))
                throw new FormatException("A template requires exactly one drawing element root.");
            if (!isData && (rootType.ContentKind != DrawingXamlContentKind.Children ||
                content[0].Elements().Any(e => !e.Name.LocalName.Contains('.') || e.Name.LocalName.EndsWith(".Children", StringComparison.Ordinal))))
                throw new FormatException("ItemsPanelTemplate requires an empty drawing panel root; layout/resource property elements are allowed.");
            if (declaration.Attribute("DataType") is not null && declaration.Attribute(x + "DataType") is not null)
                throw new FormatException("DataType and x:DataType cannot both be declared.");
            var dataType = declaration.Attribute("DataType") ?? declaration.Attribute(x + "DataType");
            var typeExpression = dataType is null ? "null" : DrawingXamlResourceKeys.Compile(
                dataType.Value.StartsWith("{x:Type ", StringComparison.Ordinal) ? dataType.Value : "{x:Type " + dataType.Value + "}",
                declaration, objects.ToDictionary(pair => pair.Key, pair => pair.Value.TypeName)).Expression;
            var root = DrawingXamlInlineThemeCompiler.CopyWithNamespaces(content[0]);
            var bindings = DrawingXamlStyleCompiler.CurrentBindings;
            var childrenArgument = "";
            var childrenNamesArgument = "";
            if (isTree)
            {
                if (dataType is null || declaration.Attribute("ItemsSource") is not { } children || bindings is null)
                    throw new FormatException("TreeDataTemplate requires DataType and a statically typed ItemsSource Binding.");
                var binding = DrawingXamlObjectCompiler.ParseBindingExpression(children.Value);
                if (binding.Mode != "OneWay" || binding.ElementName is not null || binding.RelativeSource is not null || binding.Converter is not null || binding.HasExternalSource ||
                    !bindings.Sources.TryGetValue(binding.Path, out var source) || source.ValueKind != DrawingCssValueKind.Object)
                    throw new FormatException("TreeDataTemplate.ItemsSource requires a direct OneWay data path without converters or external sources.");
                DrawingXamlObjectCompiler.CompileBindingArguments(children.Value, DrawingCssValueKind.Object, bindings.Sources,
                    bindings.Converters, "host", new Dictionary<string, DrawingCssValueKind?>(), targetNullable: true);
                var segments = source.Segments ?? new[] { new DrawingXamlBindingPathSegmentSymbol(source.TypeName, source.PropertyName) };
                var getter = new List<string> { $"if (item is not {segments[0].TypeName} value0) return null;" };
                for (var index = 0; index + 1 < segments.Count; index++)
                    getter.Add($"var value{index + 1} = {DrawingBindingPathSyntax.Access(segments[index], $"value{index}")}; if ((object)value{index + 1} is null) return null;");
                getter.Add($"return {DrawingBindingPathSyntax.Access(segments[^1], $"value{segments.Count - 1}")} as global::System.Collections.IEnumerable;");
                var body = string.Join(" ", getter);
                if (segments.Any(segment => segment.IndexerArgument is not null)) body = "try { " + body +
                    " } catch (global::System.Exception error) when (error is global::System.IndexOutOfRangeException or global::System.ArgumentOutOfRangeException or global::System.Collections.Generic.KeyNotFoundException) { return null; }";
                childrenArgument = ", static item => { " + body + " }";
                childrenNamesArgument = ", new string[] { " + string.Join(", ", segments.Select(segment => DrawingCssCompiler.Quote(DrawingBindingPathSyntax.Notification(segment)))) + " }";
            }
            var treeName = name + "_Tree";
            var layoutPlan = isData && !isTree && dataType is not null
                ? DrawingXamlDataTemplateLayoutCompiler.Compile(root, typeExpression, objects, properties, bindings?.Sources)
                : null;
            var generated = DrawingXamlObjectCompiler.Compile(new XDocument(root), ns, treeName, objects, properties,
                bindings?.Attached ?? new Dictionary<string, DrawingXamlAttachedPropertySymbol>(),
                bindings?.Sources ?? new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
                bindings?.Converters ?? new Dictionary<string, DrawingXamlBindingConverterSymbol>(),
                staticMembers: staticMembers, resourceFactories: factories,
                templateResourceScope: true, templateDataContext: isData);
            var type = TypeName(declaration);
            var construction = isData ? $"new {type}((item, host) => global::MicroSugar.Mxui.DrawControls.DrawingTemplateResources.Build(resources, host, scope => {treeName}.Create(item, scope)){childrenArgument}, {typeExpression}{childrenNamesArgument})" :
                $"new {type}(() => {treeName}.Create(resources))";
            var ownerConstruction = isData ? $"new {type}((item, host) => global::MicroSugar.Mxui.DrawControls.DrawingTemplateResources.Build(owner, scope => {treeName}.Create(item, scope)){childrenArgument}, {typeExpression}{childrenNamesArgument})" :
                $"new {type}(() => global::MicroSugar.Mxui.DrawControls.DrawingTemplateResources.Build(owner, scope => {treeName}.Create(scope)))";
            var rebind = isData && !isTree && dataType is not null &&
                CanRebindDisplay(root, rootType.TypeName, bindings?.Sources);
            if (layoutPlan is not null || rebind)
            {
                var members = new List<string>();
                if (layoutPlan is not null) members.Add("LayoutPlan = CreateLayoutPlan()");
                if (rebind) members.Add("CanRebindDataContext = true");
                var initializer = " { " + string.Join(", ", members) + " }";
                construction += initializer;
                ownerConstruction += initializer;
            }
            return $"// <auto-generated/>\n#nullable enable\nnamespace {ns};\n\npublic static class {name}\n{{\n" +
                // EnC updates method bodies, but does not rerun an initialized
                // static field. Build one current plan per template instance,
                // never per item, so replaced templates see the updated shape.
                (layoutPlan is null ? "" : $"    private static global::MicroSugar.Mxui.DrawControls.DrawingDataTemplateLayoutPlan CreateLayoutPlan() => {layoutPlan};\n") +
                $"    public static {type} Create() => Create(new global::MicroSugar.Mxui.DrawControls.DrawingResourceDictionary());\n" +
                $"    public static {type} Create(global::MicroSugar.Mxui.DrawControls.DrawingResourceDictionary resources) => {construction};\n" +
                $"    public static {type} Create(global::MicroSugar.Mxui.DrawControls.IDrawingElement owner) => {ownerConstruction};\n" +
                $"    public static {type} Create(global::MicroSugar.Mxui.View owner) => {ownerConstruction};\n}}\n" +
                // Embedded factories must retain nullable checking when assembled into another generated file.
                "#nullable enable\n" +
                generated[generated.IndexOf("public static class ", StringComparison.Ordinal)..] + "\n";
        }
        catch (FormatException error)
        { throw DrawingXamlObjectCompiler.WithLocation(declaration, error, "XAML", "<" + declaration.Name.LocalName + ">", DrawingCompilerDiagnostics.Template); }
    }

    private static bool CanRebindDisplay(XElement root, string rootType,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol>? sources)
    {
        // Only leaf displays with live, one-way item bindings can retain state.
        // In particular, named parts, editors, event handlers, and borrowed visuals
        // continue to get an independent factory result for each presentation.
        var button = rootType == "global::MicroSugar.Mxui.DrawControls.DrawingButton";
        if ((!button && rootType != "global::MicroSugar.Mxui.DrawControls.DrawingTextBlock") ||
            root.HasElements || !string.IsNullOrWhiteSpace(root.Value))
            return false;
        var hasBinding = false;
        foreach (var attribute in root.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
        {
            var property = attribute.Name.LocalName;
            var conditionalClass = property.StartsWith(DrawingXamlConditionalClassCompiler.Prefix, StringComparison.Ordinal);
            if (attribute.Name.Namespace != XNamespace.None ||
                !conditionalClass && (button ? property is not ("Content" or "Command" or "CommandParameter") : property != "Text"))
                return false;
            var value = attribute.Value;
            if (!value.StartsWith("{Binding", StringComparison.Ordinal))
            {
                if (value.StartsWith("{", StringComparison.Ordinal) || property == "Command") return false;
                continue;
            }
            var binding = DrawingXamlObjectCompiler.ParseBindingExpression(value);
            if (binding.Mode != "OneWay" || binding.ElementName is not null || binding.RelativeSource is not null ||
                binding.HasExternalSource || binding.Converter is not null || binding.FallbackValue is not null ||
                binding.TargetNullValue is not null || binding.StringFormat is not null ||
                sources is null || !sources.TryGetValue(binding.Path, out var source) ||
                ((property == "Content" || property == "Text") && source.ValueKind != DrawingCssValueKind.String) ||
                conditionalClass && source.ValueKind != DrawingCssValueKind.Boolean)
                return false;
            hasBinding = true;
        }
        return hasBinding;
    }
}
