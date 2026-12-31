using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Optional static layout description. The normal factory remains the
/// authority for literals, resources and styles; a renderer must validate the
/// realized prototype before accepting this description.</summary>
internal static class DrawingXamlDataTemplateLayoutCompiler
{
    private const string Drawing = "MicroSugar.Mxui.DrawControls.";
    private const string Plan = "global::MicroSugar.Mxui.DrawControls.DrawingDataTemplateLayout";
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "Classes", "Padding", "Width", "Height", "HorizontalAlignment", "VerticalAlignment",
        "IsVisible", "Opacity", "Margin", "MinWidth", "MinHeight", "MaxWidth", "MaxHeight",
        "Background", "BorderBrush", "BorderThickness", "CornerRadius", "ClipToBounds",
        "DrawingGrid.Row", "DrawingGrid.Column", "DrawingGrid.RowSpan", "DrawingGrid.ColumnSpan"
    };

    internal static string? Compile(XElement root, string dataTypeExpression,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol>? sources)
    {
        if (!dataTypeExpression.StartsWith("typeof(", StringComparison.Ordinal) || !dataTypeExpression.EndsWith(')'))
            return null;
        var dataType = dataTypeExpression[7..^1];
        return CompileCore(root, objects, properties, (value, property) =>
        {
            if (!value.StartsWith("{Binding ", StringComparison.Ordinal)) return null;
            var binding = DrawingXamlObjectCompiler.ParseBindingExpression(value);
            if (binding.Mode != "OneWay" || binding.ElementName is not null || binding.RelativeSource is not null ||
                binding.Converter is not null || binding.HasConverterParameter || binding.HasExternalSource ||
                binding.FallbackValue is not null || binding.TargetNullValue is not null || binding.StringFormat is not null ||
                binding.Negate || binding.Path == "." || binding.Path.StartsWith("__mxuiIdentity", StringComparison.Ordinal) ||
                sources is null || !sources.TryGetValue(binding.Path, out var source) ||
                !DrawingCssCompiler.EquivalentKind(property.ValueKind, source.ValueKind)) return null;
            var segments = source.Segments ?? new[] { new DrawingXamlBindingPathSegmentSymbol(source.TypeName, source.PropertyName) };
            if (segments.Count != 1 || segments[0].IndexerArgument is not null ||
                Unqualified(segments[0].TypeName) != Unqualified(dataType) || !DrawingBindingPathSyntax.Valid(segments[0])) return null;
            return "static item => { if (item is not " + segments[0].TypeName +
                " value) return null; return " + DrawingBindingPathSyntax.Access(segments[0], "value") + "; }";
        });
    }

    internal static string? CompileControl(XElement root, DrawingXamlObjectSymbol target,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties)
        => CompileCore(root, objects, properties, (value, property) =>
        {
            if (!value.StartsWith("{TemplateBinding ", StringComparison.Ordinal)) return null;
            var binding = DrawingXamlTemplateCompiler.ParseTemplateBindingExpression(value);
            if (binding.Mode != "OneWay" || binding.Converter is not null || binding.HasConverterParameter ||
                binding.FallbackValue is not null || binding.TargetNullValue is not null || binding.Negate ||
                !target.Properties.Contains(binding.Path) || !properties.TryGetValue(binding.Path, out var declared)) return null;
            var source = declared.ForOwner(target.TypeName);
            if (binding.StringFormat?.StartsWith("{global::", StringComparison.Ordinal) == true) return null;
            if (binding.StringFormat is null && !DrawingCssCompiler.EquivalentKind(property.ValueKind, source.ValueKind) ||
                binding.StringFormat is not null && property.ValueKind != DrawingCssValueKind.String) return null;
            var read = "value.GetValue(" + source.FieldName + ")";
            if (binding.StringFormat is not null)
                read = "global::System.String.Format(global::System.Globalization.CultureInfo.InvariantCulture, " +
                    DrawingCssCompiler.Quote(binding.StringFormat) + ", (object?)" + read + ")";
            return "static item => { if (item is not " + target.TypeName + " value) return null; return " + read +
                "; }, " + source.FieldName;
        });

    private static string? CompileCore(XElement root,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        Func<string, DrawingCssPropertySymbol, string?> readBinding)
    {
        var nodes = new List<string>();
        var bindings = new List<string>();
        if (!Visit(root, -1)) return null;
        return "new " + Plan + "Plan(new " + Plan + "Node[] { " + string.Join(", ", nodes) +
            " }, new " + Plan + "Binding[] { " + string.Join(", ", bindings) + " })";

        bool Visit(XElement element, int parent)
        {
            if (!DrawingXamlObjectCompiler.TryResolveObject(element.Name, objects, out var symbol)) return false;
            var type = Unqualified(symbol.TypeName);
            if (type is not (Drawing + "DrawingBorder" or Drawing + "DrawingGrid" or Drawing + "DrawingStack" or Drawing + "DrawingTextBlock"))
                return false;
            if (element.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value))) return false;
            var node = nodes.Count;
            nodes.Add("new " + Plan + "Node(" + parent + ", typeof(" + symbol.TypeName + "))");
            foreach (var attribute in element.Attributes())
            {
                if (attribute.IsNamespaceDeclaration) continue;
                // Names, events, resources, local styles and arbitrary CLR
                // properties do not acquire native semantics by accident.
                if (attribute.Name.NamespaceName.Length != 0 || !Supported(type, attribute.Name.LocalName)) return false;
                var value = attribute.Value.TrimStart();
                if (!value.StartsWith('{')) continue;
                if (!SupportedBinding(attribute.Name.LocalName) ||
                    !properties.TryGetValue(attribute.Name.LocalName, out var declared)) return false;
                var property = declared.ForOwner(symbol.TypeName);
                var read = readBinding(value, property);
                if (read is null) return false;
                bindings.Add("new " + Plan + "Binding(" + node + ", " + property.FieldName + ", " + read + ")");
            }
            foreach (var child in element.Elements())
            {
                // Type discovery normalizes Classes="card" to its static
                // collection property. It contributes no visual child index.
                if (child.Name == element.Name.Namespace + (element.Name.LocalName + ".Classes"))
                {
                    if (child.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration) ||
                        child.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)) ||
                        child.Elements().Any(entry => entry.Name != XName.Get("String", "http://schemas.microsoft.com/winfx/2006/xaml") ||
                            entry.HasElements || entry.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration) ||
                            !Regex.IsMatch(entry.Value, "^[A-Za-z_][A-Za-z0-9_-]*$"))) return false;
                    continue;
                }
                if (!Visit(child, node)) return false;
            }
            return true;
        }
    }

    private static bool SupportedBinding(string property) => property is "Text" or "IsVisible" or "Width" or "Height" or
        "MinWidth" or "MinHeight" or "MaxWidth" or "MaxHeight" or "Margin" or "Padding" or "Opacity" or
        "Background" or "BorderBrush" or "Foreground" or "BorderThickness" or "CornerRadius" or "FontSize" or "Spacing" or "RowSpacing" or "ColumnSpacing" or
        "DrawingGrid.Row" or "DrawingGrid.Column" or "DrawingGrid.RowSpan" or "DrawingGrid.ColumnSpan";

    private static string Unqualified(string type) => type.StartsWith("global::", StringComparison.Ordinal) ? type[8..] : type;
    private static bool Supported(string type, string property) => Common.Contains(property) || type switch
    {
        Drawing + "DrawingGrid" => property is "RowDefinitions" or "ColumnDefinitions" or "RowSpacing" or "ColumnSpacing",
        Drawing + "DrawingStack" => property is "Spacing" or "Orientation",
        Drawing + "DrawingTextBlock" => property is "Text" or "Foreground" or "FontSize" or "FontWeight" or "MaxLines" or "Trimming" or "Wrapping" or "TextAlignment",
        _ => false
    };
}
