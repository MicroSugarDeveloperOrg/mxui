using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

public enum NativeXamlContentKind { None, Content, Children, DrawingContent }

/// <summary>Explicit AOT symbol for a native view used by mixed Window/UserControl markup.</summary>
public sealed record NativeXamlObjectSymbol(string TypeName, NativeXamlContentKind ContentKind,
    IReadOnlyDictionary<string, DrawingCssValueKind> Properties, IReadOnlyCollection<string>? NullableProperties = null,
    IReadOnlyDictionary<string, string>? Fields = null);

/// <summary>
/// Build-time Window/UserControl frontend. Native children remain native; a drawing subtree enters
/// through an explicit DrawingContentView containing a DrawingScene.
/// </summary>
public static class MixedXamlCompiler
{
    internal sealed record BindingSymbols(IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> Sources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> Converters,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol> StaticMembers,
        List<string>? NativeInputBindings = null);
    private sealed record NativeStyleInitializer(string Method);
    public const string XmlNamespace = "urn:mxui:native";
    private static readonly XNamespace NativeNs = XmlNamespace;
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    internal static bool TryResolveNative(XName name,
        IReadOnlyDictionary<string, NativeXamlObjectSymbol> nativeObjects,
        out NativeXamlObjectSymbol symbol)
    {
        if (name.NamespaceName.Length != 0 && nativeObjects.TryGetValue(name.ToString(), out symbol!)) return true;
        if (name.Namespace == NativeNs && nativeObjects.TryGetValue(name.LocalName, out symbol!)) return true;
        if (XamlNamespaceMappings.TryResolveUsing(name, nativeObjects, static value => value.TypeName, out symbol!)) return true;
        symbol = null!;
        return false;
    }

    internal static bool IsNativeRoot(XName name,
        IReadOnlyDictionary<string, NativeXamlObjectSymbol> nativeObjects)
        => name.LocalName is "Window" or "UserControl" && TryResolveNative(name, nativeObjects, out _);

    public static string Compile(string xaml, string namespaceName, string className,
        IReadOnlyDictionary<string, NativeXamlObjectSymbol> nativeObjects,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> drawingObjects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> drawingProperties,
        string? pageCssClassName = null,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? resourceFactories = null,
        IReadOnlyDictionary<string, string>? styleTypes = null,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers = null,
        string? sourcePath = null,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol>? attachedProperties = null)
    {
        ArgumentNullException.ThrowIfNull(xaml);
        using var resourceInput = DrawingXamlInlineThemeCompiler.EnterInput(sourcePath);
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xaml), new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException error) { throw new FormatException("Invalid mixed XAML.", error); }
        return Compile(document, namespaceName, className, nativeObjects, drawingObjects, drawingProperties,
            pageCssClassName, resourceFactories, styleTypes, staticMembers, sourcePath, attachedProperties);
    }

    internal static string Compile(XDocument document, string namespaceName, string className,
        IReadOnlyDictionary<string, NativeXamlObjectSymbol> nativeObjects,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> drawingObjects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> drawingProperties,
        string? pageCssClassName = null,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? resourceFactories = null,
        IReadOnlyDictionary<string, string>? styleTypes = null,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers = null,
        string? sourcePath = null,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol>? attachedProperties = null,
        BindingSymbols? bindings = null)
    {
        using var staticScope = DrawingXamlStaticMemberScope.Enter(staticMembers ?? bindings?.StaticMembers);
        DrawingCssCompiler.ValidateFactoryName(namespaceName, className);
        if (pageCssClassName is not null)
            DrawingCssCompiler.ValidateFactoryName(namespaceName, pageCssClassName);
        ArgumentNullException.ThrowIfNull(nativeObjects);
        ArgumentNullException.ThrowIfNull(drawingObjects);
        ArgumentNullException.ThrowIfNull(drawingProperties);
        attachedProperties ??= new Dictionary<string, DrawingXamlAttachedPropertySymbol>();
        var root = document.Root is { } input ? DrawingXamlInlineThemeCompiler.CopyWithNamespaces(input)
            : throw new FormatException("A Window or UserControl root is required.");
        if (root.Name.LocalName is not ("Window" or "UserControl"))
            throw new FormatException("Mixed XAML requires a native Window or UserControl root.");
        if (root.Attribute(XamlNs + "Class") is { } classAttribute &&
            classAttribute.Value != namespaceName + "." + className)
            throw new FormatException("x:Class must match the generated namespace and class name.");
        if (!TryResolveNative(root.Name, nativeObjects, out var rootSymbol) ||
            rootSymbol.ContentKind != NativeXamlContentKind.Content ||
            !DrawingCssCompiler.IsValidQualifiedType(rootSymbol.TypeName))
            throw new FormatException("The native root needs an explicit single-content symbol.");

        var lines = new List<string>();
        var named = new List<(string Name, string Type)>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var drawingHelpers = new List<string>();
        var scopeHelpers = new List<string>();
        foreach (var node in root.DescendantsAndSelf().ToArray())
        {
            if (!TryResolveNative(node.Name, nativeObjects, out _)) continue;
            var scopeProperties = node.Elements().Where(e => e.Name.LocalName == node.Name.LocalName + ".Resources" ||
                e.Name.LocalName == node.Name.LocalName + ".Styles" || e.Name.LocalName == node.Name.LocalName + ".DataTemplates").ToArray();
            var requested = node.Attribute("RequestedThemeVariant");
            if (scopeProperties.Length == 0 && requested is null) continue;
            var app = DrawingXamlInlineThemeCompiler.CopyWithNamespaces(node);
            app.Name = XName.Get("Application", ApplicationXamlCompiler.XmlNamespace);
            foreach (var attribute in app.Attributes().Where(a => !a.IsNamespaceDeclaration).ToArray()) attribute.Remove();
            app.SetAttributeValue(XamlNs + "Class", namespaceName + "." + className);
            if (requested is not null) app.SetAttributeValue("RequestedThemeVariant", requested.Value);
            app.RemoveNodes();
            foreach (var property in scopeProperties)
            {
                var clone = DrawingXamlInlineThemeCompiler.CopyWithNamespaces(property);
                clone.Name = XName.Get("Application." + property.Name.LocalName.Split('.').Last(), ApplicationXamlCompiler.XmlNamespace);
                app.Add(clone); property.Remove();
            }
            requested?.Remove();
            var method = "InitializeNativeStyleScope" + scopeHelpers.Count;
            var generated = ApplicationXamlCompiler.Compile(new XDocument(app), namespaceName, className,
                styleTypes ?? drawingObjects.ToDictionary(p => p.Key, p => p.Value.TypeName), drawingObjects, drawingProperties,
                resourceFactories ?? new Dictionary<string, DrawingXamlFactoryResourceSymbol>(),
                staticMembers ?? new Dictionary<string, DrawingXamlStaticMemberSymbol>(),
                sourcePath ?? Path.GetFullPath(className + ".mxaml"), MxuiResourceAssets.Read, method);
            scopeHelpers.Add(generated[generated.IndexOf("public partial class ", StringComparison.Ordinal)..]);
            node.AddAnnotation(new NativeStyleInitializer(method));
        }
        var nextId = 0;
        // Resource/extension resolution needs the complete native ancestry, including nested scopes.
        var nativeInputBindings = new List<string>();
        bindings = (bindings ?? new BindingSymbols(new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
            new Dictionary<string, DrawingXamlBindingConverterSymbol>(),
            staticMembers ?? new Dictionary<string, DrawingXamlStaticMemberSymbol>())) with { NativeInputBindings = nativeInputBindings };
        CompileNative(root, "this", rootSymbol, isRoot: true, nativeObjects, drawingObjects,
            drawingProperties, attachedProperties, resourceFactories, namespaceName, className, pageCssClassName, lines, named, names,
            drawingHelpers, ref nextId, bindings);
        lines.AddRange(nativeInputBindings);
        if (pageCssClassName is not null && drawingHelpers.Count == 0)
            throw Error(root, "PageCss on a native page requires at least one DrawingContentView/ DrawingScene; native controls have no CSS style system.");

        var source = new StringBuilder("// <auto-generated />\n#nullable enable\nnamespace ").Append(namespaceName)
            .Append(";\n\npublic partial class ").Append(className).Append(" : ")
            .Append(rootSymbol.TypeName).Append("\n{\n")
            .Append("    private readonly global::System.Collections.Generic.List<global::System.IDisposable> _generatedChildren = new();\n")
            .Append("    private bool _moduleInitialized;\n");
        foreach (var (name, type) in named)
            source.Append("    public ").Append(type).Append(" ").Append(name).Append(" { get; private set; } = null!;\n");
        source.Append("    private void InitializeModule()\n    {\n")
            .Append("        if (_moduleInitialized) return;\n")
            .Append("        BeginInit();\n")
            .Append("        var created = new global::System.Collections.Generic.List<global::System.IDisposable>();\n")
            .Append("        try\n        {\n");
        foreach (var line in lines) source.Append("            ").Append(line).Append('\n');
        source.Append("            _generatedChildren.AddRange(created);\n")
            .Append("            _moduleInitialized = true;\n")
            .Append("            OnGeneratedContentReady();\n")
            .Append("        }\n        catch (global::System.Exception buildError)\n        {\n")
            .Append("            var errors = new global::System.Collections.Generic.List<global::System.Exception> { buildError };\n")
            .Append("            for (var i = created.Count - 1; i >= 0; i--)\n")
            .Append("                try { created[i].Dispose(); } catch (global::System.Exception cleanupError) { errors.Add(cleanupError); }\n")
            .Append("            _generatedChildren.Clear();\n")
            .Append("            _moduleInitialized = false;\n")
            .Append("            if (errors.Count > 1) throw new global::System.AggregateException(errors);\n")
            .Append("            throw;\n        }\n        finally { EndInit(); }\n    }\n")
            .Append("    partial void OnGeneratedContentReady();\n")
            .Append("    protected override void OnDispose(bool disposing)\n    {\n")
            .Append("        var errors = new global::System.Collections.Generic.List<global::System.Exception>();\n")
            .Append("            if (disposing)\n")
            .Append("                for (var i = _generatedChildren.Count - 1; i >= 0; i--)\n")
            .Append("                    try { _generatedChildren[i].Dispose(); } catch (global::System.Exception cleanupError) { errors.Add(cleanupError); }\n")
            .Append("        try { base.OnDispose(disposing); } catch (global::System.Exception cleanupError) { errors.Add(cleanupError); }\n")
            .Append("        if (errors.Count == 1) global::System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0]).Throw();\n")
            .Append("        if (errors.Count > 1) throw new global::System.AggregateException(errors);\n")
            .Append("    }\n}\n");
        foreach (var helper in drawingHelpers) source.Append('\n').Append(helper).Append('\n');
        foreach (var helper in scopeHelpers) source.Append('\n').Append(helper).Append('\n');
        return source.ToString();
    }

    /// <summary>Compiles a native subtree that is the Content of a DrawingNativeViewHost inside a
    /// DrawingUserControl page. The subtree is built by a local function with its own disposable list,
    /// so native construction keeps the regular native code path (and rolls itself back on failure)
    /// without mixing native objects into the drawing factory's element list. x:Name members are
    /// collected into <paramref name="named"/> and become page properties.</summary>
    internal static IReadOnlyList<string> CompileNativeFragment(XElement element,
        IReadOnlyDictionary<string, NativeXamlObjectSymbol> nativeObjects,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> drawingObjects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> drawingProperties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties,
        string namespaceName, string className, List<(string Name, string Type)> named, HashSet<string> names,
        ref int nextId, out string variable)
    {
        if (!TryResolveNative(element.Name, nativeObjects, out var symbol) || !DrawingCssCompiler.IsValidQualifiedType(symbol.TypeName))
            throw Error(element, "DrawingNativeViewHost content must be a registered native control.");
        if (symbol.ContentKind == NativeXamlContentKind.DrawingContent || IsNativeRoot(element.Name, nativeObjects))
            throw Error(element, "DrawingNativeViewHost content cannot be a DrawingContentView, Window or UserControl.");
        var id = nextId++;
        var root = "nativeRoot" + id;
        var body = new List<string> { $"var {root} = new {symbol.TypeName}();", $"created.Add({root});" };
        var helpers = new List<string>();
        CompileNative(element, root, symbol, isRoot: false, nativeObjects, drawingObjects, drawingProperties, attachedProperties,
            resourceFactories: null, namespaceName, className, pageCssClassName: null, body, named, names, helpers, ref nextId);
        if (helpers.Count != 0)
            throw Error(element, "A DrawingContentView inside DrawingNativeViewHost content is not supported.");
        var function = "BuildNativeContent" + id;
        var text = new StringBuilder();
        text.Append(symbol.TypeName).Append(' ').Append(function).Append("()\n{\n")
            .Append("    var created = new global::System.Collections.Generic.List<global::System.IDisposable>();\n")
            .Append("    try\n    {\n");
        foreach (var line in body) text.Append("        ").Append(line.Replace("\n", "\n        ")).Append('\n');
        text.Append("        return ").Append(root).Append(";\n    }\n    catch\n    {\n")
            .Append("        for (var i = created.Count - 1; i >= 0; i--)\n")
            .Append("            try { created[i].Dispose(); } catch { }\n")
            .Append("        throw;\n    }\n}");
        variable = "native" + id;
        return [text.ToString(), $"var {variable} = {function}();"];
    }

    private static void CompileNative(XElement element, string variable, NativeXamlObjectSymbol symbol,
        bool isRoot, IReadOnlyDictionary<string, NativeXamlObjectSymbol> nativeObjects,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> drawingObjects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> drawingProperties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? resourceFactories,
        string namespaceName, string className, string? pageCssClassName, List<string> lines,
        List<(string Name, string Type)> named, HashSet<string> names,
        List<string> drawingHelpers, ref int nextId, BindingSymbols? bindings = null)
    {
        if (element.Annotation<NativeStyleInitializer>() is { } initializer)
            lines.Add($"{initializer.Method}({variable});");
        if (element.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
            throw Error(element, "Native elements cannot contain text nodes; use a registered property.");
        var gridProperties = new HashSet<string>(StringComparer.Ordinal);
        var valueProperties = new HashSet<string>(StringComparer.Ordinal);
        foreach (var attribute in element.Attributes())
        {
            using var resourceLocation = DrawingXamlResourceKeys.EnterLocation(attribute);
            if (attribute.IsNamespaceDeclaration || isRoot && attribute.Name == XamlNs + "Class") continue;
            if (attribute.Name == XamlNs + "Name")
            {
                var name = attribute.Value;
                if (isRoot || !DrawingCssCompiler.IsValidIdentifier(name) || !names.Add(name))
                    throw Error(element, $"Invalid or duplicate x:Name: '{name}'.");
                named.Add((name, symbol.TypeName));
                lines.Add($"{name} = {variable};");
                continue;
            }
            if (DrawingXamlGridCompiler.TryAttribute(attribute, symbol.TypeName, variable, gridProperties, lines) ||
                DrawingXamlGridCompiler.TryNativeCell(attribute, variable, nativeObjects, gridProperties, lines)) continue;
            if (TryNativeAttached(attribute, symbol, variable, attachedProperties, valueProperties, lines)) continue;
            if (attribute.Name.NamespaceName.Length != 0 ||
                !symbol.Properties.TryGetValue(attribute.Name.LocalName, out var kind))
                throw Error(element, $"Unknown native property: '{attribute.Name}'.");
            if (DrawingConditionalCompiler.TryFactory(attribute.Value, kind,
                symbol.NullableProperties?.Contains(attribute.Name.LocalName) == true, out var conditionalFactory, root: "this"))
            {
                AddConditional(symbol, variable, attribute.Name.LocalName, conditionalFactory, lines);
                valueProperties.Add(attribute.Name.LocalName);
                continue;
            }
            if (DrawingMarkupCompiler.TryFactory(attribute.Value, out var markupFactory))
            {
                var name = attribute.Name.LocalName;
                if (symbol.Fields?.TryGetValue(name, out var field) == true)
                    lines.Add($"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {field}, {markupFactory}.WithRoot(this));");
                else
                    lines.Add($"{variable}.{name} = global::MicroSugar.Mxui.Markups.MarkupRuntime.ClrFactoryValue<{DrawingCssCompiler.ScalarType(kind, symbol.NullableProperties?.Contains(name) == true)}>(" +
                        $"{markupFactory}, {variable}, {DrawingCssCompiler.Quote(name)}, this);");
                valueProperties.Add(name);
                continue;
            }
            var literal = DrawingXamlValueCompiler.CompileLiteral(attribute.Value, kind, stringAttribute: true);
            valueProperties.Add(attribute.Name.LocalName);
            lines.Add($"{variable}.{attribute.Name.LocalName} = {literal};");
        }

        var contentChildren = new List<XElement>();
        var viewProperties = new List<(XElement Child, string Property)>();
        foreach (var child in element.Elements())
        {
            using var resourceLocation = DrawingXamlResourceKeys.EnterLocation(child);
            if (element.Name.LocalName == "Window" && child.Name == element.Name.Namespace + "Window.TitleBarContent")
            {
                if (!valueProperties.Add("TitleBarContent")) throw Error(child, "Duplicate native property 'TitleBarContent'.");
                var values = child.Elements().ToArray();
                if (values.Length != 1 || child.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value)))
                    throw Error(child, "Window.TitleBarContent requires exactly one native view or DrawingContentView.");
                viewProperties.Add((values[0], "TitleBarContent"));
                continue;
            }
            if (DrawingXamlInputBindingCompiler.TrySection(child, element, variable, valueProperties, lines,
                bindings?.Sources ?? new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
                bindings?.Converters ?? new Dictionary<string, DrawingXamlBindingConverterSymbol>(),
                deferred: bindings?.NativeInputBindings, native: true)) continue;
            if (DrawingXamlGridCompiler.TrySection(child, element, symbol.TypeName, variable, gridProperties, lines)) continue;
            var prefix = element.Name.LocalName + ".";
            if (child.Name.Namespace == element.Name.Namespace && child.Name.LocalName.StartsWith(prefix, StringComparison.Ordinal) &&
                symbol.Properties.TryGetValue(child.Name.LocalName[prefix.Length..], out var conditionalKind) && !child.HasElements &&
                DrawingConditionalCompiler.TryFactory(child.Value, conditionalKind,
                    symbol.NullableProperties?.Contains(child.Name.LocalName[prefix.Length..]) == true, out var conditionalFactory, root: "this"))
            {
                var name = child.Name.LocalName[prefix.Length..];
                if (!valueProperties.Add(name)) throw Error(child, $"Duplicate native property '{name}'.");
                AddConditional(symbol, variable, name, conditionalFactory, lines);
                continue;
            }
            if (child.Name.Namespace == element.Name.Namespace && child.Name.LocalName.StartsWith(prefix, StringComparison.Ordinal) &&
                symbol.Properties.TryGetValue(child.Name.LocalName[prefix.Length..], out var kind) && child.HasElements)
            {
                var name = child.Name.LocalName[prefix.Length..];
                if (!valueProperties.Add(name)) throw Error(child, $"Duplicate native property '{name}'.");
                if (!DrawingXamlValueCompiler.TryPropertyValue(child, kind, symbol.NullableProperties?.Contains(name) == true, out var value))
                    throw Error(child, "A native value property requires one typed value element.");
                lines.Add($"{variable}.{name} = {value};");
                continue;
            }
            if (child.Name.Namespace == element.Name.Namespace && child.Name.LocalName.StartsWith(prefix, StringComparison.Ordinal) &&
                symbol.Properties.TryGetValue(child.Name.LocalName[prefix.Length..], out var markupKind) && !child.HasElements &&
                DrawingMarkupCompiler.TryFactory(child.Value, out var markupFactory))
            {
                var name = child.Name.LocalName[prefix.Length..];
                if (!valueProperties.Add(name)) throw Error(child, $"Duplicate native property '{name}'.");
                if (symbol.Fields?.TryGetValue(name, out var field) == true)
                    lines.Add($"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {field}, {markupFactory}.WithRoot(this));");
                else lines.Add($"{variable}.{name} = global::MicroSugar.Mxui.Markups.MarkupRuntime.ClrFactoryValue<{DrawingCssCompiler.ScalarType(markupKind, symbol.NullableProperties?.Contains(name) == true)}>(" +
                    $"{markupFactory}, {variable}, {DrawingCssCompiler.Quote(name)}, this);");
                continue;
            }
            contentChildren.Add(child);
        }
        var children = contentChildren.ToArray();
        if (children.Length == 1 && children[0].Name == element.Name.Namespace + element.Name.LocalName + ".Content")
            children = children[0].Elements().ToArray();
        else if (children.Length == 1 && children[0].Name == element.Name.Namespace + element.Name.LocalName + ".Children")
            children = children[0].Elements().ToArray();
        if (symbol.ContentKind == NativeXamlContentKind.None && children.Length != 0 ||
            symbol.ContentKind == NativeXamlContentKind.Content && children.Length > 1)
            throw Error(element, "Native content cardinality does not match its symbol.");
        foreach (var (child, property) in children.Select(c => (Child: c, Property: symbol.ContentKind == NativeXamlContentKind.Children ? "Children" : "Content")).Concat(viewProperties))
        {
            string childVariable;
            if (TryResolveNative(child.Name, nativeObjects, out var childSymbol) &&
                childSymbol.ContentKind == NativeXamlContentKind.DrawingContent)
            {
                childVariable = CompileDrawingContentView(child, childSymbol, nativeObjects, drawingObjects,
                    drawingProperties, attachedProperties, resourceFactories, namespaceName, className, pageCssClassName, lines, named, names,
                    drawingHelpers, ref nextId, bindings);
            }
            else if (TryResolveNative(child.Name, nativeObjects, out childSymbol) &&
                DrawingCssCompiler.IsValidQualifiedType(childSymbol.TypeName))
            {
                childVariable = "node" + nextId++;
                lines.Add($"var {childVariable} = new {childSymbol.TypeName}();");
                lines.Add($"created.Add({childVariable});");
                CompileNative(child, childVariable, childSymbol, isRoot: false, nativeObjects,
                    drawingObjects, drawingProperties, attachedProperties, resourceFactories, namespaceName, className, pageCssClassName, lines, named, names,
                    drawingHelpers, ref nextId, bindings);
            }
            else throw Error(child, "Native content accepts only registered native controls or DrawingContentView.");
            lines.Add(property == "Children"
                ? $"{variable}.Children.Add({childVariable});"
                : $"{variable}.{property} = {childVariable};");
        }
    }

    private static string CompileDrawingContentView(XElement element, NativeXamlObjectSymbol symbol,
        IReadOnlyDictionary<string, NativeXamlObjectSymbol> nativeObjects,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> drawingObjects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> drawingProperties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? resourceFactories,
        string namespaceName, string className, string? pageCssClassName, List<string> lines,
        List<(string Name, string Type)> named, HashSet<string> names,
        List<string> drawingHelpers, ref int nextId, BindingSymbols? bindings = null)
    {
        if (symbol.TypeName != "global::MicroSugar.Mxui.Rendering.Hosting.DrawingContentView")
            throw Error(element, "DrawingContent must map to DrawingContentView.");
        if (element.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
            throw Error(element, "DrawingContentView cannot contain text nodes.");
        var valueSections = element.Elements().Where(child => child.Name.Namespace == element.Name.Namespace &&
            child.Name.LocalName.StartsWith(element.Name.LocalName + ".", StringComparison.Ordinal) &&
            symbol.Properties.ContainsKey(child.Name.LocalName[(element.Name.LocalName.Length + 1)..])).ToArray();
        var children = element.Elements().Except(valueSections).ToArray();
        if (children.Length == 1 && children[0].Name == element.Name.Namespace + "DrawingContentView.Content")
            children = children[0].Elements().ToArray();
        if (children.Length != 1 || children[0].Name.LocalName != "DrawingScene" ||
            !DrawingXamlObjectCompiler.TryResolveObject(children[0].Name, drawingObjects, out var sceneSymbol) ||
            sceneSymbol.TypeName != "global::MicroSugar.Mxui.DrawControls.DrawingScene")
            throw Error(element, "DrawingContentView requires exactly one DrawingScene child.");
        var scene = children[0];
        var helperName = className + "_DrawingScene" + nextId++;
        var generated = DrawingXamlObjectCompiler.Compile(DrawingXamlInlineThemeCompiler.CopyWithNamespaces(scene).ToString(), namespaceName,
            helperName, drawingObjects, drawingProperties, attachedProperties, bindingSources: bindings?.Sources,
            bindingConverters: bindings?.Converters, staticMembers: bindings?.StaticMembers, resourceFactories: resourceFactories);
        var declaration = generated.IndexOf("public static class ", StringComparison.Ordinal);
        if (declaration < 0) throw Error(scene, "DrawingScene generation failed.");
        drawingHelpers.Add(generated.Substring(declaration));
        var drawingVariable = "drawing" + nextId++;
        var viewVariable = "node" + nextId++;
        lines.Add($"var {drawingVariable} = {helperName}.Create();");
        lines.Add($"created.Add({drawingVariable});");
        if (scene.Attribute(XamlNs + "Name") is { } sceneName)
        {
            if (!DrawingCssCompiler.IsValidIdentifier(sceneName.Value) || !names.Add(sceneName.Value))
                throw Error(scene, $"Invalid or duplicate x:Name: '{sceneName.Value}'.");
            named.Add((sceneName.Value, sceneSymbol.TypeName));
            lines.Add($"{sceneName.Value} = {drawingVariable};");
        }
        lines.Add($"{drawingVariable}.SizeChanged += (_, _) =>");
        lines.Add("{");
        lines.Add($"    if ({drawingVariable}.Children.Count == 1 && !{drawingVariable}.Children[0].IsDisposed)");
        lines.Add($"        {drawingVariable}.Children[0].Arrange(new global::MicroSugar.Mxui.Rect(0, 0, {drawingVariable}.LayoutRect.Width, {drawingVariable}.LayoutRect.Height));");
        lines.Add("};");
        lines.Add($"var {viewVariable} = new {symbol.TypeName}({drawingVariable});");
        lines.Add($"created.Add({viewVariable});");
        if (element.Annotation<NativeStyleInitializer>() is { } initializer)
            lines.Add($"{initializer.Method}({viewVariable});");
        if (pageCssClassName is not null)
            lines.Add($"created.Add({pageCssClassName}.Create().AttachScope({drawingVariable}));");
        var gridProperties = new HashSet<string>(StringComparer.Ordinal);
        var valueProperties = new HashSet<string>(StringComparer.Ordinal);
        foreach (var attribute in element.Attributes())
        {
            using var resourceLocation = DrawingXamlResourceKeys.EnterLocation(attribute);
            if (attribute.IsNamespaceDeclaration) continue;
            if (attribute.Name == XamlNs + "Name")
            {
                if (!DrawingCssCompiler.IsValidIdentifier(attribute.Value) || !names.Add(attribute.Value))
                    throw Error(element, $"Invalid or duplicate x:Name: '{attribute.Value}'.");
                named.Add((attribute.Value, symbol.TypeName));
                lines.Add($"{attribute.Value} = {viewVariable};");
            }
            else if (DrawingXamlGridCompiler.TryNativeCell(attribute, viewVariable, nativeObjects, gridProperties, lines)) continue;
            else if (TryNativeAttached(attribute, symbol, viewVariable, attachedProperties, valueProperties, lines)) continue;
            else if (attribute.Name.NamespaceName.Length == 0 &&
                symbol.Properties.TryGetValue(attribute.Name.LocalName, out var kind))
            {
                valueProperties.Add(attribute.Name.LocalName);
                if (DrawingConditionalCompiler.TryFactory(attribute.Value, kind,
                    symbol.NullableProperties?.Contains(attribute.Name.LocalName) == true, out var conditionalFactory, root: "this"))
                    AddConditional(symbol, viewVariable, attribute.Name.LocalName, conditionalFactory, lines);
                else if (DrawingMarkupCompiler.TryFactory(attribute.Value, out var markupFactory))
                {
                    if (symbol.Fields?.TryGetValue(attribute.Name.LocalName, out var field) == true)
                        lines.Add($"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({viewVariable}, {field}, {markupFactory}.WithRoot(this));");
                    else lines.Add($"{viewVariable}.{attribute.Name.LocalName} = global::MicroSugar.Mxui.Markups.MarkupRuntime.ClrFactoryValue<{DrawingCssCompiler.ScalarType(kind)}>(" +
                        $"{markupFactory}, {viewVariable}, {DrawingCssCompiler.Quote(attribute.Name.LocalName)}, this);");
                }
                else lines.Add($"{viewVariable}.{attribute.Name.LocalName} = {DrawingXamlValueCompiler.CompileLiteral(attribute.Value, kind, stringAttribute: true)};");
            }
            else throw Error(element, DrawingUntypedPropertyScope.DescribeAttached(attribute.Name.ToString()) ?? $"Unknown DrawingContentView property: '{attribute.Name}'.");
        }
        foreach (var section in valueSections)
        {
            using var resourceLocation = DrawingXamlResourceKeys.EnterLocation(section);
            var name = section.Name.LocalName[(element.Name.LocalName.Length + 1)..];
            if (!valueProperties.Add(name)) throw Error(section, $"Duplicate DrawingContentView property '{name}'.");
            if (!section.HasElements && DrawingConditionalCompiler.TryFactory(section.Value, symbol.Properties[name],
                symbol.NullableProperties?.Contains(name) == true, out var conditionalFactory, root: "this"))
            {
                AddConditional(symbol, viewVariable, name, conditionalFactory, lines);
                continue;
            }
            if (!section.HasElements && DrawingMarkupCompiler.TryFactory(section.Value, out var markupFactory))
            {
                if (symbol.Fields?.TryGetValue(name, out var field) == true)
                    lines.Add($"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({viewVariable}, {field}, {markupFactory}.WithRoot(this));");
                else lines.Add($"{viewVariable}.{name} = global::MicroSugar.Mxui.Markups.MarkupRuntime.ClrFactoryValue<{DrawingCssCompiler.ScalarType(symbol.Properties[name], symbol.NullableProperties?.Contains(name) == true)}>(" +
                    $"{markupFactory}, {viewVariable}, {DrawingCssCompiler.Quote(name)}, this);");
                continue;
            }
            if (!DrawingXamlValueCompiler.TryPropertyValue(section, symbol.Properties[name], symbol.NullableProperties?.Contains(name) == true, out var value))
                throw Error(section, "A DrawingContentView value property requires one typed value element.");
            lines.Add($"{viewVariable}.{name} = {value};");
        }
        return viewVariable;
    }

    private static void AddConditional(NativeXamlObjectSymbol symbol, string variable, string name,
        string factory, List<string> lines)
    {
        if (symbol.Fields is null || !symbol.Fields.TryGetValue(name, out var field))
            throw new FormatException(DrawingUntypedPropertyScope.Describe(symbol.TypeName, name) ?? $"Conditional native property '{name}' requires a registered BindableProperty for live updates.");
        lines.Add($"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {field}, {factory});");
    }

    private static bool TryNativeAttached(XAttribute attribute, NativeXamlObjectSymbol owner, string variable,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> properties, HashSet<string> seen, List<string> lines)
    {
        if (!properties.TryGetValue(attribute.Name.ToString(), out var attached) &&
            !(attribute.Name.Namespace == XNamespace.None && properties.TryGetValue(attribute.Name.LocalName, out attached))) return false;
        var ownerName = owner.TypeName[(owner.TypeName.LastIndexOf('.') + 1)..];
        var property = attached.Property;
        if (!attached.Targets.Contains(ownerName, StringComparer.Ordinal) || property.IsReadOnly ||
            !DrawingCssCompiler.IsValidQualifiedType(property.FieldName))
            throw new FormatException($"Attached property '{attribute.Name}' is not writable on '{ownerName}'.");
        if (!seen.Add("attached:" + property.FieldName))
            throw new FormatException($"Duplicate native attached property '{attribute.Name}'.");
        if (DrawingConditionalCompiler.TryFactory(attribute.Value, property.ValueKind, property.IsNullable, out var conditional, root: "this"))
            lines.Add($"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {property.FieldName}, {conditional});");
        else if (DrawingMarkupCompiler.TryFactory(attribute.Value, out var markup))
            lines.Add($"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {property.FieldName}, {markup}.WithRoot(this));");
        else if (DrawingCssCompiler.TryCompileKeyword(attribute.Value, property, out var keyword))
        { if (keyword is not null) lines.Add($"{variable}.SetValue({property.FieldName}, {keyword});"); }
        else
        {
            var value = DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(attribute.Value, property.ValueKind, out var literal, property.IsNullable)
                ? literal : DrawingXamlValueCompiler.CompileLiteral(attribute.Value, property.ValueKind, stringAttribute: true);
            lines.Add($"{variable}.SetValue({property.FieldName}, {value});");
        }
        return true;
    }

    private static FormatException Error(XElement element, string message)
        => DrawingXamlObjectCompiler.WithLocation(element, new FormatException(message),
            "XAML", $"<{element.Name.LocalName}>");
}
