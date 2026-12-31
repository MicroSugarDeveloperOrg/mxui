using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>
/// Standard XAML MultiBinding as a property element:
/// <c>&lt;X.Prop&gt;&lt;MultiBinding StringFormat="{}{0} {1}" Converter="{StaticResource …}"&gt;&lt;Binding Path="A"/&gt;…&lt;/MultiBinding&gt;&lt;/X.Prop&gt;</c>.
/// Each child compiles to a source recipe targeting an object slot. The multi-binding combines
/// them at runtime (OneWay). Converters are static members or resources.
/// </summary>
internal static class DrawingXamlMultiBindingCompiler
{
    private static readonly HashSet<string> MultiAttributes = new(StringComparer.Ordinal)
    { "Converter", "ConverterParameter", "StringFormat", "FallbackValue", "TargetNullValue", "Mode" };
    private static readonly HashSet<string> ChildAttributes = new(StringComparer.Ordinal)
    { "Path", "Converter", "ConverterParameter", "StringFormat", "FallbackValue", "TargetNullValue", "Mode", "ElementName", "RelativeSource", "Source", "__mxuiBinding" };

    /// <summary>The {Binding} markup equivalent to a MultiBinding child element (discovery resolves and rewrites it).</summary>
    internal static string ChildMarkup(XElement child) =>
        "{Binding " + (child.Attribute("Path")?.Value ?? ".") + string.Concat(child.Attributes()
            .Where(a => !a.IsNamespaceDeclaration && a.Name.Namespace == XNamespace.None && a.Name.LocalName is not ("Path" or "__mxuiBinding"))
            .Select(a => ", " + a.Name.LocalName + "=" + a.Value)) + "}";

    internal static bool TryCompileProperty(XElement propertyElement, XElement owner, DrawingXamlObjectSymbol symbol,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties, HashSet<string> seen, string variable, List<string> deferred,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> sources, IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> converters,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> names, DrawingXamlObjectSymbol? templateTarget = null)
    {
        if (propertyElement.Elements().Count() != 1 || propertyElement.Elements().Single() is not { } multi || multi.Name.LocalName != "MultiBinding") return false;
        var name = propertyElement.Name.LocalName[(owner.Name.LocalName.Length + 1)..];
        if (!symbol.Properties.Contains(name) || !properties.TryGetValue(name, out var property))
            throw new FormatException($"'{name}' is not a bindable property of {owner.Name.LocalName}.");
        property = property.ForOwner(symbol.TypeName);
        if (!seen.Add(name)) throw new FormatException($"Duplicate XAML property: '{name}'.");
        var value = Compile(multi, variable, symbol, property, properties, sources, converters, objects, names, templateTarget, templateTarget != null);
        deferred.Add(templateTarget is null ? $"{variable}.SetBinding({property.FieldName}, {value});" :
            $"context.SetFactory({variable}, {property.FieldName}, {value});");
        return true;
    }

    internal static string Compile(XElement multi, string variable, DrawingXamlObjectSymbol symbol, DrawingCssPropertySymbol property,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> sources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> converters,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> names, DrawingXamlObjectSymbol? templateTarget, bool factory)
    {
        foreach (var attribute in multi.Attributes().Where(a => !a.IsNamespaceDeclaration))
            if (attribute.Name.Namespace != XNamespace.None || !MultiAttributes.Contains(attribute.Name.LocalName))
                throw new FormatException($"Unsupported MultiBinding attribute: {attribute.Name.LocalName}.");
        if (multi.Attribute("Mode")?.Value is { } mode && mode is not ("OneWay" or "Default" or "OneTime"))
            throw new FormatException("MultiBinding supports OneWay only.");
        var children = multi.Elements().ToList();
        if (children.Count == 0 || children.Any(child => child.Name.LocalName != "Binding"))
            throw new FormatException("MultiBinding contains one or more Binding elements.");

        var arguments = new List<string>();
        foreach (var child in children)
        {
            if (child.HasElements) throw new FormatException("A MultiBinding child Binding uses attributes only.");
            foreach (var attribute in child.Attributes().Where(a => !a.IsNamespaceDeclaration))
                if (attribute.Name.Namespace != XNamespace.None || !ChildAttributes.Contains(attribute.Name.LocalName))
                    throw new FormatException($"Unsupported child Binding attribute: {attribute.Name.LocalName}.");
            var markup = child.Attribute("__mxuiBinding")?.Value ?? ChildMarkup(child);
            var binding = DrawingXamlObjectCompiler.ParseBindingExpression(markup);
            if (binding.Mode is "TwoWay" or "OneWayToSource")
                throw new FormatException("MultiBinding children are OneWay bindings.");
            var relative = binding.ElementName is not null || binding.RelativeSource is not null;
            var method = relative ? "Source" : binding.HasExternalSource ? "ResourceSource" : "DataContext";
            var resources = new Dictionary<string, DrawingCssValueKind?>();
            var args = relative
                ? DrawingXamlObjectCompiler.CompileSourceBindingArguments(binding, DrawingCssValueKind.Object, variable,
                    symbol, templateTarget, names, objects, properties, sources, converters, resources, targetNullable: true)
                : DrawingXamlObjectCompiler.CompileBindingArguments(markup, DrawingCssValueKind.Object, sources, converters,
                    variable, resources, targetNullable: true);
            arguments.Add($"new global::MicroSugar.Mxui.DrawControls.DrawingMultiBindingChild(global::MicroSugar.Mxui.DrawControls.DrawingStyleBinding.{method}({args}))");
        }

        string Literal(string? value) => value is null ? "null" : DrawingCssCompiler.Quote(value.StartsWith("{}", StringComparison.Ordinal) ? value[2..] : value);
        var converter = "null";
        if (multi.Attribute("Converter")?.Value is { } reference)
        {
            if (reference is "{x:Static BoolConverters.And}" or "{x:Static BoolConverters.Or}")
                converter = "global::MicroSugar.Mxui.Data." + reference[10..^1];
            else if (reference.StartsWith("{x:Static ", StringComparison.Ordinal) &&
                DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(reference, DrawingCssValueKind.Object, out var literal, true))
                converter = literal;
            else if (!reference.StartsWith("{StaticResource ", StringComparison.Ordinal) || !reference.EndsWith('}'))
                throw new FormatException("MultiBinding Converter requires StaticResource or x:Static.");
            else
            {
                var key = DrawingXamlResourceKeys.Reference(reference).Expression;
                converter = $"(global::MicroSugar.Mxui.Data.IMultiValueConverter?)global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ResolveStatic({variable}, {key}, typeof(global::MicroSugar.Mxui.Data.IMultiValueConverter))";
            }
        }
        var stringFormat = multi.Attribute("StringFormat")?.Value;
        if (converter == "null" && stringFormat is null && children.Count > 1)
            throw new FormatException("A MultiBinding with several children needs a Converter or a StringFormat.");
        string Option(string? token) => token is null ? "null" : DrawingXamlObjectCompiler.CompileBindingOptionValue(
            token, property.ValueKind, variable, new Dictionary<string, DrawingCssValueKind?>(), null, property.IsNullable);
        var fallback = multi.Attribute("FallbackValue")?.Value; var targetNull = multi.Attribute("TargetNullValue")?.Value;
        if (stringFormat is not null && DrawingMarkupCompiler.TryFactory(stringFormat, out var formatFactory))
        {
            var recipe = $"new global::MicroSugar.Mxui.DrawControls.DrawingMultiBinding({(fallback is null ? "false" : "true")}, " +
                $"{Option(fallback)}, {formatFactory}, {converter}, {Literal(multi.Attribute("ConverterParameter")?.Value)}, " +
                $"{(targetNull is null ? "false" : "true")}, {Option(targetNull)}, {string.Join(", ", arguments)})";
            return factory ? $"new global::MicroSugar.Mxui.DrawControls.DrawingStyleValueFactory((_, _) => {recipe})" : recipe;
        }
        var create = factory ? "global::MicroSugar.Mxui.DrawControls.DrawingStyleBinding.Multi" :
            "new global::MicroSugar.Mxui.DrawControls.DrawingMultiBinding";
        return $"{create}({converter}, " +
            $"{Literal(multi.Attribute("ConverterParameter")?.Value)}, {Literal(stringFormat)}, {(fallback is null ? "false" : "true")}, {Option(fallback)}, " +
            $"{(targetNull is null ? "false" : "true")}, {Option(targetNull)}, {string.Join(", ", arguments)})";
    }
}
