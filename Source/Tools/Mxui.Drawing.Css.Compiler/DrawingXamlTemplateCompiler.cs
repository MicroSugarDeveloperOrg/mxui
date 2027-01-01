using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time compiler for a small, statically typed drawing control template.</summary>
public static class DrawingXamlTemplateCompiler
{
    private sealed class ResourceInfo(DrawingCssValueKind? scalarKind, bool isObject)
    {
        internal DrawingCssValueKind? ScalarKind { get; } = scalarKind;
        internal string? ScalarLiteral { get; set; }
        internal bool IsObject { get; } = isObject;
        internal int Uses { get; set; }
        internal string? Variable { get; set; }
        internal XElement? FactoryElement { get; set; }
        internal IReadOnlyDictionary<string, ResourceInfo>? FactoryResources { get; set; }
    }

    public const string XmlNamespace = "urn:mxui:drawing-template";
    private static readonly XNamespace TemplateNs = XmlNamespace;
    private static readonly XNamespace DrawingNs = DrawingXamlObjectCompiler.XmlNamespace;
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    public static string Compile(string xaml, string namespaceName, string className,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol>? attachedProperties = null,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol>? bindingSources = null,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol>? bindingConverters = null,
        IReadOnlyDictionary<string, DrawingXamlBorrowedObjectSymbol>? borrowedObjects = null,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers = null,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? resourceFactories = null,
        IReadOnlyDictionary<string, DrawingEffectSymbol>? effects = null,
        IReadOnlyDictionary<string, bool>? knownModes = null)
    {
        using var effectScope = DrawingEffectSymbolScope.Enter(effects);
        ArgumentNullException.ThrowIfNull(xaml);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(properties);
        attachedProperties ??= new Dictionary<string, DrawingXamlAttachedPropertySymbol>();
        bindingSources ??= new Dictionary<string, DrawingXamlBindingSourceSymbol>();
        bindingConverters ??= new Dictionary<string, DrawingXamlBindingConverterSymbol>();
        borrowedObjects ??= new Dictionary<string, DrawingXamlBorrowedObjectSymbol>();
        DrawingCssCompiler.ValidateFactoryName(namespaceName, className);
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xaml), new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException error)
        {
            throw DrawingCompilerDiagnostics.WithCode(
                new FormatException("Invalid drawing template XAML.", error), DrawingCompilerDiagnostics.Syntax);
        }

        return Compile(document, namespaceName, className, objects, properties, attachedProperties,
            bindingSources, bindingConverters, borrowedObjects, staticMembers, resourceFactories, knownModes);
    }

    internal static string Compile(XDocument document, string namespaceName, string className,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        IReadOnlyDictionary<string, DrawingXamlBorrowedObjectSymbol>? borrowedObjects = null,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers = null,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? resourceFactories = null,
        IReadOnlyDictionary<string, bool>? knownModes = null)
    {
        using var transitionScope = DrawingXamlTransitionCompiler.Enter(properties,
            objects.ToDictionary(entry => entry.Key, entry => entry.Value.TypeName));
        resourceFactories = DrawingXamlDataTemplateCompiler.Prepare(document, namespaceName, className,
            objects, properties, staticMembers, resourceFactories, out var dataDeclarations);
        var nestedDeclarations = new StringBuilder();
        DrawingXamlInlineThemeCompiler.PrepareControlProperties(document, namespaceName, className, objects, (template, name) =>
        {
            var code = Compile(new XDocument(template), namespaceName, name, objects, properties, attachedProperties,
                bindingSources, bindingConverters, staticMembers: staticMembers, resourceFactories: resourceFactories);
            nestedDeclarations.AppendLine(code[code.IndexOf("public static class ", StringComparison.Ordinal)..]);
        });
        using var staticScope = DrawingXamlStaticMemberScope.Enter(staticMembers);
        using var resourceScope = DrawingXamlFactoryResource.Enter(resourceFactories);
        ArgumentNullException.ThrowIfNull(document);
        DrawingXamlObjectCompiler.NormalizeNames(document, objects, inferStyleId: true);
        DrawingCssCompiler.ValidateFactoryName(namespaceName, className);

        var root = document.Root;
        if (root is null)
            throw DrawingCompilerDiagnostics.WithCode(
                new FormatException("ControlTemplate requires a root element."), DrawingCompilerDiagnostics.Template);
        if (root.Name != TemplateNs + "ControlTemplate" ||
            root.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration &&
                attribute.Name != "TargetType" && attribute.Name != "DeferUntilVisible") ||
            root.Attribute("TargetType") is not { } targetAttribute ||
            root.Elements().Count() != 1 || HasText(root))
            throw DrawingXamlObjectCompiler.WithLocation(root,
                new FormatException("ControlTemplate requires TargetType and exactly one visual root."),
                "XAML", "<ControlTemplate>", DrawingCompilerDiagnostics.Template);
        var deferUntilVisible = false;
        if (root.Attribute("DeferUntilVisible") is { } loading &&
            !bool.TryParse(loading.Value, out deferUntilVisible))
            throw DrawingXamlObjectCompiler.WithLocation(loading,
                new FormatException("ControlTemplate.DeferUntilVisible requires True or False."),
                "XAML", "<ControlTemplate>.DeferUntilVisible", DrawingCompilerDiagnostics.Template);
        if (!TryResolveTarget(root, targetAttribute.Value, objects, out var target) ||
            !DrawingCssCompiler.IsValidQualifiedType(target.TypeName))
            throw DrawingXamlObjectCompiler.WithLocation(targetAttribute,
                new FormatException($"Unknown template target type: '{targetAttribute.Value}'."),
                "XAML", "<ControlTemplate>.TargetType", DrawingCompilerDiagnostics.Template);
        RenameAliasedParts(root.Elements().Single(), target);

        borrowedObjects ??=new Dictionary<string, DrawingXamlBorrowedObjectSymbol>();
        var borrowed = new SortedDictionary<string, DrawingXamlBorrowedObjectSymbol>(StringComparer.Ordinal);
        var blueprintBorrowed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var section in root.Descendants())
        {
            if (!section.Name.LocalName.Contains('.', StringComparison.Ordinal)) continue;
            IReadOnlyList<string> keys;
            try { keys = DrawingXamlObjectCompiler.GetBorrowedObjectKeys(section); }
            catch (FormatException error)
            {
                throw DrawingXamlObjectCompiler.WithLocation(section, error, "XAML", $"<{section.Name.LocalName}>",
                    DrawingCompilerDiagnostics.Template);
            }
            foreach (var key in keys)
            {
                if (!borrowedObjects.TryGetValue(key, out var symbol) ||
                    !DrawingCssCompiler.IsValidQualifiedType(symbol.TypeName) || !borrowed.TryAdd(key, symbol))
                    throw DrawingXamlObjectCompiler.WithLocation(section,
                        new FormatException($"Unknown, invalid, or reused template borrowed object: '{key}'."),
                        "XAML", $"<{section.Name.LocalName}>", DrawingCompilerDiagnostics.Template);
                if (section.Ancestors().Any(ancestor => ancestor.Attribute(XamlNs + "Shared")?.Value == "False"))
                    blueprintBorrowed.Add(key);
            }
        }

        var factory = new List<string>();
        var initialize = new TemplateInitialization();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var nodeCount = 0;
        var ownedCount = 0;
        var presenterCount = 0;
        var objectResources = new List<ResourceInfo>();
        var visualNames = CollectTemplateVisualNameSymbols(root.Elements().Single(), objects);
        CompileNode(root.Elements().Single(), null, 0, target, objects, properties, attachedProperties, bindingSources, bindingConverters,
            visualNames, new Dictionary<string, ResourceInfo>(StringComparer.Ordinal), objectResources,
            factory, initialize, names, ref nodeCount, ref ownedCount, ref presenterCount);
        ValidateParts(root, target, visualNames, names, knownModes);
        var source = new StringBuilder("// <auto-generated />\n#nullable enable\nnamespace ").Append(namespaceName)
            .Append(";\n\npublic static class ").Append(className)
            .Append("\n{\n    public static global::MicroSugar.Mxui.DrawControls.DrawingControlTemplate Create(");
        source.Append(string.Join(", ", borrowed.Select(pair =>
            "global::System.Func<" + target.TypeName + ", " + pair.Value.TypeName + "> provide_" + pair.Key)));
        source.Append(")\n    {\n");
        foreach (var key in borrowed.Keys)
            source.Append("        global::System.ArgumentNullException.ThrowIfNull(provide_").Append(key).Append(");\n");
        source.Append("        return")
            .Append(" new global::MicroSugar.Mxui.DrawControls.DrawingControlTemplate(owner =>\n        {\n");
        source.Append("            if (owner is not ").Append(target.TypeName)
            .Append(") throw new global::System.InvalidOperationException(\"Template target type mismatch.\");\n");
        source.Append("            var created = new global::System.Collections.Generic.List<global::MicroSugar.Mxui.DrawControls.IDrawingElement>(").Append(nodeCount).Append(");\n")
            .Append("            try\n            {\n");
        DrawingFactoryPhaseEmitter.Begin(source, "                ", namespaceName + "." + className + ".Create");
        DrawingFactoryPhaseEmitter.Append(source, factory, "                ");
        source.Append("                return node0;\n            }\n")
            .Append("            catch (global::System.Exception buildError)\n            {\n")
            .Append("                var errors = new global::System.Collections.Generic.List<global::System.Exception> { buildError };\n")
            .Append("                for (var i = created.Count - 1; i >= 0; i--)\n")
            .Append("                    try { created[i].Dispose(); } catch (global::System.Exception cleanupError) { errors.Add(cleanupError); }\n")
            .Append("                if (errors.Count > 1) throw new global::System.AggregateException(errors);\n")
            .Append("                throw;\n            }\n        }, context =>\n        {\n");
        DrawingFactoryPhaseEmitter.Begin(source, "            ", namespaceName + "." + className + ".Initialize");
        if (initialize.Any(line => line.Contains("(typedOwner)", StringComparison.Ordinal)))
            source.Append("            var typedOwner = (").Append(target.TypeName).Append(")context.Owner;\n");
        foreach (var key in borrowed.Keys)
        {
            if (blueprintBorrowed.Contains(key)) continue;
            source.Append("            var borrowed_").Append(key).Append(" = provide_").Append(key)
                .Append("((").Append(target.TypeName).Append(")context.Owner) ?? throw new global::System.InvalidOperationException(")
                .Append(DrawingCssCompiler.Quote($"Template borrowed object provider '{key}' returned null."))
                .Append(");\n");
        }
        DrawingFactoryPhaseEmitter.Append(source, initialize.Concat(initialize.InlineBindings), "            ");
        source.Append("        }");
        if (DrawingTemplateCodeDependencies.Assemblies is { } dependencies)
            source.Append("\n#if DEBUG\n        , typeof(").Append(className).Append("), new string[] { ")
                .Append(string.Join(", ", dependencies.Select(DrawingCssCompiler.Quote))).Append(" }\n#endif\n        ");
        source.Append(")");
        var layout = borrowed.Count == 0 ? DrawingXamlDataTemplateLayoutCompiler.CompileControl(
            root.Elements().Single(), target, objects, properties) : null;
        var options = new List<string>();
        if (deferUntilVisible) options.Add("DeferUntilVisible = true");
        if (layout is not null) options.Add("LayoutPlan = CreateLayoutPlan()");
        if (options.Count != 0) source.Append(" { ").Append(string.Join(", ", options)).Append(" }");
        source.Append(";\n    }\n");
        if (layout is not null) source.Append("    private static global::MicroSugar.Mxui.DrawControls.DrawingDataTemplateLayoutPlan CreateLayoutPlan() => ")
            .Append(layout).Append(";\n");
        return source.Append("}\n").ToString() + dataDeclarations + nestedDeclarations;
    }

    /// <summary>Avalonia part names (x:Name="PART_LineUpButton") become the declared Mxui part names at build
    /// time; a template naming both the alias and the Mxui part reports a duplicate x:Name.</summary>
    private static void RenameAliasedParts(XElement visualRoot, DrawingXamlObjectSymbol target)
    {
        if (target.TemplateParts is not { } parts || !parts.Any(part => part.Alias is not null)) return;
        var aliases = parts.Where(part => part.Alias is not null).ToDictionary(part => part.Alias!, part => part.Name, StringComparer.Ordinal);
        foreach (var element in visualRoot.DescendantsAndSelf())
        {
            if (element.Attribute(XamlNs + "Name") is not { } name || !aliases.TryGetValue(name.Value, out var mxui) ||
                element.Ancestors().Any(ancestor => ancestor.Name.LocalName.EndsWith(".Resources", StringComparison.Ordinal))) continue;
            // Discovery mirrors x:Name into StyleId for #id selectors; keep both on the Mxui name.
            if (element.Attribute("StyleId") is { } styleId && styleId.Value == name.Value) styleId.Value = mxui;
            name.Value = mxui;
        }
    }

    private static void ValidateParts(XElement root, DrawingXamlObjectSymbol target,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> visualNames, HashSet<string> registeredNames,
        IReadOnlyDictionary<string, bool>? knownModes)
    {
        if (target.TemplateParts is null) return;
        foreach (var part in target.TemplateParts)
        {
            var required = part.Requirement == "Required" || part.Requirement == "Conditional" &&
                part.RequiredWhen is not null && knownModes?.TryGetValue(part.RequiredWhen, out var enabled) == true && enabled;
            if (!registeredNames.Contains(part.Name) || !visualNames.TryGetValue(part.Name, out var actual))
            {
                if (required) Fail($"Required template part '{part.Name}' is missing; expected {Expected(part)}.");
                continue;
            }
            // Hand-written legacy symbol tables without ancestry metadata cannot prove incompatibility.
            // Runtime validation still applies; discovered source/reference symbols have complete ancestry.
            if (actual.TypeName != part.TypeName && actual.TypeName != part.CompatibleTypeName && actual.AssignableTypes is not null &&
                !actual.AssignableTypes.Contains(part.TypeName) && (part.CompatibleTypeName is null || !actual.AssignableTypes.Contains(part.CompatibleTypeName)))
                Fail($"Template part '{part.Name}' has type '{actual.TypeName}'; expected {Expected(part)}.");
        }
        static string Expected(DrawingXamlTemplatePartSymbol part) => $"'{part.TypeName}'" +
            (part.CompatibleTypeName is null ? "" : $" or compatibility type '{part.CompatibleTypeName}'");
        void Fail(string message) => throw DrawingXamlObjectCompiler.WithLocation(root,
            new FormatException(message), "XAML", "<ControlTemplate>", DrawingCompilerDiagnostics.Template);
    }

    internal static bool TryResolveTarget(XElement root, string value,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        out DrawingXamlObjectSymbol symbol)
    {
        value = DrawingXamlInlineThemeCompiler.TypeToken(value.Trim());
        var colon = value.IndexOf(':');
        if (colon < 0) return objects.TryGetValue(value, out symbol!);
        if (colon == 0 || colon == value.Length - 1 || colon != value.LastIndexOf(':'))
        {
            symbol = null!;
            return false;
        }
        var ns = root.GetNamespaceOfPrefix(value[..colon]);
        if (ns is null)
        {
            symbol = null!;
            return false;
        }
        return DrawingXamlObjectCompiler.TryResolveObject(ns + value[(colon + 1)..], objects, out symbol!);
    }

    private static IReadOnlyDictionary<string, DrawingXamlObjectSymbol> CollectTemplateVisualNameSymbols(
        XElement root, IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects)
    {
        var names = new Dictionary<string, DrawingXamlObjectSymbol>(StringComparer.Ordinal);
        foreach (var candidate in root.DescendantsAndSelf())
        {
            if (candidate.Ancestors().Any(ancestor => ancestor.Name.LocalName.EndsWith(".Resources", StringComparison.Ordinal)) ||
                candidate.Attribute(XamlNs + "Name") is not { } attribute ||
                !DrawingXamlObjectCompiler.TryResolveObject(candidate.Name, objects, out var symbol)) continue;
            if (!names.TryAdd(attribute.Value, symbol))
                throw DrawingXamlObjectCompiler.WithLocation(attribute,
                    new FormatException($"Duplicate template x:Name: '{attribute.Value}'."),
                    "XAML", $"<{candidate.Name.LocalName}>.x:Name", DrawingCompilerDiagnostics.Template);
        }
        return names;
    }

    private sealed class TemplateInitialization : List<string>
    {
        public List<string> InlineBindings { get; } = new();
    }

    private static void CompileNode(XElement element, (int Id, DrawingXamlObjectSymbol Symbol)? parent,
        int childIndex, DrawingXamlObjectSymbol target,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> visualNames,
        IReadOnlyDictionary<string, ResourceInfo> inheritedResources, List<ResourceInfo> objectResources,
        List<string> factory, TemplateInitialization initialize, HashSet<string> names,
        ref int nodeCount, ref int ownedCount, ref int presenterCount)
    {
        try
        {
            CompileNodeCore(element, parent, childIndex, target, objects, properties, attachedProperties,
                bindingSources, bindingConverters, visualNames, inheritedResources, objectResources, factory, initialize,
                names, ref nodeCount, ref ownedCount, ref presenterCount);
        }
        catch (FormatException error)
        {
            if (DrawingXamlObjectCompiler.IsLocated(error)) throw;
            throw DrawingXamlObjectCompiler.WithLocation(element, error, "XAML", $"<{element.Name.LocalName}>",
                DrawingCompilerDiagnostics.Template);
        }
    }

    private static void CompileNodeCore(XElement element, (int Id, DrawingXamlObjectSymbol Symbol)? parent,
        int childIndex, DrawingXamlObjectSymbol target,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> visualNames,
        IReadOnlyDictionary<string, ResourceInfo> inheritedResources, List<ResourceInfo> objectResources,
        List<string> factory, TemplateInitialization initialize, HashSet<string> names,
        ref int nodeCount, ref int ownedCount, ref int presenterCount)
    {
        if (!DrawingXamlObjectCompiler.TryResolveObject(element.Name, objects, out var symbol) ||
            !DrawingCssCompiler.IsValidQualifiedType(symbol.TypeName))
            throw new FormatException($"Unknown template element: '{element.Name}'.");
        properties = DrawingCompilerProperties.ForOwner(properties, symbol.TypeName);
        var contentPropertyName = DrawingXamlObjectCompiler.GetContentPropertyName(symbol);
        var inlines = DrawingXamlInlineCompiler.IsTextBlock(symbol) ? DrawingXamlInlineCompiler.Extract(element) : Array.Empty<XNode>();
        if (HasText(element)) throw new FormatException("Template text content is not supported.");
        var id = nodeCount++;
        var variable = $"node{id}";
        factory.Add($"var {variable} = new {symbol.TypeName}();");
        factory.Add(DrawingSourceEmitter.Xml(variable, element));
        factory.Add($"created.Add({variable});");
        if (parent is not null)
        {
            if (parent.Value.Symbol.ClrContent)
            {
                var member = DrawingXamlObjectCompiler.GetContentPropertyName(parent.Value.Symbol);
                factory.Add($"node{parent.Value.Id}.{member} = {variable};");
                initialize.Add($"var {variable} = ({symbol.TypeName})node{parent.Value.Id}.{member}!;");
            }
            else if (parent.Value.Symbol.ContentKind == DrawingXamlContentKind.Content &&
                DrawingXamlObjectCompiler.GetContentPropertyName(parent.Value.Symbol) == "Child" &&
                parent.Value.Symbol.ContentPropertyField?.EndsWith(".ChildProperty", StringComparison.Ordinal) == true)
            {
                factory.Add($"node{parent.Value.Id}.SetValue({parent.Value.Symbol.ContentPropertyField}, {variable});");
                initialize.Add($"var {variable} = ({symbol.TypeName})node{parent.Value.Id}.GetValue({parent.Value.Symbol.ContentPropertyField})!;");
            }
            else
            {
                var collection = DrawingXamlObjectCompiler.GetContentPropertyName(parent.Value.Symbol);
                factory.Add($"node{parent.Value.Id}.{collection}.Add({variable});");
                initialize.Add($"var {variable} = ({symbol.TypeName})node{parent.Value.Id}.{collection}[{childIndex}];");
            }
        }
        else initialize.Add($"var {variable} = ({symbol.TypeName})context.Root;");
        if (inlines.Count != 0)
            DrawingXamlInlineCompiler.Compile(inlines, variable, initialize, ref ownedCount, bindingSources, bindingConverters, deferred: initialize.InlineBindings);

        var resources = inheritedResources.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var sections = element.Elements().Where(child =>
            child.Name == element.Name.Namespace + (element.Name.LocalName + ".Resources")).ToArray();
        if (sections.Length > 1) throw new FormatException("Duplicate template Resources property element.");
        if (sections.Length == 1)
        {
            var section = sections[0];
            if (section.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration) || HasText(section))
                throw DrawingXamlObjectCompiler.WithLocation(section,
                    new FormatException("Template Resources accepts only keyed scalar entries."),
                    "XAML", $"<{section.Name.LocalName}>", DrawingCompilerDiagnostics.Resource);
            var localKeys = new HashSet<string>(StringComparer.Ordinal);
            var entries = section.Elements().ToArray();
            if (entries.Length == 1 && entries[0].Name.LocalName == "ResourceDictionary")
            {
                if (entries[0].Attributes().Any(a => !a.IsNamespaceDeclaration) || HasText(entries[0]))
                    throw new FormatException("A template ResourceDictionary accepts only keyed entries.");
                entries = entries[0].Elements().ToArray();
            }
            foreach (var entry in entries)
            {
                try
                {
                if (DrawingXamlFactoryResource.TryCompile(entry, objects, out var factoryResource, variable + ".Resources", variable))
                {
                    if (!localKeys.Add(factoryResource.Identity))
                        throw new FormatException("Duplicate template factory resource key.");
                    var captured = $"factoryResource{id}_{localKeys.Count}";
                    initialize.Add($"var {captured} = {factoryResource.ValueExpression};");
                    initialize.Add($"context.AddResource({variable}, {factoryResource.KeyExpression}, {captured});");
                    resources[factoryResource.Identity] = new ResourceInfo(DrawingCssValueKind.Object, false) { ScalarLiteral = captured };
                    continue;
                }
                var isBrush = DrawingXamlBrushCompiler.IsBrushElement(entry);
                var kind = isBrush ? DrawingCssValueKind.Brush :
                    DrawingXamlObjectCompiler.TryResourceKind(entry.Name, out var resourceKind)
                        ? resourceKind : (DrawingCssValueKind?)null;
                if (entry.Attribute(XamlNs + "Key") is not { } keyAttribute)
                    throw new FormatException("A template resource needs a unique x:Key and scalar value.");
                var resourceKey = DrawingXamlResourceKeys.Compile(keyAttribute.Value, entry);
                if (!localKeys.Add(resourceKey.Identity)) throw new FormatException("Duplicate template resource key.");
                if (kind is DrawingCssValueKind scalarKind)
                {
                    string literal;
                    if (isBrush) literal = DrawingXamlBrushCompiler.Compile(entry, allowKey: true);
                    else if (DrawingXamlGridCompiler.TryCollectionResource(entry, out _, out var tracks)) literal = tracks;
                    else if (DrawingClrValueScope.IsCustom(scalarKind)) literal = DrawingClrValueScope.Element(entry, allowKey: true);
                    else
                    {
                        literal = DrawingXamlValueCompiler.Element(entry, scalarKind, allowKey: true);
                    }
                    var captured = $"scalarResource{id}_{localKeys.Count}";
                    initialize.Add($"{(literal == "null" ? "object?" : "var")} {captured} = {literal};");
                    resources[resourceKey.Identity] = new ResourceInfo(scalarKind, false) { ScalarLiteral = captured };
                    initialize.Add($"context.AddResource({variable}, {resourceKey.Expression}, {captured});");
                }
                else
                {
                    var info = new ResourceInfo(null, true);
                    var shared = entry.Attribute(XamlNs + "Shared")?.Value;
                    if (shared is not null && shared is not ("True" or "False"))
                        throw new FormatException("x:Shared must be True or False.");
                    if (shared == "False")
                    {
                        info.FactoryElement = entry;
                        var declarationResources = resources.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                        foreach (var dependency in DrawingXamlResourceKeys.StaticReferences(entry))
                        {
                            if (declarationResources.ContainsKey(dependency.Identity)) continue;
                            var captured = $"blueprintResource{id}_{localKeys.Count}_{declarationResources.Count}";
                            initialize.Add($"var {captured} = global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ResolveStatic({variable}, {dependency.Expression}, typeof(object));");
                            declarationResources[dependency.Identity] = new ResourceInfo(null, false) { ScalarLiteral = captured };
                        }
                        info.FactoryResources = declarationResources;
                        var validation = new TemplateInitialization();
                        var validationCount = 0;
                        _ = CompileOwnedObject(entry, objects, properties, info.FactoryResources,
                            validation, ref validationCount, null, null, bindingSources, bindingConverters, target, factoryClone: true);
                    }
                    resources[resourceKey.Identity] = info;
                    objectResources.Add(info);
                    if (shared != "False")
                        info.Variable = CompileOwnedObject(entry, objects, properties, resources,
                            initialize, ref ownedCount, variable, resourceKey.Expression, bindingSources, bindingConverters, target);
                }
                }
                catch (FormatException error)
                {
                    if (DrawingXamlObjectCompiler.IsLocated(error)) throw;
                    throw DrawingXamlObjectCompiler.WithLocation(entry, error, "XAML", $"<{entry.Name.LocalName}>",
                        DrawingCompilerDiagnostics.Resource);
                }
            }
        }

        var seenProperties = new HashSet<string>(StringComparer.Ordinal);
        foreach (var attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration) continue;
            if (attribute.Name == XamlNs + "Name")
            {
                if (!DrawingCssCompiler.IsValidIdentifier(attribute.Value) || !names.Add(attribute.Value))
                    throw new FormatException($"Invalid or duplicate template x:Name: '{attribute.Value}'.");
                initialize.Add($"context.RegisterName({DrawingCssCompiler.Quote(attribute.Value)}, {variable});");
                continue;
            }
            if (attribute.Name.LocalName is "DisplayMemberPath" or "DisplayMemberBinding" &&
                DrawingXamlObjectCompiler.TryDisplayMember(attribute, variable, initialize, bindingSources, bindingConverters,
                    resources.ToDictionary(item => item.Key, item => item.Value.ScalarKind, StringComparer.Ordinal))) continue;
            if (attribute.Name.LocalName.StartsWith("Classes.", StringComparison.Ordinal) &&
                DrawingXamlConditionalClassCompiler.TryAttribute(element, attribute, symbol, variable, initialize, true,
                    bindingSources, bindingConverters, resources.ToDictionary(item => item.Key, item => item.Value.ScalarKind, StringComparer.Ordinal)))
                continue;
            if (DrawingXamlGridCompiler.TryAttribute(attribute, symbol.TypeName, variable, seenProperties, initialize)) continue;
            DrawingXamlObjectCompiler.ResolveAttachedAttribute(attribute, objects, attachedProperties);
            DrawingXamlObjectCompiler.CompileXamlProperty(attribute, element.Name.LocalName,
                attribute.Name.LocalName, attribute.Value,
                () => CompileProperty(variable, element.Name.LocalName, symbol, attribute.Name.LocalName,
                    attribute.Value, target, objects, properties, attachedProperties, bindingSources, bindingConverters,
                    visualNames, resources, seenProperties, initialize, element));
        }

        var children = new List<XElement>();
        var contentSet = false;
        foreach (var child in element.Elements())
        {
            if (sections.Length == 1 && ReferenceEquals(child, sections[0])) continue;
            if (DrawingXamlMultiBindingCompiler.TryCompileProperty(child, element, symbol, properties, seenProperties,
                variable, initialize, bindingSources, bindingConverters, objects, visualNames, target)) continue;
            if (DrawingXamlDataTemplateCompiler.TryCollection(child, element, variable, seenProperties, initialize)) continue;
            if (child.Annotation<DrawingXamlInlineThemeCompiler.InlineControlTemplate>() is { } inlineControl)
            {
                if (!seenProperties.Add("Template")) throw new FormatException("Duplicate Template property.");
                initialize.Add($"context.Set({variable}, global::MicroSugar.Mxui.DrawControls.DrawingTemplatedControl.TemplateProperty, {inlineControl.Factory}());");
                continue;
            }
            if (child.Annotation<DrawingXamlDataTemplateCompiler.CompiledProperty>() is { } dataProperty)
            {
                if (!symbol.Properties.Contains(dataProperty.Name) || !properties.TryGetValue(dataProperty.Name, out var field) ||
                    field.ValueKind != dataProperty.Kind || !seenProperties.Add(dataProperty.Name))
                    throw new FormatException("Invalid or duplicate template property: " + dataProperty.Name);
                initialize.Add($"context.Set({variable}, {field.ForOwner(symbol.TypeName).FieldName}, {dataProperty.Factory}({variable}));");
                continue;
            }
            if (DrawingXamlInputBindingCompiler.TrySection(child, element, variable, seenProperties, initialize, bindingSources, bindingConverters,
                    ownerSymbol: symbol, templateTargetSymbol: target, namedObjects: visualNames, objects: objects, properties: properties,
                    resourceKinds: resources.ToDictionary(item => item.Key, item => item.Value.ScalarKind, StringComparer.Ordinal))) continue;
            var treeVisualOwned=ownedCount;
            if (DrawingXamlTreeDataGridCompiler.TrySection(child, element, symbol, variable, seenProperties, initialize, bindingSources, fallbackHost: "context.Owner", bindingConverters: bindingConverters,registerName:(name,value)=>{if(!names.Add(name))throw new FormatException("Duplicate column name.");initialize.Add($"context.RegisterName({DrawingCssCompiler.Quote(name)}, {value});");},compileVisual:visual=>CompileOwnedObject(visual,objects,properties,resources,initialize,ref treeVisualOwned,null,null,bindingSources,bindingConverters,target))){ownedCount=treeVisualOwned;continue;}
            if (DrawingXamlDataGridCompiler.TrySection(child, element, symbol, variable, seenProperties, initialize, bindingSources,
                    compileMarkup: (column, field, value, scope) =>
                        DrawingXamlObjectCompiler.CompileTemplateColumnValue(column, symbol, field, value, scope, objects,
                            properties, bindingSources, bindingConverters,
                            resources.ToDictionary(item => item.Key, item => item.Value.ScalarKind, StringComparer.Ordinal), initialize))) continue;
            if (DrawingXamlGridCompiler.TrySection(child, element, symbol.TypeName, variable, seenProperties, initialize, bindingSources, bindingConverters)) continue;
            if (symbol.ContentKind == DrawingXamlContentKind.Children &&
                child.Name == element.Name.Namespace + (element.Name.LocalName + "." + contentPropertyName))
            {
                children.Add(child);
                continue;
            }
            if (symbol.ContentKind == DrawingXamlContentKind.Content &&
                child.Name == element.Name.Namespace + (element.Name.LocalName + "." + contentPropertyName))
            {
                if (contentSet) throw new FormatException("Duplicate template Content property element.");
                contentSet = true;
                if (child.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration) ||
                    !symbol.ClrContent && (string.IsNullOrWhiteSpace(symbol.ContentPropertyField) ||
                    !DrawingCssCompiler.IsValidQualifiedType(symbol.ContentPropertyField)))
                    throw new FormatException("Object Content requires a registered Content property field.");
                var values = child.Elements().ToArray();
                if (values.Length == 1 && !HasText(child))
                {
                    if ((DrawingXamlObjectCompiler.TryResourceKind(values[0].Name, out _) ||
                        DrawingXamlBrushCompiler.IsBrushElement(values[0]) ||
                        values[0].Name == XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Null") &&
                        DrawingXamlValueCompiler.TryDrawingProperty(child, element, symbol, properties, seenProperties,
                            out var contentValueProperty, out var contentValueExpression))
                    {
                        initialize.Add($"context.Set({variable}, {contentValueProperty.FieldName}, {contentValueExpression});");
                        continue;
                    }
                    if (symbol.ClrContent || contentPropertyName == "Child" && symbol.ContentPropertyField!.EndsWith(".ChildProperty", StringComparison.Ordinal))
                    {
                        CompileNode(values[0], (id, symbol), 0, target, objects, properties, attachedProperties, bindingSources, bindingConverters,
                            visualNames, resources, objectResources, factory, initialize, names, ref nodeCount, ref ownedCount, ref presenterCount);
                        continue;
                    }
                    var item = CompileOwnedObject(values[0], objects, properties, resources, initialize,
                        ref ownedCount, null, null, bindingSources, bindingConverters, target);
                    initialize.Add(SetContent(variable, symbol, item, template: true));
                }
                else if (values.Length == 0)
                {
                    if (child.Value.Trim() == "{x:Null}")
                    {
                        if (!symbol.ContentNullable)
                            throw new FormatException("x:Null requires a nullable Content property.");
                        initialize.Add(SetContent(variable, symbol, "null", template: true));
                        continue;
                    }
                    if (DrawingXamlObjectCompiler.GetBorrowedObjectKey(child) is { } borrowedKey)
                    {
                        initialize.Add(SetContent(variable, symbol, $"borrowed_{borrowedKey}", template: true));
                        continue;
                    }
                    var value = child.Value.Trim();
                    const string prefix = "{StaticResource ";
                    if (!value.StartsWith(prefix, StringComparison.Ordinal) || !value.EndsWith("}", StringComparison.Ordinal))
                        throw new FormatException("Template object Content supports only an inline drawing object, StaticResource, or BorrowedObject.");
                    var key = DrawingXamlResourceKeys.Reference(value, child);
                    if (!resources.TryGetValue(key.Identity, out var info) || !info.IsObject)
                        throw new FormatException($"Unknown template object resource: '{key}'.");
                    if (symbol.ClrContent || info.FactoryElement is not null)
                    {
                        var item = UseObjectResource(info, child, objects, properties, bindingSources, bindingConverters, target, initialize, ref ownedCount);
                        initialize.Add(SetContent(variable, symbol, item, template: true));
                    }
                    else
                    {
                        ConsumeObjectResource(info, child);
                        initialize.Add($"context.SetResource({variable}, {symbol.ContentPropertyField}, {key.Expression});");
                    }
                }
                else throw new FormatException("Template object Content requires one drawing object.");
                continue;
            }
            if (child.Name.Namespace == element.Name.Namespace && child.Name.LocalName.Contains('.'))
            {
                if (DrawingXamlObjectCompiler.TryBeginObjectProperty(child, element, symbol,
                    seenProperties, out var objectProperty))
                {
                    if (DrawingXamlObjectCompiler.GetBorrowedObjectKey(child) is { } borrowedKey)
                    {
                        initialize.Add($"{variable}.{objectProperty.MemberName} = borrowed_{borrowedKey};");
                        continue;
                    }
                    var (entry, key, isNull) = DrawingXamlObjectCompiler.ReadObjectPropertyValue(child, objectProperty);
                    string item;
                    if (isNull) item = "null";
                    else if (key is not null)
                    {
                        if (!resources.TryGetValue(key, out var info) || !info.IsObject)
                            throw new FormatException($"Unknown template object property resource: '{key}'.");
                        item = UseObjectResource(info, child, objects, properties, bindingSources, bindingConverters, target, initialize, ref ownedCount);
                    }
                    else item = CompileOwnedObject(entry!, objects, properties, resources, initialize,
                        ref ownedCount, null, null, bindingSources, bindingConverters, target);
                    initialize.Add($"{variable}.{objectProperty.MemberName} = {item};");
                    continue;
                }
                if (DrawingXamlObjectCompiler.TryBeginObjectCollection(child, element, symbol,
                    seenProperties, out var objectCollection))
                {
                    try
                    {
                        foreach (var entry in DrawingXamlObjectCompiler.ReadObjectCollectionItems(child))
                        {
                            string item;
                            if (entry.Element is { } inline)
                                item = CompileOwnedObject(inline, objects, properties, resources, initialize,
                                    ref ownedCount, null, null, bindingSources, bindingConverters, target);
                            else if (entry.ResourceKey is { } key)
                            {
                                if (!resources.TryGetValue(key, out var info) || !info.IsObject)
                                    throw new FormatException($"Unknown template object collection resource: '{key}'.");
                                item = UseObjectResource(info, child, objects, properties, bindingSources, bindingConverters, target, initialize, ref ownedCount);
                            }
                            else item = "borrowed_" + entry.BorrowedKey;
                            initialize.Add($"{variable}.{objectCollection.MemberName}.Add({item});");
                        }
                    }
                    catch (FormatException error)
                    {
                        throw DrawingXamlObjectCompiler.WithLocation(child, error, "XAML", $"<{child.Name.LocalName}>",
                            DrawingCompilerDiagnostics.Template);
                    }
                    continue;
                }
                if (DrawingXamlObjectCompiler.CompileScalarCollection(child, element, symbol,
                    variable, seenProperties, initialize)) continue;
                if (DrawingXamlValueCompiler.TryDrawingProperty(child, element, symbol, properties, seenProperties,
                    out var valueProperty, out var valueExpression))
                {
                    initialize.Add($"context.Set({variable}, {valueProperty.FieldName}, {valueExpression});");
                    continue;
                }
                if (DrawingXamlBrushCompiler.TryCompileProperty(child, element, symbol, properties,
                    seenProperties, out var brushProperty, out var brushExpression))
                {
                    initialize.Add($"context.Set({variable}, {brushProperty.FieldName}, {brushExpression});");
                    continue;
                }
                if (child.HasElements || child.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
                    throw new FormatException($"Template property element '{child.Name.LocalName}' must be scalar.");
                var value = child.Value.Trim();
                DrawingXamlObjectCompiler.CompileXamlProperty(child, element.Name.LocalName,
                    child.Name.LocalName, value,
                    () => CompileProperty(variable, element.Name.LocalName, symbol, child.Name.LocalName,
                        value, target, objects, properties, attachedProperties, bindingSources, bindingConverters,
                        visualNames, resources, seenProperties, initialize, element));
            }
            else children.Add(child);
        }
        children = DrawingXamlObjectCompiler.ExpandChildrenProperty(element, symbol.ContentKind, children, contentPropertyName).ToList();

        if (symbol.TypeName.EndsWith(".DrawingContentPresenter", StringComparison.Ordinal) &&
            !element.Attributes().Any(a => a.Name.LocalName is "Content" or "ContentTemplate") &&
            !element.Elements().Any(e => e.Name.LocalName is "DrawingContentPresenter.Content" or "DrawingContentPresenter.ContentTemplate"))
        {
            if (target.ContentKind != DrawingXamlContentKind.Content)
                throw new FormatException("ContentPresenter requires a content-control target.");
            if (++presenterCount > 1)
                throw new FormatException("A control template supports only one ContentPresenter.");
            initialize.Add($"context.PresentContent({variable});");
        }
        if (contentSet && children.Count != 0)
            throw new FormatException("Explicit and implicit template Content cannot be combined.");
        if (symbol.ContentKind == DrawingXamlContentKind.Content && children.Count == 1)
        {
            if (!symbol.ClrContent && (string.IsNullOrWhiteSpace(symbol.ContentPropertyField) ||
                !DrawingCssCompiler.IsValidQualifiedType(symbol.ContentPropertyField)))
                throw new FormatException("Implicit template Content requires a registered property field.");
            if (symbol.ClrContent || contentPropertyName == "Child" && symbol.ContentPropertyField!.EndsWith(".ChildProperty", StringComparison.Ordinal))
            {
                CompileNode(children[0], (id, symbol), 0, target, objects, properties, attachedProperties, bindingSources, bindingConverters,
                    visualNames, resources, objectResources, factory, initialize, names, ref nodeCount, ref ownedCount, ref presenterCount);
                return;
            }
            var item = CompileOwnedObject(children[0], objects, properties, resources, initialize,
                ref ownedCount, null, null, bindingSources, bindingConverters, target);
            initialize.Add(SetContent(variable, symbol, item, template: true));
            return;
        }
        if (children.Count != 0 && symbol.ContentKind != DrawingXamlContentKind.Children)
            throw new FormatException($"'{element.Name.LocalName}' cannot contain template children.");
        for (var index = 0; index < children.Count; index++)
            CompileNode(children[index], (id, symbol), index, target, objects, properties, attachedProperties, bindingSources, bindingConverters,
                visualNames, resources, objectResources,
                factory, initialize, names, ref nodeCount, ref ownedCount, ref presenterCount);
    }

    private static string SetContent(string variable, DrawingXamlObjectSymbol symbol, string value, bool template = false)
        => symbol.ClrContent ? $"{variable}.{DrawingXamlObjectCompiler.GetContentPropertyName(symbol)} = {value};"
            : template ? $"context.Set({variable}, {symbol.ContentPropertyField}, {value});"
            : $"{variable}.SetValue({symbol.ContentPropertyField}, {value});";

    private static void ConsumeObjectResource(ResourceInfo info, XElement useSite)
    {
        if (info.FactoryElement is null && info.Uses != 0)
            throw DrawingXamlObjectCompiler.WithLocation(useSite,
                new FormatException("A shared template drawing object can be attached only once; use x:Shared=\"False\" for independent instances."),
                "XAML", $"<{useSite.Name.LocalName}>", DrawingCompilerDiagnostics.Resource);
        info.Uses++;
    }

    private static string UseObjectResource(ResourceInfo info, XElement useSite,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        DrawingXamlObjectSymbol templateTarget,
        TemplateInitialization initialize, ref int ownedCount, bool requireBlueprint = false)
    {
        if (requireBlueprint && info.FactoryElement is null)
            throw new FormatException("A reusable object resource can reference only another reusable object resource.");
        ConsumeObjectResource(info, useSite);
        if (info.FactoryElement is not null)
            return CompileOwnedObject(info.FactoryElement, objects, properties, info.FactoryResources!,
                initialize, ref ownedCount, null, null, bindingSources, bindingConverters, templateTarget, factoryClone: true);
        return info.Variable ?? throw new FormatException("Object resource has no generated value.");
    }

    private static string CompileOwnedObject(XElement element,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, ResourceInfo> resources,
        TemplateInitialization initialize, ref int ownedCount, string? resourceOwner, string? resourceKey,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        DrawingXamlObjectSymbol templateTarget,
        bool factoryClone = false, bool blueprintChild = false,
        List<(string Name, string Variable)>? inheritedCloneNames = null,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol>? inheritedCloneNameSymbols = null)
    {
        if (!DrawingXamlObjectCompiler.TryResolveObject(element.Name, objects, out var symbol) ||
            !DrawingCssCompiler.IsValidQualifiedType(symbol.TypeName))
            throw new FormatException($"Template object value must be a registered drawing object: '{element.Name}'.");
        var inlines = DrawingXamlInlineCompiler.IsTextBlock(symbol) ? DrawingXamlInlineCompiler.Extract(element) : Array.Empty<XNode>();
        if (HasText(element)) throw new FormatException($"Template object text content is not supported: '{element.Name}'.");
        properties = DrawingCompilerProperties.ForOwner(properties, symbol.TypeName);
        var seenProperties = new HashSet<string>(StringComparer.Ordinal);
        var contentPropertyName = DrawingXamlObjectCompiler.GetContentPropertyName(symbol);
        var inBlueprint = factoryClone || blueprintChild;
        var cloneNames = factoryClone ? new List<(string Name, string Variable)>() : inheritedCloneNames;
        var cloneNameSymbols = factoryClone ? CollectBlueprintNameSymbols(element, objects) : inheritedCloneNameSymbols;
        var variable = $"owned{ownedCount++}";
        void AttachCloneNameScope()
        {
            if (!factoryClone || cloneNames!.Count == 0) return;
            var entries = string.Join(", ", cloneNames.Select(item =>
                $"({DrawingCssCompiler.Quote(item.Name)}, {item.Variable})"));
            initialize.Add($"global::MicroSugar.Mxui.DrawControls.DrawingTree.AttachGeneratedObjectNameScope({variable}, {entries});");
        }
        string BorrowedValue(string key)
        {
            if (!inBlueprint) return "borrowed_" + key;
            var borrowedVariable = $"borrowed_{key}_{variable}";
            initialize.Add($"var {borrowedVariable} = provide_{key}(typedOwner) ?? throw new global::System.InvalidOperationException(" +
                DrawingCssCompiler.Quote($"Template borrowed object provider '{key}' returned null.") + ");");
            return borrowedVariable;
        }
        initialize.Add($"var {variable} = new {symbol.TypeName}();");
        initialize.Add(DrawingSourceEmitter.Xml(variable, element));
        initialize.Add(resourceOwner is null
            ? $"context.OwnGeneratedElement({variable});"
            : $"context.AddOwnedResource({resourceOwner}, {resourceKey!}, {variable});");
        if (inlines.Count != 0)
            DrawingXamlInlineCompiler.Compile(inlines, variable, initialize, ref ownedCount, bindingSources, bindingConverters, deferred: initialize.InlineBindings);
        void CompileScalarValue(XObject location, string name, string value)
        {
            using var resourceLocation = DrawingXamlResourceKeys.EnterLocation(location);
            // Inline CLR object slots (for example ScrollViewer.Content) are still
            // part of this template instance and may bind to its owner. Blueprints
            // remain independent objects and do not capture a template owner.
            if (!inBlueprint && templateTarget is not null &&
                (value.StartsWith("{TemplateBinding ", StringComparison.Ordinal) ||
                 value.StartsWith("{Binding ", StringComparison.Ordinal)))
            {
                CompileProperty(variable, element.Name.LocalName, symbol, name, value, templateTarget,
                    objects, properties, new Dictionary<string, DrawingXamlAttachedPropertySymbol>(),
                    bindingSources, bindingConverters, new Dictionary<string, DrawingXamlObjectSymbol>(),
                    resources, seenProperties, initialize, element);
                return;
            }
            if (!symbol.Properties.Contains(name) || !properties.TryGetValue(name, out var property))
                throw new FormatException($"Unsupported template object value property: '{name}'.");
            DrawingXamlValueCompiler.CheckDuplicate(name, property.ForOwner(symbol.TypeName).FieldName, properties, seenProperties, symbol.TypeName);
            if (!seenProperties.Add(name))
                throw new FormatException($"Duplicate template object value property: '{name}'.");
            property = property.ForOwner(symbol.TypeName);
            if (DrawingConditionalCompiler.TryFactory(value, property.ValueKind, property.IsNullable, out var conditionalFactory))
                initialize.Add($"context.SetFactory({variable}, {property.FieldName}, {conditionalFactory});");
            else if (DrawingMarkupCompiler.TryFactory(value, out var markupFactory))
                initialize.Add($"context.SetFactory({variable}, {property.FieldName}, {markupFactory});");
            else if (DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(value, property.ValueKind,
                    out var literalExtension, property.IsNullable))
            {
                if (!DrawingCssCompiler.IsValidQualifiedType(property.FieldName))
                    throw new FormatException($"Invalid template property field: '{property.FieldName}'.");
                initialize.Add($"{variable}.SetValue({property.FieldName}, {literalExtension});");
            }
            else if (value.StartsWith("{StaticResource ", StringComparison.Ordinal) && inBlueprint)
            {
                if (!value.EndsWith("}", StringComparison.Ordinal))
                    throw new FormatException("Invalid blueprint StaticResource expression.");
                var key = DrawingXamlResourceKeys.Reference(value);
                if (!resources.TryGetValue(key.Identity, out var resource) || resource.ScalarLiteral is null ||
                    resource.ScalarKind is { } scalarKind && scalarKind != DrawingCssValueKind.Object &&
                    property.ValueKind != DrawingCssValueKind.Object && !DrawingCssCompiler.EquivalentKind(scalarKind, property.ValueKind))
                    throw new FormatException($"Unknown or incompatible blueprint scalar resource: '{key}'.");
                if (!DrawingCssCompiler.IsValidQualifiedType(property.FieldName))
                    throw new FormatException($"Invalid template property field: '{property.FieldName}'.");
                initialize.Add($"{variable}.SetValue({property.FieldName}, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ValidateStatic({resource.ScalarLiteral}, {key.Expression}, {property.FieldName}.PropertyType));");
            }
            else if (value.StartsWith("{DynamicResource ", StringComparison.Ordinal) && inBlueprint)
            {
                if (!value.EndsWith("}", StringComparison.Ordinal))
                    throw new FormatException("Invalid blueprint DynamicResource expression.");
                var key = DrawingXamlResourceKeys.Reference(value);
                if (resources.TryGetValue(key.Identity, out var resource) &&
                    resource.ScalarKind is { } scalarKind && scalarKind != DrawingCssValueKind.Object &&
                    property.ValueKind != DrawingCssValueKind.Object && !DrawingCssCompiler.EquivalentKind(scalarKind, property.ValueKind))
                    throw new FormatException($"Incompatible blueprint DynamicResource: '{key}'.");
                if (!DrawingCssCompiler.IsValidQualifiedType(property.FieldName))
                    throw new FormatException($"Invalid template property field: '{property.FieldName}'.");
                initialize.Add($"{variable}.SetDynamicResource({property.FieldName}, {key.Expression});");
            }
            else if (value.StartsWith("{Binding ", StringComparison.Ordinal) && inBlueprint)
            {
                try
                {
                    if (!DrawingCssCompiler.IsValidQualifiedType(property.FieldName))
                        throw new FormatException($"Invalid template property field: '{property.FieldName}'.");
                    var binding = DrawingXamlObjectCompiler.ParseBindingExpression(value);
                    var resourceKinds = resources.ToDictionary(pair => pair.Key, pair => pair.Value.ScalarKind,
                        StringComparer.Ordinal);
                    var declarationLiterals = resources.Where(pair => pair.Value.ScalarLiteral is not null)
                        .ToDictionary(pair => pair.Key, pair => pair.Value.ScalarLiteral!, StringComparer.Ordinal);
                    if (binding.ElementName is not null || binding.RelativeSource is not null)
                    {
                        var arguments = DrawingXamlObjectCompiler.CompileSourceBindingArguments(binding,
                            property.ValueKind, variable, symbol, templateTarget, cloneNameSymbols ??
                            new Dictionary<string, DrawingXamlObjectSymbol>(), objects, properties, bindingSources, bindingConverters,
                            resourceKinds, declarationLiterals, property.IsNullable);
                        initialize.Add($"{variable}.SetSourceBinding({property.FieldName}, {arguments});");
                    }
                    else
                    {
                        var arguments = DrawingXamlObjectCompiler.CompileBindingArguments(value,
                            property.ValueKind, bindingSources, bindingConverters, variable,
                            resourceKinds, declarationLiterals, property.IsNullable);
                        initialize.Add($"{variable}.{(!binding.HasExternalSource ? "SetDataContextBinding" : "SetResourceSourceBinding")}({property.FieldName}, {arguments});");
                    }
                }
                catch (FormatException error)
                {
                    throw DrawingXamlObjectCompiler.WithLocation(location, error, "Binding",
                        $"<{element.Name.LocalName}>.{name} ({value})", DrawingCompilerDiagnostics.Binding);
                }
            }
            else if (value.StartsWith("{", StringComparison.Ordinal))
                throw new FormatException($"Unsupported template object value property: '{name}'.");
            else initialize.Add(DrawingXamlValueCompiler.CompileLocalAssignment(variable, property, value));
        }
        foreach (var attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration) continue;
            if ((resourceOwner is not null || factoryClone) &&
                (attribute.Name == XamlNs + "Key" || attribute.Name == XamlNs + "Shared")) continue;
            if (inBlueprint && attribute.Name == XamlNs + "Name")
            {
                if (!DrawingCssCompiler.IsValidIdentifier(attribute.Value))
                    throw DrawingXamlObjectCompiler.WithLocation(attribute,
                        new FormatException($"Invalid blueprint x:Name: '{attribute.Value}'."),
                        "XAML", $"<{element.Name.LocalName}>.x:Name", DrawingCompilerDiagnostics.Template);
                if (cloneNames is null || cloneNames.Any(item => item.Name == attribute.Value))
                    throw DrawingXamlObjectCompiler.WithLocation(attribute,
                        new FormatException($"Duplicate blueprint x:Name: '{attribute.Value}'."),
                        "XAML", $"<{element.Name.LocalName}>.x:Name", DrawingCompilerDiagnostics.Template);
                cloneNames.Add((attribute.Value, variable));
                continue;
            }
            if (!inBlueprint && resourceOwner is null && attribute.Name == XamlNs + "Name")
            {
                if (!DrawingCssCompiler.IsValidIdentifier(attribute.Value))
                    throw DrawingXamlObjectCompiler.WithLocation(attribute,
                        new FormatException($"Invalid template x:Name: '{attribute.Value}'."),
                        "XAML", $"<{element.Name.LocalName}>.x:Name", DrawingCompilerDiagnostics.Template);
                // Scalar drawing-object slots are generated parts too, with the
                // enclosing template's private scope (not a shared page scope).
                initialize.Add($"context.RegisterName({DrawingCssCompiler.Quote(attribute.Value)}, {variable});");
                continue;
            }
            if (attribute.Name.Namespace != XNamespace.None)
                throw new FormatException($"Unsupported template object value property: '{attribute.Name}'.");
            if (attribute.Name.LocalName.StartsWith("Classes.", StringComparison.Ordinal) &&
                DrawingXamlConditionalClassCompiler.TryAttribute(element, attribute, symbol, variable, initialize, !inBlueprint,
                    bindingSources, bindingConverters,
                    resources.ToDictionary(item => item.Key, item => item.Value.ScalarKind, StringComparer.Ordinal),
                    resources.Where(item => item.Value.ScalarLiteral is not null)
                        .ToDictionary(item => item.Key, item => item.Value.ScalarLiteral!, StringComparer.Ordinal)))
                continue;
            if (DrawingXamlGridCompiler.TryAttribute(attribute, symbol.TypeName, variable, seenProperties, initialize)) continue;
            CompileScalarValue(attribute, attribute.Name.LocalName, attribute.Value);
        }
        var contentChildren = new List<XElement>();
        foreach (var child in element.Elements())
        {
            if (DrawingXamlMultiBindingCompiler.TryCompileProperty(child, element, symbol, properties, seenProperties,
                variable, initialize, bindingSources, bindingConverters, objects, cloneNameSymbols ??
                new Dictionary<string, DrawingXamlObjectSymbol>())) continue;
            if (DrawingXamlDataTemplateCompiler.TryCollection(child, element, variable, seenProperties, initialize)) continue;
            if (child.Annotation<DrawingXamlInlineThemeCompiler.InlineControlTemplate>() is { } inlineControl)
            {
                if (!seenProperties.Add("Template")) throw new FormatException("Duplicate Template property.");
                initialize.Add($"{variable}.Template = {inlineControl.Factory}();");
                continue;
            }
            if (child.Annotation<DrawingXamlDataTemplateCompiler.CompiledProperty>() is { } dataProperty)
            {
                if (!symbol.Properties.Contains(dataProperty.Name) || !properties.TryGetValue(dataProperty.Name, out var field) ||
                    field.ValueKind != dataProperty.Kind || !seenProperties.Add(dataProperty.Name))
                    throw new FormatException("Invalid or duplicate template property: " + dataProperty.Name);
                initialize.Add($"{variable}.SetValue({field.ForOwner(symbol.TypeName).FieldName}, {dataProperty.Factory}({variable}));");
                continue;
            }
            if (DrawingXamlInputBindingCompiler.TrySection(child, element, variable, seenProperties, initialize, bindingSources, bindingConverters,
                    ownerSymbol: symbol, templateTargetSymbol: templateTarget, namedObjects: cloneNameSymbols, objects: objects, properties: properties,
                    resourceKinds: resources.ToDictionary(item => item.Key, item => item.Value.ScalarKind, StringComparer.Ordinal),
                    declarationLiterals: resources.Where(item => item.Value.ScalarLiteral is not null).ToDictionary(item => item.Key, item => item.Value.ScalarLiteral!, StringComparer.Ordinal))) continue;
            if (DrawingXamlGridCompiler.TrySection(child, element, symbol.TypeName, variable, seenProperties, initialize, bindingSources, bindingConverters)) continue;
            var treeVisualOwned=ownedCount;
            if (DrawingXamlTreeDataGridCompiler.TrySection(child, element, symbol, variable, seenProperties, initialize, bindingSources, fallbackHost: "context.Owner", bindingConverters: bindingConverters,registerName:(name,value)=>{if(inBlueprint)cloneNames!.Add((name,value));else initialize.Add($"context.RegisterName({DrawingCssCompiler.Quote(name)}, {value});");},compileVisual:visual=>CompileOwnedObject(visual,objects,properties,resources,initialize,ref treeVisualOwned,null,null,bindingSources,bindingConverters,templateTarget,blueprintChild:inBlueprint,inheritedCloneNames:cloneNames,inheritedCloneNameSymbols:cloneNameSymbols))){ownedCount=treeVisualOwned;continue;}
            if (DrawingXamlDataGridCompiler.TrySection(child, element, symbol, variable, seenProperties, initialize, bindingSources,
                    compileMarkup: (column, field, value, scope) =>
                        DrawingXamlObjectCompiler.CompileTemplateColumnValue(column, symbol, field, value, scope, objects,
                            properties, bindingSources, bindingConverters,
                            resources.ToDictionary(item => item.Key, item => item.Value.ScalarKind, StringComparer.Ordinal), initialize))) continue;
            if (DrawingXamlObjectCompiler.TryBeginObjectProperty(child, element, symbol,
                seenProperties, out var objectProperty))
            {
                if (DrawingXamlObjectCompiler.GetBorrowedObjectKey(child) is { } borrowedKey)
                {
                    initialize.Add($"{variable}.{objectProperty.MemberName} = {BorrowedValue(borrowedKey)};");
                    continue;
                }
                var (entry, key, isNull) = DrawingXamlObjectCompiler.ReadObjectPropertyValue(child, objectProperty);
                string item;
                if (isNull) item = "null";
                else if (key is not null)
                {
                    if (!resources.TryGetValue(key, out var info) || !info.IsObject)
                        throw new FormatException($"Unknown template object property resource: '{key}'.");
                    item = UseObjectResource(info, child, objects, properties, bindingSources, bindingConverters, templateTarget, initialize, ref ownedCount,
                        requireBlueprint: inBlueprint);
                }
                else item = CompileOwnedObject(entry!, objects, properties, resources, initialize,
                    ref ownedCount, null, null, bindingSources, bindingConverters, templateTarget, blueprintChild: inBlueprint,
                    inheritedCloneNames: cloneNames, inheritedCloneNameSymbols: cloneNameSymbols);
                initialize.Add($"{variable}.{objectProperty.MemberName} = {item};");
            }
            else if (DrawingXamlObjectCompiler.TryBeginObjectCollection(child, element, symbol,
                seenProperties, out var objectCollection))
            {
                try
                {
                    foreach (var entry in DrawingXamlObjectCompiler.ReadObjectCollectionItems(child))
                    {
                        string item;
                        if (entry.Element is { } inline)
                            item = CompileOwnedObject(inline, objects, properties, resources, initialize,
                                ref ownedCount, null, null, bindingSources, bindingConverters, templateTarget, blueprintChild: inBlueprint,
                                inheritedCloneNames: cloneNames, inheritedCloneNameSymbols: cloneNameSymbols);
                        else if (entry.ResourceKey is { } key)
                        {
                            if (!resources.TryGetValue(key, out var info) || !info.IsObject)
                                throw new FormatException($"Unknown template object collection resource: '{key}'.");
                            item = UseObjectResource(info, child, objects, properties, bindingSources, bindingConverters, templateTarget, initialize, ref ownedCount,
                                requireBlueprint: inBlueprint);
                        }
                        else
                        {
                            item = BorrowedValue(entry.BorrowedKey!);
                        }
                        initialize.Add($"{variable}.{objectCollection.MemberName}.Add({item});");
                    }
                }
                catch (FormatException error)
                {
                    throw DrawingXamlObjectCompiler.WithLocation(child, error, "XAML", $"<{child.Name.LocalName}>",
                        DrawingCompilerDiagnostics.Template);
                }
            }
            else if (!DrawingXamlObjectCompiler.CompileScalarCollection(child, element, symbol,
                variable, seenProperties, initialize))
            {
                if (DrawingXamlValueCompiler.TryDrawingProperty(child, element, symbol, properties, seenProperties,
                    out var valueProperty, out var valueExpression))
                {
                    initialize.Add($"{variable}.SetValue({valueProperty.FieldName}, {valueExpression});");
                    continue;
                }
                if (DrawingXamlBrushCompiler.TryCompileProperty(child, element, symbol, properties,
                    seenProperties, out var brushProperty, out var brushExpression))
                {
                    initialize.Add($"{variable}.SetValue({brushProperty.FieldName}, {brushExpression});");
                    continue;
                }
                var prefix = element.Name.LocalName + ".";
                if (child.Name.Namespace == element.Name.Namespace &&
                    child.Name.LocalName.StartsWith(prefix, StringComparison.Ordinal) &&
                    symbol.Properties.Contains(child.Name.LocalName[prefix.Length..]))
                {
                    var name = child.Name.LocalName[prefix.Length..];
                    if (child.HasElements || child.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
                        throw DrawingXamlObjectCompiler.WithLocation(child,
                            new FormatException($"Template object scalar property element '{child.Name.LocalName}' must contain only a scalar value."),
                            "XAML", $"<{child.Name.LocalName}>", DrawingCompilerDiagnostics.Property);
                    var value = child.Value.Trim();
                    DrawingXamlObjectCompiler.CompileXamlProperty(child, element.Name.LocalName,
                        child.Name.LocalName, value, () => CompileScalarValue(child, name, value));
                }
                else contentChildren.Add(child);
            }
        }
        var children = DrawingXamlObjectCompiler.ExpandChildrenProperty(element, symbol.ContentKind,
            contentChildren, contentPropertyName);
        if (children.Length != 0 && symbol.ContentKind == DrawingXamlContentKind.None)
            throw new FormatException($"Template object '{element.Name}' cannot contain drawing children.");
        if (symbol.ContentKind == DrawingXamlContentKind.Content && children.Length != 0)
        {
            if (children.Length != 1)
                throw new FormatException($"Template object '{element.Name}' requires one Content value.");
            var child = children[0];
            XElement? value;
            string? contentResourceKey = null;
            string? contentBorrowedKey = null;
            var contentNull = false;
            if (child.Name == element.Name.Namespace + (element.Name.LocalName + "." + contentPropertyName))
            {
                if (child.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
                    throw new FormatException("Template object Content property cannot have attributes.");
                if (!child.HasElements && child.Value.Trim() == "{x:Null}")
                {
                    contentNull = true;
                    value = null;
                }
                else if (!child.HasElements && DrawingXamlObjectCompiler.GetBorrowedObjectKey(child) is { } borrowedKey)
                {
                    contentBorrowedKey = borrowedKey;
                    value = null;
                }
                else if (inBlueprint && !child.HasElements)
                {
                    contentResourceKey = DrawingXamlObjectCompiler.GetObjectCollectionResourceKey(child)
                        ?? throw new FormatException("Template object Content property requires one drawing object.");
                    value = null;
                }
                else
                {
                    if (HasText(child) || child.Elements().Count() != 1)
                        throw new FormatException("Template object Content property requires one drawing object.");
                    value = child.Elements().Single();
                }
            }
            else value = child;
            if (!symbol.ClrContent && (string.IsNullOrWhiteSpace(symbol.ContentPropertyField) ||
                !DrawingCssCompiler.IsValidQualifiedType(symbol.ContentPropertyField)))
                throw new FormatException("Template object Content requires a registered property field.");
            if (contentNull)
            {
                if (!symbol.ContentNullable)
                    throw new FormatException("x:Null requires a nullable Content property.");
                initialize.Add(SetContent(variable, symbol, "null"));
            }
            else if (contentBorrowedKey is not null)
                initialize.Add(SetContent(variable, symbol, BorrowedValue(contentBorrowedKey)));
            else
            {
                string item;
                if (contentResourceKey is not null)
                {
                    if (!resources.TryGetValue(contentResourceKey, out var info) || !info.IsObject)
                        throw new FormatException($"Unknown template object resource: '{contentResourceKey}'.");
                    item = UseObjectResource(info, child, objects, properties, bindingSources, bindingConverters, templateTarget, initialize, ref ownedCount,
                        requireBlueprint: true);
                }
                else item = CompileOwnedObject(value!, objects, properties, resources, initialize, ref ownedCount, null, null,
                    bindingSources, bindingConverters, templateTarget, blueprintChild: inBlueprint,
                    inheritedCloneNames: cloneNames, inheritedCloneNameSymbols: cloneNameSymbols);
                initialize.Add(SetContent(variable, symbol, item));
            }
        }
        else foreach (var child in children)
        {
            if (child.Name.Namespace == element.Name.Namespace && child.Name.LocalName.Contains('.'))
                throw new FormatException($"Template object value does not support property elements: '{child.Name}'.");
            var item = CompileOwnedObject(child, objects, properties, resources, initialize, ref ownedCount, null, null,
                bindingSources, bindingConverters, templateTarget, blueprintChild: inBlueprint,
                inheritedCloneNames: cloneNames, inheritedCloneNameSymbols: cloneNameSymbols);
            initialize.Add($"{variable}.{contentPropertyName}.Add({item});");
        }
        AttachCloneNameScope();
        return variable;
    }

    private static IReadOnlyDictionary<string, DrawingXamlObjectSymbol> CollectBlueprintNameSymbols(
        XElement root, IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects)
    {
        var names = new Dictionary<string, DrawingXamlObjectSymbol>(StringComparer.Ordinal);
        foreach (var candidate in root.DescendantsAndSelf())
        {
            if (candidate.Attribute(XamlNs + "Name") is not { } attribute ||
                !DrawingXamlObjectCompiler.TryResolveObject(candidate.Name, objects, out var symbol)) continue;
            if (!DrawingCssCompiler.IsValidIdentifier(attribute.Value))
                throw DrawingXamlObjectCompiler.WithLocation(attribute,
                    new FormatException($"Invalid blueprint x:Name: '{attribute.Value}'."),
                    "XAML", $"<{candidate.Name.LocalName}>.x:Name", DrawingCompilerDiagnostics.Template);
            if (!names.TryAdd(attribute.Value, symbol))
                throw DrawingXamlObjectCompiler.WithLocation(attribute,
                    new FormatException($"Duplicate blueprint x:Name: '{attribute.Value}'."),
                    "XAML", $"<{candidate.Name.LocalName}>.x:Name", DrawingCompilerDiagnostics.Template);
        }
        return names;
    }

    private static void CompileProperty(string variable, string ownerName, DrawingXamlObjectSymbol owner,
        string name, string value, DrawingXamlObjectSymbol target,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> visualNames,
        IReadOnlyDictionary<string, ResourceInfo> resources,
        HashSet<string> seen, List<string> initialize, XElement sourceElement)
    {
        DrawingCssPropertySymbol property;
        var canonicalName = name;
        if (name.StartsWith(ownerName + ".", StringComparison.Ordinal) && !attachedProperties.ContainsKey(name))
            canonicalName = name.Substring(ownerName.Length + 1);
        if (name.Contains('.') && canonicalName == name)
        {
            if (!attachedProperties.TryGetValue(name, out var attached) ||
                !attached.Targets.Contains(ownerName, StringComparer.Ordinal))
                throw new FormatException(DrawingUntypedPropertyScope.DescribeAttached(name) ?? $"Attached template property '{name}' is not registered for '{ownerName}'.");
            property = attached.Property;
        }
        else
        {
            if (!owner.Properties.Contains(canonicalName) ||
                !properties.TryGetValue(canonicalName, out var ordinary))
                throw new FormatException(DrawingUntypedPropertyScope.Describe(owner.TypeName, canonicalName) ?? $"Unknown template property: '{name}'.");
            property = ordinary.ForOwner(owner.TypeName);
        }
        DrawingXamlValueCompiler.CheckDuplicate(canonicalName, property.FieldName, properties, seen, owner.TypeName);
        if (!seen.Add(canonicalName)) throw new FormatException($"Duplicate template property: '{name}'.");
        value = DrawingXamlObjectCompiler.ApplyDefaultBindingMode(value, property);
        if (property.IsReadOnly) throw new FormatException($"Cannot set read-only template property: '{name}'.");
        if (!DrawingCssCompiler.IsValidQualifiedType(property.FieldName))
            throw new FormatException($"Invalid template property field: '{property.FieldName}'.");

        if (DrawingConditionalCompiler.TryFactory(value, property.ValueKind, property.IsNullable, out var conditionalFactory))
            initialize.Add($"context.SetFactory({variable}, {property.FieldName}, {conditionalFactory});");
        else if (DrawingMarkupCompiler.TryFactory(value, out var markupFactory))
            initialize.Add($"context.SetFactory({variable}, {property.FieldName}, {markupFactory});");
        else if (DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(value, property.ValueKind,
                out var literalExtension, property.IsNullable))
        {
            initialize.Add($"context.Set({variable}, {property.FieldName}, {literalExtension});");
        }
        else if (value.StartsWith("{StaticResource ", StringComparison.Ordinal))
        {
            if (!value.EndsWith("}", StringComparison.Ordinal))
                throw new FormatException("Invalid StaticResource expression.");
            var key = DrawingXamlResourceKeys.Reference(value, sourceElement);
            if (resources.TryGetValue(key.Identity, out var resource) &&
                resource.ScalarKind is { } scalarKind && scalarKind != DrawingCssValueKind.Object &&
                property.ValueKind != DrawingCssValueKind.Object && !DrawingCssCompiler.EquivalentKind(scalarKind, property.ValueKind))
                throw new FormatException($"Unknown or incompatible template resource: '{key}'.");
            initialize.Add($"context.SetResource({variable}, {property.FieldName}, {DrawingXamlInlineThemeCompiler.StaticResourceKey(sourceElement, value, objects.ToDictionary(item => item.Key, item => item.Value.TypeName))});");
        }
        else if (value.StartsWith("{DynamicResource ", StringComparison.Ordinal))
        {
            if (!value.EndsWith("}", StringComparison.Ordinal))
                throw new FormatException("Invalid DynamicResource expression.");
            var key = DrawingXamlResourceKeys.Reference(value, sourceElement);
            if (resources.TryGetValue(key.Identity, out var resource) &&
                resource.ScalarKind is { } scalarKind && scalarKind != DrawingCssValueKind.Object &&
                property.ValueKind != DrawingCssValueKind.Object && !DrawingCssCompiler.EquivalentKind(scalarKind, property.ValueKind))
                throw new FormatException($"Incompatible template resource: '{key}'.");
            initialize.Add($"context.BindResource({variable}, {property.FieldName}, {key.Expression});");
        }
        else if (value.StartsWith("{Binding ", StringComparison.Ordinal))
        {
            var resourceKinds = resources.ToDictionary(item => item.Key, item => item.Value.ScalarKind, StringComparer.Ordinal);
            var binding = DrawingXamlObjectCompiler.ParseBindingExpression(value);
            if (binding.ElementName is not null || binding.RelativeSource is not null)
            {
                var arguments = DrawingXamlObjectCompiler.CompileSourceBindingArguments(binding,
                    property.ValueKind, variable, owner, target, visualNames, objects, properties,
                    bindingSources, bindingConverters, resourceKinds, targetNullable: property.IsNullable);
                initialize.Add($"context.BindSource({variable}, {property.FieldName}, {arguments});");
            }
            else
            {
                var arguments = DrawingXamlObjectCompiler.CompileBindingArguments(value, property.ValueKind,
                    bindingSources, bindingConverters, variable, resourceKinds,
                    targetNullable: property.IsNullable);
                initialize.Add($"context.{(!binding.HasExternalSource ? "BindDataContext" : "BindResourceSource")}({variable}, {property.FieldName}, {arguments});");
            }
        }
        else if (value.StartsWith("{TemplateBinding ", StringComparison.Ordinal))
        {
            var binding = ParseTemplateBindingExpression(value);
            var sourceName = binding.Path;
            var isAttached = attachedProperties.TryGetValue(sourceName, out var attachedSource) && attachedSource.Targets.Contains(target.TypeName.Split('.').Last(), StringComparer.Ordinal);
            var sourceProperty = isAttached ? attachedSource!.Property : properties.TryGetValue(sourceName, out var ordinarySource) ? ordinarySource.ForOwner(target.TypeName) : null;
            if ((!isAttached && !target.Properties.Contains(sourceName)) || sourceProperty is null ||
                !DrawingCssCompiler.IsValidQualifiedType((sourceProperty = sourceProperty.ForOwner(target.TypeName)).FieldName))
                throw new FormatException($"Unknown or incompatible TemplateBinding source: '{sourceName}'.");
            if (sourceProperty.IsReadOnly && binding.Mode == "TwoWay")
                throw new FormatException($"Read-only TemplateBinding source '{sourceName}' requires OneWay.");
            var options = DrawingXamlObjectCompiler.CompileBindingOptions(binding, sourceProperty.ValueKind, property.ValueKind,
                bindingConverters, variable, resources.ToDictionary(item => item.Key, item => item.Value.ScalarKind, StringComparer.Ordinal),
                targetNullable: property.IsNullable, sourceNullable: sourceProperty.IsNullable);
            initialize.Add($"context.Bind({variable}, {property.FieldName}, {sourceProperty.FieldName}, {options});");
        }
        else
        {
            if (value.StartsWith("{", StringComparison.Ordinal))
                throw new FormatException($"Unsupported template markup extension: '{value}'.");
            if (DrawingCssCompiler.TryCompileKeyword(value, property, out var keyword))
            { if (keyword is not null) initialize.Add($"context.Set({variable}, {property.FieldName}, {keyword});"); return; }
            var literal = DrawingXamlValueCompiler.CompileLiteral(value, property.ValueKind, stringAttribute: true);
            initialize.Add($"context.Set({variable}, {property.FieldName}, {literal});");
        }
    }

    internal static (string Property, string Mode) ParseTemplateBinding(string value)
    {
        var expression = ParseTemplateBindingExpression(value);
        return (expression.Path, expression.Mode);
    }

    internal static DrawingXamlBindingExpression ParseTemplateBindingExpression(string value)
    {
        if (!value.StartsWith("{TemplateBinding ", StringComparison.Ordinal) || !value.EndsWith('}'))
            throw new FormatException("Invalid TemplateBinding expression.");
        string? property = null; string? mode = null;
        var options = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var component in DrawingXamlObjectCompiler.SplitBindingClauses(value[17..^1]))
        {
            var token = component.Trim(); var equals = token.IndexOf('=');
            if (equals < 0) { if (property is not null || token.Length == 0) throw new FormatException("Duplicate TemplateBinding property."); property = token; }
            else if (token[..equals].Trim() == "Property" && property is null) property = token[(equals + 1)..].Trim();
            else if (token[..equals].Trim() == "Mode" && mode is null) mode = token[(equals + 1)..].Trim();
            else if (token[..equals].Trim() is "Converter" or "ConverterParameter" or "StringFormat" && seen.Add(token[..equals].Trim())) options.Add(token);
            else throw new FormatException("Unsupported or duplicate TemplateBinding argument.");
        }
        if (string.IsNullOrWhiteSpace(property) || mode is not (null or "Default" or "OneWay" or "TwoWay"))
            throw new FormatException("TemplateBinding requires a property and supports OneWay or TwoWay.");
        // Reuse the Binding option contract without imposing ordinary path syntax on attached properties.
        var binding = DrawingXamlObjectCompiler.ParseBindingExpression("{Binding Value, Mode=" +
            (mode is null or "Default" ? "OneWay" : mode) + (options.Count == 0 ? "" : ", " + string.Join(", ", options)) + "}");
        return binding with { Path = property };
    }

    private static bool HasText(XElement element) => element.Nodes().OfType<XText>()
        .Any(node => !string.IsNullOrWhiteSpace(node.Value));
}
