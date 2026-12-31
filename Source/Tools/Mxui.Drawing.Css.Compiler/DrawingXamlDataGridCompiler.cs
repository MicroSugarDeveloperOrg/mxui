using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Explicit nonvisual columns and compiled row accessors, not general CLR object construction.</summary>
internal static class DrawingXamlDataGridCompiler
{
    internal static bool TrySection(XElement section, XElement owner, DrawingXamlObjectSymbol symbol, string variable,
        HashSet<string> seen, List<string> lines, IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol>? sources,
        Action<string, DrawingCssPropertySymbol, string, string> compileMarkup)
    {
        if (section.Name != owner.Name.Namespace + (owner.Name.LocalName + ".Columns") || !symbol.Properties.Contains("RowHeight")) return false;
        try
        {
            if (!seen.Add("Columns") || section.Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new FormatException("Invalid or duplicate DataGrid.Columns.");
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
            if (section.Elements().Take(4097).Count() > 4096) throw new FormatException("A XAML DataGrid supports at most 4096 column declarations.");
            var index = 0;
            foreach (var entry in section.Elements())
            {
                if (entry.Name.LocalName is not ("DrawingDataGridTextColumn" or "DrawingDataGridTemplateColumn" or "DrawingDataGridCheckBoxColumn") ||
                    entry.Name.NamespaceName is not ("using:MicroSugar.Mxui.DrawControls" or "http://www.microsugar.com/mxui" or DrawingXamlObjectCompiler.XmlNamespace))
                    throw new FormatException("Columns accepts DrawingDataGridTextColumn, DrawingDataGridTemplateColumn or DrawingDataGridCheckBoxColumn declarations.");
                var column = variable + "_column" + index++; var properties = new HashSet<string>();
                lines.Add($"var {column} = new global::MicroSugar.Mxui.DrawControls.{entry.Name.LocalName}();");
                var expressions = new List<(XObject Location, string Name, string Value, DrawingCssPropertySymbol Property)>();
                foreach (var attribute in entry.Attributes().Where(a => !a.IsNamespaceDeclaration))
                    DrawingXamlObjectCompiler.CompileXamlProperty(attribute, entry.Name.LocalName,
                        attribute.Name.LocalName, attribute.Value, () =>
                        {
                            if (attribute.Name.LocalName.Contains('.')) throw ColumnAttachedProperty();
                            if (attribute.Name.Namespace != XNamespace.None) throw new FormatException("Unsupported column attribute: " + attribute.Name);
                            CompileColumnValue(attribute, attribute.Name.LocalName, attribute.Value, column, properties, expressions, lines, sources);
                        });
                DrawingXamlStyleCompiler.RequireWhitespaceOnly(entry);
                foreach (var child in entry.Elements())
                {
                    if (child.Annotation<DrawingXamlDataTemplateCompiler.CompiledProperty>() is { } template)
                    {
                        if (template.Name is not ("HeaderTemplate" or "CellTemplate" or "CellEditingTemplate") || !properties.Add(template.Name))
                            throw new FormatException("A column supports one inline DataTemplate per header, cell or editing template property.");
                        lines.Add($"{column}.{template.Name} = {template.Factory}({variable});");
                        continue;
                    }

                    var prefix = entry.Name.LocalName + ".";
                    var ownProperty = child.Name.Namespace == entry.Name.Namespace &&
                        child.Name.LocalName.StartsWith(prefix, StringComparison.Ordinal);
                    var name = ownProperty ? child.Name.LocalName[prefix.Length..] : child.Name.LocalName;
                    var value = child.Value.Trim();
                    DrawingXamlObjectCompiler.CompileXamlProperty(child, entry.Name.LocalName, name, value, () =>
                    {
                        if (!ownProperty && name.Contains('.')) throw ColumnAttachedProperty();
                        if (!ownProperty || child.HasElements || child.Attributes().Any(a => !a.IsNamespaceDeclaration))
                            throw new FormatException("Use a column property element with a literal, a markup extension, or an inline cell template.");
                        CompileColumnValue(child, name, value, column, properties, expressions, lines, sources);
                    });
                }
                lines.Add($"{variable}.Columns.Add({column});");
                foreach (var (location, name, value, property) in expressions)
                    DrawingXamlObjectCompiler.CompileXamlProperty(location, entry.Name.LocalName, name, value,
                        () => compileMarkup(column, property, value.TrimStart(), variable));
            }
            return true;
        }
        catch (FormatException error) { throw DrawingXamlObjectCompiler.WithLocation(section, error, "XAML", "Columns"); }
    }
    private static FormatException ColumnAttachedProperty() => new(
        "DataGrid columns do not support attached properties. Set the attached property on the grid or on a visual in a cell template.");

    private static void CompileColumnValue(XObject location, string name, string value, string column,
        HashSet<string> properties, List<(XObject Location, string Name, string Value, DrawingCssPropertySymbol Property)> expressions,
        List<string> lines, IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol>? sources)
    {
        if (!properties.Add(name)) throw new FormatException("Duplicate column property: " + name);
        if (name == "Binding")
        {
            var format = CompileBinding(value, column, lines, sources);
            if (format is not null && DrawingMarkupCompiler.TryFactory(format, out _))
                CompileColumnValue(location, "StringFormat", format, column, properties, expressions, lines, sources);
            return;
        }

        var kind = name switch
        {
            "Header" or "StringFormat" => DrawingCssValueKind.String,
            "Tag" => DrawingCssValueKind.Object,
            "Width" => DrawingCssValueKind.GridLength,
            "HorizontalContentAlignment" => DrawingCssValueKind.HorizontalAlignment,
            "VerticalContentAlignment" => DrawingCssValueKind.VerticalAlignment,
            "MinWidth" or "MaxWidth" => DrawingCssValueKind.Double,
            "IsVisible" or "IsReadOnly" or "CanUserSort" or "CanUserFilter" or "CanUserResize" or "CanUserReorder" or "IsThreeState" => DrawingCssValueKind.Boolean,
            "HeaderTemplate" or "CellTemplate" or "CellEditingTemplate" => DrawingCssValueKind.DataTemplate,
            _ => throw new FormatException("Unsupported column property: " + name)
        };
        var literalText = kind is DrawingCssValueKind.String or DrawingCssValueKind.Object;
        if (literalText && value.StartsWith("{}", StringComparison.Ordinal))
            value = value[2..];
        else if (value.TrimStart().StartsWith("{", StringComparison.Ordinal))
        {
            var field = "global::MicroSugar.Mxui.DrawControls." +
                (name == "IsThreeState" ? "DrawingDataGridCheckBoxColumn." : "DrawingDataGridColumn.") + name + "Property";
            expressions.Add((location, name, value, new(field, kind, IsNullable: literalText ||
                kind is DrawingCssValueKind.HorizontalAlignment or DrawingCssValueKind.VerticalAlignment or DrawingCssValueKind.DataTemplate)));
            return;
        }
        if (kind == DrawingCssValueKind.DataTemplate)
            throw new FormatException("Specify an inline DataTemplate or a markup expression for a cell template.");
        var literal = literalText ? DrawingCssCompiler.Quote(value) : kind == DrawingCssValueKind.GridLength
            ? DrawingXamlGridCompiler.CompileLength(value) : DrawingXamlValueCompiler.CompileLiteral(value, kind, true);
        lines.Add($"{column}.{name} = {literal};");
    }

    private static string? CompileBinding(string raw, string column, List<string> lines, IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol>? sources)
    {
        var binding = DrawingXamlObjectCompiler.ParseBindingExpression(raw);
        if (binding.ElementName is not null || binding.RelativeSource is not null || binding.HasExternalSource || binding.Converter is not null ||
            binding.FallbackValue is not null || binding.TargetNullValue is not null || binding.HasConverterParameter || binding.Mode is "OneWayToSource" or "OneTime")
            throw new FormatException("Column Binding supports a typed row path, OneWay/TwoWay and StringFormat. Use an explicit accessor for custom conversion.");
        if (sources is null || !sources.TryGetValue(binding.Path, out var source)) throw new FormatException("Column Binding needs a discoverable x:DataType on the column or its scope.");
        var segments = source.Segments ?? new[] { new DrawingXamlBindingPathSegmentSymbol(source.TypeName, source.PropertyName) };
        if (binding.Path == "." || binding.Path.StartsWith("__mxuiIdentity", StringComparison.Ordinal)) throw new FormatException("Column Binding requires a row-value path; use a cell template for row identity.");
        if (binding.Negate && source.ValueKind != DrawingCssValueKind.Boolean) throw new FormatException("Boolean negation requires a Boolean column path.");
        if (!DrawingBindingPathSyntax.ValidType(source.TypeName) || segments.Any(s => !DrawingBindingPathSyntax.Valid(s))) throw new FormatException("Invalid static column accessor.");
        var parser = source.ValueKind switch
        {
            DrawingCssValueKind.String => "String", DrawingCssValueKind.Integer => "Int32", DrawingCssValueKind.Decimal => "Decimal",
            DrawingCssValueKind.Double => "Double", DrawingCssValueKind.Boolean => "Boolean", DrawingCssValueKind.DateTime => "DateTime",
            DrawingCssValueKind.TimeSpan => "TimeSpan", _ => null
        };
        if (source.IsNullable && source.ValueKind != DrawingCssValueKind.String && parser is not null) parser = "Nullable" + parser;
        var read = new List<string>(); var write = new List<string>();
        var current = "item";
        for (var i = 0; i < segments.Count - 1; i++)
        {
            var next = "value" + i;
            read.Add($"if ({DrawingBindingPathSyntax.Access(segments[i], current)} is not {{ }} {next}) return null;");
            write.Add($"if ({DrawingBindingPathSyntax.Access(segments[i], current)} is not {{ }} {next}) throw new global::System.InvalidOperationException(\"The binding path is null.\");");
            current = next;
        }
        var leaf = DrawingBindingPathSyntax.Access(segments[^1], current);
        read.Add($"return (object?)({(binding.Negate ? "!" : "")}{leaf});");
        write.Add($"{leaf} = {(binding.Negate ? "!" : "")}({DrawingCssCompiler.ScalarType(source.ValueKind, source.IsNullable)})value!;");
        var writable = source.IsWritable && parser is not null && (!binding.HasExplicitMode || binding.Mode == "TwoWay");
        if (binding.Mode == "TwoWay" && (!source.IsWritable || parser is null)) throw new FormatException("TwoWay column Binding requires a public row-property setter and a supported text parser on a reference-type path.");
        var setter = writable ? $"static (item, value) => {{ {string.Join(" ", write)} }}" : "null";
        var parse = writable ? $"static (string text, global::System.Globalization.CultureInfo culture, out object? value) => {{ var ok = global::MicroSugar.Mxui.DrawControls.DrawingDataGridValueParsers.{parser}(text, culture, out var parsed); value = parsed; return ok; }}" : "null";
        var path = segments.Count <= 1 ? "null" : "new global::MicroSugar.Mxui.DrawControls.DrawingDataGridBindingPathSegment[] { " + string.Join(", ", segments.Select(s => $"new({DrawingCssCompiler.Quote(DrawingBindingPathSyntax.Notification(s))}, static item => {DrawingBindingPathSyntax.Access(s, $"(({s.TypeName})item)")})")) + " }";
        var getter = string.Join(" ", read);
        if (segments.Any(segment => segment.IndexerArgument is not null))
            getter = "try { " + getter + " } catch (global::System.Exception error) when (error is global::System.IndexOutOfRangeException or global::System.ArgumentOutOfRangeException or global::System.Collections.Generic.KeyNotFoundException) { return null; }";
        lines.Add($"{column}.Binding = new global::MicroSugar.Mxui.DrawControls.DrawingDataGridValueAccessor<{source.TypeName}, object?>(static item => {{ {getter} }}, {setter}, {parse}, {DrawingCssCompiler.Quote(DrawingBindingPathSyntax.Notification(segments[0]))}, path: {path});");
        if (binding.StringFormat is not null && !binding.StringFormat.StartsWith("{global::", StringComparison.Ordinal))
            lines.Add($"{column}.StringFormat = {DrawingCssCompiler.Quote(binding.StringFormat)};");
        return binding.StringFormat;
    }
}
