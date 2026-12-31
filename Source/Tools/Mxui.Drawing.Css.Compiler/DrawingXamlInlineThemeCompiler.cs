using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Adapts conventional inline theme/template markup to the existing checked static factories.</summary>
internal static class DrawingXamlInlineThemeCompiler
{
    internal static string StaticResourceKey(XElement element, string expression,
        IReadOnlyDictionary<string, string>? types = null)
    {
        var raw = expression["{StaticResource ".Length..^1];
        return DrawingXamlResourceKeys.Compile(raw, element, types).Expression;
    }
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly System.Threading.AsyncLocal<(string Path, Func<string, string> Read)?> Input = new();
    internal static IDisposable EnterInput(string? path, Func<string, string>? read = null)
    {
        var previous = Input.Value;
        if (path is not null) Input.Value = (System.IO.Path.GetFullPath(path), read ?? MxuiResourceAssets.Read);
        return new InputLease(() => Input.Value = previous);
    }
    private sealed class InputLease(Action restore) : IDisposable { public void Dispose() => restore(); }
    internal sealed record ResourceAsset(string Factory, IReadOnlyDictionary<string, DrawingCssValueKind> Kinds);
    internal static string CompileStandalone(XElement theme, string ns, string name,
        IReadOnlyDictionary<string, string> types, IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol> factories,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol> members, string sourcePath, Func<string, string> readSource)
    {
        string? resourceDeclaration = null;
        var code = Compile(theme, ns, name, types, objects, properties, members, out var templateDeclaration, dictionary =>
        {
            var resourceName = name + "_Resources";
            resourceDeclaration = ApplicationXamlCompiler.CompileAsset(new XDocument(dictionary), ns, resourceName,
                types, objects, properties, factories, members, sourcePath, readSource, resources: true);
            return "global::" + ns + "." + resourceName + ".Create()";
        });
        code = code.Replace("public static class " + name + "\n{\n", "public static class " + name + "\n{\n" +
            "    public static global::MicroSugar.Mxui.DrawControls.DrawingControlTheme Create() => Create(new global::MicroSugar.Mxui.DrawControls.DrawingResourceDictionary());\n");
        foreach (var declaration in new[] { templateDeclaration, resourceDeclaration })
            if (declaration is not null) code += declaration[declaration.IndexOf("public static class ", StringComparison.Ordinal)..];
        // Inline template declarations lose their own header when concatenated below.
        // Keep generated typed TwoWay delegates in an explicit nullable context.
        return "#nullable enable\n" + code;
    }
    internal static XElement CopyWithNamespaces(XElement element)
    {
        var clone = new XElement(element);
        foreach (var pair in element.DescendantsAndSelf().Zip(clone.DescendantsAndSelf()))
        {
            if (pair.First.Annotation<DrawingXamlIncludeExpander.SourceOrigin>() is { } origin) pair.Second.AddAnnotation(origin);
            foreach (var attribute in pair.First.Attributes())
                if (attribute.Annotation<DrawingXamlIncludeExpander.SourceOrigin>() is { } location)
                    pair.Second.Attribute(attribute.Name)?.AddAnnotation(location);
            if (pair.First.Annotation<DrawingXamlStyleCompiler.CompiledSetter>() is { } setter) pair.Second.AddAnnotation(setter);
            if (pair.First.Annotation<DrawingXamlDataTemplateCompiler.CompiledProperty>() is { } template) pair.Second.AddAnnotation(template);
            if (pair.First.Annotation<DrawingXamlDataTemplateCompiler.CompiledCollection>() is { } templates) pair.Second.AddAnnotation(templates);
        }
        foreach (var ancestor in element.Ancestors())
            foreach (var attribute in ancestor.Attributes().Where(a => a.IsNamespaceDeclaration))
                if (clone.Attribute(attribute.Name) is null) clone.Add(new XAttribute(attribute));
        return clone;
    }

    /// <summary>Converts ordinary and nested Style templates to checked static factories before namespace normalization.</summary>
    internal static string PrepareStyleTemplates(IEnumerable<XElement> styles, string ns, string name,
        IReadOnlyDictionary<string, string> types, IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol> staticMembers,
        string? parentSelector = null, string? ownerType = null)
    {
        var declarations = new List<string>();
        var index = 0;
        Visit(styles, types, parentSelector);
        return string.Join("\n", declarations);

        void Visit(IEnumerable<XElement> entries, IReadOnlyDictionary<string, string> inheritedTypes, string? parent)
        {
            foreach (var style in entries)
            {
                try
                {
                    var selectorTypes = new Dictionary<string, string>(inheritedTypes, StringComparer.Ordinal);
                    var selector = style.Attribute("Selector") ?? throw new FormatException("Style requires Selector.");
                    var normalized = DrawingXamlStyleCompiler.NormalizeSelector(style, selector.Value, selectorTypes);
                    var expanded = DrawingXamlStyleCompiler.ExpandSelectors(normalized, parent);
                    var dataSetters = DrawingXamlDataTemplateCompiler.PrepareSetters(style.Elements().Where(e => e.Name.LocalName == "Setter"),
                        ns, name + "_StyleData" + index++, objects, properties, staticMembers);
                    if (dataSetters.Length > 0) declarations.Add(dataSetters);
                    foreach (var setter in style.Elements().Where(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == "Template"))
                    {
                        if (!setter.HasElements || setter.Annotation<DrawingXamlStyleCompiler.CompiledSetter>() is not null) continue;
                        DrawingXamlStyleCompiler.RequireWhitespaceOnly(setter);
                        var children = setter.Elements().ToArray();
                        if (children.Length == 1 && children[0].Name.LocalName == "Setter.Value")
                        {
                            if (children[0].Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new FormatException("Setter.Value accepts no attributes.");
                            DrawingXamlStyleCompiler.RequireWhitespaceOnly(children[0]);
                            children = children[0].Elements().ToArray();
                        }
                        if (setter.Attribute("Value") is not null || setter.Attributes().Count(a => !a.IsNamespaceDeclaration) != 1 ||
                            children.Length != 1 || children[0].Name.LocalName != "ControlTemplate")
                            throw DrawingXamlObjectCompiler.WithLocation(setter,
                                new FormatException("Template setter requires one ControlTemplate."), "XAML", "<Setter>");
                        var template = CopyWithNamespaces(children[0]);
                        string targetType;
                        if (template.Attribute("TargetType") is { } explicitTarget)
                        {
                            if (!XamlNamespaceMappings.TryResolveType(template, explicitTarget.Value, selectorTypes, out targetType!))
                                throw new FormatException("Unknown ControlTemplate.TargetType: " + explicitTarget.Value);
                        }
                        else
                        {
                            var targets = expanded.Select(value => DrawingCssCompiler.TerminalSelectorType(value, selectorTypes, ownerType)).Distinct().ToArray();
                            if (targets.Length != 1 || targets[0] is null)
                                throw DrawingXamlObjectCompiler.WithLocation(setter, new FormatException(
                                    "Cannot infer a single template target from this Style selector; specify ControlTemplate.TargetType."), "XAML", "<Setter>.Template");
                            targetType = targets[0]!;
                        }
                        var target = objects.Values.FirstOrDefault(symbol => symbol.TypeName == targetType)
                            ?? throw new FormatException("Template target is not a discovered drawing object: " + targetType);
                        var templateObjects = new Dictionary<string, DrawingXamlObjectSymbol>(objects, StringComparer.Ordinal);
                        var targetAlias = "MxuiInferredTemplateTarget";
                        while (templateObjects.ContainsKey(targetAlias)) targetAlias += "_";
                        templateObjects[targetAlias] = target;
                        template.Attribute("xmlns")?.Remove();
                        template.Name = XName.Get("ControlTemplate", DrawingXamlTemplateCompiler.XmlNamespace);
                        template.SetAttributeValue("TargetType", targetAlias);
                        var templateName = name + "_StyleTemplate" + index++;
                        var bindings = DrawingXamlStyleCompiler.CurrentBindings;
                        var code = DrawingXamlTemplateCompiler.Compile(new XDocument(template), ns, templateName, templateObjects, properties,
                            bindings?.Attached ?? new Dictionary<string, DrawingXamlAttachedPropertySymbol>(),
                            bindings?.Sources ?? new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
                            bindings?.Converters ?? new Dictionary<string, DrawingXamlBindingConverterSymbol>(), staticMembers: staticMembers);
                        declarations.Add(code[code.IndexOf("public static class ", StringComparison.Ordinal)..]);
                        setter.RemoveNodes();
                        setter.AddAnnotation(new DrawingXamlStyleCompiler.CompiledSetter(
                            "global::MicroSugar.Mxui.DrawControls.DrawingTemplatedControl.TemplateProperty",
                            "global::" + ns + "." + templateName + ".Create()"));
                    }
                    Visit(style.Elements().Where(e => e.Name.LocalName == "Style"), selectorTypes, string.Join(",", expanded));
                }
                catch (FormatException error)
                {
                    if (DrawingXamlObjectCompiler.IsLocated(error)) throw;
                    throw DrawingXamlObjectCompiler.WithLocation(style, error, "XAML", "<Style>");
                }
            }
        }
    }
    internal static string Compile(XElement element, string ns, string name,
        IReadOnlyDictionary<string, string> types,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol> staticMembers,
        out string? templateDeclaration, Func<XElement, string>? compileResources = null)
    {
        templateDeclaration = null;
        var theme = CopyWithNamespaces(element);
        theme.Attribute("xmlns")?.Remove();
        theme.Attribute(Xaml + "Key")?.Remove();
        var target = theme.Attribute("TargetType") ?? throw new FormatException("ControlTheme requires TargetType.");
        target.Value = TypeToken(target.Value);
        string? resourceExpression = null;
        var resourceProperties = theme.Elements().Where(e => e.Name.LocalName == "ControlTheme.Resources").ToArray();
        if (resourceProperties.Length > 1) throw new FormatException("Duplicate ControlTheme.Resources.");
        if (resourceProperties.Length == 1)
        {
            var section = resourceProperties[0];
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
            if (section.Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new FormatException("ControlTheme.Resources accepts resource entries only.");
            if (compileResources is null) throw new FormatException("ControlTheme.Resources requires the resource asset compiler.");
            var dictionary = section.Elements().Count() == 1 && section.Elements().Single().Name.LocalName == "ResourceDictionary"
                ? CopyWithNamespaces(section.Elements().Single())
                : new XElement(XName.Get("ResourceDictionary", DrawingXamlResourceCompiler.XmlNamespace), section.Elements().Select(CopyWithNamespaces));
            if (section.Annotation<DrawingXamlIncludeExpander.SourceOrigin>() is { } resourceOrigin &&
                dictionary.Annotation<DrawingXamlIncludeExpander.SourceOrigin>() is null) dictionary.AddAnnotation(resourceOrigin);
            resourceExpression = compileResources(dictionary);
            section.Remove();
        }
        var basedOn = theme.Attribute("BasedOn");
        string? basedOnExpression = null;
        if (basedOn is not null)
        {
            if (theme.Attribute("BasedOnFactory") is not null) throw new FormatException("BasedOn cannot be combined with BasedOnFactory.");
            var raw = basedOn.Value.Trim();
            const string prefix = "{StaticResource ";
            if (!raw.StartsWith(prefix, StringComparison.Ordinal) || !raw.EndsWith('}'))
                throw new FormatException("ControlTheme.BasedOn requires StaticResource.");
            var key = DrawingXamlFactoryResource.CompileKey(theme, raw[prefix.Length..^1].Trim(), objects).Expression;
            basedOnExpression = "(resources.TryFindResource(" + key + ", out var inheritedTheme) ? inheritedTheme as global::MicroSugar.Mxui.DrawControls.DrawingControlTheme ?? throw new global::System.InvalidOperationException(\"BasedOn resource has the wrong type.\") : throw new global::System.Collections.Generic.KeyNotFoundException(\"BasedOn resource was not found.\"))";
            basedOn.Remove();
        }
        var templates = theme.Elements().Where(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == "Template").ToArray();
        string? templateExpression = null;
        if (templates.Length > 1) throw new FormatException("A ControlTheme supports one Template setter.");
        if (templates.Length == 1)
        {
            if (theme.Attribute("TemplateFactory") is not null) throw new FormatException("Template setter cannot be combined with TemplateFactory.");
            var setter = templates[0];
            using var resourceLocation = DrawingXamlResourceKeys.EnterLocation(setter);
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(setter);
            if (setter.Attribute("Value") is { } adaptiveValue && !setter.HasElements &&
                DrawingConditionalCompiler.TryFactory(adaptiveValue.Value, DrawingCssValueKind.Object, nullable: true, out var adaptiveTemplate))
            {
                if (setter.Attributes().Count(a => !a.IsNamespaceDeclaration) != 2)
                    throw new FormatException("Template conditional setter accepts Property and Value only.");
                // A conditional template is evaluated per target by the normal
                // theme setter lifetime, rather than eagerly by TemplateFactory.
                setter.AddAnnotation(new DrawingXamlStyleCompiler.CompiledSetter(
                    "global::MicroSugar.Mxui.DrawControls.DrawingTemplatedControl.TemplateProperty", adaptiveTemplate));
            }
            else if (setter.Attribute("Value") is { } value && !setter.HasElements)
            {
                if (setter.Attributes().Count(a => !a.IsNamespaceDeclaration) != 2)
                    throw new FormatException("Template resource setter accepts Property and Value only.");
                var raw = value.Value.Trim();
                const string prefix = "{StaticResource ";
                if (!raw.StartsWith(prefix, StringComparison.Ordinal) || !raw.EndsWith('}'))
                    throw new FormatException("Template resource reference requires StaticResource.");
                var key = DrawingXamlFactoryResource.CompileKey(theme, raw[prefix.Length..^1].Trim(), objects).Expression;
                templateExpression = "(resources.TryFindResource(" + key + ", out var sharedTemplate) ? sharedTemplate as global::MicroSugar.Mxui.DrawControls.IDrawingTemplate ?? throw new global::System.InvalidOperationException(\"Template resource has the wrong type.\") : throw new global::System.Collections.Generic.KeyNotFoundException(\"Template resource was not found.\"))";
                theme.SetAttributeValue("TemplateFactory", "global::" + ns + "." + name + ".TemplatePlaceholder");
                setter.Remove();
            }
            else
            {
                if (setter.Attributes().Count(a => !a.IsNamespaceDeclaration) != 1 || setter.Elements().Count() != 1 ||
                    setter.Elements().Single().Name.LocalName != "ControlTemplate")
                    throw new FormatException("Template setter requires one inline ControlTemplate.");
                var template = CopyWithNamespaces(setter.Elements().Single());
                template.Attribute("xmlns")?.Remove();
                template.Name = XName.Get("ControlTemplate", DrawingXamlTemplateCompiler.XmlNamespace);
                template.SetAttributeValue("TargetType", (string?)template.Attribute("TargetType") is { } templateTarget
                    ? TypeToken(templateTarget) : target.Value);
                var templateName = name + "_Template";
                var bindings = DrawingXamlStyleCompiler.CurrentBindings;
                templateDeclaration = DrawingXamlTemplateCompiler.Compile(template.ToString(), ns, templateName, objects, properties,
                    bindings?.Attached, bindings?.Sources, bindings?.Converters, staticMembers: staticMembers,
                    knownModes: ReadConstantModes(theme));
                theme.SetAttributeValue("TemplateFactory", "global::" + ns + "." + templateName + ".Create");
                setter.Remove();
            }
        }
        if (!XamlNamespaceMappings.TryResolveType(theme, target.Value, types, out var ownerType))
            throw new FormatException("Unknown ControlTheme.TargetType: " + target.Value);
        var dataSetters = DrawingXamlDataTemplateCompiler.PrepareSetters(theme.Elements().Where(e => e.Name.LocalName == "Setter"),
            ns, name + "_ThemeData", objects, properties, staticMembers);
        if (dataSetters.Length > 0) templateDeclaration = (templateDeclaration ?? "") + dataSetters;
        var conditionalDeclarations = PrepareStyleTemplates(theme.Elements().Where(e => e.Name.LocalName == "Style"),
            ns, name, types, objects, properties, staticMembers, parentSelector: "^", ownerType: ownerType);
        if (conditionalDeclarations.Length > 0) templateDeclaration = (templateDeclaration ?? "") + conditionalDeclarations;
        foreach (var child in theme.DescendantsAndSelf())
        {
            if (child.Ancestors().Any(a => a.Name.LocalName == "Setter.Value")) continue;
            if (child.Name.LocalName is "ControlTheme" or "Setter" or "Setter.Value" or "Style" or "Animation" or "Style.Animations" or "Keyframe" or "KeyFrame")
                child.Name = XName.Get(child.Name.LocalName, DrawingXamlThemeCompiler.XmlNamespace);
        }
        if (basedOnExpression is not null && !theme.HasElements && theme.Attribute("TemplateFactory") is null)
            theme.SetAttributeValue("BasedOnFactory", "global::" + ns + "." + name + ".BasePlaceholder");
        var generated = DrawingXamlThemeCompiler.Compile(new XDocument(theme), ns, name, types, properties, staticMembers);
        generated = generated.Replace(" Create() =>", " Create(global::MicroSugar.Mxui.DrawControls.DrawingResourceDictionary resources) =>");
        if (templateExpression is not null)
            generated = generated.Replace("global::" + ns + "." + name + ".TemplatePlaceholder()", templateExpression);
        if (basedOnExpression is not null)
        {
            var marker = theme.Attribute("BasedOnFactory") is not null ? "global::" + ns + "." + name + ".BasePlaceholder()" : "null";
            var finalArgument = ", " + marker + ");";
            generated = generated.Replace(finalArgument, ", " + basedOnExpression + ");");
        }
        if (resourceExpression is not null)
            generated = generated.Replace(");\n}\n", ", resources: " + resourceExpression + ");\n}\n");
        return generated;
    }

    private static IReadOnlyDictionary<string, bool> ReadConstantModes(XElement theme)
    {
        var modes = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var setter in theme.Elements().Where(element => element.Name.LocalName == "Setter"))
            if (setter.Attribute("Property") is { } property && setter.Attribute("Value") is { } value && bool.TryParse(value.Value, out var enabled))
                modes[property.Value] = enabled;
        return modes;
    }

    internal sealed record InlineControlTemplate(string Factory);

    internal static void PrepareControlProperties(XDocument document, string ns, string className,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects, Action<XElement, string> compile)
    {
        var index = 0;
        // Compile property templates with the same factory as keyed resources, without
        // leaking a synthetic resource key into the owner's lookup scope.
        foreach (var section in document.Descendants().Where(e => e.Name.LocalName.EndsWith(".Template", StringComparison.Ordinal)
            && e.Elements().Any(child => child.Name.LocalName == "ControlTemplate")).ToArray())
        {
            if (section.Ancestors().Any(a => a != document.Root && a.Name.LocalName is ("ControlTheme" or "ControlTemplate"))) continue;
            if (section.Parent is not { } owner || section.Name != owner.Name.Namespace + (owner.Name.LocalName + ".Template") ||
                !DrawingXamlObjectCompiler.TryResolveObject(owner.Name, objects, out var control) ||
                !control.Properties.Contains("Template") || section.Attributes().Any(a => !a.IsNamespaceDeclaration) ||
                section.Elements().Count() != 1)
                throw new FormatException("Expected one ControlTemplate on a templated control.");
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
            var entry = section.Elements().Single();
            if (entry.Attribute(Xaml + "Key") is not null)
                throw new FormatException("An inline ControlTemplate cannot declare x:Key.");
            var template = CopyWithNamespaces(entry);
            if (template.Attribute("TargetType") is not { } target)
            {
                var prefix = owner.GetPrefixOfNamespace(owner.Name.Namespace);
                template.SetAttributeValue("TargetType", string.IsNullOrEmpty(prefix) ? owner.Name.LocalName : prefix + ":" + owner.Name.LocalName);
            }
            else if (!DrawingXamlTemplateCompiler.TryResolveTarget(template, target.Value, objects, out var declared) ||
                declared.TypeName != control.TypeName && control.AssignableTypes?.Contains(declared.TypeName) != true)
                throw new FormatException("Incompatible ControlTemplate.TargetType: " + target.Value);
            var name = className + "_InlineTemplate" + index++;
            template.Attribute("xmlns")?.Remove();
            template.Name = XName.Get("ControlTemplate", DrawingXamlTemplateCompiler.XmlNamespace);
            compile(template, name);
            section.RemoveNodes();
            section.AddAnnotation(new InlineControlTemplate("global::" + ns + "." + name + ".Create"));
        }
    }

    internal static IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol> PrepareObjectResources(
        XDocument document, string ns, string className,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? resourceFactories,
        out string declarations)
    {
        var factories = new Dictionary<string, DrawingXamlFactoryResourceSymbol>(resourceFactories ?? new Dictionary<string, DrawingXamlFactoryResourceSymbol>());
        var types = objects.ToDictionary(p => p.Key, p => p.Value.TypeName);
        var members = staticMembers ?? new Dictionary<string, DrawingXamlStaticMemberSymbol>();
        var helpers = new List<string>();
        var index = 0;
        void Append(string code) => helpers.Add(code[code.IndexOf("public static class ", StringComparison.Ordinal)..]);
        foreach (var section in document.Descendants().Where(e => e.Name.LocalName.EndsWith(".Resources", StringComparison.Ordinal) &&
            !e.Ancestors().Any(a => a.Name.LocalName is "ControlTheme" or "ControlTemplate")).ToArray())
        {
            var advanced = section.Descendants().Any(e => e.Name.LocalName is "ResourceDictionary.MergedDictionaries" or "ResourceDictionary.ThemeDictionaries");
            if (advanced)
            {
                var dictionary = section.Elements().Count() == 1 && section.Elements().Single().Name.LocalName == "ResourceDictionary"
                    ? CopyWithNamespaces(section.Elements().Single())
                    : new XElement(XName.Get("ResourceDictionary", DrawingXamlResourceCompiler.XmlNamespace), section.Elements().Select(CopyWithNamespaces));
                var name = className + "_ResourceDictionary" + index++;
                if (section.Annotation<DrawingXamlIncludeExpander.SourceOrigin>() is { } sectionOrigin &&
                    dictionary.Annotation<DrawingXamlIncludeExpander.SourceOrigin>() is null) dictionary.AddAnnotation(sectionOrigin);
                var input = Input.Value ?? (System.IO.Path.GetFullPath("Inline.mxaml"), (Func<string, string>)(_ => throw new FormatException("ResourceInclude requires a source path and reader.")));
                var asset = ApplicationXamlCompiler.CompileAsset(new XDocument(dictionary), ns, name,
                    types, objects, properties, factories, members, input.Item1, input.Item2, resources: true);
                Append(asset);
                var kinds = new Dictionary<string, DrawingCssValueKind>(StringComparer.Ordinal);
                void AddKind(string key, DrawingCssValueKind kind)
                {
                    if (kinds.TryGetValue(key, out var existing) && !DrawingCssCompiler.EquivalentKind(existing, kind))
                        throw new FormatException("Resource declarations across includes/variants have incompatible kinds: " + key);
                    kinds[key] = kind;
                }
                var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                void Collect(XElement dict, string file)
                {
                    file = dict.Annotation<DrawingXamlIncludeExpander.SourceOrigin>()?.Path ?? file;
                    foreach (var include in dict.Descendants().Where(e => e.Name.LocalName == "ResourceInclude" &&
                        !e.Ancestors().Any(a => a.Name.LocalName is "ControlTheme" or "ControlTemplate")))
                    {
                        var source = (string?)include.Attribute("Source") ?? "";
                        var path = MxuiResourceAssets.Resolve(source, file, input.Item1);
                        if (!active.Add(path)) throw new FormatException("ResourceInclude cycle: " + path);
                        var imported = DrawingXamlIncludeExpander.ExpandWithOrigins(input.Item2(path), path, input.Item2, out _);
                        Collect(imported.Root!, path); active.Remove(path);
                    }
                    foreach (var entry in dict.Descendants().Where(e => e.Attribute(Xaml + "Key") is not null &&
                        !e.Ancestors().Any(a => a.Name.LocalName is "ControlTheme" or "ControlTemplate")))
                    {
                        var key = DrawingXamlResourceKeys.Compile((string)entry.Attribute(Xaml + "Key")!, entry, types).Identity;
                        if (DrawingXamlBrushCompiler.IsBrushElement(entry)) AddKind(key, DrawingCssValueKind.Brush);
                        else if (DrawingXamlObjectCompiler.TryResourceKind(entry.Name, out var kind)) AddKind(key, kind);
                    }
                }
                Collect(dictionary, input.Item1);
                section.RemoveNodes();
                section.AddAnnotation(new ResourceAsset("global::" + ns + "." + name + ".Create()", kinds));
                continue;
            }
            if (section.Elements().Any(e => e.Name.LocalName == "ResourceDictionary"))
            {
                if (section.Elements().Count() != 1) throw new FormatException("Resources accepts one ResourceDictionary or direct entries, not both.");
                var dictionary = section.Elements().Single();
                if (dictionary.Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new FormatException("ResourceDictionary accepts no attributes.");
                DrawingXamlStyleCompiler.RequireWhitespaceOnly(dictionary);
                dictionary.ReplaceWith(dictionary.Elements().Select(CopyWithNamespaces).ToArray());
            }
        }
        PrepareControlProperties(document, ns, className, objects, CompileTemplate);

        void CompileTemplate(XElement template, string name)
        {
            template.Attribute("xmlns")?.Remove();
            template.Attribute(Xaml + "Key")?.Remove();
            template.Name = XName.Get("ControlTemplate", DrawingXamlTemplateCompiler.XmlNamespace);
            if (template.Attribute("TargetType") is { } target) target.Value = TypeToken(target.Value);
            var bindings = DrawingXamlStyleCompiler.CurrentBindings;
            Append(DrawingXamlTemplateCompiler.Compile(template.ToString(), ns, name, objects, properties,
                bindings?.Attached, bindings?.Sources, bindings?.Converters, staticMembers: members));
        }

        foreach (var entry in document.Descendants().Where(e => e.Name.LocalName is "ControlTheme" or "ControlTemplate").ToArray())
        {
            if (entry.Ancestors().Any(a => a.Name.LocalName is "ControlTheme" or "ControlTemplate")) continue;
            if (!entry.Ancestors().Any(a => a.Name.LocalName.EndsWith(".Resources", StringComparison.Ordinal))) continue;
            var key = entry.Attribute(Xaml + "Key") ?? throw new FormatException("A theme/template resource requires x:Key.");
            var name = className + "_InlineResource" + index++;
            var isTheme = entry.Name.LocalName == "ControlTheme";
            if (isTheme)
            {
                var code = Compile(entry, ns, name, types, objects, properties, members, out var template, dictionary =>
                {
                    var assetName = name + "_Resources";
                    var asset = ApplicationXamlCompiler.CompileAsset(new XDocument(dictionary), ns, assetName,
                        types, objects, properties, factories, members, Input.Value?.Path ?? System.IO.Path.GetFullPath("Inline.mxaml"),
                        Input.Value?.Read ?? (_ => throw new FormatException("ResourceInclude requires a source path and reader.")), resources: true);
                    Append(asset);
                    return "global::" + ns + "." + assetName + ".Create()";
                });
                if (template is not null) Append(template);
                Append(code);
            }
            else
            {
                CompileTemplate(CopyWithNamespaces(entry), name);
            }
            factories.Add(name, new(isTheme ? "global::MicroSugar.Mxui.DrawControls.DrawingControlTheme" : "global::MicroSugar.Mxui.DrawControls.IDrawingTemplate",
                "global::" + ns + "." + name + ".Create", RequiresResourceScope: isTheme));
            entry.ReplaceWith(new XElement(XName.Get("FactoryResource", DrawingXamlObjectCompiler.XmlNamespace), new XAttribute(key), new XAttribute("Factory", name)));
        }
        declarations = string.Join("\n", helpers);
        return factories;
    }
    internal static string TypeToken(string raw)
        => raw.StartsWith("{x:Type ", StringComparison.Ordinal) && raw.EndsWith('}') ? raw[8..^1].Trim() : raw;
}
