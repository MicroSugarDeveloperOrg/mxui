using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;
/// <summary>Independent declarative nonvisual columns and static typed row bindings.</summary>
internal static class DrawingXamlTreeDataGridCompiler
{
    private const string Prefix = "global::MicroSugar.Mxui.DrawControls.";
    private static bool IsColumn(XElement value) => value.Name.LocalName is "DrawingTreeDataGridTextColumn" or "DrawingTreeDataGridCheckBoxColumn" or "DrawingTreeDataGridTemplateColumn" or "DrawingTreeDataGridHierarchicalExpanderColumn" or "DrawingTreeDataGridRowHeaderColumn";
    internal static bool TrySection(XElement section, XElement owner, DrawingXamlObjectSymbol symbol, string variable, HashSet<string> seen, List<string> lines, IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol>? sources, List<string>? deferred = null, string? fallbackHost = null, IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol>? bindingConverters = null, Action<string, string>? registerName = null, Func<XElement, string>? compileVisual = null)
    {
        if (symbol.TypeName != Prefix + "DrawingTreeDataGrid" && symbol.AssignableTypes?.Contains(Prefix + "DrawingTreeDataGrid") != true)
            return false;
        var explicitSection = section.Name == owner.Name.Namespace + (owner.Name.LocalName + ".Columns");
        if (!explicitSection && !IsColumn(section))
            return false;
        try
        {
            if (explicitSection)
            {
                if (!seen.Add("Columns") || seen.Contains("__treeImplicitColumns") || section.Attributes().Any(a => !a.IsNamespaceDeclaration))
                    throw new FormatException("Invalid, mixed or duplicate TreeDataGrid.Columns.");
                DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
            }
            else
            {
                if (seen.Contains("Columns"))
                    throw new FormatException("Implicit columns cannot be combined with TreeDataGrid.Columns.");
                seen.Add("__treeImplicitColumns");
            }

            var entries = explicitSection ? section.Elements().ToArray() : new[]
            {
                section
            };
            if (entries.Length > 4096)
                throw new FormatException("At most 4096 declarative columns are supported.");
            foreach (var entry in entries)
            {
                var column = CompileColumn(entry, variable, lines, sources, deferred, fallbackHost, variable + "_treeColumn" + lines.Count, 0, bindingConverters, registerName, compileVisual);
                lines.Add($"{variable}.Columns.Add({column});");
            }

            return true;
        }
        catch (FormatException error)
        {
            throw DrawingXamlObjectCompiler.WithLocation(section, error, "XAML", "Columns");
        }
    }

    private static string CompileColumn(XElement entry, string owner, List<string> lines, IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol>? sources, List<string>? deferred, string? fallback, string column, int depth, IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol>? converters, Action<string, string>? registerName, Func<XElement, string>? compileVisual)
    {
        if (!IsColumn(entry) || depth > 1 || entry.Name.NamespaceName is not ("using:MicroSugar.Mxui.DrawControls" or "http://www.microsugar.com/mxui" or DrawingXamlObjectCompiler.XmlNamespace))
            throw new FormatException("Expected a TreeDataGrid column declaration.");
        if (depth == 1 && entry.Name.LocalName == "DrawingTreeDataGridHierarchicalExpanderColumn")
            throw new FormatException("An expander's inner column cannot be another expander.");
        lines.Add($"var {column}=new {Prefix}{entry.Name.LocalName}();");
        var seen = new HashSet<string>();
        foreach (var attribute in entry.Attributes().Where(a => !a.IsNamespaceDeclaration))
        {
            if (attribute.Name == XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))
            {
                if (!DrawingCssCompiler.IsValidIdentifier(attribute.Value) || registerName is null)
                    throw new FormatException("Invalid column name.");
                registerName(attribute.Value, column);
                continue;
            }

            if (attribute.Name.Namespace != XNamespace.None)
                throw new FormatException("Unsupported column attribute: " + attribute.Name);
            var name = attribute.Name.LocalName;
            if (!seen.Add(name))
                throw new FormatException("Duplicate column property: " + name);
            if (name is "Binding" or "ChildrenBinding" or "HasChildrenBinding" or "IsExpandedBinding" or "TextSearchBinding")
            {
                CompileBinding(attribute.Value, column, name, owner, lines, deferred ?? lines, sources, converters);
                continue;
            }

            if (name is "CellTemplate" or "CellEditingTemplate")
            {
                var key = DrawingXamlResourceKeys.Reference(attribute.Value);
                var result = column + "_" + name;
                var lookup = $"{owner}.TryFindResource({key.Expression},out var {result})";
                if (fallback is not null)
                    lookup += $"||{fallback}.TryFindResource({key.Expression},out {result})";
                (deferred ?? lines).Add($"{column}.{name}=({lookup})?{result} as {Prefix}IDrawingDataTemplate??throw new global::System.InvalidOperationException(\"Invalid column template resource.\"):throw new global::System.Collections.Generic.KeyNotFoundException(\"Missing column template resource.\");");
                continue;
            }

            var raw = attribute.Value;
            string literal;
            if (raw.StartsWith("{Binding", StringComparison.Ordinal))
            {
                var expression = CompileBindingExpression(raw, column, name, owner, lines, sources, converters, rowBinding: false);
                (deferred ?? lines).Add($"{column}.SetBinding({Prefix}{entry.Name.LocalName}.{name}Property,{expression}.ToPropertyBinding());");
                continue;
            }

            if (name == "Culture")
                literal = "global::System.Globalization.CultureInfo.GetCultureInfo(" + DrawingCssCompiler.Quote(raw) + ")";
            else if (name == "SortDirection")
                literal = raw == "{x:Null}" ? "null" : raw is "Ascending" or "Descending" ? "global::System.ComponentModel.ListSortDirection." + raw : throw new FormatException("Invalid sort direction.");
            else if (raw == "{x:Null}" && name is "CanUserReorder" or "CanUserResize" or "CanUserSort" or "AllowTriStateSorting")
                literal = "null";
            else if (name is "Width" or "MinWidth" or "MaxWidth")
                literal = raw == "{x:Null}" && name == "MaxWidth" ? "null" : DrawingXamlGridCompiler.CompileLength(raw);
            else if (name == "BeginEditGestures")
                literal = Flags("DrawingTreeDataGridBeginEditGestures", raw, new[] { "None", "F2", "Tap", "DoubleTap", "TextInput", "WhenSelected", "Default" });
            else if (name is "TextAlignment" or "TextTrimming" or "TextWrapping")
                literal = DrawingXamlValueCompiler.CompileLiteral(raw, name == "TextAlignment" ? DrawingCssValueKind.TextLayoutAlignment : name == "TextTrimming" ? DrawingCssValueKind.TextLayoutTrimming : DrawingCssValueKind.TextLayoutWrapping, true);
            else
            {
                var kind = name switch
                {
                    "Header" or "Tag" or "StringFormat" => DrawingCssValueKind.String,
                    "HorizontalContentAlignment" => DrawingCssValueKind.HorizontalAlignment,
                    "VerticalContentAlignment" => DrawingCssValueKind.VerticalAlignment,
                    "AllowTriStateSorting" or "CanUserReorder" or "CanUserResize" or "CanUserSort" or "IsVisible" or "IsReadOnly" or "IsTextSearchEnabled" or "IsThreeState" or "UseDrawnCells" => DrawingCssValueKind.Boolean,
                    _ => throw new FormatException("Unsupported column property: " + name)};
                literal = DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(raw, kind, out var extension) ? extension : DrawingXamlValueCompiler.CompileLiteral(raw.StartsWith("{}", StringComparison.Ordinal) ? raw[2..] : raw, kind, true);
            }

            lines.Add($"{column}.{name}={literal};");
        }

        DrawingXamlStyleCompiler.RequireWhitespaceOnly(entry);
        foreach (var child in entry.Elements())
        {
            if (child.Name.LocalName == entry.Name.LocalName + ".Header")
            {
                if (!seen.Add("Header"))
                    throw new FormatException("Duplicate column header.");
                if (child.Elements().Count() == 1 && compileVisual is not null)
                {
                    var visual = child.Elements().Single();
                    var headerVisual = compileVisual(visual);
                    if (visual.Attribute("DataContext")is null && !visual.Elements().Any(element => element.Name.LocalName.EndsWith(".DataContext", StringComparison.Ordinal)))
                        (deferred ?? lines).Add($"{headerVisual}.SetSourceBinding({Prefix}DrawingElement.DataContextProperty,{Prefix}DrawingSourceReference.Ancestor<{Prefix}DrawingTreeDataGrid>(),static element=>(({Prefix}DrawingTreeDataGrid)element).DataContext,\"DataContext\");");
                    lines.Add($"{column}.Header={headerVisual};");
                }
                else if (!child.HasElements)
                    lines.Add($"{column}.Header={DrawingCssCompiler.Quote(child.Value.Trim())};");
                else
                    throw new FormatException("A column header requires one visual value.");
                continue;
            }

            if (child.Annotation<DrawingXamlDataTemplateCompiler.CompiledProperty>()is { } template && template.Name is "CellTemplate" or "CellEditingTemplate")
            {
                if (!seen.Add(template.Name))
                    throw new FormatException("Duplicate column template.");
                lines.Add($"{column}.{template.Name}={template.Factory}({owner});");
                continue;
            }

            if (entry.Name.LocalName != "DrawingTreeDataGridHierarchicalExpanderColumn" || !seen.Add("Inner"))
                throw new FormatException("Only an expander accepts one inner column.");
            var inner = child.Name.LocalName == entry.Name.LocalName + ".Inner" ? child.Elements().Single() : child;
            var value = CompileColumn(inner, owner, lines, sources, deferred, fallback, column + "_inner", depth + 1, converters, registerName, compileVisual);
            lines.Add($"{column}.Inner={value};");
        }

        if (entry.Name.LocalName == "DrawingTreeDataGridHierarchicalExpanderColumn" && !seen.Contains("Inner"))
            throw new FormatException("An expander requires an inner column.");
        return column;
    }

    private static string Flags(string type, string raw, IReadOnlyCollection<string> allowed)
    {
        var values = raw.Split(new[] { ',', '|', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (values.Length == 0 || values.Any(v => !allowed.Contains(v)))
            throw new FormatException("Invalid " + type + " value.");
        return string.Join(" | ", values.Select(v => Prefix + type + "." + v));
    }

    private static void CompileBinding(string raw, string column, string property, string owner, List<string> lines, List<string> deferred, IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol>? sources, IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol>? converters)
    {
        var expression = CompileBindingExpression(raw, column, property, owner, lines, sources, converters);
        lines.Add($"{column}.{property}={expression};");
        var binding = DrawingXamlObjectCompiler.ParseBindingExpression(raw);
        if (binding.StringFormat is not null && DrawingMarkupCompiler.TryFactory(binding.StringFormat, out var factory))
            deferred.Add($"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({column}, {Prefix}DrawingTreeDataGridTextColumn.StringFormatProperty, ({factory}).WithRoot({owner}));");
        else if (binding.StringFormat is not null)
            lines.Add($"{column}.StringFormat={DrawingCssCompiler.Quote(binding.StringFormat)};");
    }

    private static string CompileBindingExpression(string raw, string column, string property, string owner, List<string> lines, IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol>? sources, IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol>? converters, bool rowBinding = true)
    {
        var binding = DrawingXamlObjectCompiler.ParseBindingExpression(raw);
        if (sources is null || !sources.TryGetValue(binding.Path, out var source))
            throw new FormatException("A declarative column binding requires x:DataType for the row model.");
        var segments = source.Segments ?? new[]
        {
            new DrawingXamlBindingPathSegmentSymbol(source.TypeName, source.PropertyName)
        };
        if (!DrawingBindingPathSyntax.ValidType(source.TypeName) || segments.Any(s => !DrawingBindingPathSyntax.Valid(s)))
            throw new FormatException("Invalid static row binding path.");
        var valueType = source.ValueTypeName ?? DrawingCssCompiler.ScalarType(source.ValueKind, source.IsNullable);
        var read = new List<string>();
        var write = new List<string>();
        var current = "item";
        for (var i = 0; i < segments.Count - 1; i++)
        {
            var next = "value" + i;
            var access = DrawingBindingPathSyntax.Access(segments[i], current);
            read.Add($"if({access} is not {{ }} {next})return {Prefix}DrawingTreeDataGridBinding.UnsetValue;");
            write.Add($"if({access} is not {{ }} {next})throw new global::System.InvalidOperationException(\"The binding path is null.\");");
            current = next;
        }

        var identity = binding.Path == "." || binding.Path.StartsWith("__mxuiIdentity", StringComparison.Ordinal);
        var leaf = identity ? "item" : DrawingBindingPathSyntax.Access(segments[^1], current);
        read.Add($"return (object?)({""}{leaf});");
        write.Add($"{leaf}={""}({valueType})value!;");
        var writable = !identity && source.IsWritable && binding.Mode != "OneTime" && ((rowBinding && !binding.HasExplicitMode) || binding.Mode is "TwoWay" or "OneWayToSource");
        if (binding.Mode is "TwoWay" or "OneWayToSource" && !source.IsWritable)
            throw new FormatException("Source-writing column binding requires a writable reference-type path.");
        var setter = writable ? $"static(item,value)=>{{{string.Join(" ", write)}}}" : "null";
        var parseType = binding.Converter is { } converter && converters?.TryGetValue(converter, out var converterSymbol) == true ? DrawingCssCompiler.ScalarType(converterSymbol.TargetKind, source.IsNullable) : binding.Converter is not null ? "string" : valueType;
        var parser = $"static(string text,global::System.Globalization.CultureInfo culture,out object? value)=>{Prefix}DrawingTreeDataGridParsers.TryParse<{parseType}>(text,culture,out value)";
        var path = "new " + Prefix + "DrawingTreeDataGridBindingSegment[]{" + string.Join(",", segments.Select(s => $"new({DrawingCssCompiler.Quote(DrawingBindingPathSyntax.Notification(s))},static item=>{DrawingBindingPathSyntax.Access(s, $"(({s.TypeName})item)")})")) + "}";
        var getter = string.Join(" ", read);
        if (segments.Any(segment => segment.IndexerArgument is not null))
            getter = "try{" + getter + "}catch(global::System.Exception error)when(error is global::System.IndexOutOfRangeException or global::System.ArgumentOutOfRangeException or global::System.Collections.Generic.KeyNotFoundException){return " + Prefix + "DrawingTreeDataGridBinding.UnsetValue;}";
        if (identity)
            path = "new " + Prefix + "DrawingTreeDataGridBindingSegment[]{new(string.Empty,static item=>item)}";
        var expression = $"new {Prefix}DrawingTreeDataGridBinding<{source.TypeName},object?>(static item=>{{{getter}}},{setter},{parser},path:{path})";
        var normalized = binding with
        {
            StringFormat = rowBinding ? null : binding.StringFormat,
            Mode = writable ? (binding.HasExplicitMode ? binding.Mode : "TwoWay") : binding.Mode
        };
        var options = DrawingXamlObjectCompiler.CompileBindingOptions(normalized, source.ValueKind, DrawingCssValueKind.Object, converters ?? new Dictionary<string, DrawingXamlBindingConverterSymbol>(), owner, new Dictionary<string, DrawingCssValueKind?>(), targetNullable: true, sourceNullable: source.IsNullable);
        expression += ".WithOptions(" + options + "," + owner + ")";
        string? resolver = null;
        if (binding.ElementName is { } elementName)
            resolver = $"{Prefix}DrawingTree.ResolveBindingSource(host,{Prefix}DrawingSourceReference.ElementName({DrawingCssCompiler.Quote(elementName)}))";
        else if (binding.RelativeSource is "Self" or "TemplatedParent")
            resolver = $"{Prefix}DrawingTree.ResolveBindingSource(host,{Prefix}DrawingSourceReference.{binding.RelativeSource})";
        else if (binding.RelativeSource == "Ancestor")
            resolver = $"{Prefix}DrawingTree.ResolveBindingSource(host,{Prefix}DrawingSourceReference.Ancestor(typeof({source.TypeName}),{binding.AncestorLevel ?? 1},{Prefix}DrawingAncestorTree.{binding.AncestorTree}))";
        else if (binding.ResourceSourceKey is { } resourceKey)
            resolver = $"host.TryFindResource({DrawingXamlResourceKeys.Compile(resourceKey).Expression},out var resource)?resource:null";
        else if (binding.StaticSourceMember is { } member)
        {
            if (!DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension("{x:Static " + member + "}", DrawingCssValueKind.Object, out var staticSource, true))
                throw new FormatException("Unknown static column binding source.");
            resolver = staticSource;
        }

        if (resolver is not null)
            expression += $".WithHost({owner},static host=>{resolver})";
        if (resolver is null && !rowBinding)
            expression += $".WithHost({owner},static host=>host.DataContext)";
        return expression;
    }
}
