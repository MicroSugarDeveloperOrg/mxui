using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>
/// Standard XAML text inlines in a text block's content: DrawingRun / DrawingSpan / DrawingBold / DrawingItalic /
/// DrawingUnderline / DrawingLineBreak elements and bare text (a run), with XAML whitespace collapsing. Compiled to
/// Inlines.Add(...) statements; literal formatting is assigned directly, {Binding} on an inline property binds to the
/// text block's DataContext (OneWay/OneTime, like input bindings).
/// </summary>
internal static class DrawingXamlInlineCompiler
{
    private const string Prefix = "global::MicroSugar.Mxui.DrawControls.";
    private static readonly HashSet<string> TextBlocks = new(StringComparer.Ordinal)
    { Prefix + "DrawingTextBlock", Prefix + "DrawingSelectableTextBlock" };
    private static readonly HashSet<string> Inlines = new(StringComparer.Ordinal)
    { "DrawingRun", "DrawingSpan", "DrawingBold", "DrawingItalic", "DrawingUnderline", "DrawingLineBreak", "DrawingInlineUIContainer" };

    /// <summary>Compiles the drawing element hosted by an InlineUIContainer; <paramref name="attach"/> receives its variable
    /// before its own children are compiled (parent-first, like ordinary content).</summary>
    internal delegate void ChildCompiler(XElement element, ref int nextId, Action<string> attach);

    internal static bool IsTextBlock(DrawingXamlObjectSymbol symbol) => TextBlocks.Contains(symbol.TypeName);

    private static bool IsInlineNode(XNode node) =>
        node is XText text && !string.IsNullOrWhiteSpace(text.Value) || node is XElement element && Inlines.Contains(element.Name.LocalName);

    /// <summary>Removes the inline content of a text block element and returns it (empty when there is none).</summary>
    internal static IReadOnlyList<XNode> Extract(XElement element)
    {
        var name = element.Name.Namespace + (element.Name.LocalName + ".Inlines");
        var property = element.Elements(name).ToArray();
        var hasImplicitContent = element.Nodes().Any(IsInlineNode);
        if (property.Length == 0 && !hasImplicitContent) return Array.Empty<XNode>();
        if (element.Attribute("Text") is not null)
            throw new FormatException("A text block uses Text or inline content, not both.");
        if (property.Length > 1 || property.Length == 1 && (hasImplicitContent ||
            property[0].Attributes().Any(attribute => !attribute.IsNamespaceDeclaration)))
            throw new FormatException("Inlines accepts a single property element without implicit inline content or attributes.");
        var nodes = property.Length == 1
            ? property[0].Nodes().Where(node => node is XText or XElement).ToList()
            : element.Nodes().Where(node => node is XText || node is XElement child && Inlines.Contains(child.Name.LocalName)).ToList();
        foreach (var node in nodes) node.Remove();
        if (property.Length == 1) property[0].Remove();
        return nodes;
    }

    internal static void Compile(IReadOnlyList<XNode> nodes, string textBlock, List<string> lines, ref int nextId,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> sources, IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> converters,
        ChildCompiler? childCompiler = null, List<string>? deferred = null)
    {
        var id = nextId;
        CompileNodes(nodes, textBlock + ".Inlines", textBlock, lines, ref id, sources, converters, isOuter: true, childCompiler, deferred);
        nextId = id;
    }

    private static void CompileNodes(IReadOnlyList<XNode> nodes, string collection, string textBlock, List<string> lines, ref int nextId,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> sources, IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> converters, bool isOuter,
        ChildCompiler? childCompiler = null, List<string>? deferred = null)
    {
        for (var index = 0; index < nodes.Count; index++)
        {
            switch (nodes[index])
            {
                case XText text:
                    var value = Regex.Replace(text.Value, @"\s+", " ");
                    if (isOuter && index == 0) value = value.TrimStart();
                    if (isOuter && index == nodes.Count - 1) value = value.TrimEnd();
                    if (value.Length != 0) lines.Add($"{collection}.Add({DrawingCssCompiler.Quote(value)});");
                    break;
                case XElement element:
                    if (!Inlines.Contains(element.Name.LocalName))
                        throw new FormatException($"'{element.Name.LocalName}' is not a text inline (Run, Span, Bold, Italic, Underline, LineBreak or InlineUIContainer).");
                    var variable = "inline" + nextId++;
                    lines.Add($"var {variable} = new {Prefix}{element.Name.LocalName}();");
                    foreach (var attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration))
                    {
                        DrawingXamlObjectCompiler.CompileXamlProperty(attribute, element.Name.LocalName, attribute.Name.LocalName, attribute.Value,
                            () => CompileValue(element, attribute.Name, attribute.Value, variable, textBlock, lines, deferred ?? lines, sources, converters));
                    }
                    var children = element.Nodes().Where(node => node is XText || node is XElement).ToList();
                    if (element.Name.LocalName == "DrawingRun")
                    {
                        var textProperty = children.OfType<XElement>().FirstOrDefault(child => child.Name == element.Name.Namespace + "DrawingRun.Text");
                        var content = Regex.Replace(string.Concat(children.OfType<XText>().Select(t => t.Value)), @"\s+", " ");
                        if (children.OfType<XElement>().Any(child => !ReferenceEquals(child, textProperty)))
                            throw new FormatException("A Run contains text only.");
                        if (textProperty is not null)
                        {
                            if (element.Attribute("Text") is not null || content.Trim().Length != 0 || textProperty.HasElements ||
                                textProperty.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
                                throw new FormatException("A Run accepts one scalar Text property or text content.");
                            DrawingXamlObjectCompiler.CompileXamlProperty(textProperty, element.Name.LocalName, "Text", textProperty.Value,
                                () => CompileValue(element, "Text", textProperty.Value.Trim(), variable, textBlock, lines, deferred ?? lines, sources, converters));
                        }
                        else if (content.Trim().Length != 0)
                        {
                            if (element.Attribute("Text") is not null) throw new FormatException("A Run uses Text or text content, not both.");
                            lines.Add($"{variable}.Text = {DrawingCssCompiler.Quote(content)};");
                        }
                    }
                    else if (element.Name.LocalName == "DrawingLineBreak")
                    { if (children.Any(node => node is XElement || node is XText t && !string.IsNullOrWhiteSpace(t.Value))) throw new FormatException("A LineBreak has no content."); }
                    else if (element.Name.LocalName == "DrawingInlineUIContainer")
                    {
                        var hosted = children.OfType<XElement>().ToList();
                        if (hosted.Count != 1 || children.Any(node => node is XText t && !string.IsNullOrWhiteSpace(t.Value)))
                            throw new FormatException("An InlineUIContainer contains exactly one element.");
                        if (childCompiler is null) throw new FormatException("An InlineUIContainer is not supported here.");
                        var container = variable;
                        childCompiler(hosted[0], ref nextId, child => lines.Add($"{container}.Child = {child};"));
                    }
                    else CompileNodes(children, variable + ".Inlines", textBlock, lines, ref nextId, sources, converters, isOuter: false, childCompiler, deferred);
                    lines.Add($"{collection}.Add({variable});");
                    break;
            }
        }
    }

    private static void CompileValue(XElement element, XName propertyName, string value, string variable, string textBlock, List<string> lines, List<string> deferred,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> sources, IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> converters)
    {
        if (propertyName.Namespace != XNamespace.None) throw new FormatException("Inline attributes must be unqualified.");
        var name = propertyName.LocalName;
        if (name == "Text" && element.Name.LocalName != "DrawingRun") throw new FormatException("Only a Run has Text.");
        var kind = name switch
        {
            "Text" or "FontFamily" => DrawingCssValueKind.String,
            "FontSize" => DrawingCssValueKind.Double,
            "FontWeight" => DrawingCssValueKind.FontWeight,
            "FontStyle" => DrawingCssValueKind.FontStyle,
            "Foreground" or "Background" => DrawingCssValueKind.Brush,
            "TextDecorations" => DrawingCssValueKind.Object,
            _ => throw new FormatException("Unknown inline property: " + name),
        };
        var owner = name == "Text" ? Prefix + "DrawingRun" : Prefix + "DrawingInline";
        if (value.StartsWith("{Binding ", StringComparison.Ordinal) || value == "{Binding}")
        {
            if (name == "TextDecorations") throw new FormatException("TextDecorations accepts literal values.");
            var binding = DrawingXamlObjectCompiler.ParseBindingExpression(value);
            if (binding.Mode is "TwoWay" or "OneWayToSource" || binding.HasExternalSource || binding.ElementName is not null || binding.RelativeSource is not null)
                throw new FormatException("Inline properties accept OneWay/OneTime DataContext bindings.");
            var args = DrawingXamlObjectCompiler.CompileBindingArguments(value, kind, sources, converters, textBlock,
                new Dictionary<string, DrawingCssValueKind?>(), targetNullable: true);
            EmitScoped($"{textBlock}.BindInline({variable}, {owner}.{name}Property, {args});",
                binding.Converter, binding.ConverterParameter, binding.FallbackValue, binding.TargetNullValue);
            return;
        }
        if (value.StartsWith("{StaticResource ", StringComparison.Ordinal) && value.EndsWith('}'))
        {
            var key = DrawingXamlResourceKeys.Reference(value, element);
            var field = $"{owner}.{name}Property";
            EmitScoped($"{variable}.SetValue({field}, {Prefix}DrawingBindingResource.ResolveStatic({textBlock}, {key.Expression}, {field}.PropertyType));", value);
            return;
        }
        if (DrawingMarkupCompiler.TryFactory(value, out var factory))
        {
            var property = owner + "." + name + "Property";
            deferred.Add($"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({variable}, {property}, ({factory}).WithRoot({textBlock}));");
            deferred.Add($"{textBlock}.Disposed += (_, _) => {variable}.ClearBinding({property});");
            return;
        }
        if (value == "{x:Null}")
        {
            lines.Add($"{variable}.{name} = null;");
            return;
        }
        if (DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(value, kind, out var scalar))
        {
            lines.Add($"{variable}.{name} = {scalar};");
            return;
        }
        if (value.StartsWith('{')) throw new FormatException("Unsupported inline markup extension: " + value);
        var literal = name == "TextDecorations" ? Decorations(value) : DrawingXamlValueCompiler.CompileLiteral(value, kind, stringAttribute: true);
        lines.Add($"{variable}.{name} = {literal};");

        // A page or template can be built before it joins its application scene.
        // Resolve static values once, when the last required ancestor becomes available.
        void EmitScoped(string statement, params string?[] options)
        {
            var keys = options.Where(option => option?.StartsWith("{StaticResource ", StringComparison.Ordinal) == true)
                .Select(option => DrawingXamlResourceKeys.Reference(option!, element).Expression).Distinct().ToArray();
            if (keys.Length == 0) { deferred.Add(statement); return; }
            var bind = $"bind_{variable}_{name}";
            var absent = string.Join(" || ", keys.Select(key => $"!{textBlock}.TryFindResource({key}, out _)"));
            // Emit a single operation so phase instrumentation stays outside the callback.
            deferred.Add($$"""
                {
                    void {{bind}}(object? sender, global::System.EventArgs args)
                    {
                        if ({{textBlock}}.LogicalRoot is null && {{textBlock}}.VisualRoot is null && ({{absent}}))
                        {
                            if (sender is null)
                            {
                                {{textBlock}}.AncestryChanged += {{bind}};
                                {{textBlock}}.LogicalRootChanged += {{bind}};
                                {{textBlock}}.VisualRootChanged += {{bind}};
                            }
                            return;
                        }
                        if (sender is not null)
                        {
                            {{textBlock}}.AncestryChanged -= {{bind}};
                            {{textBlock}}.LogicalRootChanged -= {{bind}};
                            {{textBlock}}.VisualRootChanged -= {{bind}};
                        }
                        {{statement}}
                    }
                    {{bind}}(null, global::System.EventArgs.Empty);
                }
                """);
        }
    }

    /// <summary>"Underline", "Strikethrough", "Overline" (comma or space separated); Baseline is not supported.</summary>
    private static string Decorations(string value)
    {
        var parts = value.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "global::MicroSugar.Mxui.Rendering.TextDecorationKind.None";
        return string.Join(" | ", parts.Select(part => part is "Underline" or "Strikethrough" or "Overline" or "None"
            ? "global::MicroSugar.Mxui.Rendering.TextDecorationKind." + part
            : throw new FormatException($"Unsupported text decoration '{part}'. Use Underline, Strikethrough or Overline.")));
    }
}
