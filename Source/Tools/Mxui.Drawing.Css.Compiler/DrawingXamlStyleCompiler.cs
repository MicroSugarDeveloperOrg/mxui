using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using System.Threading;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time style-only XAML frontend for the same DrawingStyleSheet IR as CSS.</summary>
public static class DrawingXamlStyleCompiler
{
    internal sealed record CompiledSetter(string Field, string Expression, string? PropertyName = null);
    public const string XmlNamespace = "urn:mxui:drawing-style";
    private static readonly XNamespace Ns = XmlNamespace;
    internal sealed record BindingSymbols(
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> Attached,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> Sources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> Converters,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol>? Objects = null,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol>? Properties = null);
    private static readonly AsyncLocal<BindingSymbols?> BindingContext = new();
    private static readonly AsyncLocal<IReadOnlyDictionary<string, DrawingCssPropertySymbol>?> TemplateContext = new();
    private static readonly AsyncLocal<(string? Target, string? Owner)> SourceTypes = new();
    // Includes can be compiled before the dictionary supplying a setter. Resolve only
    // after the owning application has seen all variants, without changing factory order.
    internal sealed class ResourceTypes(ResourceTypes? parent = null)
    {
        private readonly Dictionary<string, DrawingCssValueKind> kinds = new(StringComparer.Ordinal);
        private readonly List<(string Key, DrawingCssValueKind Expected)> uses = new();
        private readonly List<ResourceTypes> children = new();

        internal ResourceTypes Child()
        {
            var child = new ResourceTypes(this);
            children.Add(child);
            return child;
        }

        internal void Declare(string key, DrawingCssValueKind kind) => kinds[key] = kind;

        internal void Declare(string key, XElement entry)
        {
            var kind = DrawingXamlBrushCompiler.IsBrushElement(entry) ? DrawingCssValueKind.Brush :
                DrawingXamlObjectCompiler.TryResourceKind(entry.Name, out var known) ? known : DrawingCssValueKind.Object;
            // A factory or conflicting variant makes the effective type unknown.
            kinds[key] = kinds.TryGetValue(key, out var previous) && !DrawingCssCompiler.EquivalentKind(previous, kind)
                ? DrawingCssValueKind.Object : kind;
        }

        internal void Require(string key, DrawingCssValueKind expected) => uses.Add((key, expected));

        private DrawingCssValueKind Lookup(string key) => kinds.TryGetValue(key, out var kind)
            ? kind : parent?.Lookup(key) ?? DrawingCssValueKind.Object;

        internal void Validate()
        {
            foreach (var (key, expected) in uses)
                CheckResourceType(key, Lookup(key), expected);
            foreach (var child in children) child.Validate();
        }
    }

    internal static void CheckResourceType(string key, DrawingCssValueKind actual, DrawingCssValueKind expected)
    {
        if (actual != DrawingCssValueKind.Object && expected != DrawingCssValueKind.Object &&
            !DrawingCssCompiler.EquivalentKind(actual, expected))
            throw new FormatException($"Resource '{key}' has the wrong value kind. Actual {DrawingCssCompiler.ScalarType(actual)}, expected {DrawingCssCompiler.ScalarType(expected)}.");
    }

    private static readonly AsyncLocal<ResourceTypes?> ResourceContext = new();
    internal static IDisposable EnterResources(ResourceTypes types)
    { var previous = ResourceContext.Value; ResourceContext.Value = types; return new ContextLease(() => ResourceContext.Value = previous); }

    internal static BindingSymbols? CurrentBindings => BindingContext.Value;
    internal static IDisposable EnterBindings(BindingSymbols symbols)
    { var previous = BindingContext.Value; BindingContext.Value = symbols; return new ContextLease(() => BindingContext.Value = previous); }
    internal static IDisposable EnterTemplateProperties(IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties)
    { var previous = TemplateContext.Value; TemplateContext.Value = properties; return new ContextLease(() => TemplateContext.Value = previous); }
    internal static IDisposable EnterSourceTypes(string? target, string? owner)
    { var previous = SourceTypes.Value; SourceTypes.Value = (target, owner); return new ContextLease(() => SourceTypes.Value = previous); }
    private sealed class ContextLease(Action restore) : IDisposable { public void Dispose() => restore(); }

    public static string Compile(string xaml, string namespaceName, string className,
        IReadOnlyDictionary<string, string> types,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers = null,
        IReadOnlyDictionary<string, DrawingEffectSymbol>? effects = null,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol>? objects = null)
    {
        using var effectScope = DrawingEffectSymbolScope.Enter(effects);
        ArgumentNullException.ThrowIfNull(xaml);
        ArgumentNullException.ThrowIfNull(types);
        ArgumentNullException.ThrowIfNull(properties);

        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xaml), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            });
            document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException error)
        {
            throw DrawingCompilerDiagnostics.WithCode(
                new FormatException("Invalid drawing style XAML.", error), DrawingCompilerDiagnostics.Syntax);
        }

        return Compile(document, namespaceName, className, types, properties, staticMembers, objects);
    }

    internal static string Compile(XDocument document, string namespaceName, string className,
        IReadOnlyDictionary<string, string> types,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers = null,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol>? objects = null)
    {
        using var staticScope = DrawingXamlStaticMemberScope.Enter(staticMembers);
        ArgumentNullException.ThrowIfNull(document);

        var root = document.Root;
        if (root is null || root.Name != Ns + "StyleSheet" ||
            root.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
            throw root is null ? DrawingCompilerDiagnostics.WithCode(
                new FormatException("The root must be a drawing StyleSheet without attributes."),
                DrawingCompilerDiagnostics.Syntax) :
                DrawingXamlObjectCompiler.WithLocation(root,
                    new FormatException("The root must be a drawing StyleSheet without attributes."),
                    "XAML", "<StyleSheet>");
        try { RequireWhitespaceOnly(root); }
        catch (FormatException error)
        { throw DrawingXamlObjectCompiler.WithLocation(root, error, "XAML", "<StyleSheet>"); }

        var styles = objects is null ? root : DrawingXamlInlineThemeCompiler.CopyWithNamespaces(root);
        var declarations = objects is null ? "" : DrawingXamlInlineThemeCompiler.PrepareStyleTemplates(styles.Elements(),
            namespaceName, className, types, objects, properties,
            staticMembers ?? new Dictionary<string, DrawingXamlStaticMemberSymbol>());
        return DrawingCssCompiler.Emit(namespaceName, className,
            CompileRules(styles, types, properties)) + declarations;
    }

    internal static IReadOnlyList<string> CompileRules(XElement root,
        IReadOnlyDictionary<string, string> types,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        string? xmlNamespace = null)
        => CompileRules(root.Elements(), types, properties, xmlNamespace);

    internal static IReadOnlyList<string> CompileRules(IEnumerable<XElement> styles,
        IReadOnlyDictionary<string, string> types,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        string? xmlNamespace = null, string? parentSelector = null, string? ownerType = null)
    {
        var elementNamespace = xmlNamespace is null ? Ns : XNamespace.Get(xmlNamespace);
        var rules = new List<string>();
        foreach (var style in styles)
        {
            try
            {
            if (style.Name != elementNamespace + "Style" ||
                style.Attributes().Count(attribute => !attribute.IsNamespaceDeclaration) != 1 ||
                style.Attribute("Selector") is not { } selectorAttribute)
                throw new FormatException("A Style requires exactly one Selector attribute.");
            RequireWhitespaceOnly(style);
            var selectorTypes = new Dictionary<string, string>(types, StringComparer.Ordinal);
            var normalized = NormalizeSelector(style, selectorAttribute.Value, selectorTypes);
            var expanded = ExpandSelectors(normalized, parentSelector);
            var selectorText = string.Join(",", expanded);
            IReadOnlyList<(string Selector, bool HasState)> selectors;
            try { selectors = DrawingCssCompiler.CompileSelectorList(selectorText, selectorTypes, properties, ownerType, exactTypes: true); }
            catch (FormatException error)
            {
                throw DrawingXamlObjectCompiler.WithLocation(selectorAttribute, error, "XAML",
                    "<Style>.Selector", DrawingCompilerDiagnostics.Selector);
            }
            var children = style.Elements().ToArray();
            if (children.Any(child => child.Name != elementNamespace + "Setter" &&
                child.Name != elementNamespace + "Animation" && child.Name != elementNamespace + "Style.Animations" && child.Name != elementNamespace + "Style"))
                throw new FormatException("A Style supports Setter, Animation and nested Style children only.");
            var selectorIndex = 0;
            foreach (var (selector, hasState) in selectors)
            {
                var current = expanded[selectorIndex++];
                var selectedType = DrawingCssCompiler.TerminalSelectorType(current, selectorTypes, ownerType);
                var scoped = selectedType is not null
                    ? DrawingCompilerProperties.ForOwner(properties, selectedType)
                    : DrawingCompilerProperties.ForSelector(properties, current, selectorTypes);
                var templateOwner = DrawingCssCompiler.TemplateOwnerSelectorType(current, selectorTypes, ownerType);
                using var sourceTypes = EnterSourceTypes(selectedType, templateOwner);
                using var templateScope = templateOwner is not null
                    ? EnterTemplateProperties(DrawingCompilerProperties.ForOwner(properties, templateOwner)) : null;
                var setters = CompileSetters(children.Where(child => child.Name == elementNamespace + "Setter"), scoped, xmlNamespace, selectorTypes);
                var animationElements = children.Where(child => child.Name == elementNamespace + "Animation").ToList();
                foreach (var section in children.Where(child => child.Name == elementNamespace + "Style.Animations"))
                {
                    if (section.Attributes().Any(a => !a.IsNamespaceDeclaration) || section.Elements().Any(a => a.Name != elementNamespace + "Animation")) throw new FormatException("Style.Animations accepts Animation children only.");
                    RequireWhitespaceOnly(section); animationElements.AddRange(section.Elements());
                }
                var animations = CompileAnimations(animationElements, scoped, xmlNamespace);
                if (setters.Count == 0 && animations.Count == 0)
                {
                    if (!children.Any(child => child.Name == elementNamespace + "Style"))
                        throw new FormatException("A Style requires at least one Setter, Animation or nested Style.");
                }
                else rules.Add(DrawingCssCompiler.CompileRule(selector, setters, hasState,
                    animations: animations, useSelectorSpecificity: false, sourceArguments: DrawingSourceEmitter.XmlArguments(style)));
            }
            rules.AddRange(CompileRules(children.Where(child => child.Name == elementNamespace + "Style"),
                selectorTypes, properties, xmlNamespace, selectorText, ownerType));
            }
            catch (FormatException error)
            {
                if (DrawingXamlObjectCompiler.IsLocated(error)) throw;
                throw DrawingXamlObjectCompiler.WithLocation(style, error, "XAML", "<Style>");
            }
        }
        return rules;
    }

    internal static string NormalizeSelector(XElement style, string selector, Dictionary<string, string> types)
        => System.Text.RegularExpressions.Regex.Replace(selector,
            @"([A-Za-z_][A-Za-z0-9_]*)\|([A-Za-z_][A-Za-z0-9_]*)(?![A-Za-z0-9_])", match =>
            {
                var quote = '\0';
                var brackets = 0;
                for (var i = 0; i < match.Index; i++)
                {
                    var c = selector[i];
                    if (quote != '\0') { if (c == quote) quote = '\0'; }
                    else if (c is '\'' or '"') quote = c;
                    else if (c == '[') brackets++;
                    else if (c == ']') brackets--;
                }
                // .class is a valid suffix after a type. Attached-property names and quoted
                // values inside [...] must instead remain intact for the property frontend.
                if (quote != '\0' || brackets != 0) return match.Value;
                if (!XamlNamespaceMappings.TryResolveType(style, match.Groups[1].Value + ":" + match.Groups[2].Value, types, out var type)) return match.Value;
                var alias = "MxuiSelectorType" + types.Count;
                while (types.ContainsKey(alias)) alias += "_";
                types[alias] = type;
                return alias;
            });

    internal static IReadOnlyList<string> ExpandSelectors(string selector, string? parentSelector)
    {
        var expanded = new List<string>();
        foreach (var part in DrawingCssCompiler.SplitSelectorList(selector))
        {
            var current = part.Trim();
            if (current.Length == 0) throw new FormatException("A selector cannot be empty.");
            if (parentSelector is null) expanded.Add(current);
            else foreach (var parent in DrawingCssCompiler.SplitSelectorList(parentSelector))
                expanded.Add(current.StartsWith('^') ? parent + current[1..] :
                    parent == "^" && (current.StartsWith(':') || current.StartsWith('.')) ? parent + current : parent + " " + current);
        }
        return expanded;
    }

    internal static IReadOnlyList<string> CompileSetters(IEnumerable<XElement> elements,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        string? xmlNamespace = null, IReadOnlyDictionary<string, string>? types = null)
    {
        var elementNamespace = xmlNamespace is null ? Ns : XNamespace.Get(xmlNamespace);
        var setters = new List<string>();
        using var transitionScope = DrawingXamlTransitionCompiler.Enter(properties, types);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var setter in elements)
        {
            using var resourceLocation = DrawingXamlResourceKeys.EnterLocation(setter);
            try
            {
                if (setter.Attribute("Property") is { } readDeclaration && properties.TryGetValue(readDeclaration.Value, out var readProperty) && readProperty.IsReadOnly)
                    throw new FormatException($"Cannot set read-only style property: '{readDeclaration.Value}'.");
                if (setter.Annotation<CompiledSetter>() is { } compiled)
                {
                    var field = compiled.PropertyName is { } propertyName && properties.TryGetValue(propertyName, out var scopedProperty)
                        ? scopedProperty.FieldName : compiled.Field;
                    if (!seen.Add(field)) throw new FormatException("Duplicate compiled setter.");
                    setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({field}, {compiled.Expression})");
                    continue;
                }
                if (setter.Attribute("Property") is { } declaration && properties.TryGetValue(declaration.Value, out var declaredProperty))
                    DrawingXamlValueCompiler.CheckDuplicate(declaration.Value, declaredProperty.FieldName, properties, seen);
                if (setter.Name == elementNamespace + "Setter" && setter.HasElements)
                {
                    if (setter.Attributes().Count(a => !a.IsNamespaceDeclaration) != 1 || setter.Attribute("Property") is not { } objectProperty ||
                        !properties.TryGetValue(objectProperty.Value, out var objectSymbol) || !DrawingCssCompiler.IsValidQualifiedType(objectSymbol.FieldName))
                        throw new FormatException("An object Setter requires a known Property and one Setter.Value element, without a Value attribute.");
                    RequireWhitespaceOnly(setter);
                    var sections = setter.Elements().Take(2).ToArray();
                    if (sections.Length != 1) throw new FormatException("An object Setter requires exactly one value.");
                    var valueElement = sections[0].Name.LocalName == "Setter.Value" ? sections[0].Elements().FirstOrDefault() : sections[0];
                    if (valueElement?.Name.LocalName == "MultiBinding" && CurrentBindings is { Objects: { } catalog } scope)
                    {
                        if (!seen.Add(objectProperty.Value)) throw new FormatException($"Duplicate style property '{objectProperty.Value}'.");
                        DrawingXamlObjectSymbol? Lookup(string? type) => catalog.Values.FirstOrDefault(o => o.TypeName == type);
                        var targetSymbol = Lookup(SourceTypes.Value.Target) ?? throw new FormatException("MultiBinding requires a known style target.");
                        var named = new Dictionary<string, DrawingXamlObjectSymbol>();
                        foreach (var child in valueElement.Elements())
                        {
                            var parsed = DrawingXamlObjectCompiler.ParseBindingExpression(child.Attribute("__mxuiBinding")?.Value ??
                                DrawingXamlMultiBindingCompiler.ChildMarkup(child));
                            if (parsed.ElementName is { } id && scope.Sources.TryGetValue(parsed.Path, out var path) && Lookup(path.TypeName) is { } found)
                                named[id] = found;
                        }
                        var recipe = DrawingXamlMultiBindingCompiler.Compile(valueElement, "target", targetSymbol, objectSymbol,
                            scope.Properties ?? properties, scope.Sources, scope.Converters, catalog, named, Lookup(SourceTypes.Value.Owner), true);
                        setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({objectSymbol.FieldName}, new global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory((target, property) => {recipe}.Evaluate(target, property)))");
                        continue;
                    }
                    var objectValue = sections[0].Name == elementNamespace + "Setter.Value" && !sections[0].HasElements &&
                        DrawingConditionalCompiler.TryFactory(sections[0].Value, objectSymbol.ValueKind, objectSymbol.IsNullable, out var conditionalValue)
                        ? conditionalValue
                        : sections[0].Name == elementNamespace + "Setter.Value"
                            ? DrawingXamlValueCompiler.Compile(sections[0], objectSymbol.ValueKind, objectSymbol.IsNullable)
                            : DrawingXamlValueCompiler.Element(sections[0], objectSymbol.ValueKind, objectSymbol.IsNullable);
                    if (!seen.Add(objectProperty.Value)) throw new FormatException($"Duplicate style property '{objectProperty.Value}'.");
                    setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({objectSymbol.FieldName}, {objectValue})");
                    continue;
                }
                if (setter.Name != elementNamespace + "Setter" || setter.HasElements ||
                    setter.Attributes().Count(attribute => !attribute.IsNamespaceDeclaration) != 2 ||
                    setter.Attribute("Property") is not { } propertyAttribute ||
                    setter.Attribute("Value") is not { } valueAttribute)
                    throw new FormatException("A Setter requires Property and Value attributes only.");
                RequireWhitespaceOnly(setter);
                if (!seen.Add(propertyAttribute.Value))
                    throw new FormatException($"Duplicate style property: '{propertyAttribute.Value}'.");
                if (valueAttribute.Value.StartsWith("{StaticResource ", StringComparison.Ordinal) && valueAttribute.Value.EndsWith('}') &&
                    (propertyAttribute.Value is "Theme" or "Template" || properties.ContainsKey(propertyAttribute.Value)))
                {
                    var resourceKey = DrawingXamlResourceKeys.Compile(valueAttribute.Value["{StaticResource ".Length..^1], setter, types);
                    if (properties.TryGetValue(propertyAttribute.Value, out var symbol))
                        ResourceContext.Value?.Require(resourceKey.Identity, symbol.ValueKind);
                    var key = resourceKey.Expression;
                    var field = propertyAttribute.Value == "Theme" ? "global::MicroSugar.Mxui.DrawControls.DrawingControl.ThemeProperty" :
                        propertyAttribute.Value == "Template" ? "global::MicroSugar.Mxui.DrawControls.DrawingTemplatedControl.TemplateProperty" : properties[propertyAttribute.Value].FieldName;
                    setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({field}, global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory.StaticResource({key}))");
                }
                else if (properties.TryGetValue(propertyAttribute.Value, out var resourceProperty) &&
                    valueAttribute.Value.StartsWith("{DynamicResource ", StringComparison.Ordinal) &&
                    valueAttribute.Value.EndsWith('}'))
                {
                    if (!DrawingCssCompiler.IsValidQualifiedType(resourceProperty.FieldName))
                        throw new FormatException($"Invalid style property: '{propertyAttribute.Value}'.");
                    var key = DrawingXamlResourceKeys.Reference(valueAttribute.Value, setter);
                    ResourceContext.Value?.Require(key.Identity, resourceProperty.ValueKind);
                    var reference = $"new global::MicroSugar.Mxui.DrawControls.DrawingStyleResourceReference({key.Expression})";
                    setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter(" +
                        $"{resourceProperty.FieldName}, {reference})");
                }
                else if (properties.TryGetValue(propertyAttribute.Value, out var templateProperty) &&
                    valueAttribute.Value.StartsWith("{TemplateBinding ", StringComparison.Ordinal))
                {
                    var raw = valueAttribute.Value.Trim();
                    var binding = DrawingXamlTemplateCompiler.ParseTemplateBindingExpression(raw);
                    var sourceName = binding.Path;
                    if (binding.Mode != "OneWay") throw new FormatException("TwoWay TemplateBinding belongs on template element properties, not shared Style setters.");
                    if (!raw.EndsWith('}') || TemplateContext.Value is not { } templateProperties ||
                        !templateProperties.TryGetValue(sourceName, out var source) ||
                        !DrawingCssCompiler.IsValidQualifiedType(source.FieldName))
                        throw new FormatException("TemplateBinding requires a compatible property on the ControlTheme target.");
                    var options = DrawingXamlObjectCompiler.CompileBindingOptions(binding, source.ValueKind, templateProperty.ValueKind,
                        CurrentBindings?.Converters ?? new Dictionary<string, DrawingXamlBindingConverterSymbol>(), "target",
                        new Dictionary<string, DrawingCssValueKind?>(), targetNullable: templateProperty.IsNullable, sourceNullable: source.IsNullable);
                    setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({templateProperty.FieldName}, new global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory((target, property) => global::MicroSugar.Mxui.DrawControls.DrawingStyleBinding.Template({source.FieldName}, {options}).Evaluate(target, property)))");
                }
                else if (properties.TryGetValue(propertyAttribute.Value, out var boundProperty) &&
                    valueAttribute.Value.StartsWith("{Binding ", StringComparison.Ordinal))
                {
                    var binding = DrawingXamlObjectCompiler.ParseBindingExpression(valueAttribute.Value);
                    if (binding.Mode is not ("OneWay" or "OneTime"))
                        throw new FormatException("Style Binding supports OneWay and OneTime; source-writing bindings belong on control properties.");
                    var symbols = CurrentBindings;
                    if ((binding.ElementName is not null || binding.RelativeSource is not null) && symbols?.Objects is { } sourceObjects)
                    {
                        symbols.Sources.TryGetValue(binding.Path, out var sourcePath);
                        DrawingXamlObjectSymbol? ObjectFor(string? name) => sourceObjects.Values.FirstOrDefault(value => value.TypeName == name);
                        var currentObject = ObjectFor(SourceTypes.Value.Target) ?? ObjectFor(sourcePath?.TypeName);
                        var templateObject = ObjectFor(SourceTypes.Value.Owner);
                        if (currentObject is null) throw new FormatException("Source style Binding requires a statically known selector target.");
                        var names = new Dictionary<string, DrawingXamlObjectSymbol>(StringComparer.Ordinal);
                        if (binding.ElementName is { } name)
                            names[name] = ObjectFor(sourcePath?.TypeName) ?? throw new FormatException($"ElementName '{name}' has no declaration-scope type.");
                        var sourceArguments = DrawingXamlObjectCompiler.CompileSourceBindingArguments(binding, boundProperty.ValueKind, "target",
                            currentObject, templateObject, names, sourceObjects, symbols.Properties ?? properties,
                            symbols.Sources, symbols.Converters, new Dictionary<string, DrawingCssValueKind?>(), targetNullable: boundProperty.IsNullable);
                        setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({boundProperty.FieldName}, new global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory((target, property) => global::MicroSugar.Mxui.DrawControls.DrawingStyleBinding.Source({sourceArguments}).Evaluate(target, property)))");
                        continue;
                    }
                    if (binding.RelativeSource is "TemplatedParent" or "Self")
                    {
                        var sourceProperties = binding.RelativeSource == "TemplatedParent" ? TemplateContext.Value : properties;
                        if (sourceProperties is null || !sourceProperties.TryGetValue(binding.Path, out var source) ||
                            !DrawingCssCompiler.IsValidQualifiedType(source.FieldName))
                            throw new FormatException("Relative style Binding requires a statically known source property.");
                        var options = DrawingXamlObjectCompiler.CompileBindingOptions(binding, source.ValueKind, boundProperty.ValueKind,
                            symbols?.Converters ?? new Dictionary<string, DrawingXamlBindingConverterSymbol>(), "target",
                            new Dictionary<string, DrawingCssValueKind?>(), targetNullable: boundProperty.IsNullable);
                        var reference = "global::MicroSugar.Mxui.DrawControls.DrawingSourceReference." + binding.RelativeSource;
                        setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({boundProperty.FieldName}, new global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory((target, property) => global::MicroSugar.Mxui.DrawControls.DrawingStyleBinding.Source({reference}, static element => ((global::MicroSugar.Mxui.BindableObject)element).GetValue({source.FieldName}), {source.FieldName}.Name, {options}).Evaluate(target, property)))");
                        continue;
                    }
                    var arguments = DrawingXamlObjectCompiler.CompileBindingArguments(valueAttribute.Value, boundProperty.ValueKind,
                        symbols?.Sources ?? new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
                        symbols?.Converters ?? new Dictionary<string, DrawingXamlBindingConverterSymbol>(), "target",
                        new Dictionary<string, DrawingCssValueKind?>(), targetNullable: boundProperty.IsNullable);
                    var factory = !binding.HasExternalSource ? "DataContext" : "ResourceSource";
                    setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({boundProperty.FieldName}, new global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory((target, property) => global::MicroSugar.Mxui.DrawControls.DrawingStyleBinding.{factory}({arguments}).Evaluate(target, property)))");
                }
                else if (properties.TryGetValue(propertyAttribute.Value, out var conditionalProperty) &&
                    DrawingConditionalCompiler.TryFactory(valueAttribute.Value, conditionalProperty.ValueKind, conditionalProperty.IsNullable, out var conditionalFactory))
                    setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({conditionalProperty.FieldName}, {conditionalFactory})");
                else if (properties.TryGetValue(propertyAttribute.Value, out var markupProperty) &&
                    DrawingMarkupCompiler.TryFactory(valueAttribute.Value, out var markupFactory))
                    setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({markupProperty.FieldName}, {markupFactory})");
                else if (properties.TryGetValue(propertyAttribute.Value, out var symbol) &&
                    DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(valueAttribute.Value,
                        symbol.ValueKind, out var literal, symbol.IsNullable))
                {
                    if (!DrawingCssCompiler.IsValidQualifiedType(symbol.FieldName))
                        throw new FormatException($"Invalid style property: '{propertyAttribute.Value}'.");
                    setters.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleSetter({symbol.FieldName}, {literal})");
                }
                else if (DrawingXamlValueCompiler.CompileSetter(propertyAttribute.Value, valueAttribute.Value,
                    properties, stringAttribute: true) is { } xamlSetter) setters.Add(xamlSetter);
            }
            catch (FormatException error)
            {
                if (DrawingXamlObjectCompiler.IsLocated(error)) throw;
                throw DrawingXamlObjectCompiler.WithLocation(setter, error, "XAML", "<Setter>",
                    DrawingCompilerDiagnostics.Property);
            }
        }
        return setters;
    }

    private static IReadOnlyList<string> CompileAnimations(IEnumerable<XElement> elements,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties, string? xmlNamespace)
    {
        var ns = xmlNamespace is null ? Ns : XNamespace.Get(xmlNamespace);
        var animations = new List<string>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var animation in elements)
        {
            try
            {
                RequireWhitespaceOnly(animation);
                if (animation.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None ||
                    a.Name.LocalName is not ("Property" or "Duration" or "Delay" or "RepeatCount" or "IterationCount" or "AutoReverse" or "PlaybackDirection" or "Easing" or "FillMode" or "SpeedRatio" or "DelayBetweenIterations" or "PlaybackBehavior"))))
                    throw new FormatException("Unsupported animation attribute.");
                var duration = animation.Attribute("Duration")?.Value.Trim() ?? throw new FormatException("Animation requires Duration.");
                var delay = animation.Attribute("Delay")?.Value.Trim() ?? "0ms";
                var animationEasing = ReadEasingElement(animation, ns, "Animation.Easing", animation.Attribute("Easing")?.Value.Trim());
                var durationSpan = DrawingAnimationDeclarationCompiler.ParseTime(duration);
                // DelayBetweenIterations holds the last frame after each iteration: the iteration grows by the gap and the
                // keyframes are compressed into the leading part. Alternating legs would hold twice, so that is rejected.
                var gap = animation.Attribute("DelayBetweenIterations") is { } gapAttribute
                    ? DrawingAnimationDeclarationCompiler.ParseTime(gapAttribute.Value.Trim()) : TimeSpan.Zero;
                if (gap < TimeSpan.Zero) throw new FormatException("DelayBetweenIterations cannot be negative.");
                if (gap > TimeSpan.Zero && ((animation.Attribute("PlaybackDirection")?.Value.Trim() is "Alternate" or "AlternateReverse") ||
                    animation.Attribute("AutoReverse")?.Value.Trim() == "true"))
                    throw new FormatException("DelayBetweenIterations is not supported with alternating playback.");
                var gapScale = 1d;
                if (gap > TimeSpan.Zero)
                {
                    gapScale = durationSpan.Ticks / (double)(durationSpan + gap).Ticks;
                    durationSpan += gap;
                    duration = durationSpan.TotalMilliseconds.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "ms";
                }
                // Avalonia SpeedRatio scales the whole animation clock (duration and delay).
                if (animation.Attribute("SpeedRatio") is { } speedAttribute)
                {
                    if (!double.TryParse(speedAttribute.Value.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var speed) ||
                        !double.IsFinite(speed) || speed <= 0)
                        throw new FormatException("SpeedRatio must be a positive number.");
                    durationSpan = TimeSpan.FromTicks((long)Math.Round(durationSpan.Ticks / speed));
                    duration = durationSpan.TotalMilliseconds.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "ms";
                    delay = (DrawingAnimationDeclarationCompiler.ParseTime(delay).TotalMilliseconds / speed).ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "ms";
                }
                if (animation.Attribute("RepeatCount") is not null && animation.Attribute("IterationCount") is not null) throw new FormatException("Use RepeatCount or IterationCount, not both.");
                var repeat = animation.Attribute("IterationCount")?.Value.Trim() ?? animation.Attribute("RepeatCount")?.Value.Trim() ?? "1";
                var direction = animation.Attribute("PlaybackDirection")?.Value.Trim() ?? "Normal";
                if (direction is not ("Normal" or "Reverse" or "Alternate" or "AlternateReverse")) throw new FormatException("Unsupported playback direction.");
                if (animation.Attribute("AutoReverse") is not null && animation.Attribute("PlaybackDirection") is not null) throw new FormatException("Use AutoReverse or PlaybackDirection, not both.");
                var reverse = animation.Attribute("AutoReverse")?.Value.Trim() ?? (direction is "Alternate" or "AlternateReverse" ? "true" : "false");
                var groups = new Dictionary<string, List<(string Position, string Value, string? Easing)>>(StringComparer.Ordinal);
                var compact = animation.Attribute("Property")?.Value.Trim();
                foreach (var frame in animation.Elements())
                {
                    if (frame.Name.LocalName == "Animation.Easing") continue; // property element; kept in its source namespace by the theme pipeline
                    if (frame.Name != ns + "KeyFrame" && frame.Name != ns + "Keyframe") throw new FormatException("Animation accepts KeyFrame children only.");
                    RequireWhitespaceOnly(frame);
                    if (frame.Attributes().Any(a => !a.IsNamespaceDeclaration && (a.Name.Namespace != XNamespace.None || a.Name.LocalName is not ("Position" or "Cue" or "Value" or "Easing" or "KeyTime" or "KeySpline"))))
                        throw new FormatException("Unsupported keyframe attribute.");
                    if (new[] { "Cue", "Position", "KeyTime" }.Count(name => frame.Attribute(name) is not null) > 1) throw new FormatException("Use one of Cue, Position or KeyTime.");
                    if (frame.Attribute("KeySpline") is not null && frame.Attribute("Easing") is not null) throw new FormatException("Use KeySpline or Easing, not both.");
                    string? position = frame.Attribute("Cue")?.Value.Trim() ?? frame.Attribute("Position")?.Value.Trim();
                    // Avalonia KeyTime is an absolute time within the (unscaled) Duration.
                    if (position is null && frame.Attribute("KeyTime") is { } keyTime)
                    {
                        var offset = DrawingAnimationDeclarationCompiler.ParseTime(keyTime.Value);
                        var total = DrawingAnimationDeclarationCompiler.ParseTime(animation.Attribute("Duration")!.Value);
                        if (total <= TimeSpan.Zero || offset > total) throw new FormatException("KeyTime must lie within Duration.");
                        position = (offset.Ticks * 100d / total.Ticks).ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "%";
                    }
                    if (position is null) throw new FormatException("KeyFrame requires Cue or KeyTime.");
                    if (!position.EndsWith('%')) position = (double.Parse(position, System.Globalization.CultureInfo.InvariantCulture) * 100).ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "%";
                    if (gapScale != 1d)
                        position = (double.Parse(position.TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture) * gapScale)
                            .ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "%";
                    void Add(string property, string value)
                    {
                        if (!groups.TryGetValue(property, out var frames)) groups.Add(property, frames = new());
                        frames.Add((position, DrawingXamlValueCompiler.CssColorValue(value, properties.TryGetValue(property, out var animationProperty) ? animationProperty.ValueKind : DrawingCssValueKind.Object),
                            frame.Attribute("Easing")?.Value.Trim() ?? frame.Attribute("KeySpline")?.Value.Trim()));
                    }
                    if (compact is not null)
                    {
                        if (frame.HasElements) throw new FormatException("Compact keyframes use Value, not Setter children.");
                        Add(compact, frame.Attribute("Value")?.Value.Trim() ?? throw new FormatException("Keyframe requires Value."));
                    }
                    else
                    {
                        if (frame.Attribute("Value") is not null || !frame.HasElements) throw new FormatException("KeyFrame requires Setter children.");
                        var frameProperties = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var setter in frame.Elements())
                        {
                            if (setter.Name != ns + "Setter" || setter.HasElements || setter.Attributes().Count(a => !a.IsNamespaceDeclaration) != 2 ||
                                setter.Attribute("Property") is not { } property || setter.Attribute("Value") is not { } value)
                                throw new FormatException("Animation Setter requires Property and Value.");
                            RequireWhitespaceOnly(setter);
                            if (!frameProperties.Add(property.Value.Trim())) throw new FormatException("Duplicate property in a keyframe.");
                            Add(property.Value.Trim(), value.Value.Trim());
                        }
                    }
                }
                if (groups.Count == 0) throw new FormatException("Animation requires keyframes.");
                foreach (var pair in groups)
                {
                    if (!seen.Add(pair.Key)) throw new FormatException("Duplicate animation property: " + pair.Key);
                    var frames = pair.Value;
                    if (gapScale != 1d && frames.Count > 0) frames.Add(("100%", frames[^1].Value, null)); // hold during the gap
                    var code = DrawingAnimationDeclarationCompiler.Compile(pair.Key, duration, delay, repeat, reverse,
                        animationEasing ?? "Linear", frames.Select(f => (f.Position, f.Value)).ToArray(), properties, frames.Select(f => f.Easing).ToArray(), iterationsPerLeg: compact is null || animation.Attribute("IterationCount") is not null || animation.Attribute("PlaybackDirection") is not null,
                        reverseDirection: direction is "Reverse" or "AlternateReverse", activeFraction: gapScale);
                    var fill = animation.Attribute("FillMode")?.Value.Trim() ?? (compact is null ? "None" : null);
                    if (fill is not null)
                    {
                        if (fill is not ("None" or "Forward" or "Backward" or "Both")) throw new FormatException("Unsupported FillMode.");
                        code += ".WithFillMode(global::MicroSugar.Mxui.DrawControls.DrawingAnimationFillMode." + fill + ")";
                    }
                    if (animation.Attribute("PlaybackBehavior")?.Value.Trim() is { } playback)
                    {
                        if (playback is not ("Auto" or "Always" or "OnlyIfVisible")) throw new FormatException("Unsupported PlaybackBehavior.");
                        code += ".WithPlaybackBehavior(global::MicroSugar.Mxui.DrawControls.DrawingAnimationPlaybackBehavior." + playback + ")";
                    }
                    animations.Add(code);
                }
            }
            catch (Exception error) when (error is FormatException or OverflowException)
            {
                if (error is FormatException located && DrawingXamlObjectCompiler.IsLocated(located)) throw;
                throw DrawingXamlObjectCompiler.WithLocation(animation, new FormatException(error.Message, error), "XAML", "<Animation>", DrawingCompilerDiagnostics.Property);
            }
        }
        return animations;
    }

    /// <summary>
    /// Reads an element-form easing (<c>&lt;Animation.Easing&gt;&lt;SplineEasing X1 Y1 X2 Y2/&gt;&lt;/Animation.Easing&gt;</c> or a
    /// named easing element such as <c>&lt;CubicEaseOut/&gt;</c>) as the text the Easing attribute accepts.
    /// </summary>
    private static string? ReadEasingElement(XElement owner, XNamespace ns, string propertyElementName, string? attributeValue)
    {
        var elements = owner.Elements().Where(e => e.Name.LocalName == propertyElementName).ToArray();
        if (elements.Length == 0) return attributeValue;
        if (elements.Length > 1 || attributeValue is not null) throw new FormatException("Easing is set more than once.");
        var section = elements[0];
        RequireWhitespaceOnly(section);
        if (section.Attributes().Any(a => !a.IsNamespaceDeclaration) || section.Elements().Count() != 1)
            throw new FormatException("Easing requires exactly one easing object.");
        var easing = section.Elements().Single();
        if (easing.HasElements) throw new FormatException("Easing objects cannot contain elements.");
        var attributes = easing.Attributes().Where(a => !a.IsNamespaceDeclaration).ToArray();
        if (easing.Name.LocalName == "SplineEasing")
        {
            if (attributes.Any(a => a.Name.LocalName is not ("X1" or "Y1" or "X2" or "Y2")))
                throw new FormatException("SplineEasing accepts X1, Y1, X2 and Y2.");
            string Read(string name, string fallback) => easing.Attribute(name)?.Value.Trim() ?? fallback;
            // Standard defaults: (0,0) and (1,1), a linear curve.
            return $"{Read("X1", "0")},{Read("Y1", "0")},{Read("X2", "1")},{Read("Y2", "1")}";
        }
        if (attributes.Length != 0) throw new FormatException($"Easing object '{easing.Name.LocalName}' has no configurable properties here.");
        return easing.Name.LocalName; // named easing; validated with the attribute form
    }

    internal static void RequireWhitespaceOnly(XElement element)
    {
        if (element.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)))
            throw new FormatException($"Unexpected text in {element.Name.LocalName}.");
    }
}
