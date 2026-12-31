using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Native: a single native view child (DrawingNativeViewHost), compiled as native markup.</summary>
public enum DrawingXamlContentKind { None, Children, Content, Native }

/// <summary>Explicit build-time object type, allowed property names, and child attachment mode.</summary>
public sealed record DrawingXamlObjectSymbol(string TypeName, DrawingXamlContentKind ContentKind,
    IReadOnlyList<string> Properties, string? ContentPropertyField = null,
    string? ContentPropertyName = null,
    IReadOnlyDictionary<string, DrawingXamlCollectionSymbol>? Collections = null,
    IReadOnlyDictionary<string, DrawingXamlObjectPropertySymbol>? ObjectProperties = null,
    bool ContentNullable = false,
    IReadOnlyList<DrawingXamlTemplatePartSymbol>? TemplateParts = null,
    IReadOnlyList<string>? AssignableTypes = null, bool ClrContent = false,
    // Children-mode content that collects data items (an items control's Items): x:String and other primitive
    // children compile to values, element children are added as declared item objects.
    bool ItemContent = false,
    // Settable CLR properties of simple literal kinds (not bindable): XAML literals compile to plain assignments.
    IReadOnlyDictionary<string, DrawingXamlClrPropertySymbol>? ClrProperties = null);

/// <summary>A settable non-bindable CLR property that accepts XAML literal values.</summary>
public sealed record DrawingXamlClrPropertySymbol(string MemberName, DrawingCssValueKind Kind, bool IsNullable);

/// <summary>Build-only contract metadata. Conditional modes unknown to the compiler defer to runtime.</summary>
public sealed record DrawingXamlTemplatePartSymbol(string Name, string TypeName,
    string Requirement = "Optional", string? RequiredWhen = null, string? CompatibleTypeName = null,
    string? Alias = null);

/// <summary>An explicitly registered single drawing-object CLR property.</summary>
/// <summary>An element-valued property slot. <paramref name="IsAnyObject"/>: an <c>object</c>-typed property (Header, Pane, …) that takes
/// the element path only when its property element holds a single element (typed values keep the value path).</summary>
public sealed record DrawingXamlObjectPropertySymbol(string MemberName, bool IsNullable = false, bool IsAnyObject = false);

/// <summary>A caller-owned object passed to an object-tree factory by a typed parameter.</summary>
public sealed record DrawingXamlBorrowedObjectSymbol(string TypeName);

/// <summary>A collection exposed by a generated object; null element kind means drawing object items.</summary>
public sealed record DrawingXamlCollectionSymbol(string MemberName, DrawingCssValueKind? ElementKind,
    string? CollectionTypeName = null, bool Assign = false);

/// <summary>An explicitly registered attached property and its allowed XAML target elements.</summary>
public sealed record DrawingXamlAttachedPropertySymbol(DrawingCssPropertySymbol Property,
    IReadOnlyList<string> Targets);

/// <summary>One typed property access in a generated DataContext binding path.</summary>
public sealed record DrawingXamlBindingPathSegmentSymbol(string TypeName, string PropertyName, string? IndexerArgument = null);

/// <summary>An explicitly registered DataContext path for AOT binding.</summary>
public sealed record DrawingXamlBindingSourceSymbol(string TypeName, string PropertyName,
    DrawingCssValueKind ValueKind, IReadOnlyList<DrawingXamlBindingPathSegmentSymbol>? Segments = null,
    bool IsNullable = false, bool IsWritable = false, string? ValueTypeName = null);

/// <summary>An explicitly registered static converter for a generated Binding.</summary>
public sealed record DrawingXamlBindingConverterSymbol(string TypeName, string MethodName,
    DrawingCssValueKind SourceKind, DrawingCssValueKind TargetKind,
    DrawingCssValueKind? ParameterKind = null, bool ParameterNullable = false,
    string? ConvertBackMethodName = null, bool? InputNullable = null, bool? ReverseInputNullable = null)
{
    internal DrawingBindingAssignment? Assignment { get; init; }
}

internal sealed record DrawingBindingAssignment(string Source, string Destination, string Kind);

/// <summary>An explicitly registered static field or property usable by x:Static.</summary>
public sealed record DrawingXamlStaticMemberSymbol(string TypeName, string MemberName,
    DrawingCssValueKind ValueKind);

internal sealed record DrawingXamlBindingExpression(string Path, string? ElementName,
    string? RelativeSource, string? AncestorType, int? AncestorLevel,
    string? FallbackValue, string? TargetNullValue, string? Converter,
    bool HasConverterParameter, string? ConverterParameter, string? StringFormat,
    string Mode, string? ResourceSourceKey, bool ResourceSourceDynamic, bool HasExplicitMode = false,
    string? StaticSourceMember = null, string AncestorTree = "Logical", bool Negate = false, string? UpdateSourceTrigger = null, string? Priority = null)
{
    internal bool HasExternalSource => ResourceSourceKey is not null || StaticSourceMember is not null;
}

/// <summary>Build-time XAML object-tree frontend. Generated code contains no runtime XML or reflection.</summary>
public static class DrawingXamlObjectCompiler
{
    private sealed class ResourceInfo(DrawingCssValueKind? scalarKind, string? objectVariable)
    {
        internal DrawingCssValueKind? ScalarKind { get; } = scalarKind;
        internal string? ObjectVariable { get; } = objectVariable;
        internal int Uses { get; set; }
    }

    public const string XmlNamespace = "urn:mxui:drawing";
    private static readonly XNamespace Ns = XmlNamespace;
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    internal static void NormalizeNames(XDocument document, IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        bool inferStyleId)
    {
        foreach (var element in document.Descendants())
            if (TryResolveObject(element.Name, objects, out var symbol))
            {
                if (element.Attribute("Name") is { } name)
                {
                    if (element.Attribute(XamlNs + "Name") is not null) throw WithLocation(name,
                        new FormatException("Name and x:Name cannot be combined."), "XAML", "Name");
                    element.SetAttributeValue(XamlNs + "Name", name.Value); name.Remove();
                }
                if (inferStyleId && symbol.Properties.Contains("StyleId") && element.Attribute("StyleId") is null &&
                    element.Attribute(XamlNs + "Name") is { } declared) element.SetAttributeValue("StyleId", declared.Value);
            }
    }
    internal static bool TryResolveObject(XName name,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        out DrawingXamlObjectSymbol symbol)
    {
        if (name.NamespaceName.Length != 0 && objects.TryGetValue(name.ToString(), out symbol!))
            return true;
        if (name.Namespace == Ns && objects.TryGetValue(name.LocalName, out symbol!))
            return true;
        if (XamlNamespaceMappings.TryResolveUsing(name, objects, static value => value.TypeName, out symbol!))
            return true;
        symbol = null!;
        return false;
    }

    internal static string GetContentPropertyName(DrawingXamlObjectSymbol symbol)
    {
        var name = symbol.ContentPropertyName ?? (symbol.ContentKind == DrawingXamlContentKind.Children ? "Children" : "Content");
        if (symbol.ContentNullable && (symbol.ContentKind != DrawingXamlContentKind.Content ||
            !symbol.ClrContent && string.IsNullOrWhiteSpace(symbol.ContentPropertyField)))
            throw new FormatException("Nullable Content requires a registered Content property field.");
        if (symbol.ClrContent && (symbol.ContentKind != DrawingXamlContentKind.Content || symbol.ContentPropertyField is not null))
            throw new FormatException("CLR Content requires a single content slot without a bindable field.");
        if (symbol.ContentPropertyName is not null &&
            (symbol.ContentKind is not (DrawingXamlContentKind.Content or DrawingXamlContentKind.Children) ||
             !DrawingCssCompiler.IsValidIdentifier(name)))
            throw new FormatException($"Invalid content property name: '{name}'.");
        if (symbol.ContentKind == DrawingXamlContentKind.Content && !symbol.ClrContent && symbol.ContentPropertyName is not null && name != "Content" &&
            (string.IsNullOrWhiteSpace(symbol.ContentPropertyField) ||
            !DrawingCssCompiler.IsValidQualifiedType(symbol.ContentPropertyField)))
            throw new FormatException($"Content property '{name}' requires a registered property field.");
        if (symbol.Collections is not null)
            foreach (var collection in symbol.Collections)
                if (!DrawingCssCompiler.IsValidIdentifier(collection.Key) ||
                    !DrawingCssCompiler.IsValidIdentifier(collection.Value.MemberName) ||
                    (collection.Value.ElementKind is { } kind && !DrawingCssCompiler.IsBindingKind(kind)) ||
                    collection.Key == "Resources" ||
                    (symbol.ContentKind == DrawingXamlContentKind.Children && collection.Key == "Children") ||
                    (symbol.ContentKind == DrawingXamlContentKind.Content && collection.Key == name) ||
                    (symbol.Properties.Contains(collection.Key, StringComparer.Ordinal) && !collection.Value.Assign) ||
                    (collection.Value.Assign && (collection.Value.CollectionTypeName is null || !DrawingCssCompiler.IsValidQualifiedType(collection.Value.CollectionTypeName))) ||
                    symbol.ObjectProperties?.ContainsKey(collection.Key) == true)
                    throw new FormatException($"Invalid or conflicting collection symbol: '{collection.Key}'.");
        if (symbol.ObjectProperties is not null)
            foreach (var property in symbol.ObjectProperties)
                if (!DrawingCssCompiler.IsValidIdentifier(property.Key) ||
                    !DrawingCssCompiler.IsValidIdentifier(property.Value.MemberName) ||
                    property.Key == "Resources" ||
                    (symbol.ContentKind == DrawingXamlContentKind.Children && property.Key == "Children") ||
                    (symbol.ContentKind == DrawingXamlContentKind.Content && property.Key == name))
                    throw new FormatException($"Invalid or conflicting object property symbol: '{property.Key}'.");
        return name;
    }

    internal static XElement[] ExpandChildrenProperty(XElement owner, DrawingXamlContentKind kind,
        IEnumerable<XElement> children, string collectionName = "Children")
    {
        var items = children.ToArray();
        if (kind != DrawingXamlContentKind.Children) return items;
        var sectionName = owner.Name.Namespace + (owner.Name.LocalName + "." + collectionName);
        var sections = items.Where(child => child.Name == sectionName).ToArray();
        if (sections.Length == 0) return items;
        if (sections.Length != 1 || items.Length != 1)
            throw new FormatException("Explicit and implicit Children cannot be combined or duplicated.");
        var section = sections[0];
        if (section.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration) ||
            section.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)))
            throw new FormatException("Children property element accepts only drawing objects.");
        return section.Elements().ToArray();
    }

    internal static bool CompileScalarCollection(XElement section, XElement owner,
        DrawingXamlObjectSymbol symbol, string variable, HashSet<string> seen, List<string> lines)
    {
        if (section.Name.Namespace != owner.Name.Namespace ||
            !section.Name.LocalName.StartsWith(owner.Name.LocalName + ".", StringComparison.Ordinal))
            return false;
        var name = section.Name.LocalName.Substring(owner.Name.LocalName.Length + 1);
        if (symbol.Collections is null || !symbol.Collections.TryGetValue(name, out var collection) ||
            collection.ElementKind is not { } elementKind) return false;
        if (!section.HasElements && !string.IsNullOrWhiteSpace(section.Value)) return false;
        // A writable collection may explicitly assign a collection object (or null),
        // rather than use the existing shorthand list of items. The value-property
        // path checks its exact CLR identity and nullable contract.
        if (collection.Assign && symbol.Properties.Contains(name) && collection.CollectionTypeName is not null)
        {
            var entries = section.Elements().Take(2).ToArray();
            if (entries.Length == 1 && (entries[0].Name == XamlNs + "Null" ||
                DrawingClrValueScope.TryResource(entries[0].Name, out var declaredKind) &&
                DrawingClrValueScope.IsCollection(declaredKind) && DrawingClrValueScope.Type(declaredKind, false) == collection.CollectionTypeName))
                return false;
        }
        if (!DrawingCssCompiler.IsValidIdentifier(name) ||
            !DrawingCssCompiler.IsValidIdentifier(collection.MemberName) ||
            !DrawingCssCompiler.IsBindingKind(elementKind) ||
            collection.CollectionTypeName is { } collectionType && !DrawingCssCompiler.IsValidQualifiedType(collectionType))
            throw new FormatException($"Invalid collection symbol: '{name}'.");
        if (!seen.Add(name)) throw new FormatException($"Duplicate XAML collection property: '{name}'.");
        if (section.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration) ||
            section.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)))
            throw new FormatException($"Collection '{name}' accepts only scalar entries.");
        var entryName = DrawingClrValueScope.IsCustom(elementKind) ? XName.Get("Custom") : elementKind switch
        {
            DrawingCssValueKind.String => XamlNs + "String",
            DrawingCssValueKind.Double or DrawingCssValueKind.Opacity => XamlNs + "Double",
            DrawingCssValueKind.Boolean => XamlNs + "Boolean",
            DrawingCssValueKind.Integer => XamlNs + "Int32",
            _ when DrawingCssCompiler.IsBindingKind(elementKind) => XNamespace.Get(XmlNamespace) + elementKind.ToString(),
            _ => throw new FormatException($"Unsupported collection element kind: '{elementKind}'.")
        };
        var values = new List<string>();
        if (collection.CollectionTypeName is not null && section.Elements().Take(129).Count() > 128)
            throw new FormatException("A custom collection supports at most 128 entries.");
        foreach (var entry in section.Elements())
        {
            if (DrawingClrValueScope.IsCustom(elementKind))
            {
                if (!DrawingClrValueScope.TryResource(entry.Name, out var customKind) || customKind != elementKind)
                    throw new FormatException($"Wrong collection element type for '{name}'.");
                values.Add(DrawingClrValueScope.Element(entry));
                continue;
            }
            if (!(elementKind == DrawingCssValueKind.Brush && DrawingXamlBrushCompiler.IsBrushElement(entry)) &&
                (!TryResourceKind(entry.Name, out var actualKind) || actualKind != elementKind))
                throw new FormatException($"Collection '{name}' requires x:{entryName.LocalName} entries.");
            var value = DrawingXamlValueCompiler.Element(entry, elementKind);
            values.Add(value);
        }
        if (collection.Assign)
            lines.Add($"{variable}.{collection.MemberName} = new {collection.CollectionTypeName} {{ {string.Join(", ", values)} }};");
        else foreach (var value in values) lines.Add($"{variable}.{collection.MemberName}.Add({value});");
        return true;
    }

    internal static bool TryBeginObjectCollection(XElement section, XElement owner,
        DrawingXamlObjectSymbol symbol, HashSet<string> seen, out DrawingXamlCollectionSymbol collection)
    {
        collection = null!;
        if (section.Name.Namespace != owner.Name.Namespace ||
            !section.Name.LocalName.StartsWith(owner.Name.LocalName + ".", StringComparison.Ordinal))
            return false;
        var name = section.Name.LocalName.Substring(owner.Name.LocalName.Length + 1);
        if (symbol.Collections is null || !symbol.Collections.TryGetValue(name, out collection!) ||
            collection.ElementKind is not null) return false;
        if (!seen.Add(name)) throw new FormatException($"Duplicate XAML collection property: '{name}'.");
        if (section.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
            throw new FormatException($"Collection '{name}' cannot have attributes.");
        return true;
    }

    internal static string? GetObjectCollectionResourceKey(XElement section)
    {
        var text = section.Nodes().OfType<XText>()
            .Where(node => !string.IsNullOrWhiteSpace(node.Value)).ToArray();
        if (section.HasElements)
        {
            if (text.Length != 0)
                throw new FormatException("Object collection cannot mix drawing items and text.");
            return null;
        }
        var value = section.Value.Trim();
        if (value.Length == 0) return null;
        const string prefix = "{StaticResource ";
        if (!value.StartsWith(prefix, StringComparison.Ordinal) || !value.EndsWith("}", StringComparison.Ordinal))
            throw new FormatException("Object collection supports only inline drawing items or one StaticResource.");
        return DrawingXamlResourceKeys.Reference(value, section).Identity;
    }

    internal static IReadOnlyList<(XElement? Element, string? ResourceKey, string? BorrowedKey)>
        ReadObjectCollectionItems(XElement section)
    {
        var items = new List<(XElement?, string?, string?)>();
        foreach (var node in section.Nodes())
        {
            if (node is XElement element)
            {
                items.Add((element, null, null));
                continue;
            }
            if (node is XComment) continue;
            if (node is not XText text)
                throw new FormatException("Object collection contains an unsupported XML node.");
            var value = text.Value;
            var index = 0;
            while (index < value.Length)
            {
                while (index < value.Length && char.IsWhiteSpace(value[index])) index++;
                if (index == value.Length) break;
                if (value[index] != '{')
                    throw new FormatException("Object collection accepts only inline objects, StaticResource, or BorrowedObject.");
                var depth = 1;
                var end = index + 1;
                for (; end < value.Length && depth != 0; end++)
                {
                    if (value[end] == '{') depth++;
                    else if (value[end] == '}') depth--;
                }
                if (depth != 0)
                    throw new FormatException("Unclosed object collection expression.");
                end--;
                var expression = value.Substring(index + 1, end - index - 1);
                const string resourcePrefix = "StaticResource ";
                const string borrowedPrefix = "BorrowedObject ";
                if (expression.StartsWith(resourcePrefix, StringComparison.Ordinal))
                {
                    var key = DrawingXamlResourceKeys.Compile(expression.Substring(resourcePrefix.Length), section).Identity;
                    items.Add((null, key, null));
                }
                else if (expression.StartsWith(borrowedPrefix, StringComparison.Ordinal))
                {
                    var key = expression.Substring(borrowedPrefix.Length).Trim();
                    if (!DrawingCssCompiler.IsValidIdentifier(key))
                        throw new FormatException($"Invalid borrowed object key: '{key}'.");
                    items.Add((null, null, key));
                }
                else throw new FormatException($"Unsupported object collection expression: '{{{expression}}}'.");
                index = end + 1;
            }
        }
        return items;
    }

    internal static IReadOnlyList<string> GetBorrowedObjectKeys(XElement section)
    {
        if (!section.Nodes().OfType<XText>().Any(node =>
            node.Value.Contains("{BorrowedObject ", StringComparison.Ordinal))) return [];
        return ReadObjectCollectionItems(section).Where(item => item.BorrowedKey is not null)
            .Select(item => item.BorrowedKey!).ToArray();
    }

    internal static bool TryBeginObjectProperty(XElement section, XElement owner,
        DrawingXamlObjectSymbol symbol, HashSet<string> seen, out DrawingXamlObjectPropertySymbol property)
    {
        property = null!;
        if (section.Name.Namespace != owner.Name.Namespace ||
            !section.Name.LocalName.StartsWith(owner.Name.LocalName + ".", StringComparison.Ordinal))
            return false;
        var name = section.Name.LocalName.Substring(owner.Name.LocalName.Length + 1);
        if (symbol.ObjectProperties is null || !symbol.ObjectProperties.TryGetValue(name, out property!))
            return false;
        if (property.IsAnyObject && !IsElementValue(section)) return false;
        if (!seen.Add(name)) throw new FormatException($"Duplicate XAML object property: '{name}'.");
        if (section.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
            throw new FormatException($"Object property '{name}' cannot have attributes.");
        return true;
    }

    /// <summary>True when an object-typed property element holds exactly one element that is not a typed value
    /// (brush, transform, x:Null, x:String, …), so it is compiled as an element and assigned.</summary>
    private static bool IsElementValue(XElement section)
    {
        var elements = section.Elements().ToArray();
        if (elements.Length != 1 || section.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value))) return false;
        var value = elements[0];
        if (value.Name.Namespace != section.Name.Namespace || value.Name.LocalName.Contains('.')) return false;
        return !TryResourceKind(value.Name, out _) && !DrawingXamlBrushCompiler.IsBrushElement(value) &&
            !DrawingXamlTransformCompiler.IsTransform(value.Name) && !DrawingXamlGeometryCompiler.IsGeometry(value.Name) && value.Name.LocalName != "MultiBinding";
    }

    internal static (XElement? Element, string? ResourceKey, bool IsNull) ReadObjectPropertyValue(
        XElement section, DrawingXamlObjectPropertySymbol property)
    {
        var elements = section.Elements().ToArray();
        if (elements.Length == 1 &&
            !section.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)))
            return (elements[0], null, false);
        if (elements.Length != 0)
            throw new FormatException("Object property requires exactly one inline drawing object, StaticResource, or x:Null.");
        if (section.Value.Trim() == "{x:Null}")
        {
            if (!property.IsNullable) throw new FormatException("x:Null requires a nullable object property.");
            return (null, null, true);
        }
        var key = GetObjectCollectionResourceKey(section);
        if (key is null)
            throw new FormatException("Object property requires one inline drawing object, StaticResource, or x:Null.");
        return (null, key, false);
    }

    internal static string? GetBorrowedObjectKey(XElement section)
    {
        if (section.HasElements) return null;
        var value = section.Value.Trim();
        const string prefix = "{BorrowedObject ";
        if (!value.StartsWith(prefix, StringComparison.Ordinal) || !value.EndsWith("}", StringComparison.Ordinal))
            return null;
        var key = value.Substring(prefix.Length, value.Length - prefix.Length - 1).Trim();
        if (!DrawingCssCompiler.IsValidIdentifier(key))
            throw new FormatException($"Invalid borrowed object key: '{key}'.");
        return key;
    }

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
        string? sourcePath = null, Func<string, string>? readSource = null)
    {
        using var effectScope = DrawingEffectSymbolScope.Enter(effects);
        using var resourceInput = DrawingXamlInlineThemeCompiler.EnterInput(sourcePath, readSource);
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
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            });
            document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException error)
        {
            throw DrawingCompilerDiagnostics.WithCode(
                new FormatException("Invalid drawing object XAML.", error), DrawingCompilerDiagnostics.Syntax);
        }

        return Compile(document, namespaceName, className, objects, properties, attachedProperties,
            bindingSources, bindingConverters, borrowedObjects, staticMembers, resourceFactories);
    }

    /// <summary>Generate an in-place DrawingUserControl initializer for a code-behind partial class.</summary>
    public static string CompilePage(string xaml, string namespaceName, string className,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        string? pageCssClassName = null, string? sourcePath = null, Func<string, string>? readSource = null)
    {
        using var resourceInput = DrawingXamlInlineThemeCompiler.EnterInput(sourcePath, readSource);
        ArgumentNullException.ThrowIfNull(xaml);
        using var reader = XmlReader.Create(new StringReader(xaml), new XmlReaderSettings
        { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        return Compile(document, namespaceName, className, objects, properties,
            new Dictionary<string, DrawingXamlAttachedPropertySymbol>(),
            new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
            new Dictionary<string, DrawingXamlBindingConverterSymbol>(),
            initializeExistingRoot: true, pageCssClassName: pageCssClassName);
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
        bool initializeExistingRoot = false, string? pageCssClassName = null,
        bool templateResourceScope = false, bool templateDataContext = false)
    {
        NormalizeNames(document, objects, inferStyleId: false);
        using var nativePageScope = NativeXamlFragmentScope.EnterPage(initializeExistingRoot);
        using var transitionScope = DrawingXamlTransitionCompiler.Enter(properties,
            objects.ToDictionary(entry => entry.Key, entry => entry.Value.TypeName));
        var localStyleDeclarations = DrawingXamlElementStyleCompiler.Prepare(document, namespaceName, className,
            objects, properties, resourceFactories, staticMembers);
        resourceFactories = DrawingXamlDataTemplateCompiler.Prepare(document, namespaceName, className,
            objects, properties, staticMembers, resourceFactories, out var dataDeclarations);
        resourceFactories = DrawingXamlInlineThemeCompiler.PrepareObjectResources(document, namespaceName, className,
            objects, properties, staticMembers, resourceFactories, out var inlineDeclarations);
        inlineDeclarations = localStyleDeclarations + dataDeclarations + inlineDeclarations;
        using var staticScope = DrawingXamlStaticMemberScope.Enter(staticMembers);
        using var resourceScope = DrawingXamlFactoryResource.Enter(resourceFactories);
        ArgumentNullException.ThrowIfNull(document);
        DrawingCssCompiler.ValidateFactoryName(namespaceName, className);

        if (document.Root is not { } root)
            throw DrawingCompilerDiagnostics.WithCode(
                new FormatException("A drawing root element is required."), DrawingCompilerDiagnostics.Syntax);
        if (initializeExistingRoot)
        {
            if (root.Name.LocalName != "DrawingUserControl" ||
                !TryResolveObject(root.Name, objects, out var pageSymbol) ||
                pageSymbol.TypeName != "global::MicroSugar.Mxui.DrawControls.DrawingUserControl" ||
                pageSymbol.ContentKind != DrawingXamlContentKind.Children)
                throw WithLocation(root, new FormatException("A drawing page requires a registered DrawingUserControl root."),
                    "XAML", $"<{root.Name.LocalName}>");
            if (root.Attribute(XamlNs + "Class")?.Value != namespaceName + "." + className)
                throw WithLocation(root, new FormatException("DrawingUserControl requires a matching x:Class."),
                    "XAML", $"<{root.Name.LocalName}>");
            if (pageCssClassName is not null)
                DrawingCssCompiler.ValidateFactoryName(namespaceName, pageCssClassName);
        }
        borrowedObjects ??= new Dictionary<string, DrawingXamlBorrowedObjectSymbol>();
        var borrowed = new SortedDictionary<string, DrawingXamlBorrowedObjectSymbol>(StringComparer.Ordinal);
        foreach (var section in root.DescendantsAndSelf())
        {
            if (!section.Name.LocalName.Contains('.', StringComparison.Ordinal)) continue;
            IReadOnlyList<string> keys;
            try { keys = GetBorrowedObjectKeys(section); }
            catch (FormatException error)
            {
                throw WithLocation(section, error, "XAML", $"<{section.Name.LocalName}>");
            }
            foreach (var key in keys)
                if (!borrowedObjects.TryGetValue(key, out var symbol) ||
                    !DrawingCssCompiler.IsValidQualifiedType(symbol.TypeName) || !borrowed.TryAdd(key, symbol))
                    throw WithLocation(section, new FormatException($"Unknown, invalid, or reused borrowed object: '{key}'."),
                        "XAML", $"<{section.Name.LocalName}>");
        }
        var lines = new List<string>();
        var deferred = new List<string>();
        var postOwnershipAttachments = new List<string>();
        var ownedResources = new List<(string Owner, string Key, string Variable)>();
        var ownedCollectionItems = new List<string>();
        var objectResources = new List<ResourceInfo>();
        var names = new List<(string Name, string Variable)>();
        var seenNames = new HashSet<string>(StringComparer.Ordinal);
        var namedObjects = CollectNamedObjectSymbols(root, objects,
            initializeExistingRoot ? "global::" + namespaceName + "." + className : null);
        var nextId = 0;
        var (rootVariable, rootType) = CompileElement(root, objects, properties, attachedProperties, bindingSources, bindingConverters,
            namedObjects, new Dictionary<string, ResourceInfo>(StringComparer.Ordinal), lines, deferred,
            ownedResources, ownedCollectionItems, objectResources, names, seenNames, ref nextId, isResource: false,
            postOwnershipAttachments: postOwnershipAttachments, existingRoot: initializeExistingRoot);
        DrawingXamlDrawingCompiler.ResolveElementReferences(deferred, names);
        if (templateResourceScope)
        {
            if (initializeExistingRoot || borrowed.Count != 0)
                throw new FormatException("A generated template cannot borrow constructor objects or initialize an existing root.");
            lines.Insert(2, $"{rootVariable}.Resources.MergedDictionaries.Add(resources);");
            if (templateDataContext) lines.Insert(3, $"{rootVariable}.DataContext = item;");
        }
        if (initializeExistingRoot && borrowed.Count != 0)
            throw WithLocation(root, new FormatException("DrawingUserControl pages do not support BorrowedObject constructor parameters."),
                "XAML", $"<{root.Name.LocalName}>");
        if (initializeExistingRoot)
            return BuildPageSource(namespaceName, className, rootType, pageCssClassName, lines, deferred,
                ownedResources, ownedCollectionItems, names, namedObjects, postOwnershipAttachments) + inlineDeclarations;
        var generatedPage = borrowed.Count == 0 && !templateResourceScope;
        var source = new StringBuilder("// <auto-generated />\n#nullable enable\nnamespace ").Append(namespaceName)
            .Append(";\n\npublic static class ").Append(className)
            .Append("\n{\n");
        if (generatedPage) source.Append(DrawingXamlPageRegistration.FactoryMembers(namespaceName, className, rootType));
        source.Append(generatedPage ? "    private static " : "    public static ").Append(rootType)
            .Append(generatedPage ? " CreateCore(global::System.Action<" + rootType + ">? initialize" : " Create(");
        source.Append(templateResourceScope
            ? (templateDataContext ? "object? item, " : "") + "global::MicroSugar.Mxui.DrawControls.DrawingResourceDictionary resources"
            : string.Join(", ", borrowed.Select(pair => pair.Value.TypeName + " borrowed_" + pair.Key)));
        source.Append(")\n    {\n");
        foreach (var key in borrowed.Keys)
            source.Append("        global::System.ArgumentNullException.ThrowIfNull(borrowed_").Append(key).Append(");\n");
        source
            .Append("        var created = new global::System.Collections.Generic.List<global::MicroSugar.Mxui.DrawControls.IDrawingElement>();\n")
            .Append("        var generatedStyles = global::MicroSugar.Mxui.DrawControls.DrawingStyles.BeginUpdate();\n")
            .Append("        try\n        {\n");
        DrawingFactoryPhaseEmitter.Begin(source, "            ", namespaceName + "." + className);
        DrawingFactoryPhaseEmitter.Append(source, lines, "            ");
        DrawingFactoryPhaseEmitter.Append(source, deferred, "            ");
        DrawingFactoryPhaseEmitter.Append(source, ["// Generated ownership and names"], "            ");
        if (ownedResources.Count != 0)
        {
            source.Append("            global::MicroSugar.Mxui.DrawControls.DrawingTree.AttachGeneratedResourceOwnership(")
                .Append(rootVariable);
            foreach (var (owner, key, variable) in ownedResources)
                source.Append(", (").Append(owner).Append(", ")
                    .Append(key).Append(", ").Append(variable).Append(')');
            source.Append(");\n");
        }
        if (ownedCollectionItems.Count != 0)
        {
            source.Append("            global::MicroSugar.Mxui.DrawControls.DrawingTree.AttachGeneratedElementOwnership(")
                .Append(rootVariable);
            foreach (var item in ownedCollectionItems) source.Append(", ").Append(item);
            source.Append(");\n");
        }
        DrawingFactoryPhaseEmitter.Append(source, postOwnershipAttachments, "            ");
        if (names.Count != 0)
        {
            source.Append("            global::MicroSugar.Mxui.DrawControls.DrawingTree.AttachGeneratedObjectNameScope(")
                .Append(rootVariable);
            foreach (var (name, variable) in names)
                source.Append(", (\"").Append(name).Append("\", ").Append(variable).Append(')');
            source.Append(");\n");
        }
        if (generatedPage) source.Append("            initialize?.Invoke(").Append(rootVariable).Append(");\n");
        DrawingFactoryPhaseEmitter.Append(source, ["// Style settlement"], "            ");
        return source.Append("            generatedStyles.Dispose();\n")
            .Append("            return ").Append(rootVariable)
            .Append(";\n        }\n        catch (global::System.Exception buildError)\n        {\n")
            .Append("            var errors = new global::System.Collections.Generic.List<global::System.Exception> { buildError };\n")
            .Append("            for (var i = created.Count - 1; i >= 0; i--)\n")
            .Append("                if (!created[i].IsDisposed)\n")
            .Append("                    try { created[i].Dispose(); } catch (global::System.Exception cleanupError) { errors.Add(cleanupError); }\n")
            .Append("            try { generatedStyles.Dispose(); } catch (global::System.Exception cleanupError) { errors.Add(cleanupError); }\n")
            .Append("            if (errors.Count > 1) throw new global::System.AggregateException(errors);\n")
            .Append("            throw;\n        }\n        finally { generatedStyles.Dispose(); }\n    }\n}\n").Append(inlineDeclarations).ToString();
    }

    private static string BuildPageSource(string namespaceName, string className, string rootType,
        string? pageCssClassName, List<string> lines, List<string> deferred,
        List<(string Owner, string Key, string Variable)> ownedResources,
        List<string> ownedCollectionItems, List<(string Name, string Variable)> names,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> namedObjects,
        List<string> postOwnershipAttachments)
    {
        var source = new StringBuilder("// <auto-generated />\n#nullable enable\nnamespace ").Append(namespaceName)
            .Append(";\n\npublic partial class ").Append(className).Append(" : ").Append(rootType)
            .Append("\n{\n    private readonly global::System.Collections.Generic.List<global::MicroSugar.Mxui.DrawControls.IDrawingElement> _generatedChildren = new();\n")
            .Append("    private global::System.IDisposable? _generatedStyleLease;\n")
            .Append("    private readonly global::System.Collections.Generic.List<global::System.IDisposable> _generatedResourceLeases = new();\n")
            .Append("    private bool _moduleInitialized;\n");
        source.Append(DrawingXamlPageRegistration.CodeBehindMembers(namespaceName, className));
        foreach (var (name, _) in names)
            if (namedObjects.TryGetValue(name, out var symbol))
                source.Append("    public ").Append(symbol.TypeName).Append(' ').Append(name)
                    .Append(" { get; private set; } = null!;\n");
        // Named native views inside DrawingNativeViewHost content (assigned by the native builder).
        if (NativeXamlFragmentScope.CurrentPage is { } nativePage)
            foreach (var (name, type) in nativePage.Named)
                source.Append("    public ").Append(type).Append(' ').Append(name).Append(" { get; private set; } = null!;\n");
        source.Append("    private void InitializeModule()\n    {\n")
            .Append("        if (_moduleInitialized) return;\n")
            .Append("        var created = new global::System.Collections.Generic.List<global::MicroSugar.Mxui.DrawControls.IDrawingElement>();\n")
            .Append("        var generatedStyles = global::MicroSugar.Mxui.DrawControls.DrawingStyles.BeginUpdate();\n")
            .Append("        try\n        {\n");
        DrawingFactoryPhaseEmitter.Begin(source, "            ", namespaceName + "." + className);
        DrawingFactoryPhaseEmitter.Append(source, lines, "            ");
        DrawingFactoryPhaseEmitter.Append(source, deferred, "            ");
        DrawingFactoryPhaseEmitter.Append(source, ["// Generated ownership and names"], "            ");
        if (ownedResources.Count != 0)
        {
            source.Append("            global::MicroSugar.Mxui.DrawControls.DrawingTree.AttachGeneratedResourceOwnership(this");
            foreach (var (owner, key, variable) in ownedResources)
                source.Append(", (").Append(owner).Append(", ")
                    .Append(key).Append(", ").Append(variable).Append(')');
            source.Append(");\n");
        }
        if (ownedCollectionItems.Count != 0)
        {
            source.Append("            global::MicroSugar.Mxui.DrawControls.DrawingTree.AttachGeneratedElementOwnership(this");
            foreach (var item in ownedCollectionItems) source.Append(", ").Append(item);
            source.Append(");\n");
        }
        DrawingFactoryPhaseEmitter.Append(source, postOwnershipAttachments, "            ");
        if (names.Count != 0)
        {
            source.Append("            global::MicroSugar.Mxui.DrawControls.DrawingTree.AttachGeneratedObjectNameScope(this");
            foreach (var (name, variable) in names)
                source.Append(", (").Append(DrawingCssCompiler.Quote(name)).Append(", ").Append(variable).Append(')');
            source.Append(");\n");
        }
        foreach (var (name, variable) in names)
            source.Append("            ").Append(name).Append(" = ").Append(variable).Append(";\n");
        if (pageCssClassName is not null)
            source.Append("            _generatedStyleLease = ").Append(pageCssClassName)
                .Append(".Create().AttachScope(this);\n");
        source.Append("            _generatedChildren.AddRange(created);\n")
            .Append("            _moduleInitialized = true;\n");
        DrawingFactoryPhaseEmitter.Append(source, ["generatedStyles.Dispose();", "OnGeneratedContentReady();"], "            ");
        source
            .Append("        }\n        catch (global::System.Exception buildError)\n        {\n")
            .Append("            var errors = new global::System.Collections.Generic.List<global::System.Exception> { buildError };\n")
            .Append("            try { _generatedStyleLease?.Dispose(); } catch (global::System.Exception cleanupError) { errors.Add(cleanupError); }\n")
            .Append("            _generatedStyleLease = null;\n")
            .Append("            foreach (var lease in _generatedResourceLeases) try { lease.Dispose(); } catch (global::System.Exception cleanupError) { errors.Add(cleanupError); }\n")
            .Append("            _generatedResourceLeases.Clear();\n")
            .Append("            _generatedChildren.Clear();\n")
            .Append("            _moduleInitialized = false;\n")
            .Append("            for (var i = created.Count - 1; i >= 0; i--)\n")
            .Append("                if (!created[i].IsDisposed)\n")
            .Append("                    try { created[i].Dispose(); } catch (global::System.Exception cleanupError) { errors.Add(cleanupError); }\n")
            .Append("            try { generatedStyles.Dispose(); } catch (global::System.Exception cleanupError) { errors.Add(cleanupError); }\n")
            .Append("            if (errors.Count > 1) throw new global::System.AggregateException(errors);\n")
            .Append("            throw;\n        }\n        finally { generatedStyles.Dispose(); }\n    }\n")
            .Append("    partial void OnGeneratedContentReady();\n")
            .Append("    protected override void OnDispose()\n    {\n")
            .Append("        using var styles = global::MicroSugar.Mxui.DrawControls.DrawingStyles.BeginUpdate();\n")
            .Append("        var errors = new global::System.Collections.Generic.List<global::System.Exception>();\n")
            // Preserve reverse declaration cleanup: a borrowed-child panel's
            // Dispose clears its collection, which would detach still-live owned
            // declarations if their parent died first. Template-generated trees
            // remain managed by their control, not by this declaration list.
            // Withdraw scope values only after these owned declarations retire.
            .Append("        for (var i = _generatedChildren.Count - 1; i >= 0; i--)\n")
            .Append("            if (!_generatedChildren[i].IsDisposed)\n")
            .Append("                try { _generatedChildren[i].Dispose(); } catch (global::System.Exception error) { errors.Add(error); }\n")
            .Append("        _generatedChildren.Clear();\n")
            .Append("        try { _generatedStyleLease?.Dispose(); } catch (global::System.Exception error) { errors.Add(error); }\n")
            .Append("        _generatedStyleLease = null;\n")
            .Append("        foreach (var lease in _generatedResourceLeases) try { lease.Dispose(); } catch (global::System.Exception error) { errors.Add(error); }\n")
            .Append("        _generatedResourceLeases.Clear();\n")
            .Append("        try { base.OnDispose(); } catch (global::System.Exception error) { errors.Add(error); }\n")
            .Append("        if (errors.Count == 1) global::System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0]).Throw();\n")
            .Append("        if (errors.Count > 1) throw new global::System.AggregateException(errors);\n")
            .Append("    }\n}\n");
        return source.ToString();
    }

    internal static IReadOnlyDictionary<string, DrawingXamlObjectSymbol> CollectNamedObjectSymbols(
        XElement root, IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects, string? rootClass = null)
    {
        var names = new Dictionary<string, DrawingXamlObjectSymbol>(StringComparer.Ordinal);
        foreach (var candidate in root.DescendantsAndSelf())
            if (candidate.Attribute(XamlNs + "Name") is { } attribute &&
                TryResolveObject(candidate.Name, objects, out var symbol))
                names.TryAdd(attribute.Value, rootClass is not null && ReferenceEquals(candidate, root)
                    ? symbol with { TypeName = rootClass } : symbol);
        return names;
    }

    private static (string Variable, string Type) CompileElement(XElement element,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> namedObjects,
        IReadOnlyDictionary<string, ResourceInfo> inheritedResources,
        List<string> lines, List<string> deferred,
        List<(string Owner, string Key, string Variable)> ownedResources,
        List<string> ownedCollectionItems,
        List<ResourceInfo> objectResources, List<(string Name, string Variable)> names,
        HashSet<string> seenNames, ref int nextId, bool isResource,
        List<string> postOwnershipAttachments, bool existingRoot = false, Action<string>? attachBeforeChildren = null)
    {
        try
        {
            return CompileElementCore(element, objects, properties, attachedProperties, bindingSources,
                bindingConverters, namedObjects, inheritedResources, lines, deferred, ownedResources, ownedCollectionItems, objectResources,
                names, seenNames, ref nextId, isResource, postOwnershipAttachments, existingRoot, attachBeforeChildren);
        }
        catch (FormatException error)
        {
            if (IsLocated(error)) throw;
            throw WithLocation(element, error, "XAML", $"<{element.Name.LocalName}>");
        }
    }

    private static (string Variable, string Type) CompileElementCore(XElement element,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> namedObjects,
        IReadOnlyDictionary<string, ResourceInfo> inheritedResources,
        List<string> lines, List<string> deferred,
        List<(string Owner, string Key, string Variable)> ownedResources,
        List<string> ownedCollectionItems,
        List<ResourceInfo> objectResources, List<(string Name, string Variable)> names,
        HashSet<string> seenNames, ref int nextId, bool isResource,
        List<string> postOwnershipAttachments, bool existingRoot, Action<string>? attachBeforeChildren)
    {
        if (!TryResolveObject(element.Name, objects, out var symbol) ||
            !DrawingCssCompiler.IsValidQualifiedType(symbol.TypeName))
            throw new FormatException($"Unknown or invalid drawing object: '{element.Name}'.");
        properties = DrawingCompilerProperties.ForOwner(properties, symbol.TypeName);
        var contentPropertyName = GetContentPropertyName(symbol);
        // Text blocks take standard XAML inline content (Run, Span, Bold, …, bare text) into Inlines.
        var inlineContent = DrawingXamlInlineCompiler.IsTextBlock(symbol) ? DrawingXamlInlineCompiler.Extract(element) : Array.Empty<XNode>();
        var textContent = string.Concat(element.Nodes().OfType<XText>().Select(node => node.Value)).Trim();
        if (textContent.Length != 0)
        {
            if (symbol.ContentKind != DrawingXamlContentKind.Content || !properties.TryGetValue(contentPropertyName, out var contentProperty) ||
                contentProperty.ValueKind != DrawingCssValueKind.Object || element.HasElements || element.Attribute(contentPropertyName) is not null)
                throw new FormatException($"Text content is not supported or conflicts with Content in '{element.Name.LocalName}'.");
            element.SetAttributeValue(contentPropertyName, textContent);
            foreach (var node in element.Nodes().OfType<XText>().ToArray()) node.Remove();
        }

        var variable = existingRoot ? "this" : "node" + nextId++;
        if (!existingRoot)
        {
            lines.Add($"var {variable} = new {symbol.TypeName}();");
            lines.Add($"created.Add({variable});");
        }
        lines.Add(DrawingSourceEmitter.Xml(variable, element));
        if (inlineContent.Count != 0)
        {
            // InlineUIContainer children are ordinary drawing elements of this page (names, resources, bindings).
            void CompileHosted(XElement hosted, ref int id, Action<string> attach) =>
                CompileElement(hosted, objects, properties, attachedProperties, bindingSources, bindingConverters,
                    namedObjects, inheritedResources, lines, deferred, ownedResources, ownedCollectionItems, objectResources, names, seenNames,
                    ref id, isResource: false, postOwnershipAttachments, attachBeforeChildren: attach);
            DrawingXamlInlineCompiler.Compile(inlineContent, variable, lines, ref nextId, bindingSources, bindingConverters, CompileHosted, deferred);
        }
        var allowed = new HashSet<string>(symbol.Properties, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var resources = new Dictionary<string, ResourceInfo>(StringComparer.Ordinal);
        foreach (var resource in inheritedResources) resources.Add(resource.Key, resource.Value);
        var children = new List<XElement>();
        XElement? resourceSection = null;
        foreach (var child in element.Elements())
        {
            if (child.Name == element.Name.Namespace + (element.Name.LocalName + ".Resources"))
            {
                if (resourceSection is not null) throw new FormatException("Duplicate Resources property element.");
                resourceSection = child;
            }
            else children.Add(child);
        }
        if (resourceSection is not null)
        {
            if (isResource) throw new FormatException("A drawing object resource cannot declare nested resources.");
            try
            {
                CompileResources(variable, resourceSection, objects, properties, attachedProperties, bindingSources, bindingConverters,
                    namedObjects, resources, lines, deferred, ownedResources, ownedCollectionItems, objectResources, names, seenNames, ref nextId,
                    postOwnershipAttachments);
            }
            catch (FormatException error)
            {
                if (IsLocated(error)) throw;
            throw WithLocation(resourceSection, error, "XAML", $"<{resourceSection.Name.LocalName}>",
                DrawingCompilerDiagnostics.Resource);
            }
        }

        foreach (var attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration) continue;
            if (existingRoot && attribute.Name == XamlNs + "Class") continue;
            if (attribute.Name.LocalName is "DisplayMemberPath" or "DisplayMemberBinding" &&
                TryDisplayMember(attribute, variable, deferred, bindingSources, bindingConverters,
                    resources.ToDictionary(item => item.Key, item => item.Value.ScalarKind, StringComparer.Ordinal))) continue;
            if (isResource && attribute.Name == XamlNs + "Key") continue;
            if (attribute.Name == XamlNs + "Name")
            {
                if (isResource) throw new FormatException("A drawing object resource cannot have x:Name.");
                if (!DrawingCssCompiler.IsValidIdentifier(attribute.Value) || !seenNames.Add(attribute.Value))
                    throw new FormatException($"Invalid or duplicate x:Name: '{attribute.Value}'.");
                names.Add((attribute.Value, variable));
                continue;
            }
            if (attribute.Name.LocalName.StartsWith("Classes.", StringComparison.Ordinal) &&
                DrawingXamlConditionalClassCompiler.TryAttribute(element, attribute, symbol, variable, deferred, false,
                    bindingSources, bindingConverters, resources.ToDictionary(item => item.Key, item => item.Value.ScalarKind, StringComparer.Ordinal)))
                continue;
            if (DrawingXamlGridCompiler.TryAttribute(attribute, symbol.TypeName, variable, seen, lines)) continue;
            ResolveAttachedAttribute(attribute, objects, attachedProperties);
            CompileXamlProperty(attribute, element.Name.LocalName, attribute.Name.LocalName, attribute.Value,
                () => CompileProperty(variable, element.Name.LocalName, symbol, attribute.Name.LocalName,
                    attribute.Value, allowed, objects, properties, attachedProperties, bindingSources, bindingConverters, namedObjects,
                    resources, seen, lines, deferred, isResource));
        }

        var contentChildren = new List<XElement>();
        XElement? explicitContent = null;
        foreach (var child in children)
        {
            if (child.Annotation<DrawingXamlElementStyleCompiler.CompiledStyles>() is { } localStyles)
            {
                if (!seen.Add("Styles")) throw new FormatException("Duplicate Styles property element.");
                foreach (var item in resources)
                    localStyles.Types.Declare(item.Key, item.Value.ScalarKind ?? DrawingCssValueKind.Object);
                localStyles.Types.Validate();
                postOwnershipAttachments.Add($"{variable}.Styles.Add({localStyles.Factory}.Create());");
                continue;
            }
            if (DrawingXamlDataTemplateCompiler.TryCollection(child, element, variable, seen, lines)) continue;
            if (child.Annotation<DrawingXamlInlineThemeCompiler.InlineControlTemplate>() is { } inline)
            {
                if (!seen.Add("Template")) throw new FormatException("Duplicate Template property.");
                deferred.Add($"{variable}.Template = {inline.Factory}();");
                continue;
            }
            if (child.Annotation<DrawingXamlDataTemplateCompiler.CompiledProperty>() is { } templateProperty)
            {
                if (!allowed.Contains(templateProperty.Name) || !properties.TryGetValue(templateProperty.Name, out var templateSymbol) ||
                    templateSymbol.ValueKind != templateProperty.Kind || !seen.Add(templateProperty.Name))
                    throw WithLocation(child, new FormatException("Invalid or duplicate template property: " + templateProperty.Name), "XAML", child.Name.LocalName);
                lines.Add($"{variable}.SetValue({templateSymbol.ForOwner(symbol.TypeName).FieldName}, {templateProperty.Factory}({variable}));");
                continue;
            }
            if (DrawingXamlInputBindingCompiler.TrySection(child, element, variable, seen, lines, bindingSources, bindingConverters, deferred)) continue;
            if (DrawingXamlTextDecorationCompiler.TrySection(child, element, variable, seen, lines)) continue;
            var treeVisualId=nextId;
            if (DrawingXamlTreeDataGridCompiler.TrySection(child, element, symbol, variable, seen, lines, bindingSources, deferred, bindingConverters: bindingConverters,registerName:(name,value)=>{if(!seenNames.Add(name))throw new FormatException("Duplicate column name.");names.Add((name,value));},compileVisual:visual=>{var (value,_)=CompileElement(visual,objects,properties,attachedProperties,bindingSources,bindingConverters,namedObjects,resources,lines,deferred,ownedResources,ownedCollectionItems,objectResources,names,seenNames,ref treeVisualId,isResource:false,postOwnershipAttachments);ownedCollectionItems.Add(value);return value;})){nextId=treeVisualId;continue;}
            if (DrawingXamlDataGridCompiler.TrySection(child, element, symbol, variable, seen, lines, bindingSources,
                    compileMarkup: (column, field, value, scope) => CompileValue(column, symbol, field, value, objects,
                        bindingSources, bindingConverters, namedObjects, properties, resources, lines, deferred, isResource,
                        columnScope: scope))) continue;
            if (DrawingXamlGridCompiler.TrySection(child, element, symbol.TypeName, variable, seen, lines, bindingSources, bindingConverters, deferred)) continue;
            if (symbol.ContentKind == DrawingXamlContentKind.Children &&
                child.Name == element.Name.Namespace + (element.Name.LocalName + "." + contentPropertyName))
            {
                contentChildren.Add(child);
                continue;
            }
            if (symbol.ContentKind == DrawingXamlContentKind.Content &&
                child.Name == element.Name.Namespace + (element.Name.LocalName + "." + contentPropertyName))
            {
                var contentValues = child.Elements().Take(2).ToArray();
                var leaf = contentValues.Length == 1 ? contentValues[0] : null;
                if (leaf is not null && (TryResourceKind(leaf.Name, out _) || DrawingXamlBrushCompiler.IsBrushElement(leaf) ||
                    leaf.Name == XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Null") &&
                    DrawingXamlValueCompiler.TryDrawingProperty(child, element, symbol, properties, seen,
                        out var contentValueProperty, out var contentValueExpression))
                {
                    lines.Add($"{variable}.SetValue({contentValueProperty.FieldName}, {contentValueExpression});");
                    continue;
                }
                if (explicitContent is not null) throw new FormatException("Duplicate Content property element.");
                explicitContent = child;
                continue;
            }
            if (child.Name.Namespace == element.Name.Namespace && child.Name.LocalName.Contains('.'))
            {
                if (DrawingXamlMultiBindingCompiler.TryCompileProperty(child, element, symbol, properties, seen, variable, deferred, bindingSources, bindingConverters, objects, namedObjects)) continue;
                if (DrawingXamlBrushCompiler.TryCompileConicProperty(child, element, symbol, properties, seen, out var conicProperty, out var conicPaint))
                {
                    lines.Add($"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {conicProperty.FieldName}, {conicPaint});");
                    continue;
                }
                if (TryBeginObjectProperty(child, element, symbol, seen, out var objectProperty))
                {
                    if (GetBorrowedObjectKey(child) is { } borrowedKey)
                    {
                        postOwnershipAttachments.Add($"{variable}.{objectProperty.MemberName} = borrowed_{borrowedKey};");
                        continue;
                    }
                    var (entry, key, isNull) = ReadObjectPropertyValue(child, objectProperty);
                    if (isNull) lines.Add($"{variable}.{objectProperty.MemberName} = null;");
                    else if (key is not null)
                    {
                        if (!resources.TryGetValue(key, out var resource) || resource.ObjectVariable is null)
                            throw new FormatException($"Unknown object property resource: '{key}'.");
                        ConsumeObjectResource(resource, child);
                        deferred.Add($"{variable}.{objectProperty.MemberName} = {resource.ObjectVariable};");
                    }
                    else
                    {
                        var (item, _) = CompileElement(entry!, objects, properties, attachedProperties,
                            bindingSources, bindingConverters, namedObjects, resources, lines, deferred, ownedResources,
                            ownedCollectionItems, objectResources, names, seenNames, ref nextId, isResource: false,
                            postOwnershipAttachments);
                        ownedCollectionItems.Add(item);
                        lines.Add($"{variable}.{objectProperty.MemberName} = {item};");
                    }
                    continue;
                }
                if (TryBeginObjectCollection(child, element, symbol, seen, out var objectCollection))
                {
                    try
                    {
                        foreach (var item in ReadObjectCollectionItems(child))
                        {
                            string itemValue;
                            if (item.Element is { } entry)
                            {
                                (itemValue, _) = CompileElement(entry, objects, properties, attachedProperties,
                                    bindingSources, bindingConverters, namedObjects, resources, lines, deferred, ownedResources,
                                    ownedCollectionItems, objectResources, names, seenNames, ref nextId, isResource: false,
                                    postOwnershipAttachments);
                                ownedCollectionItems.Add(itemValue);
                            }
                            else if (item.ResourceKey is { } key)
                            {
                                if (!resources.TryGetValue(key, out var resource) || resource.ObjectVariable is null)
                                    throw new FormatException($"Unknown object collection resource: '{key}'.");
                                ConsumeObjectResource(resource, child);
                                itemValue = resource.ObjectVariable;
                            }
                            else itemValue = "borrowed_" + item.BorrowedKey;
                            // Attach after generated ownership is recorded, preserving the XAML item order.
                            postOwnershipAttachments.Add($"{variable}.{objectCollection.MemberName}.Add({itemValue});");
                        }
                    }
                    catch (FormatException error)
                    {
                        throw WithLocation(child, error, "XAML", $"<{child.Name.LocalName}>");
                    }
                    continue;
                }
                if (CompileScalarCollection(child, element, symbol, variable, seen, lines)) continue;
                if (DrawingXamlPageTransitionCompiler.TryCompileProperty(child, element, symbol, properties, seen, variable, lines)) continue;
                // A visual brush names another element: its assignment needs the owner and runs once the tree exists.
                if (child.Elements().Take(2).Count() == 1 && DrawingXamlDrawingCompiler.IsVisualBrush(child.Elements().First().Name) &&
                    DrawingXamlBrushCompiler.TryCompileProperty(child, element, symbol, properties, seen, out var visualProperty, out var visualExpression, variable))
                {
                    deferred.Add($"{variable}.SetValue({visualProperty.FieldName}, {visualExpression});");
                    continue;
                }
                if (DrawingXamlValueCompiler.TryDrawingProperty(child, element, symbol, properties, seen,
                    out var valueProperty, out var valueExpression))
                {
                    lines.Add($"{variable}.SetValue({valueProperty.FieldName}, {valueExpression});");
                    continue;
                }
                if (DrawingXamlBrushCompiler.TryCompileProperty(child, element, symbol, properties,
                    seen, out var brushProperty, out var brushExpression, variable))
                {
                    // A visual brush names another element: assign it once the whole tree (and its names) exists.
                    (brushExpression.Contains("DrawingVisualBrush(", StringComparison.Ordinal) ? deferred : lines)
                        .Add($"{variable}.SetValue({brushProperty.FieldName}, {brushExpression});");
                    continue;
                }
                if (child.HasElements || child.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
                    throw new FormatException($"Property element '{child.Name.LocalName}' must contain only a scalar value.");
                var value = child.Value.Trim();
                CompileXamlProperty(child, element.Name.LocalName, child.Name.LocalName, value,
                    () => CompileProperty(variable, element.Name.LocalName, symbol, child.Name.LocalName,
                        value, allowed, objects, properties, attachedProperties, bindingSources, bindingConverters, namedObjects,
                        resources, seen, lines, deferred, isResource));
            }
            else contentChildren.Add(child);
        }
        List<string>? nativeContentLines = null;
        if (symbol.ContentKind == DrawingXamlContentKind.Native)
        {
            var nativeChildren = contentChildren;
            if (explicitContent is not null)
            {
                if (contentChildren.Count != 0) throw new FormatException("Explicit and implicit Content cannot be combined.");
                if (explicitContent.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
                    throw new FormatException("Content property element cannot have attributes.");
                nativeChildren = explicitContent.Elements().ToList();
                explicitContent = null;
            }
            if (nativeChildren.Count > 1)
                throw new FormatException($"'{element.Name.LocalName}' supports only one native child.");
            if (nativeChildren.Count == 1)
            {
                if (NativeXamlFragmentScope.NativeObjects is not { } nativeObjects)
                    throw new FormatException($"Native content inside '{element.Name.LocalName}' requires the native control symbols (reference Mxui.Controls).");
                if (NativeXamlFragmentScope.CurrentPage is not { } page)
                    throw new FormatException($"Native content inside '{element.Name.LocalName}' is supported in DrawingUserControl pages; set Content from code elsewhere.");
                nativeContentLines = MixedXamlCompiler.CompileNativeFragment(nativeChildren[0], nativeObjects, objects, properties,
                    attachedProperties, namespaceName: "", className: "", page.Named, seenNames, ref nextId, out var nativeVariable).ToList();
                nativeContentLines.Add($"{variable}.{contentPropertyName} = {nativeVariable};");
            }
            contentChildren = new List<XElement>();
        }
        contentChildren = ExpandChildrenProperty(element, symbol.ContentKind, contentChildren, contentPropertyName).ToList();
        if (symbol.ContentKind == DrawingXamlContentKind.None && contentChildren.Count != 0)
            throw new FormatException($"'{element.Name.LocalName}' cannot contain drawing children.");
        if (symbol.ContentKind == DrawingXamlContentKind.Content && contentChildren.Count > 1)
            throw new FormatException($"'{element.Name.LocalName}' supports only one drawing child.");
        if (explicitContent is not null && contentChildren.Count != 0)
            throw new FormatException("Explicit and implicit Content cannot be combined.");
        if (contentChildren.Count != 0 && seen.Contains(contentPropertyName))
            throw new FormatException("Explicit and implicit Content cannot be combined.");
        // Initialize this node's own properties before attaching it, then grow its subtree
        // in place. Reparenting a completed subtree repeats inheritance and ancestry work
        // for every level; ControlTemplate construction uses the same parent-first order.
        attachBeforeChildren?.Invoke(variable);
        foreach (var child in contentChildren)
        {
            if (symbol.ItemContent && TryItemLiteral(child, out var literal))
            { lines.Add($"{variable}.{contentPropertyName}.Add({literal});"); continue; }
            CompileElement(child, objects, properties, attachedProperties, bindingSources, bindingConverters,
                namedObjects, resources, lines, deferred, ownedResources, ownedCollectionItems, objectResources, names, seenNames,
                ref nextId, isResource: false, postOwnershipAttachments, attachBeforeChildren: childVariable =>
                    lines.Add(symbol.ContentKind == DrawingXamlContentKind.Children
                        ? $"{variable}.{contentPropertyName}.Add({childVariable});"
                        : AssignContent(variable, childVariable, symbol, contentPropertyName)));
        }
        if (nativeContentLines is not null) lines.AddRange(nativeContentLines);
        if (explicitContent is not null)
        {
            if (explicitContent.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
                throw new FormatException("Content property element cannot have attributes.");
            var values = explicitContent.Elements().ToArray();
            if (values.Length == 1 &&
                !explicitContent.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)))
            {
                CompileElement(values[0], objects, properties, attachedProperties, bindingSources, bindingConverters,
                    namedObjects, resources, lines, deferred, ownedResources, ownedCollectionItems, objectResources, names, seenNames,
                    ref nextId, isResource: false, postOwnershipAttachments, attachBeforeChildren: childVariable =>
                        lines.Add(AssignContent(variable, childVariable, symbol, contentPropertyName)));
            }
            else if (values.Length == 0)
            {
                const string prefix = "{StaticResource ";
                var value = explicitContent.Value.Trim();
                if (value == "{x:Null}")
                {
                    if (!symbol.ContentNullable)
                        throw new FormatException("x:Null requires a nullable Content property.");
                    if (!symbol.ClrContent && (string.IsNullOrWhiteSpace(symbol.ContentPropertyField) ||
                        !DrawingCssCompiler.IsValidQualifiedType(symbol.ContentPropertyField)))
                        throw new FormatException($"'{element.Name.LocalName}' needs a registered Content property field.");
                    lines.Add(AssignContent(variable, "null", symbol, contentPropertyName));
                }
                else if (GetBorrowedObjectKey(explicitContent) is { } borrowedKey)
                    postOwnershipAttachments.Add(AssignContent(variable, $"borrowed_{borrowedKey}", symbol, contentPropertyName));
                else if (properties.TryGetValue(contentPropertyName, out var textProperty) && textProperty.ValueKind == DrawingCssValueKind.Object &&
                    !value.StartsWith(prefix, StringComparison.Ordinal))
                    CompileProperty(variable, element.Name.LocalName, symbol, contentPropertyName, value, allowed, objects, properties,
                        attachedProperties, bindingSources, bindingConverters, namedObjects, resources, seen, lines, deferred, isResource);
                else
                {
                    if (!value.StartsWith(prefix, StringComparison.Ordinal) || !value.EndsWith('}'))
                        throw new FormatException("Object Content supports only an inline element, StaticResource, or x:Null.");
                    var key = DrawingXamlResourceKeys.Reference(value, explicitContent);
                    if (!resources.TryGetValue(key.Identity, out var resource) || resource.ObjectVariable is null)
                        throw new FormatException($"Unknown object resource: '{key}'.");
                    if (!symbol.ClrContent && (string.IsNullOrWhiteSpace(symbol.ContentPropertyField) ||
                        !DrawingCssCompiler.IsValidQualifiedType(symbol.ContentPropertyField)))
                        throw new FormatException($"'{element.Name.LocalName}' needs a registered Content property field.");
                    ConsumeObjectResource(resource, explicitContent);
                    deferred.Add(symbol.ClrContent ? AssignContent(variable, resource.ObjectVariable, symbol, contentPropertyName)
                        : $"{variable}.SetStaticResource({symbol.ContentPropertyField}, {key.Expression});");
                }
            }
            else throw new FormatException("Content property element requires exactly one drawing object.");
        }
        return (variable, symbol.TypeName);
    }

    private static void ConsumeObjectResource(ResourceInfo resource, XElement useSite)
    {
        if (resource.Uses != 0)
            throw WithLocation(useSite,
                new FormatException("A drawing object resource can be attached only once in generated markup; repeated resource lookup remains allowed."),
                "XAML", $"<{useSite.Name.LocalName}>", DrawingCompilerDiagnostics.Resource);
        resource.Uses++;
    }

    private static string AssignContent(string variable, string childVariable,
        DrawingXamlObjectSymbol symbol, string contentPropertyName) =>
        (symbol.ClrContent || contentPropertyName == "Content")
            ? $"{variable}.{contentPropertyName} = {childVariable};"
            : $"{variable}.SetValue({symbol.ContentPropertyField}, {childVariable});";

    private static void CompileProperty(string variable, string ownerName, DrawingXamlObjectSymbol owner,
        string name, string value, HashSet<string> allowed,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> namedObjects,
        IReadOnlyDictionary<string, ResourceInfo> resources, HashSet<string> seen,
        List<string> lines, List<string> deferred, bool isResource)
    {
        var ordinaryToken = name.StartsWith(ownerName + ".", StringComparison.Ordinal) ? name[(ownerName.Length + 1)..] : name;
        if (allowed.Contains(ordinaryToken) && properties.TryGetValue(ordinaryToken, out var declaredProperty))
            DrawingXamlValueCompiler.CheckDuplicate(ordinaryToken, declaredProperty.ForOwner(owner.TypeName).FieldName, properties, seen, owner.TypeName);
        if (!seen.Add(name)) throw new FormatException($"Duplicate XAML property: '{name}'.");
        if (name.Contains('.'))
        {
            var prefix = ownerName + ".";
            if (name.StartsWith(prefix, StringComparison.Ordinal) && !attachedProperties.ContainsKey(name))
            {
                var ordinaryName = name[prefix.Length..];
                if (!allowed.Contains(ordinaryName))
                    throw new FormatException(DrawingUntypedPropertyScope.Describe(owner.TypeName, ordinaryName) ?? $"Property '{name}' is not registered on '{ownerName}'.");
                if (!seen.Add(ordinaryName)) throw new FormatException($"Duplicate XAML property: '{ordinaryName}'.");
                if (!properties.TryGetValue(ordinaryName, out var ordinary))
                    throw new FormatException($"Unknown XAML property: '{ordinaryName}'.");
                CompileValue(variable, owner, ordinary, value, objects, bindingSources, bindingConverters, namedObjects, properties, resources, lines, deferred, isResource);
                return;
            }
            if (!attachedProperties.TryGetValue(name, out var attached) ||
                !attached.Targets.Contains(ownerName, StringComparer.Ordinal))
                throw new FormatException(DrawingUntypedPropertyScope.DescribeAttached(name) ?? $"Attached property '{name}' is not registered for '{ownerName}'.");
            CompileValue(variable, owner, attached.Property, value, objects, bindingSources, bindingConverters, namedObjects, properties, resources, lines, deferred, isResource);
            return;
        }
        if (!allowed.Contains(name) && owner.ClrProperties?.TryGetValue(name, out var clr) == true)
        {
            if (value.TrimStart().StartsWith("{", StringComparison.Ordinal) && !value.StartsWith("{}", StringComparison.Ordinal))
                throw new FormatException(DrawingUntypedPropertyScope.Describe(owner.TypeName, name) ?? $"'{name}' is a plain CLR property: it accepts literal values, not bindings or resources.");
            if (!DrawingCssCompiler.IsValidIdentifier(clr!.MemberName)) throw new FormatException("Invalid CLR property member.");
            lines.Add($"{variable}.{clr.MemberName} = {DrawingCssCompiler.CompileLiteral(value.StartsWith("{}", StringComparison.Ordinal) ? value[2..] : value, clr.Kind, stringAttribute: true)};");
            return;
        }
        if (!allowed.Contains(name))
            throw new FormatException(DrawingUntypedPropertyScope.Describe(owner.TypeName, name) ?? $"Property '{name}' is not registered on '{ownerName}'.");
        if (!properties.TryGetValue(name, out var property))
            throw new FormatException($"Unknown XAML property: '{name}'.");
        CompileValue(variable, owner, property, value, objects, bindingSources, bindingConverters, namedObjects, properties, resources, lines, deferred, isResource);
    }

    private static void CompileValue(string variable, DrawingXamlObjectSymbol owner,
        DrawingCssPropertySymbol property, string value,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> namedObjects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, ResourceInfo> resources,
        List<string> lines, List<string> deferred, bool isResource,
        string? columnScope = null, string? columnResourceFallback = null)
    {
        value = ApplyDefaultBindingMode(value, property);
        void EmitFactory(string factory) => deferred.Add(
            $"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {property.FieldName}, {factory});");
        if (property.IsReadOnly) throw new FormatException($"Cannot set read-only XAML property: '{property.FieldName}'.");
        if (!DrawingCssCompiler.IsValidQualifiedType(property.FieldName))
            throw new FormatException($"Invalid XAML property field: '{property.FieldName}'.");
        if (DrawingConditionalCompiler.TryFactory(value, property.ValueKind, property.IsNullable, out var conditionalFactory))
        {
            EmitFactory(columnScope is null ? conditionalFactory :
                $"new global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory((scope, property) => {conditionalFactory}.Evaluate(scope, property))");
            return;
        }
        if (DrawingMarkupCompiler.TryFactory(value, out var markupFactory))
        {
            EmitFactory(markupFactory);
            return;
        }
        if (TryCompileScalarLiteralExtension(value, property.ValueKind, out var literalExtension,
                property.IsNullable))
        {
            lines.Add($"{variable}.SetValue({property.FieldName}, {literalExtension});");
            return;
        }
        if (value.StartsWith('{'))
        {
            if (isResource) throw new FormatException("Object resources require literal scalar properties.");
            const string bindingPrefix = "{Binding ";
            if (value.StartsWith(bindingPrefix, StringComparison.Ordinal) && value.EndsWith('}'))
            {
                var resourceKinds = resources.ToDictionary(item => item.Key, item => item.Value.ScalarKind, StringComparer.Ordinal);
                var binding = ParseBindingExpression(value);
                if (columnScope is not null)
                {
                    if (binding.Mode is "TwoWay" or "OneWayToSource" || binding.Priority is not (null or "Local"))
                        throw new FormatException("Column property bindings support OneWay and OneTime at local priority. Use the column's Binding property for editable row values.");
                    var scope = variable + "_scope";
                    var relative = binding.ElementName is not null || binding.RelativeSource is not null;
                    var arguments = relative
                        ? CompileSourceBindingArguments(binding, property.ValueKind, scope, owner, null, namedObjects,
                            objects, properties, bindingSources, bindingConverters, resourceKinds, targetNullable: property.IsNullable)
                        : CompileBindingArguments(value, property.ValueKind, bindingSources, bindingConverters,
                            scope, resourceKinds, targetNullable: property.IsNullable);
                    var factory = relative ? "Source" : binding.HasExternalSource ? "ResourceSource" : "DataContext";
                    EmitFactory($"new global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory(({scope}, {variable}_property) => global::MicroSugar.Mxui.DrawControls.DrawingStyleBinding.{factory}({arguments}).Evaluate({variable}, {property.FieldName}))");
                }
                else if (binding.ElementName is not null || binding.RelativeSource is not null)
                {
                    var arguments = CompileSourceBindingArguments(binding, property.ValueKind, variable,
                        owner, null, namedObjects, objects, properties, bindingSources, bindingConverters, resourceKinds,
                        targetNullable: property.IsNullable);
                    deferred.Add($"{variable}.SetSourceBinding({property.FieldName}, {arguments});");
                }
                else if (binding.Priority is { } priority)
                {
                    // Standard BindingPriority: a one-way data-context contribution below the local value.
                    if (binding.HasExternalSource) throw new FormatException("Binding Priority is supported on element data-context bindings.");
                    var withoutPriority = System.Text.RegularExpressions.Regex.Replace(value, @",\s*Priority\s*=\s*\w+", "");
                    var arguments = CompileBindingArguments(withoutPriority, property.ValueKind, bindingSources, bindingConverters,
                        variable, resourceKinds, targetNullable: property.IsNullable);
                    deferred.Add($"{variable}.SetDataContextBinding({property.FieldName}, global::MicroSugar.Mxui.Data.BindableValuePriority.{priority}, {arguments});");
                }
                else
                {
                    var arguments = CompileBindingArguments(value, property.ValueKind, bindingSources, bindingConverters,
                        variable, resourceKinds, targetNullable: property.IsNullable);
                    deferred.Add($"{variable}.{(!binding.HasExternalSource ? "SetDataContextBinding" : "SetResourceSourceBinding")}({property.FieldName}, {arguments});");
                }
                return;
            }
            const string staticPrefix = "{StaticResource ";
            const string dynamicPrefix = "{DynamicResource ";
            var isStatic = value.StartsWith(staticPrefix, StringComparison.Ordinal);
            if ((!isStatic && !value.StartsWith(dynamicPrefix, StringComparison.Ordinal)) || !value.EndsWith('}'))
                throw new FormatException($"Unsupported XAML markup extension: '{value}'.");
            var key = DrawingXamlResourceKeys.Reference(value);
            if (resources.TryGetValue(key.Identity, out var resource) &&
                resource.ScalarKind is { } scalarKind)
                DrawingXamlStyleCompiler.CheckResourceType(key.Identity, scalarKind, property.ValueKind);
            // The generated tree must be linked before either resource expression resolves its scope.
            if (columnScope is not null)
            {
                if (isStatic && property.ValueKind == DrawingCssValueKind.DataTemplate)
                {
                    var member = property.FieldName.Split('.').Last();
                    var resourceVariable = variable + "_" + member + "_resource";
                    var lookup = $"{columnScope}.TryFindResource({key.Expression}, out var {resourceVariable})";
                    if (columnResourceFallback is not null)
                        lookup += $" || {columnResourceFallback}.TryFindResource({key.Expression}, out {resourceVariable})";
                    var read = $"({lookup}) ? {resourceVariable} as global::MicroSugar.Mxui.DrawControls.IDrawingDataTemplate ?? throw new global::System.InvalidOperationException(\"Column template resource has the wrong type.\") : throw new global::System.Collections.Generic.KeyNotFoundException(\"Column template resource was not found.\")";
                    deferred.Add($"{variable}.SetValue({property.FieldName}, {read});");
                }
                else if (isStatic && columnResourceFallback is not null)
                {
                    var resourceValue = variable + "_" + property.FieldName.Split('.').Last() + "_resource";
                    deferred.Add($"{variable}.SetValue({property.FieldName}, {columnScope}.TryFindResource({key.Expression}, out var {resourceValue}) ? {resourceValue} : global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ResolveStatic({columnResourceFallback}, {key.Expression}, {property.FieldName}.PropertyType));");
                }
                else
                {
                    var factory = isStatic ? "StaticResource" : "DynamicResource";
                    EmitFactory($"global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory.{factory}({key.Expression})");
                }
            }
            else
                deferred.Add(isStatic
                    ? $"{variable}.SetStaticResource({property.FieldName}, {key.Expression});"
                    : $"{variable}.SetDynamicResource({property.FieldName}, {key.Expression});");
            return;
        }
        lines.Add(DrawingXamlValueCompiler.CompileLocalAssignment(variable, property, value));
    }

    internal static void CompileTemplateColumnValue(string column, DrawingXamlObjectSymbol grid, DrawingCssPropertySymbol property,
        string value, string scope, IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        IReadOnlyDictionary<string, DrawingCssValueKind?> resources, List<string> initialize)
        => CompileValue(column, grid, property, value, objects, bindingSources, bindingConverters,
            new Dictionary<string, DrawingXamlObjectSymbol>(),
            properties, resources.ToDictionary(item => item.Key, item => new ResourceInfo(item.Value, null), StringComparer.Ordinal),
            initialize, initialize, isResource: false, columnScope: scope, columnResourceFallback: "context.Owner");

    internal static bool TryCompileScalarLiteralExtension(string value, DrawingCssValueKind kind,
        out string literal, bool nullable = false,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers = null)
    {
        staticMembers ??= DrawingXamlStaticMemberScope.Current;
        if (nullable && !DrawingCssCompiler.IsNullableKind(kind))
            throw new FormatException($"Cannot declare nullable for kind '{kind}'.");
        if (value == "{x:Null}")
        {
            if (!DrawingCssCompiler.IsNullableKind(kind) || !nullable)
                throw new FormatException($"x:Null requires a nullable {kind} property.");
            literal = "null";
            return true;
        }
        if (value.StartsWith("{}", StringComparison.Ordinal))
        {
            if (kind != DrawingCssValueKind.String)
                throw new FormatException("XAML markup escape requires a string scalar property.");
            literal = DrawingXamlValueCompiler.CompileLiteral(value[2..], kind, stringAttribute: true);
            return true;
        }
        if (value.StartsWith("{x:Static", StringComparison.Ordinal))
        {
            const string prefix = "{x:Static ";
            if (!value.StartsWith(prefix, StringComparison.Ordinal) || !value.EndsWith('}'))
                throw new FormatException($"Invalid x:Static expression: '{value}'.");
            var key = value[prefix.Length..^1].Trim();
            if (key.Length == 0 || key.Any(char.IsWhiteSpace) ||
                staticMembers is null || !staticMembers.TryGetValue(key, out var symbol) ||
                (kind != DrawingCssValueKind.Object && !DrawingCssCompiler.EquivalentKind(symbol.ValueKind, kind)) ||
                !DrawingCssCompiler.IsValidQualifiedType(symbol.TypeName) ||
                !DrawingCssCompiler.IsValidIdentifier(symbol.MemberName))
                throw new FormatException($"Unknown or incompatible x:Static member: '{key}'.");
            literal = $"{symbol.TypeName}.{symbol.MemberName}";
            return true;
        }
        literal = "";
        return false;
    }

    internal static DrawingXamlBindingExpression ParseBindingExpression(string value)
    {
        value = DrawingXamlBindingShorthand.Normalize(value);
        const string prefix = "{Binding ";
        if (!value.StartsWith(prefix, StringComparison.Ordinal) || !value.EndsWith('}'))
            throw new FormatException($"Invalid Binding expression: '{value}'.");
        var clauses = SplitBindingClauses(value[prefix.Length..^1]);
        var first = clauses[0].Trim();
        if (first.Length == 0) throw new FormatException("Binding requires a Path.");
        var positionalPath = !System.Text.RegularExpressions.Regex.IsMatch(first, @"^[A-Za-z_][A-Za-z0-9_]*\s*=");
        string? path = positionalPath ? first : null;
        string? elementName = null;
        string? relativeSource = null;
        string? ancestorType = null;
        int? ancestorLevel = null;
        string? ancestorTree = null;
        string? fallback = null;
        string? targetNull = null;
        string? converter = null;
        string? converterParameter = null;
        var hasConverterParameter = false;
        bool? negate = null;
        string? mode = null;
        string? stringFormat = null;
        string? updateSourceTrigger = null;
        string? priority = null;
        string? resourceSourceKey = null;
        string? staticSourceMember = null;
        bool resourceSourceDynamic = false;
        for (var index = positionalPath ? 1 : 0; index < clauses.Count; index++)
        {
            var clause = clauses[index].Trim();
            var equals = clause.IndexOf('=');
            if (equals < 1) throw new FormatException($"Invalid Binding option: '{clause}'.");
            var name = clause[..equals].Trim();
            var optionText = clause[(equals + 1)..].Trim();
            var rawValue = name == "Path" && optionText.Length > 0 && optionText[0] is not ('\'' or '"')
                ? optionText : ParseBindingOptionValue(optionText);
            switch (name)
            {
                case "Negate" when negate is null:
                    negate = rawValue switch { "True" or "true" => true, "False" or "false" => false, _ => throw new FormatException("Negate requires a Boolean literal.") };
                    break;
                case "Path" when path is null:
                    path = rawValue;
                    break;
                case "Path":
                    throw new FormatException(positionalPath
                        ? "Binding cannot combine a positional path with Path=."
                        : "Duplicate Binding Path option.");
                case "ElementName" when elementName is null:
                    if (!DrawingCssCompiler.IsValidIdentifier(rawValue))
                        throw new FormatException($"Invalid Binding ElementName: '{rawValue}'.");
                    elementName = rawValue;
                    break;
                case "RelativeSource" when relativeSource is null:
                    if (rawValue.StartsWith("{RelativeSource ", StringComparison.Ordinal) && rawValue.EndsWith('}'))
                    {
                        var sourceClauses = SplitBindingClauses(rawValue[16..^1]);
                        relativeSource = sourceClauses[0].Trim();
                        if (relativeSource.StartsWith("Mode=", StringComparison.Ordinal)) relativeSource = relativeSource[5..].Trim();
                        // {RelativeSource AncestorType=X}: a named ancestor option without a mode implies FindAncestor
                        // (standard XAML), so every clause is an option.
                        var optionClauses = sourceClauses.Skip(1);
                        if (relativeSource.Contains('=')) { optionClauses = sourceClauses; relativeSource = "FindAncestor"; }
                        foreach (var sourceClause in optionClauses)
                        {
                            var sourceEquals = sourceClause.IndexOf('=');
                            if (sourceEquals < 1) throw new FormatException("RelativeSource requires named ancestor options.");
                            var sourceName = sourceClause[..sourceEquals].Trim();
                            var sourceValue = ParseBindingOptionValue(sourceClause[(sourceEquals + 1)..].Trim());
                            switch (sourceName)
                            {
                                case "AncestorType" when ancestorType is null: ancestorType = ParseAncestorType(sourceValue); break;
                                case "AncestorLevel" when ancestorLevel is null: ancestorLevel = ParseAncestorLevel(sourceValue); break;
                                case "Tree" when ancestorTree is null: ancestorTree = ParseAncestorTree(sourceValue); break;
                                default: throw new FormatException($"Unknown or duplicate RelativeSource option: '{sourceName}'.");
                            }
                        }
                    }
                    else relativeSource = rawValue;
                    break;
                case "AncestorType" when ancestorType is null:
                    ancestorType = ParseAncestorType(rawValue);
                    break;
                case "AncestorLevel" when ancestorLevel is null:
                    ancestorLevel = ParseAncestorLevel(rawValue);
                    break;
                case "Tree" when ancestorTree is null: ancestorTree = ParseAncestorTree(rawValue); break;
                case "FallbackValue" when fallback is null: fallback = rawValue; break;
                case "TargetNullValue" when targetNull is null: targetNull = rawValue; break;
                case "Converter" when converter is null:
                    if (!((rawValue.StartsWith("{StaticResource ", StringComparison.Ordinal) || rawValue.StartsWith("{x:Static ", StringComparison.Ordinal)) && rawValue.EndsWith('}')) &&
                        !System.Text.RegularExpressions.Regex.IsMatch(rawValue, @"^(?:[A-Za-z_][A-Za-z0-9_]*:)?[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*$"))
                        throw new FormatException($"Invalid Binding converter: '{rawValue}'.");
                    converter = rawValue;
                    break;
                case "ConverterParameter" when !hasConverterParameter:
                    hasConverterParameter = true;
                    converterParameter = rawValue;
                    break;
                case "Mode" when mode is null:
                    mode = rawValue;
                    break;
                case "StringFormat" when stringFormat is null:
                    // WPF/XAML escape: a leading {} marks the rest as literal text, as in StringFormat={}{0:0.0} °C.
                    // "{}" is never a valid composite format, so the quoted form is unescaped the same way.
                    stringFormat = rawValue.StartsWith("{}", StringComparison.Ordinal) ? rawValue[2..] : rawValue;
                    break;
                case "Priority" when priority is null:
                    // Standard BindingPriority. LocalValue is the ordinary binding; Inherited/Unset/Animation have no binding form.
                    priority = rawValue switch { "LocalValue" => "Local", "Style" or "StyleTrigger" or "Template" => rawValue,
                        _ => throw new FormatException($"Unsupported Binding Priority: '{rawValue}'.") };
                    break;
                case "UpdateSourceTrigger" when updateSourceTrigger is null:
                    // Standard UpdateSourceTrigger: when a source-writing binding writes back.
                    updateSourceTrigger = rawValue is "Default" or "PropertyChanged" or "LostFocus" or "Explicit" ? rawValue
                        : throw new FormatException($"Unsupported Binding UpdateSourceTrigger: '{rawValue}'.");
                    break;
                case "Source" when resourceSourceKey is null && staticSourceMember is null:
                    const string referencePrefix = "{x:Reference ";
                    if (rawValue.StartsWith(referencePrefix, StringComparison.Ordinal) && rawValue.EndsWith('}'))
                    {
                        if (elementName is not null)
                            throw new FormatException("Binding cannot combine Source and ElementName.");
                        elementName = rawValue[referencePrefix.Length..^1].Trim();
                        if (!DrawingCssCompiler.IsValidIdentifier(elementName))
                            throw new FormatException($"Invalid Binding ElementName: '{elementName}'.");
                        break;
                    }
                    if (rawValue.StartsWith("{x:Static ", StringComparison.Ordinal) && rawValue.EndsWith('}'))
                    {
                        staticSourceMember = rawValue[10..^1].Trim();
                        if (staticSourceMember.Length == 0 || staticSourceMember.Any(char.IsWhiteSpace)) throw new FormatException("Invalid static Binding Source.");
                        break;
                    }
                    var dynamicPrefix = "{DynamicResource ";
                    var staticPrefix = "{StaticResource ";
                    resourceSourceDynamic = rawValue.StartsWith(dynamicPrefix, StringComparison.Ordinal);
                    var sourcePrefix = resourceSourceDynamic ? dynamicPrefix : staticPrefix;
                    if (!rawValue.StartsWith(sourcePrefix, StringComparison.Ordinal) || !rawValue.EndsWith('}'))
                        throw new FormatException("Binding Source requires StaticResource or DynamicResource.");
                    resourceSourceKey = rawValue[sourcePrefix.Length..^1].Trim();
                    break;
                default: throw new FormatException($"Unknown or duplicate Binding option: '{name}'.");
            }
        }
        if (mode is not null and not ("OneWay" or "OneTime" or "TwoWay" or "OneWayToSource"))
            throw new FormatException($"Unsupported Binding Mode: '{mode}'.");
        // Identity bindings are tree references, not reflection-based property access.
        if (path is null && (elementName is not null || relativeSource is not null)) path = ".";
        if (path is null) throw new FormatException("Binding requires a Path.");
        if (path != "." && !(relativeSource is "Ancestor" or "FindAncestor" or "Self" &&
            System.Text.RegularExpressions.Regex.IsMatch(path, @"^\((?:\w+:)?\w+\.\w+\)$")))
            _ = DrawingBindingPathSyntax.Parse(path);
        if (path == "." && mode is "TwoWay" or "OneWayToSource")
            throw new FormatException("Identity bindings support OneWay/OneTime mode.");
        if (negate == true && (converter is not null || hasConverterParameter))
            throw new FormatException("Boolean negation cannot combine with Converter or ConverterParameter.");
        if ((elementName is not null ? 1 : 0) + (relativeSource is not null ? 1 : 0) +
            (resourceSourceKey is not null || staticSourceMember is not null ? 1 : 0) > 1)
            throw new FormatException("Binding cannot combine Source, ElementName and RelativeSource.");
        if (relativeSource == "FindAncestor")
        {
            relativeSource = "Ancestor";
            ancestorTree ??= "Visual";
        }
        switch (relativeSource)
        {
            case null when ancestorType is not null || ancestorLevel is not null || ancestorTree is not null:
            case "Self" or "TemplatedParent" when ancestorType is not null || ancestorLevel is not null || ancestorTree is not null:
            case "Ancestor" when ancestorType is null:
                throw new FormatException("Invalid Binding RelativeSource and ancestor options.");
            case null or "Self" or "Ancestor" or "TemplatedParent":
                break;
            default:
                throw new FormatException($"Unknown Binding RelativeSource: '{relativeSource}'.");
        }
        return new DrawingXamlBindingExpression(path, elementName, relativeSource, ancestorType,
            ancestorLevel, fallback, targetNull,
            converter, hasConverterParameter, converterParameter, stringFormat, mode ?? "OneWay",
            resourceSourceKey, resourceSourceDynamic, mode is not null, staticSourceMember, ancestorTree ?? "Logical", negate == true, updateSourceTrigger, priority == "Local" ? null : priority);
    }

    private static int ParseAncestorLevel(string value)
        => int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
            out var level) && level > 0 ? level : throw new FormatException($"Invalid Binding AncestorLevel: '{value}'.");

    private static string ParseAncestorTree(string value)
        => value is "Logical" or "Visual" ? value : throw new FormatException($"Invalid RelativeSource Tree: '{value}'.");

    private static string ParseAncestorType(string value)
    {
        if (value.StartsWith("{x:Type ", StringComparison.Ordinal) && value.EndsWith('}')) value = value[8..^1].Trim();
        if (!System.Text.RegularExpressions.Regex.IsMatch(value, @"^(?:[A-Za-z_][A-Za-z0-9_]*:)?[A-Za-z_][A-Za-z0-9_]*$"))
            throw new FormatException($"Invalid Binding AncestorType: '{value}'.");
        return value;
    }

    /// <summary>Standard implicit text conversion for a string target: the value formats with the current culture; a
    /// source-writing binding parses back (number, Boolean, date, time and character sources). Null when no implicit form applies.</summary>
    private static string? ImplicitTextConverter(DrawingCssValueKind sourceKind, bool sourceNullable, bool writesSource)
    {
        const string Text = "global::MicroSugar.Mxui.Data.BindingText";
        if (!writesSource)
            return $"new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueConverter(static value => {Text}.Format(value))";
        var parse = sourceKind switch
        {
            DrawingCssValueKind.Integer => "ParseInteger",
            DrawingCssValueKind.Double or DrawingCssValueKind.Opacity => "ParseDouble",
            DrawingCssValueKind.Decimal => "ParseDecimal",
            DrawingCssValueKind.Boolean => "ParseBoolean",
            DrawingCssValueKind.DateTime => "ParseDateTime",
            DrawingCssValueKind.TimeSpan => "ParseTimeSpan",
            DrawingCssValueKind.Character => "ParseCharacter",
            _ => null
        };
        var converter = $"new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueConverter(static value => {Text}.Format(value), ";
        if (parse is not null)
            return converter + $"static value => {Text}.{parse}(value, {(sourceNullable ? "true" : "false")}))";

        // These primitive source types already have precise binding-only CLR identities.
        // Parse directly into that identity so large integers never round-trip through double.
        var type = DrawingClrValueScope.Get(sourceKind)?["type"]?.GetValue<string>();
        var style = type switch
        {
            "float" => "Float",
            "byte" or "sbyte" or "short" or "ushort" or "uint" or "long" or "ulong" => "Integer",
            _ => null
        };
        if (style is null) return null;
        const string NumberStyles = "global::System.Globalization.NumberStyles";
        var number = $"{type}.Parse((string)value!, {NumberStyles}.{style} | {NumberStyles}.AllowThousands, global::System.Globalization.CultureInfo.CurrentCulture)";
        return converter + (sourceNullable
            ? $"static value => global::System.String.IsNullOrWhiteSpace(value as string) ? null : (object){number})"
            : $"static value => {number})");
    }

    internal static string ApplyDefaultBindingMode(string value, DrawingCssPropertySymbol property)
    {
        value = DrawingXamlBindingShorthand.Normalize(value);
        if (property.DefaultBindingMode == "OneWay" || !value.StartsWith("{Binding ", StringComparison.Ordinal)) return value;
        if (property.DefaultBindingMode is not ("TwoWay" or "OneTime" or "OneWayToSource")) throw new FormatException("Invalid default binding mode.");
        return ParseBindingExpression(value).HasExplicitMode ? value : value[..^1] + ", Mode=" + property.DefaultBindingMode + "}";
    }

    internal static string CompileBindingOptions(DrawingXamlBindingExpression binding,
        DrawingCssValueKind sourceKind, DrawingCssValueKind targetKind,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        string targetVariable, IReadOnlyDictionary<string, DrawingCssValueKind?> resources,
        IReadOnlyDictionary<string, string>? declarationLiterals = null,
        bool targetNullable = false, bool sourceNullable = false)
    {
        var writesSource = binding.Mode is "TwoWay" or "OneWayToSource";
        if (binding.Negate && sourceKind != DrawingCssValueKind.Boolean)
            throw new FormatException("Boolean negation requires a Boolean source path.");
        if (writesSource && binding.StringFormat is not null)
            throw new FormatException("Source-writing Binding does not support StringFormat without a reverse formatting contract.");
        string? formatFactory = null;
        if (binding.StringFormat is not null)
        {
            if (targetKind is not (DrawingCssValueKind.String or DrawingCssValueKind.Object))
                throw new FormatException("Binding StringFormat requires a String target property.");
            if (DrawingMarkupCompiler.TryFactory(binding.StringFormat, out var factory)) formatFactory = factory;
            else try
            {
                _ = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    binding.StringFormat, "value");
            }
            catch (FormatException error)
            {
                throw new FormatException($"Invalid Binding StringFormat: '{binding.StringFormat}'.", error);
            }
        }
        var fallback = binding.FallbackValue is null ? null :
            CompileBindingOptionValue(binding.FallbackValue, targetKind, targetVariable, resources,
                declarationLiterals, targetNullable, allowFactory: true);
        var targetNull = binding.TargetNullValue is null ? null :
            CompileBindingOptionValue(binding.TargetNullValue, targetKind, targetVariable, resources,
                declarationLiterals, targetNullable, allowFactory: true);
        if (binding.Converter is { } resourceConverter && (resourceConverter.StartsWith("{StaticResource ", StringComparison.Ordinal) ||
            resourceConverter.StartsWith("{x:Static ", StringComparison.Ordinal)))
        {
            // Standard static converters ({x:Static BoolConverters.Not}) are IValueConverter objects like converter resources.
            var resourceValue = resourceConverter.StartsWith("{x:Static ", StringComparison.Ordinal)
                ? StandardStaticConverter(resourceConverter["{x:Static ".Length..^1].Trim())
                : StaticBindingResource(DrawingXamlResourceKeys.Reference(resourceConverter), targetVariable,
                    "global::MicroSugar.Mxui.Data.IValueConverter", declarationLiterals);
            var adapter = "new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueConverter(" +
                $"(global::MicroSugar.Mxui.Data.IValueConverter){resourceValue}!, " +
                $"typeof({DrawingCssCompiler.ScalarType(sourceKind, sourceNullable)}), typeof({DrawingCssCompiler.ScalarType(targetKind, targetNullable)}))";
            var parameter = binding.HasConverterParameter ? CompileConverterResourceParameter(binding.ConverterParameter!, targetVariable, declarationLiterals) : "null";
            return "new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueOptions(" +
                (formatFactory is null ? "" : formatFactory + ", ") +
                $"{(fallback is null ? "false" : "true")}, {fallback ?? "null"}, {(targetNull is null ? "false" : "true")}, {targetNull ?? "null"}, " +
                $"{adapter}, {(binding.HasConverterParameter ? "true" : "false")}, {parameter}, " +
                (formatFactory is null ? $"stringFormat: {(binding.StringFormat is null ? "null" : DrawingCssCompiler.Quote(binding.StringFormat))}, " : "") +
                $"mode: global::MicroSugar.Mxui.Data.BindingMode.{binding.Mode}" +
                (UpdateSourceTriggerArgument(binding) is { } resourceTrigger ? ", " + resourceTrigger : "") + ")";
        }
        DrawingXamlBindingConverterSymbol? converter = null;
        string? implicitText = null;
        if (binding.Converter is { } key && bindingConverters.TryGetValue(key, out var symbol) &&
            symbol.Assignment is { } pair)
        {
            if (pair.Kind == "Widen" && !writesSource)
                implicitText = "new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueConverter(" +
                    $"static value => {{ if (value is null) return null; {pair.Destination} widened = ({pair.Source})value; return widened; }})";
            else if (pair.Kind != "Assignable")
                throw new FormatException($"Binding path '{binding.Path}' cannot assign '{pair.Source}' to '{pair.Destination}'; " +
                    (writesSource && pair.Kind == "Widen" ? "writing back requires a converter." : "this binding requires a converter."));
        }
        else if (binding.Converter is null)
        {
            if (binding.StringFormat is null && targetKind != DrawingCssValueKind.Object && !DrawingCssCompiler.EquivalentKind(sourceKind, targetKind))
                implicitText = targetKind == DrawingCssValueKind.String && !binding.Negate ? ImplicitTextConverter(sourceKind, sourceNullable, writesSource) : null;
            if (binding.StringFormat is null && targetKind != DrawingCssValueKind.Object && !DrawingCssCompiler.EquivalentKind(sourceKind, targetKind) && implicitText is null)
                throw new FormatException($"Binding path '{binding.Path}' requires a converter" +
                    (targetKind == DrawingCssValueKind.String && writesSource ? " (a source-writing text binding parses number, Boolean, date, time and character sources only)." : "."));
        }
        else if (!bindingConverters.TryGetValue(binding.Converter, out converter) ||
            !DrawingCssCompiler.EquivalentKind(converter.SourceKind, sourceKind) ||
            binding.StringFormat is null && !DrawingCssCompiler.EquivalentKind(converter.TargetKind, targetKind) ||
            !DrawingCssCompiler.IsValidQualifiedType(converter.TypeName) ||
            !DrawingCssCompiler.IsValidIdentifier(converter.MethodName))
            throw new FormatException($"Unknown or incompatible Binding converter: '{binding.Converter}'.");
        if (writesSource && converter is not null &&
            (converter.ConvertBackMethodName is null ||
             !DrawingCssCompiler.IsValidIdentifier(converter.ConvertBackMethodName)))
            throw new FormatException($"Binding converter '{binding.Converter}' requires a registered convertBack method for {binding.Mode}.");
        if (binding.HasConverterParameter != (converter?.ParameterKind is not null))
            throw new FormatException($"Binding converter '{binding.Converter ?? "<none>"}' has an incompatible ConverterParameter option.");
        if (converter?.ParameterNullable == true &&
            (converter.ParameterKind is not { } optionalKind || !DrawingCssCompiler.IsNullableKind(optionalKind)))
            throw new FormatException($"Binding converter '{binding.Converter}' requires a scalar nullable parameter.");
        var parameterCode = converter?.ParameterKind is { } parameterKind
            ? CompileBindingOptionValue(binding.ConverterParameter!, parameterKind, targetVariable, resources,
                declarationLiterals, converter.ParameterNullable)
            : null;
        var valueType = sourceKind switch
        {
            DrawingCssValueKind.String => "string?",
            DrawingCssValueKind.Double or DrawingCssValueKind.Opacity => "double?",
            DrawingCssValueKind.Boolean => "bool?",
            _ => DrawingCssCompiler.ScalarType(sourceKind, nullable: true, referenceAnnotations: true)
        };
        var parameterType = converter?.ParameterKind is { } parameterScalar
            ? DrawingCssCompiler.ScalarType(parameterScalar, converter.ParameterNullable, referenceAnnotations: true) : null;
        var inputType = DrawingCssCompiler.ScalarType(sourceKind, converter?.InputNullable ?? true, referenceAnnotations: true);
        var reverseInputType = DrawingCssCompiler.ScalarType(converter?.TargetKind ?? targetKind, converter?.ReverseInputNullable ?? true, referenceAnnotations: true);
        var converterCode = converter is null ? null :
            $"new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueConverter(" +
            (parameterType is null ? "static value => { " : "static (value, parameter) => { ") +
            $"{inputType} input = ({inputType})value!; " +
            (parameterType is null ? "" : $"{parameterType} argument = ({parameterType})parameter!; ") +
            $"{DrawingCssCompiler.ScalarType(converter.TargetKind, nullable: true, referenceAnnotations: true)} result = " +
            $"{converter.TypeName}.{converter.MethodName}(input{(parameterType is null ? "" : ", argument")}); return result; }}" +
            (converter.ConvertBackMethodName is null ? ")" :
                $", {(parameterType is null ? "static value => { " : "static (value, parameter) => { ")}" +
                $"{reverseInputType} input = ({reverseInputType})value!; " +
                (parameterType is null ? "" : $"{parameterType} argument = ({parameterType})parameter!; ") +
                $"{valueType} result = {converter.TypeName}.{converter.ConvertBackMethodName}(input" +
                $"{(parameterType is null ? "" : ", argument")}); return result; }})");
        if (implicitText is not null) converterCode = implicitText;
        if (binding.Negate) converterCode = "global::MicroSugar.Mxui.DrawControls.DrawingBindingValueConverter.BooleanNot";
        var optionArguments = new List<string>
        {
            fallback is not null ? "true" : "false", fallback ?? "null",
            targetNull is not null ? "true" : "false", targetNull ?? "null"
        };
        if (converterCode is not null) optionArguments.Add(converterCode);
        if (parameterCode is not null)
        {
            optionArguments.Add("true");
            optionArguments.Add(parameterCode);
        }
        if (formatFactory is not null) optionArguments.Insert(0, formatFactory);
        else if (binding.StringFormat is not null)
            optionArguments.Add($"stringFormat: {DrawingCssCompiler.Quote(binding.StringFormat)}");
        if (binding.Mode != "OneWay")
            optionArguments.Add($"mode: global::MicroSugar.Mxui.Data.BindingMode.{binding.Mode}");
        if (UpdateSourceTriggerArgument(binding) is { } trigger) optionArguments.Add(trigger);
        return $"new global::MicroSugar.Mxui.DrawControls.DrawingBindingValueOptions({string.Join(", ", optionArguments)})";
    }

    private static string? UpdateSourceTriggerArgument(DrawingXamlBindingExpression binding)
    {
        if (binding.Priority is not null)
            throw new FormatException("Binding Priority is supported on element data-context bindings.");
        return binding.UpdateSourceTrigger is { } value && value != "Default"
            ? "updateSourceTrigger: global::MicroSugar.Mxui.Data.UpdateSourceTrigger." + value : null;
    }

    private static string CompileConverterResourceParameter(string value, string targetVariable,
        IReadOnlyDictionary<string, string>? declarationLiterals)
    {
        if (value == "{x:Null}") return "null";
        if (value.StartsWith("{}", StringComparison.Ordinal)) return DrawingCssCompiler.Quote(value[2..]);
        if (TryCompileScalarLiteralExtension(value, DrawingCssValueKind.Object, out var literal, true)) return literal;
        var dynamic = value.StartsWith("{DynamicResource ", StringComparison.Ordinal);
        if (dynamic || value.StartsWith("{StaticResource ", StringComparison.Ordinal))
        {
            if (!value.EndsWith('}')) throw new FormatException("Invalid converter parameter resource.");
            var key = DrawingXamlResourceKeys.Reference(value);
            return dynamic ? $"new global::MicroSugar.Mxui.DrawControls.DrawingBindingDynamicResource({key.Expression}, typeof(object))" :
                StaticBindingResource(key, targetVariable, "object", declarationLiterals);
        }
        if (value.StartsWith('{')) throw new FormatException("Unsupported ConverterParameter markup extension.");
        return DrawingCssCompiler.Quote(value);
    }

    internal static bool TryDisplayMember(XAttribute attribute, string variable, ICollection<string> statements,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> sources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> converters,
        IReadOnlyDictionary<string, DrawingCssValueKind?> resources)
    {
        if (attribute.Name.Namespace != XNamespace.None ||
            attribute.Name.LocalName is not ("DisplayMemberPath" or "DisplayMemberBinding")) return false;
        var value = attribute.Value;
        if (string.IsNullOrWhiteSpace(value)) return true;
        if (!value.StartsWith("{Binding", StringComparison.Ordinal)) value = "{Binding " + value + "}";
        var arguments = CompileBindingArguments(value, DrawingCssValueKind.String, sources, converters, variable, resources, targetNullable: true);
        statements.Add($"{variable}.DisplayMemberBinding = global::MicroSugar.Mxui.DrawControls.DrawingStyleBinding.DataContext({arguments});");
        return true;
    }

    internal static string CompileBindingArguments(string value, DrawingCssValueKind targetKind,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        string targetVariable, IReadOnlyDictionary<string, DrawingCssValueKind?> resources,
        IReadOnlyDictionary<string, string>? declarationLiterals = null,
        bool targetNullable = false)
    {
        var binding = ParseBindingExpression(value);
        if (targetKind is DrawingCssValueKind.RowDefinitions or DrawingCssValueKind.ColumnDefinitions && binding.Mode is "TwoWay" or "OneWayToSource")
            throw new FormatException("Grid collection bindings support OneWay/OneTime; mutations flow through the borrowed observable collection.");
        if (binding.ElementName is not null || binding.RelativeSource is not null)
            throw new FormatException("Source Binding requires a drawing source.");
        if (!bindingSources.TryGetValue(binding.Path, out var source))
            throw new FormatException($"Unknown or incompatible Binding path: '{binding.Path}'.");
        var options = CompileBindingOptions(binding, source.ValueKind, targetKind,
            bindingConverters, targetVariable, resources, declarationLiterals, targetNullable, source.IsNullable);
        var identity = binding.Path == "." || binding.Path.StartsWith("__mxuiIdentity", StringComparison.Ordinal);
        var parts = identity ? new[] { new DrawingBindingPathSyntax.Step("__identity") } : DrawingBindingPathSyntax.Parse(binding.Path);
        var segments = source.Segments ??
            new[] { new DrawingXamlBindingPathSegmentSymbol(source.TypeName, source.PropertyName) };
        if ((!binding.Path.StartsWith("__mxuiPath", StringComparison.Ordinal) && parts.Count != segments.Count) ||
            segments.Any(segment => !DrawingBindingPathSyntax.Valid(segment)))
            throw new FormatException($"Invalid Binding path symbol: '{binding.Path}'.");
        var valueType = source.ValueKind switch
        {
            DrawingCssValueKind.String => "string?",
            DrawingCssValueKind.Double or DrawingCssValueKind.Opacity => "double?",
            DrawingCssValueKind.Boolean => "bool?",
            _ => DrawingCssCompiler.ScalarType(source.ValueKind, nullable: true, referenceAnnotations: true)
        };
        var steps = new List<string>();
        for (var index = 0; index < segments.Count; index++)
        {
            var segment = segments[index];
            var access = identity ? $"({valueType})source" : DrawingBindingPathSyntax.Access(segment, $"(({segment.TypeName})source)");
            var accessor = binding.Mode == "OneWayToSource" && index + 1 == segments.Count
                ? "static source => null"
                : index + 1 == segments.Count
                ? $"static source => {{ {valueType} result = {access}; return result; }}"
                : $"static source => {{ var next = {access}; return next; }}";
            steps.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingBindingPathSegment(" +
                $"typeof({segment.TypeName}), {accessor}, {DrawingCssCompiler.Quote(identity ? "." : DrawingBindingPathSyntax.Notification(segment))}" +
                (binding.Mode is "TwoWay" or "OneWayToSource" && index + 1 == segments.Count
                    ? $", {CompileWriteAccessor(segment.TypeName, segment.PropertyName, source.ValueKind, source.IsNullable, segment.IndexerArgument, source.ValueTypeName)}" : "") + ")");
        }
        var externalSource = "";
        if (binding.ResourceSourceKey is { } rawSourceKey)
        {
            var key = DrawingXamlResourceKeys.Compile(rawSourceKey);
            externalSource = !binding.ResourceSourceDynamic && declarationLiterals is not null
                ? $"new global::MicroSugar.Mxui.DrawControls.DrawingBindingResourceSource({StaticBindingResource(key, targetVariable, segments[0].TypeName, declarationLiterals)}!, typeof({segments[0].TypeName})), "
                : $"new global::MicroSugar.Mxui.DrawControls.DrawingBindingResourceSource({key.Expression}, typeof({segments[0].TypeName}), {(binding.ResourceSourceDynamic ? "true" : "false")}), ";
        }
        if (binding.StaticSourceMember is { } staticSource)
        {
            if (!TryCompileScalarLiteralExtension("{x:Static " + staticSource + "}", DrawingCssValueKind.Object, out var sourceExpression, true))
                throw new FormatException("Unknown static Binding Source.");
            externalSource = $"new global::MicroSugar.Mxui.DrawControls.DrawingBindingResourceSource((object){sourceExpression}, typeof({segments[0].TypeName})), ";
        }
        return $"{externalSource}{options}, {string.Join(", ", steps)}";
    }

    internal static string CompileSourceBindingArguments(DrawingXamlBindingExpression binding,
        DrawingCssValueKind targetKind, string targetVariable,
        DrawingXamlObjectSymbol currentSymbol, DrawingXamlObjectSymbol? templateTargetSymbol,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> namedObjects,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> converters,
        IReadOnlyDictionary<string, DrawingCssValueKind?> resources,
        IReadOnlyDictionary<string, string>? declarationLiterals = null,
        bool targetNullable = false)
    {
        if (targetKind is DrawingCssValueKind.RowDefinitions or DrawingCssValueKind.ColumnDefinitions && binding.Mode is "TwoWay" or "OneWayToSource")
            throw new FormatException("Grid collection bindings support OneWay/OneTime; mutations flow through the borrowed observable collection.");
        DrawingXamlObjectSymbol sourceSymbol;
        string reference;
        if (binding.ElementName is { } sourceName)
        {
            if (!namedObjects.TryGetValue(sourceName, out sourceSymbol!))
                throw new FormatException($"Unknown or incompatible ElementName Binding source: '{sourceName}.{binding.Path}'.");
            reference = $"global::MicroSugar.Mxui.DrawControls.DrawingSourceReference.ElementName({DrawingCssCompiler.Quote(sourceName)})";
        }
        else if (binding.RelativeSource is { } relative)
        {
            switch (relative)
            {
                case "Self":
                    sourceSymbol = currentSymbol;
                    reference = "global::MicroSugar.Mxui.DrawControls.DrawingSourceReference.Self";
                    break;
                case "TemplatedParent" when templateTargetSymbol is not null:
                    sourceSymbol = templateTargetSymbol;
                    reference = "global::MicroSugar.Mxui.DrawControls.DrawingSourceReference.TemplatedParent";
                    break;
                case "Ancestor" when binding.AncestorType is { } ancestorType &&
                    objects.TryGetValue(ancestorType, out sourceSymbol!):
                    reference = $"global::MicroSugar.Mxui.DrawControls.DrawingSourceReference.Ancestor(typeof({sourceSymbol.TypeName}), {binding.AncestorLevel ?? 1}, global::MicroSugar.Mxui.DrawControls.DrawingAncestorTree.{binding.AncestorTree})";
                    break;
                case "Ancestor" when binding.AncestorType == "DrawingElement":
                    sourceSymbol = new DrawingXamlObjectSymbol("global::MicroSugar.Mxui.DrawControls.DrawingElement",
                        DrawingXamlContentKind.None, properties.Where(pair => pair.Value.ForOwner("global::MicroSugar.Mxui.DrawControls.DrawingElement")
                            .FieldName.StartsWith("global::MicroSugar.Mxui.DrawControls.DrawingElement.", StringComparison.Ordinal)).Select(pair => pair.Key).ToArray());
                    reference = $"global::MicroSugar.Mxui.DrawControls.DrawingSourceReference.Ancestor<global::MicroSugar.Mxui.DrawControls.DrawingElement>({binding.AncestorLevel ?? 1}, global::MicroSugar.Mxui.DrawControls.DrawingAncestorTree.{binding.AncestorTree})";
                    break;
                default:
                    throw new FormatException($"Unknown or unsupported Binding RelativeSource: '{relative}'.");
            }
        }
        else throw new FormatException("A named or relative Binding source is required.");
        if (!DrawingCssCompiler.IsValidQualifiedType(sourceSymbol.TypeName))
            throw new FormatException($"Invalid Binding source type: '{sourceSymbol.TypeName}'.");

        if (binding.Path == ".")
        {
            var identityOptions = CompileBindingOptions(binding, DrawingCssValueKind.Object, targetKind,
                converters, targetVariable, resources, declarationLiterals, targetNullable, sourceNullable: true);
            return $"{reference}, static element => element, null, {identityOptions}";
        }

        if (!sourceSymbol.TypeName.Contains("TreeDataGridColumn",StringComparison.Ordinal)&&!sourceSymbol.TypeName.EndsWith("Column",StringComparison.Ordinal)&&DrawingCssCompiler.IsValidIdentifier(binding.Path) &&
            sourceSymbol.Properties.Contains(binding.Path) &&
            properties.TryGetValue(binding.Path, out var sourceProperty) &&
            DrawingCssCompiler.IsValidQualifiedType((sourceProperty = sourceProperty.ForOwner(sourceSymbol.TypeName)).FieldName))
        {
            var directOptions = CompileBindingOptions(binding, sourceProperty.ValueKind, targetKind,
                converters, targetVariable, resources, declarationLiterals, targetNullable, sourceProperty.IsNullable);
            return $"{reference}, " +
                (binding.Mode == "OneWayToSource" ? "static element => null" :
                    $"static element => (({sourceSymbol.TypeName})element).GetValue({sourceProperty.FieldName})") + ", " +
                $"{sourceProperty.FieldName}.Name, {directOptions}" +
                (binding.Mode is "TwoWay" or "OneWayToSource"
                    ? $", static (element, value) => (({sourceSymbol.TypeName})element).SetValue({sourceProperty.FieldName}, value)" : "");
        }

        var parts = DrawingBindingPathSyntax.Parse(binding.Path);
        if (!bindingSources.TryGetValue(binding.Path, out var pathSymbol) ||
            pathSymbol.Segments is not { } segments || !binding.Path.StartsWith("__mxuiPath", StringComparison.Ordinal) && segments.Count != parts.Count ||
            segments.Count < 1 || segments[0].TypeName != sourceSymbol.TypeName ||
            segments.Where((segment, index) =>
                !DrawingBindingPathSyntax.Valid(segment)).Any())
            throw new FormatException($"Unknown or incompatible source Binding path: '{binding.Path}'.");
        var options = CompileBindingOptions(binding, pathSymbol.ValueKind, targetKind,
            converters, targetVariable, resources, declarationLiterals, targetNullable, pathSymbol.IsNullable);
        var valueType = pathSymbol.ValueKind switch
        {
            DrawingCssValueKind.String => "string?",
            DrawingCssValueKind.Double or DrawingCssValueKind.Opacity => "double?",
            DrawingCssValueKind.Boolean => "bool?",
            _ => DrawingCssCompiler.ScalarType(pathSymbol.ValueKind, nullable: true, referenceAnnotations: true)
        };
        var steps = segments.Select((segment, index) =>
        {
            var access = DrawingBindingPathSyntax.Access(segment, $"(({segment.TypeName})source)");
            var read = binding.Mode == "OneWayToSource" && index == segments.Count - 1
                ? "static source => null"
                : index == segments.Count - 1
                ? $"static source => {{ {valueType} result = {access}; return result; }}"
                : $"static source => {access}";
            return $"new global::MicroSugar.Mxui.DrawControls.DrawingBindingPathSegment(" +
                $"typeof({segment.TypeName}), {read}, {DrawingCssCompiler.Quote(DrawingBindingPathSyntax.Notification(segment))}" +
                (binding.Mode is "TwoWay" or "OneWayToSource" && index == segments.Count - 1
                    ? $", {CompileWriteAccessor(segment.TypeName, segment.PropertyName, pathSymbol.ValueKind, pathSymbol.IsNullable, segment.IndexerArgument, pathSymbol.ValueTypeName)}" : "") + ")";
        });
        return $"{reference}, {options}, {string.Join(", ", steps)}";
    }

    private static string CompileWriteAccessor(string typeName, string propertyName,
        DrawingCssValueKind kind, bool nullable, string? indexerArgument = null, string? actualTypeName = null)
    {
        var valueType = DrawingCssCompiler.ScalarType(kind, nullable);
        if (actualTypeName is not null)
            valueType = DrawingBindingPathSyntax.ValidType(actualTypeName) ? actualTypeName : throw new FormatException("Invalid static Binding value type.");
        var access = DrawingBindingPathSyntax.Access(new(typeName, propertyName, indexerArgument), $"(({typeName})source)");
        return $"static (source, value) => {access} = ({valueType})value!";
    }

    internal static bool IsLocated(FormatException error) => error.Data.Contains("Mxui.XamlLocated");

    internal static FormatException WithLocation(XObject location, FormatException error,
        string kind, string context, string? code = null)
    {
        if (IsLocated(error)) return error;
        var lineInfo = (IXmlLineInfo)location;
        var origin = location.Annotation<DrawingXamlIncludeExpander.SourceOrigin>();
        var source = origin?.Path ?? location.BaseUri;
        var line = lineInfo.HasLineInfo() ? lineInfo.LineNumber : origin?.Line ?? 0;
        var column = lineInfo.HasLineInfo() ? lineInfo.LinePosition : origin?.Column ?? 0;
        if (Uri.TryCreate(source, UriKind.Absolute, out var sourceUri) && sourceUri.IsFile)
            source = sourceUri.LocalPath;
        var file = string.IsNullOrEmpty(source) ? "" : $"'{source}' ";
        var position = line > 0 ? $"line {line}, column {column} " : "";
        code ??= kind == "Binding" ? DrawingCompilerDiagnostics.Binding : DrawingCompilerDiagnostics.Syntax;
        var wrapped = new FormatException($"{code}: {kind} error at {file}{position}{context}: {error.Message}", error);
        wrapped.Data["Mxui.XamlLocated"] = true;
        wrapped.Data["Mxui.DiagnosticCode"] = code;
        DrawingCompilerDiagnostics.SetLocation(wrapped, source, line, column);
        return wrapped;
    }

    internal static void CompileXamlProperty(XObject location, string elementName,
        string propertyName, string value, Action compile)
    {
        using var resourceLocation = DrawingXamlResourceKeys.EnterLocation(location);
        try { compile(); }
        catch (FormatException error)
        {
            var kind = value.StartsWith("{Binding ", StringComparison.Ordinal) ? "Binding" : "XAML";
            var code = kind == "Binding" ? DrawingCompilerDiagnostics.Binding :
                value.Contains("Resource", StringComparison.Ordinal) ? DrawingCompilerDiagnostics.Resource :
                DrawingCompilerDiagnostics.Property;
            throw WithLocation(location, error, kind, $"<{elementName}>.{propertyName} ({value})", code);
        }
    }

    internal static string CompileBindingOptionValue(string value, DrawingCssValueKind targetKind,
        string targetVariable, IReadOnlyDictionary<string, DrawingCssValueKind?> resources,
        IReadOnlyDictionary<string, string>? declarationLiterals, bool nullable, bool allowFactory = false)
    {
        if (allowFactory && DrawingMarkupCompiler.TryFactory(value, out var factory)) return factory;
        if (TryCompileScalarLiteralExtension(value, targetKind, out var literalExtension, nullable))
            return literalExtension;
        const string staticPrefix = "{StaticResource ";
        const string dynamicPrefix = "{DynamicResource ";
        var isStatic = value.StartsWith(staticPrefix, StringComparison.Ordinal);
        var isDynamic = value.StartsWith(dynamicPrefix, StringComparison.Ordinal);
        if (!isStatic && !isDynamic)
            return DrawingXamlValueCompiler.CompileLiteral(value, targetKind, stringAttribute: true);
        if (!value.EndsWith('}'))
            throw new FormatException($"Invalid Binding option resource: '{value}'.");
        var key = DrawingXamlResourceKeys.Reference(value);
        if (resources.TryGetValue(key.Identity, out var kind) && kind.HasValue &&
            kind != DrawingCssValueKind.Object && targetKind != DrawingCssValueKind.Object &&
            !DrawingCssCompiler.EquivalentKind(kind.Value, targetKind))
            throw new FormatException($"Incompatible Binding option resource: '{key.Identity}'.");
        var type = DrawingCssCompiler.ScalarType(targetKind, nullable);
        if (isDynamic)
            return $"new global::MicroSugar.Mxui.DrawControls.DrawingBindingDynamicResource(" +
                $"{key.Expression}, typeof({type}))";
        return StaticBindingResource(key, targetVariable, type, declarationLiterals);
    }

    private static string StaticBindingResource(DrawingXamlResourceKeys.Key key, string targetVariable,
        string type, IReadOnlyDictionary<string, string>? declarationLiterals)
    {
        if (declarationLiterals is null)
            return $"global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ResolveStatic({targetVariable}, {key.Expression}, typeof({type}))";
        if (!declarationLiterals.TryGetValue(key.Identity, out var captured))
            throw new FormatException($"Blueprint StaticResource '{key.Identity}' has no declaration-scope capture.");
        return $"global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ValidateStatic({captured}, {key.Expression}, typeof({type}))";
    }

    internal static List<string> SplitBindingClauses(string text)
    {
        var clauses = new List<string>();
        var start = 0;
        var quote = '\0';
        var depth = 0;
        for (var index = 0; index < text.Length; index++)
        {
            var ch = text[index];
            if (quote != '\0')
            {
                if (ch == '\\' && index + 1 < text.Length && text[index + 1] is '\\' or '\'' or '"')
                { index++; continue; }
                if (ch == quote) quote = '\0';
            }
            else if (ch is '\'' or '"') quote = ch;
            else if (ch == '{') depth++;
            else if (ch == '}' && --depth < 0) throw new FormatException("Unbalanced Binding option braces.");
            else if (ch == ',' && depth == 0)
            {
                clauses.Add(text[start..index]);
                start = index + 1;
            }
        }
        if (quote != '\0') throw new FormatException("Unterminated Binding option quote.");
        if (depth != 0) throw new FormatException("Unbalanced Binding option braces.");
        clauses.Add(text[start..]);
        return clauses;
    }

    private static string ParseBindingOptionValue(string value)
    {
        if (value.Length == 0 || value[0] is not ('\'' or '"'))
        {
            if (value.Contains('\'') || value.Contains('"'))
                throw new FormatException($"Invalid Binding option value: '{value}'.");
            return value;
        }
        var quote = value[0];
        if (value.Length < 2 || value[^1] != quote)
            throw new FormatException($"Invalid Binding option value: '{value}'.");
        var result = new System.Text.StringBuilder();
        for (var index = 1; index < value.Length - 1; index++)
        {
            var ch = value[index];
            if (ch == '\\')
            {
                if (index + 1 >= value.Length - 1 || value[index + 1] is not ('\\' or '\'' or '"'))
                    throw new FormatException($"Invalid Binding option escape: '{value}'.");
                ch = value[++index];
            }
            else if (ch == quote)
                throw new FormatException($"Invalid Binding option value: '{value}'.");
            result.Append(ch);
        }
        return result.ToString();
    }

    private static void CompileResources(string variable, XElement section,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> namedObjects,
        Dictionary<string, ResourceInfo> resources, List<string> lines, List<string> deferred,
        List<(string Owner, string Key, string Variable)> ownedResources,
        List<string> ownedCollectionItems,
        List<ResourceInfo> objectResources, List<(string Name, string Variable)> names,
        HashSet<string> seenNames, ref int nextId, List<string> postOwnershipAttachments)
    {
        if (section.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration) ||
            section.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)))
            throw new FormatException("Resources property element accepts only resource entries.");
        if (section.Annotation<DrawingXamlInlineThemeCompiler.ResourceAsset>() is { } asset)
        {
            var attach = $"global::MicroSugar.Mxui.DrawControls.DrawingTree.AttachGeneratedResourceDictionary({variable}, {asset.Factory})";
            lines.Add(variable == "this" ? $"_generatedResourceLeases.Add({attach});" : attach + ";");
            foreach (var entry in asset.Kinds) resources[entry.Key] = new ResourceInfo(entry.Value, null);
            return;
        }
        var localKeys = new HashSet<string>(StringComparer.Ordinal);
        var variants = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in section.Elements())
        {
            try
            {
            if (entry.Name == XNamespace.Get(XmlNamespace) + "ThemeDictionary")
            {
                if (entry.Attributes().Count(attribute => !attribute.IsNamespaceDeclaration) != 1 ||
                    entry.Attribute("Variant") is not { } variantAttribute ||
                    entry.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)))
                    throw new FormatException("ThemeDictionary requires only a Variant attribute and keyed primitive entries.");
                var variant = variantAttribute.Value.Trim();
                if (variant.Length == 0 || variant.Any(char.IsWhiteSpace) || !variants.Add(variant))
                    throw new FormatException($"Invalid or duplicate theme variant: '{variant}'.");
                var themeDictionary = "themeDictionary" + nextId++;
                lines.Add($"var {themeDictionary} = new global::MicroSugar.Mxui.DrawControls.DrawingResourceDictionary();");
                lines.Add($"{variable}.Resources.ThemeDictionaries.Add({DrawingCssCompiler.Quote(variant)}, {themeDictionary});");
                var themeKeys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var themedEntry in entry.Elements())
                {
                    try
                    {
                        if (themedEntry.Attribute(XamlNs + "Key") is not { } themedKeyAttribute)
                            throw new FormatException("A themed resource requires a supported primitive type and x:Key.");
                        var themedKey = DrawingXamlResourceKeys.Compile(themedKeyAttribute.Value, themedEntry);
                        if (!themeKeys.Add(themedKey.Identity))
                            throw new FormatException($"Invalid or duplicate themed resource key: '{themedKey}'.");
                        string themedLiteral;
                        if (DrawingXamlBrushCompiler.IsBrushElement(themedEntry))
                            themedLiteral = DrawingXamlBrushCompiler.Compile(themedEntry, allowKey: true);
                        else if (DrawingXamlGridCompiler.TryCollectionResource(themedEntry, out _, out var tracks)) themedLiteral = tracks;
                        else if (DrawingClrValueScope.TryResource(themedEntry.Name, out _)) themedLiteral = DrawingClrValueScope.Element(themedEntry, allowKey: true);
                        else
                        {
                            if (!TryResourceKind(themedEntry.Name, out var themedKind))
                                throw new FormatException("A themed resource requires a supported primitive type and x:Key.");
                            themedLiteral = DrawingXamlValueCompiler.Element(themedEntry, themedKind, allowKey: true);
                        }
                        lines.Add($"{themeDictionary}.Add({themedKey.Expression}, {themedLiteral});");
                        lines.Add(DrawingSourceEmitter.Xml(themeDictionary, themedEntry, themedKey.Expression));
                    }
                    catch (FormatException error)
                    {
                        if (IsLocated(error)) throw;
                        throw WithLocation(themedEntry, error, "XAML", $"<{themedEntry.Name.LocalName}>",
                            DrawingCompilerDiagnostics.Resource);
                    }
                }
                continue;
            }
            if (DrawingXamlFactoryResource.TryCompile(entry, objects, out var factoryResource, variable + ".Resources", variable))
            {
                if (!localKeys.Add(factoryResource.Identity))
                    throw new FormatException("Duplicate factory resource key.");
                lines.Add($"global::MicroSugar.Mxui.DrawControls.DrawingTree.AddGeneratedSharedResource(" +
                    $"{variable}, {factoryResource.KeyExpression}, {factoryResource.ValueExpression});");
                var factoryKind = DrawingCssValueKind.Object;
                if (entry.Attribute("Factory") is { } resourceFactory &&
                    DrawingXamlFactoryResource.Current?.TryGetValue(resourceFactory.Value.Trim(), out var factorySymbol) == true &&
                    factorySymbol.TypeName is "global::MicroSugar.Mxui.DrawControls.DrawingDataTemplate" or "global::MicroSugar.Mxui.DrawControls.IDrawingDataTemplate")
                    factoryKind = DrawingCssValueKind.DataTemplate;
                else if (entry.Attribute("Factory") is { } panelFactory &&
                    DrawingXamlFactoryResource.Current?.TryGetValue(panelFactory.Value.Trim(), out var panelSymbol) == true &&
                    panelSymbol.TypeName is "global::MicroSugar.Mxui.DrawControls.DrawingItemsPanelTemplate" or "global::MicroSugar.Mxui.DrawControls.IDrawingItemsPanelTemplate")
                    factoryKind = DrawingCssValueKind.ItemsPanelTemplate;
                resources[factoryResource.Identity] = new ResourceInfo(factoryKind, null);
                lines.Add(DrawingSourceEmitter.Xml(variable + ".Resources", entry, factoryResource.KeyExpression));
                continue;
            }
            if (entry.Attribute(XamlNs + "Key") is not { } keyAttribute)
                throw new FormatException("A resource requires x:Key.");
            var compiledKey = DrawingXamlResourceKeys.Compile(keyAttribute.Value, entry);
            var key = compiledKey.Identity;
            if (!localKeys.Add(key))
                throw new FormatException($"Invalid or duplicate resource key: '{key}'.");
            if (DrawingXamlGridCompiler.TryCollectionResource(entry, out var trackKind, out var trackExpression))
            {
                resources[key] = new ResourceInfo(trackKind, null);
                lines.Add($"{variable}.Resources.Add({compiledKey.Expression}, {trackExpression});");
            }
            else if (DrawingXamlBrushCompiler.IsBrushElement(entry))
            {
                var expression = DrawingXamlBrushCompiler.Compile(entry, allowKey: true);
                resources[key] = new ResourceInfo(DrawingCssValueKind.Brush, null);
                lines.Add($"{variable}.Resources.Add({compiledKey.Expression}, {expression});");
            }
            else if (TryResourceKind(entry.Name, out var kind))
            {
                if (DrawingClrValueScope.IsCustom(kind))
                {
                    resources[key] = new ResourceInfo(kind, null);
                    lines.Add($"{variable}.Resources.Add({compiledKey.Expression}, {DrawingClrValueScope.Element(entry, allowKey: true)});");
                    lines.Add(DrawingSourceEmitter.Xml(variable + ".Resources", entry, compiledKey.Expression));
                    continue;
                }
                var literal = DrawingXamlValueCompiler.Element(entry, kind, allowKey: true);
                resources[key] = new ResourceInfo(kind, null);
                lines.Add($"{variable}.Resources.Add({compiledKey.Expression}, {literal});");
            }
            else if (TryResolveObject(entry.Name, objects, out var objectSymbol) &&
                objectSymbol.ContentKind == DrawingXamlContentKind.None)
            {
                var (resourceVariable, _) = CompileElement(entry, objects, properties, attachedProperties, bindingSources, bindingConverters,
                    namedObjects, resources, lines, deferred, ownedResources, ownedCollectionItems, objectResources, names, seenNames,
                    ref nextId, isResource: true, postOwnershipAttachments);
                var info = new ResourceInfo(null, resourceVariable);
                resources[key] = info;
                objectResources.Add(info);
                ownedResources.Add((variable, compiledKey.Expression, resourceVariable));
                lines.Add($"{variable}.Resources.Add({compiledKey.Expression}, {resourceVariable});");
            }
            else throw new FormatException($"Unsupported object resource type: '{entry.Name}'.");
            lines.Add(DrawingSourceEmitter.Xml(variable + ".Resources", entry, compiledKey.Expression));
            }
            catch (FormatException error)
            {
                if (IsLocated(error)) throw;
                throw WithLocation(entry, error, "XAML", $"<{entry.Name.LocalName}>",
                    DrawingCompilerDiagnostics.Resource);
            }
        }
    }

    internal static void ResolveAttachedAttribute(XAttribute attribute,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties)
    {
        if (attribute.Name.Namespace == XNamespace.None) return;
        var name = attribute.Name.LocalName;
        var dot = name.IndexOf('.');
        if (dot <= 0 || !attachedProperties.TryGetValue(name, out var attached) ||
            !TryResolveObject(attribute.Name.Namespace + name[..dot], objects, out var owner) ||
            !attached.Property.FieldName.Replace("global::", "", StringComparison.Ordinal)
                .StartsWith(owner.TypeName.Replace("global::", "", StringComparison.Ordinal) + ".", StringComparison.Ordinal))
            throw WithLocation(attribute, new FormatException(DrawingUntypedPropertyScope.DescribeAttached(attribute.Name.ToString()) ??
                $"Namespaced attached property '{attribute.Name}' is not registered for its owner namespace."), "XAML", name, DrawingCompilerDiagnostics.Property);
    }

    /// <summary>A primitive data item (x:String, x:Int32, x:Double, x:Boolean) declared in an items control.</summary>
    internal static bool TryItemLiteral(XElement element, out string literal)
    {
        literal = "";
        if (element.HasElements || element.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration) ||
            !TryResourceKind(element.Name, out var kind)) return false;
        var text = element.Value;
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        switch (kind)
        {
            case DrawingCssValueKind.String:
                literal = Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(text, quote: true); return true;
            case DrawingCssValueKind.Integer when int.TryParse(text.Trim(), System.Globalization.NumberStyles.Integer, invariant, out var number):
                literal = "(object)" + number.ToString(invariant); return true;
            case DrawingCssValueKind.Double when double.TryParse(text.Trim(), System.Globalization.NumberStyles.Float, invariant, out var real) && double.IsFinite(real):
                literal = "(object)" + real.ToString("R", invariant) + "d"; return true;
            case DrawingCssValueKind.Boolean when bool.TryParse(text.Trim(), out var flag):
                literal = flag ? "(object)true" : "(object)false"; return true;
            case DrawingCssValueKind.String or DrawingCssValueKind.Integer or DrawingCssValueKind.Double or DrawingCssValueKind.Boolean:
                throw new FormatException($"Invalid {element.Name.LocalName} item value '{text}'.");
            default: return false;
        }
    }

    // Standard static IValueConverters available to {x:Static} binding converters (statically known, AOT-safe).
    private static string StandardStaticConverter(string member) => member switch
    {
        "BoolConverters.Not" or "ObjectConverters.IsNull" or "ObjectConverters.IsNotNull" or "ObjectConverters.Equal" or "ObjectConverters.NotEqual" or
            "StringConverters.IsNullOrEmpty" or "StringConverters.IsNotNullOrEmpty" => "global::MicroSugar.Mxui.Data." + member,
        _ when TryCompileScalarLiteralExtension("{x:Static " + member + "}", DrawingCssValueKind.Object, out var literal, true) => literal,
        _ => throw new FormatException($"Unsupported {{x:Static}} Binding converter: '{member}' (use a converter resource).")
    };

    internal static bool TryResourceKind(XName name, out DrawingCssValueKind kind)
    {
        if (DrawingXamlCacheModeCompiler.IsBitmapCache(name)) { kind = DrawingCssValueKind.CacheMode; return true; }
        if (DrawingXamlTransformCompiler.IsTransform(name)) { kind = DrawingCssValueKind.TransformSource; return true; }
        if (DrawingXamlGeometryCompiler.IsGeometry(name) && DrawingXamlGeometryCompiler.TryKind(out kind)) return true;
        if (DrawingXamlTransitionCompiler.IsCollection(name)) { kind = DrawingCssValueKind.Transitions; return true; }
        if (DrawingClrValueScope.TryResource(name, out kind)) return true;
        if (DrawingXamlGridCompiler.IsCoreNamespace(name.NamespaceName) && name.LocalName is "RowDefinitionCollection" or "ColumnDefinitionCollection")
        { kind = name.LocalName == "RowDefinitionCollection" ? DrawingCssValueKind.RowDefinitions : DrawingCssValueKind.ColumnDefinitions; return true; }
        if (name == XamlNs + "String") { kind = DrawingCssValueKind.String; return true; }
        if (name == XamlNs + "Double") { kind = DrawingCssValueKind.Double; return true; }
        if (name == XamlNs + "Boolean") { kind = DrawingCssValueKind.Boolean; return true; }
        if (name == XamlNs + "Int32") { kind = DrawingCssValueKind.Integer; return true; }
        if (name.NamespaceName is "using:System" or "http://schemas.microsoft.com/winfx/2006/xaml" && name.LocalName == "Char")
        { kind = DrawingCssValueKind.Character; return true; }
        if (name.NamespaceName is "using:System" or "http://schemas.microsoft.com/winfx/2006/xaml" &&
            name.LocalName is "Decimal" or "DateTime" or "TimeSpan")
        { kind = Enum.Parse<DrawingCssValueKind>(name.LocalName); return true; }
        var typedNamespace = name.NamespaceName;
        var typedName = name.LocalName switch { "DrawingTransform" => "Transform", "IDrawingEffectChain" => "Effects", "DrawingBoxShadowCollection" => "BoxShadow", _ => name.LocalName };
        if (Enum.TryParse(typedName, out kind) && Enum.IsDefined(kind) &&
            kind is not (DrawingCssValueKind.String or DrawingCssValueKind.Double or DrawingCssValueKind.Boolean or DrawingCssValueKind.Integer or DrawingCssValueKind.Decimal or DrawingCssValueKind.Character or DrawingCssValueKind.Opacity or DrawingCssValueKind.RowDefinitions or DrawingCssValueKind.ColumnDefinitions))
        {
            var type = DrawingCssCompiler.ScalarType(kind);
            var clr = type["global::".Length..type.LastIndexOf('.')];
            if (DrawingXamlGridCompiler.IsMappedNamespace(typedNamespace, clr)) return true;
        }
        if (typedNamespace is XmlNamespace or "using:MicroSugar.Mxui" or "using:MicroSugar.Mxui.Media" or
            "using:MicroSugar.Mxui.Typography" or "using:MicroSugar.Mxui.Rendering" &&
            Enum.TryParse(typedName, out kind) && DrawingCssCompiler.IsBindingKind(kind) &&
            kind is not (DrawingCssValueKind.String or DrawingCssValueKind.Double or DrawingCssValueKind.Boolean or DrawingCssValueKind.Integer or DrawingCssValueKind.Character or DrawingCssValueKind.Opacity)) return true;
        if (name.LocalName == "GridLength" && DrawingXamlGridCompiler.IsCoreNamespace(name.NamespaceName))
        { kind = DrawingCssValueKind.GridLength; return true; }
        if (name.NamespaceName == XmlNamespace && Enum.TryParse<DrawingCssValueKind>(name.LocalName, out kind) &&
            kind is DrawingCssValueKind.Orientation or DrawingCssValueKind.ImageStretch or DrawingCssValueKind.ImageSampling or
                DrawingCssValueKind.TextLayoutWrapping or DrawingCssValueKind.TextLayoutAlignment or
                DrawingCssValueKind.TextLayoutTrimming or DrawingCssValueKind.TextLayoutDirection) return true;
        if (name == XNamespace.Get(XmlNamespace) + "Color") { kind = DrawingCssValueKind.Color; return true; }
        if (name == XNamespace.Get(XmlNamespace) + "Brush") { kind = DrawingCssValueKind.Brush; return true; }
        if (name == XNamespace.Get(XmlNamespace) + "FontFamily") { kind = DrawingCssValueKind.FontFamily; return true; }
        kind = default;
        return false;
    }
}

/// <summary>Small, statically compiled XAML Brush object subset shared by trees and templates.</summary>
internal static class DrawingXamlBrushCompiler
{
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    internal static bool IsBrushElement(XElement element)
        => element.Name.LocalName == "DrawingLayoutBrush" && (element.Name.NamespaceName == DrawingXamlObjectCompiler.XmlNamespace ||
            DrawingXamlGridCompiler.IsMappedNamespace(element.Name.NamespaceName, "MicroSugar.Mxui.DrawControls")) ||
            (element.Name.NamespaceName == DrawingXamlObjectCompiler.XmlNamespace ||
            DrawingXamlGridCompiler.IsMappedNamespace(element.Name.NamespaceName, "MicroSugar.Mxui.Media")) &&
            element.Name.LocalName is "SolidColorBrush" or "LinearGradientBrush" or "RadialGradientBrush" ||
            DrawingXamlDrawingCompiler.IsTileBrush(element.Name);

    /// <summary>
    /// Standard XAML ConicGradientBrush as a brush property element. Its sweep depends on the element size, so it lowers
    /// to the equivalent CSS conic-gradient paint and is applied like a CSS gradient value (size-aware subscription).
    /// Center is a relative point ("50%,50%"; a value without % is absolute DIP); Angle is the start angle
    /// in degrees clockwise from the top.
    /// </summary>
    internal static bool TryCompileConicProperty(XElement propertyElement, XElement owner,
        DrawingXamlObjectSymbol symbol, IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        HashSet<string> seen, out DrawingCssPropertySymbol property, out string paint)
    {
        property = null!; paint = null!;
        if (propertyElement.Name.Namespace != owner.Name.Namespace || !propertyElement.Name.LocalName.StartsWith(owner.Name.LocalName + ".", StringComparison.Ordinal) ||
            propertyElement.Elements().Count() != 1 || propertyElement.Elements().Single() is not { } brush || brush.Name.LocalName != "ConicGradientBrush" ||
            brush.Name.Namespace != owner.Name.Namespace) return false;
        var name = propertyElement.Name.LocalName[(owner.Name.LocalName.Length + 1)..];
        if (!symbol.Properties.Contains(name) || !properties.TryGetValue(name, out property!) || property.ValueKind != DrawingCssValueKind.Brush)
            throw new FormatException($"ConicGradientBrush needs a Brush property; '{name}' is not one.");
        property = property.ForOwner(symbol.TypeName);
        DrawingXamlValueCompiler.CheckDuplicate(name, property.FieldName, properties, seen, symbol.TypeName);
        if (!seen.Add(name)) throw new FormatException($"Duplicate XAML property: '{name}'.");
        var members = ReadMembers(brush, false);
        if (members.Keys.FirstOrDefault(key => key is not ("Center" or "Angle")) is { } unknown) throw new FormatException($"Unsupported ConicGradientBrush property: '{unknown}'.");
        static string Number(string text) => double.TryParse(text.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
            ? value.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : throw new FormatException($"Invalid number '{text}'.");
        static string Coordinate(string text) => text.Trim().EndsWith('%') ? Number(text.Trim()[..^1]) + "%"
            : Number(text) + "px"; // standard RelativePoint: no % means absolute DIP
        var center = "50% 50%";
        if (members.GetValueOrDefault("Center") is { } c)
        {
            var parts = c.Split(',');
            if (parts.Length != 2) throw new FormatException("ConicGradientBrush Center must be X,Y.");
            center = Coordinate(parts[0]) + " " + Coordinate(parts[1]);
        }
        var stops = brush.Elements().Where(e => !IsMember(e, brush) || e.Name.LocalName == "ConicGradientBrush.GradientStops").ToArray();
        if (stops.Length == 1 && stops[0].Name.LocalName == "ConicGradientBrush.GradientStops") stops = stops[0].Elements().ToArray();
        if (stops.Length < 2) throw new FormatException("A gradient Brush requires at least two GradientStop entries.");
        var css = new List<string>();
        foreach (var stop in stops)
        {
            if (stop.Name.LocalName != "GradientStop") throw new FormatException("A gradient accepts only GradientStop Offset/Color entries.");
            var values = ReadMembers(stop, false);
            if (values.Keys.Any(key => key is not ("Offset" or "Color"))) throw new FormatException("Unknown GradientStop property.");
            var offset = double.Parse(Number(values.GetValueOrDefault("Offset") ?? "0"), System.Globalization.CultureInfo.InvariantCulture);
            if (offset is < 0 or > 1 || values.GetValueOrDefault("Color") is not { Length: > 0 } color) throw new FormatException("GradientStop requires Offset in [0,1] and Color.");
            css.Add(color.Trim() + " " + (offset * 100).ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "%");
        }
        var angle = members.GetValueOrDefault("Angle") is { } a ? Number(a) : "0";
        paint = DrawingCssValueCompiler.CompilePaint($"conic-gradient(from {angle}deg at {center}, {string.Join(", ", css)})", true);
        return true;
    }

    internal static bool TryCompileProperty(XElement propertyElement, XElement owner,
        DrawingXamlObjectSymbol symbol, IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        HashSet<string> seen, out DrawingCssPropertySymbol property, out string expression, string? ownerVariable = null)
    {
        property = null!;
        expression = null!;
        if (propertyElement.Name.Namespace != owner.Name.Namespace ||
            !propertyElement.Name.LocalName.StartsWith(owner.Name.LocalName + ".", StringComparison.Ordinal) ||
            !propertyElement.HasElements) return false;
        var name = propertyElement.Name.LocalName[(owner.Name.LocalName.Length + 1)..];
        if (!symbol.Properties.Contains(name) || !properties.TryGetValue(name, out property!) ||
            property.ValueKind != DrawingCssValueKind.Brush) return false;
        property = property.ForOwner(symbol.TypeName);
        DrawingXamlValueCompiler.CheckDuplicate(name, property.FieldName, properties, seen, symbol.TypeName);
        if (!seen.Add(name)) throw new FormatException($"Duplicate XAML property: '{name}'.");
        if (!DrawingCssCompiler.IsValidQualifiedType(property.FieldName))
            throw new FormatException($"Invalid XAML property field: '{property.FieldName}'.");
        if (propertyElement.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration) ||
            propertyElement.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)) ||
            propertyElement.Elements().Count() != 1)
            throw new FormatException($"Brush property '{name}' requires exactly one Brush object.");
        expression = Compile(propertyElement.Elements().Single(), allowKey: false, ownerVariable);
        return true;
    }

    // Standard Brush.Opacity / Transform / TransformOrigin on any brush: read here, emitted as an object initializer (the
    // brush stays an immutable value; a transform object contributes its current matrix).
    internal static string Compile(XElement brush, bool allowKey, string? ownerVariable = null)
    {
        if (!IsBrushElement(brush)) return CompileCore(brush, allowKey, ownerVariable);
        if (brush.Attribute("Opacity") is null && brush.Attribute("Transform") is null && brush.Attribute("TransformOrigin") is null &&
            brush.Element(brush.Name.Namespace + (brush.Name.LocalName + ".Transform")) is null) return CompileCore(brush, allowKey, ownerVariable);
        brush = new XElement(brush); // never mutate the source document: it may be compiled more than once
        var initializers = new List<string>();
        void Take(string name, Func<string, string> compile)
        {
            if (brush.Attribute(name) is { } attribute) { initializers.Add(name + " = " + compile(attribute.Value.Trim())); attribute.Remove(); }
        }
        Take("Opacity", value => DrawingXamlValueCompiler.CompileLiteral(value, DrawingCssValueKind.Double, true));
        Take("Transform", value => DrawingXamlValueCompiler.CompileLiteral(value, DrawingCssValueKind.Transform, true));
        Take("TransformOrigin", value => DrawingXamlValueCompiler.CompileLiteral(value, DrawingCssValueKind.RelativePoint, true));
        if (brush.Element(brush.Name.Namespace + (brush.Name.LocalName + ".Transform")) is { } section)
        {
            if (initializers.Any(i => i.StartsWith("Transform =", StringComparison.Ordinal))) throw new FormatException("Brush Transform is set twice.");
            if (section.Attributes().Any(a => !a.IsNamespaceDeclaration) || section.Elements().Count() != 1 || !DrawingXamlTransformCompiler.IsTransform(section.Elements().Single().Name))
                throw new FormatException("Brush.Transform requires exactly one transform object.");
            initializers.Add("Transform = (" + DrawingXamlTransformCompiler.Compile(section.Elements().Single()) + ").Value");
            section.Remove();
        }
        var core = CompileCore(brush, allowKey, ownerVariable);
        if (initializers.Count == 0) return core;
        // A DrawingBrush already ends with its own object initializer: merge into it.
        return DrawingXamlDrawingCompiler.IsTileBrush(brush.Name) && core.EndsWith(" }", StringComparison.Ordinal)
            ? core[..^2] + ", " + string.Join(", ", initializers) + " }"
            : core + " { " + string.Join(", ", initializers) + " }";
    }

    private static string CompileCore(XElement brush, bool allowKey, string? ownerVariable)
    {
        if (!IsBrushElement(brush))
            throw new FormatException($"Unsupported XAML Brush object: '{brush.Name}'.");
        if (DrawingXamlDrawingCompiler.IsTileBrush(brush.Name))
        {
            var tileAttributes = brush.Attributes().Where(a => !a.IsNamespaceDeclaration && !(allowKey && a.Name == XamlNs + "Key"))
                .ToDictionary(a => a.Name.NamespaceName.Length == 0 ? a.Name.LocalName : throw new FormatException("Brush member attributes must be unqualified."), a => a.Value.Trim(), StringComparer.Ordinal);
            return DrawingXamlDrawingCompiler.IsVisualBrush(brush.Name) ? DrawingXamlDrawingCompiler.CompileVisualBrush(brush, tileAttributes, ownerVariable)
                : DrawingXamlDrawingCompiler.CompileBrush(brush, tileAttributes);
        }
        if (brush.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)))
            throw new FormatException("Brush objects cannot contain text.");
        var attributes = ReadMembers(brush, allowKey);
        string? Read(string name) => attributes.GetValueOrDefault(name);
        void Check(params string[] allowed)
        {
            var unknown = attributes.Keys.FirstOrDefault(name => !allowed.Contains(name, StringComparer.Ordinal));
            if (unknown is not null) throw new FormatException($"Unsupported Brush property: '{unknown}'.");
        }
        if (brush.Name.LocalName == "SolidColorBrush")
        {
            Check("Color");
            if (brush.Elements().Any(e => !IsMember(e, brush)) || Read("Color") is not { Length: > 0 } color)
                throw new FormatException("SolidColorBrush requires a Color value and no unrelated children.");
            return $"new global::MicroSugar.Mxui.Media.SolidColorBrush({DrawingXamlValueCompiler.CompileColor(color, false)})";
        }
        if (brush.Name.LocalName == "DrawingLayoutBrush")
        {
            Check("Paint", "Position", "Size", "Repeat", "Origin", "Clip");
            var children = brush.Elements().Where(e => !IsMember(e,brush)).ToArray();
            var section = brush.Element(brush.Name.Namespace + "DrawingLayoutBrush.Paint");
            string paint;
            if (section is not null)
            {
                if (Read("Paint") is not null || children.Length != 0 || section.Attributes().Any(a => !a.IsNamespaceDeclaration) || section.Elements().Count() != 1)
                    throw new FormatException("DrawingLayoutBrush.Paint requires exactly one Brush.");
                paint = Compile(section.Elements().Single(),false);
            }
            else if (children.Length == 1 && Read("Paint") is null) paint = Compile(children[0],false);
            else if (children.Length == 0 && Read("Paint") is { Length: > 0 } literal && !DrawingCssPaintCompiler.NeedsFactory(literal))
                paint = DrawingXamlValueCompiler.CompileLiteral(literal,DrawingCssValueKind.Brush,true);
            else throw new FormatException("DrawingLayoutBrush requires one Paint brush or constant paint value.");
            var args = new List<string> { paint };
            var optionsSection=brush.Element(brush.Name.Namespace+"DrawingLayoutBrush.Options");
            var options=optionsSection?.Elements().FirstOrDefault();
            if(optionsSection is not null && (optionsSection.Attributes().Any(a=>!a.IsNamespaceDeclaration)||optionsSection.Elements().Count()!=1||
                options is null||options.Name.LocalName!="DrawingBrushOptions"||options.Name.Namespace!=brush.Name.Namespace||options.HasElements||options.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value))||
                options.Attributes().Any(a=>!a.IsNamespaceDeclaration&&(a.Name.Namespace!=XNamespace.None||a.Name.LocalName is not ("Position" or "Size" or "Repeat" or "Origin" or "Clip")))))
                throw new FormatException("DrawingLayoutBrush.Options requires one DrawingBrushOptions value.");
            if(optionsSection is not null)DrawingXamlStyleCompiler.RequireWhitespaceOnly(optionsSection);
            var optionArgs=new List<string>();
            foreach (var name in new[] { "Position", "Size", "Repeat", "Origin", "Clip" })
            {
                if(optionsSection is not null&&Read(name) is not null)throw new FormatException("Specify brush placement through Options or direct members, not both.");
                if ((optionsSection is null?Read(name):options!.Attribute(name)?.Value) is not { } value) continue;
                value = value.Replace("BorderBox","border-box",StringComparison.OrdinalIgnoreCase).Replace("PaddingBox","padding-box",StringComparison.OrdinalIgnoreCase)
                    .Replace("ContentBox","content-box",StringComparison.OrdinalIgnoreCase).Replace("NoRepeat","no-repeat",StringComparison.OrdinalIgnoreCase);
                var code = name switch {
                    "Position" => DrawingCssBackgroundCompiler.Position(value,false), "Size" => DrawingCssBackgroundCompiler.Size(value,false),
                    "Repeat" => DrawingCssBackgroundCompiler.Repeat(value), _ => DrawingCssBackgroundCompiler.Boxes(value) };
                optionArgs.Add(name.ToLowerInvariant()+": "+code);
            }
            args.Add("options: new global::MicroSugar.Mxui.DrawControls.DrawingBrushOptions("+string.Join(", ",optionArgs)+")");
            return "new global::MicroSugar.Mxui.DrawControls.DrawingLayoutBrush("+string.Join(", ",args)+")";
        }
        var linear = brush.Name.LocalName == "LinearGradientBrush";
        if (linear) Check("StartPoint", "EndPoint", "SpreadMethod");
        else Check("Center", "RadiusX", "RadiusY", "Origin", "SpreadMethod");
        var stopSections = brush.Elements().Where(e => !IsMember(e, brush) || e.Name.LocalName.EndsWith(".GradientStops", StringComparison.Ordinal)).ToArray();
        var stopContainer = stopSections.Length == 1 && stopSections[0].Name == brush.Name.Namespace + (brush.Name.LocalName + ".GradientStops") ? stopSections[0] : null;
        if (stopContainer is not null && (stopContainer.Attributes().Any(a => !a.IsNamespaceDeclaration) || stopContainer.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value))))
            throw new FormatException("GradientStops contains only GradientStop entries.");
        var stops = stopContainer is null ? stopSections : stopContainer.Elements().ToArray();
        if (stops.Length < 2) throw new FormatException("A gradient Brush requires at least two GradientStop entries.");
        var stopExpressions = new List<string>();
        foreach (var stop in stops)
        {
            if (stop.Name.Namespace != brush.Name.Namespace || stop.Name.LocalName != "GradientStop" ||
                stop.Elements().Any(e => !IsMember(e, stop)) ||
                stop.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)))
                throw new FormatException("A gradient accepts only GradientStop Offset/Color entries.");
            var members = ReadMembers(stop, false);
            if (members.Keys.Any(name => name is not ("Offset" or "Color"))) throw new FormatException("Unknown GradientStop property.");
            var offset = members.GetValueOrDefault("Offset");
            var color = members.GetValueOrDefault("Color");
            if (!double.TryParse(offset, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var number) ||
                !double.IsFinite(number) || number < 0 || number > 1 || string.IsNullOrWhiteSpace(color))
                throw new FormatException("GradientStop requires Offset in [0,1] and Color.");
            stopExpressions.Add($"new global::MicroSugar.Mxui.Media.GradientStop({number.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}d, {DrawingXamlValueCompiler.CompileColor(color, false)})");
        }
        static string Point(string? value, string fallback)
        {
            if (value is null) return fallback;
            var parts = value.Split(',');
            if (parts.Length != 2) throw new FormatException("Brush point must be X,Y.");
            var x = DrawingCssValueCompiler.CompileNumber(parts[0].Trim());
            var y = DrawingCssValueCompiler.CompileNumber(parts[1].Trim());
            return $"new global::MicroSugar.Mxui.Point({x}, {y})";
        }
        static string Radius(string? value)
        {
            if (value is null) return "0.5d";
            var number = DrawingCssValueCompiler.CompileNumber(value);
            if (!double.TryParse(value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
                throw new FormatException("Radial gradient radius must be positive.");
            return number;
        }
        var stopsCode = string.Join(", ", stopExpressions);
        // Standard GradientSpreadMethod as an init property (Pad is the default and is not written).
        var spread = Read("SpreadMethod")?.Trim() switch
        {
            null or "Pad" => "", var method when method is "Reflect" or "Repeat" => " { SpreadMethod = global::MicroSugar.Mxui.Media.GradientSpreadMethod." + method + " }",
            var other => throw new FormatException("Unsupported SpreadMethod: " + other)
        };
        if (linear)
            return $"new global::MicroSugar.Mxui.Media.LinearGradientBrush({Point(Read("StartPoint"), "global::MicroSugar.Mxui.Media.LinearGradientBrush.DefaultStartPoint")}, {Point(Read("EndPoint"), "global::MicroSugar.Mxui.Media.LinearGradientBrush.DefaultEndPoint")}, {stopsCode})" + spread;
        var center = Point(Read("Center"), "global::MicroSugar.Mxui.Media.RadialGradientBrush.DefaultCenter");
        return $"new global::MicroSugar.Mxui.Media.RadialGradientBrush({center}, {Radius(Read("RadiusX"))}, {Radius(Read("RadiusY"))}, {Point(Read("Origin"), center)}, {stopsCode})" + spread;
    }

    private static bool IsMember(XElement section, XElement owner) => section.Name.Namespace == owner.Name.Namespace &&
        section.Name.LocalName.StartsWith(owner.Name.LocalName + ".", StringComparison.Ordinal);

    private static Dictionary<string, string> ReadMembers(XElement owner, bool allowKey)
    {
        var members = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var attribute in owner.Attributes().Where(a => !a.IsNamespaceDeclaration && !(allowKey && a.Name == XamlNs + "Key")))
        {
            if (attribute.Name.Namespace != XNamespace.None) throw new FormatException("Brush member attributes must be unqualified.");
            members.Add(attribute.Name.LocalName, attribute.Value.Trim());
        }
        foreach (var section in owner.Elements().Where(e => IsMember(e, owner)))
        {
            var name = section.Name.LocalName[(owner.Name.LocalName.Length + 1)..];
            if (name is "Paint" or "Options" && owner.Name.LocalName == "DrawingLayoutBrush") continue;
            if (name == "GradientStops" && owner.Name.LocalName is "LinearGradientBrush" or "RadialGradientBrush") continue;
            if (section.Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new FormatException("Brush member containers cannot have attributes.");
            var raw = section.Value.Trim();
            if (section.HasElements)
            {
                DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
                var leaves = section.Elements().Take(2).ToArray();
                var expected = name == "Color" ? DrawingCssValueKind.Color : DrawingCssValueKind.Double;
                if (name is not ("Color" or "Offset" or "RadiusX" or "RadiusY") || leaves.Length != 1 || leaves[0].HasElements || leaves[0].Attributes().Any(a => !a.IsNamespaceDeclaration) ||
                    !DrawingXamlObjectCompiler.TryResourceKind(leaves[0].Name, out var actual) || actual != expected)
                    throw new FormatException("Brush scalar members require one matching typed leaf.");
            }
            if (!members.TryAdd(name, raw)) throw new FormatException("Duplicate Brush member: '" + name + "'.");
        }
        return members;
    }
}
