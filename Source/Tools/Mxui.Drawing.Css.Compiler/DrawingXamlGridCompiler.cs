using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Static construction of shared Core track definitions, not visual children.</summary>
internal static class DrawingXamlGridCompiler
{
    private static readonly AsyncLocal<IReadOnlyDictionary<string, IReadOnlyList<string>>?> Namespaces = new();
    internal static IDisposable EnterNamespaces(IReadOnlyDictionary<string, IReadOnlyList<string>> definitions)
    {
        var restore = new Restore(Namespaces.Value);
        Namespaces.Value = definitions;
        return restore;
    }
    private sealed class Restore(IReadOnlyDictionary<string, IReadOnlyList<string>>? previous) : IDisposable
    {
        public void Dispose() => Namespaces.Value = previous;
    }
    internal static bool IsCoreNamespace(string ns) => ns is "using:MicroSugar.Mxui" or "urn:mxui:drawing" or "urn:mxui:native" ||
        Namespaces.Value is { } definitions && definitions.TryGetValue(ns, out var mappings) && mappings.Contains("MicroSugar.Mxui", StringComparer.Ordinal);

    internal static bool IsMappedNamespace(string ns, string clr) => ns == "using:" + clr ||
        Namespaces.Value is { } definitions && definitions.TryGetValue(ns, out var mappings) && mappings.Contains(clr, StringComparer.Ordinal);

    internal static bool IsGrid(string type) => type.Replace("global::", "", StringComparison.Ordinal) is
        "MicroSugar.Mxui.DrawControls.DrawingGrid" or "MicroSugar.Mxui.Grid";

    internal static string CompileLength(string raw)
    {
        var value = raw.Trim();
        if (value.Equals("Auto", StringComparison.OrdinalIgnoreCase)) return "global::MicroSugar.Mxui.GridLength.Auto";
        var star = value.EndsWith('*');
        var number = star ? value[..^1].Trim() : value;
        if (star && number.Length == 0) number = "1";
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var size) ||
            !double.IsFinite(size) || size < 0 || star && size <= 0)
            throw new FormatException($"Invalid GridLength '{raw}': expected Auto, non-negative pixels, or a positive Star weight.");
        return $"global::MicroSugar.Mxui.GridLength.{(star ? "Star" : "Pixels")}({size.ToString("R", CultureInfo.InvariantCulture)}d)";
    }

    private static bool IsAxis(string name) => name is "RowDefinitions" or "ColumnDefinitions";
    internal static bool TryCollectionResource(XElement entry, out DrawingCssValueKind kind, out string expression)
    {
        if (DrawingClrValueScope.TryCollectionResource(entry, out kind, out expression)) return true;
        kind = default; expression = "";
        if (!IsCoreNamespace(entry.Name.NamespaceName) || entry.Name.LocalName is not ("RowDefinitionCollection" or "ColumnDefinitionCollection")) return false;
        var row = entry.Name.LocalName == "RowDefinitionCollection";
        kind = row ? DrawingCssValueKind.RowDefinitions : DrawingCssValueKind.ColumnDefinitions;
        var definition = row ? "RowDefinition" : "ColumnDefinition";
        var size = row ? "Height" : "Width";
        if (entry.Attributes().Any(a => !a.IsNamespaceDeclaration && a.Name != XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Key"))
            throw new FormatException("A definition collection resource accepts only x:Key.");
        DrawingXamlStyleCompiler.RequireWhitespaceOnly(entry);
        if (entry.Elements().Take(4097).Count() > 4096) throw new FormatException("A grid supports at most 4096 tracks.");
        var values = new List<string>();
        foreach (var child in entry.Elements())
        {
            if (child.Name.LocalName != definition || !IsCoreNamespace(child.Name.NamespaceName) || child.HasElements)
                throw new FormatException($"A definition collection accepts only {definition} objects.");
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(child);
            var assignments = new List<string>();
            foreach (var attribute in child.Attributes().Where(a => !a.IsNamespaceDeclaration))
            {
                var name = attribute.Name.LocalName;
                if (attribute.Name.Namespace != XNamespace.None || name != size && name != "Min" + size && name != "Max" + size)
                    throw new FormatException("Unknown track definition property: " + attribute.Name);
                var valueKind = name == size ? DrawingCssValueKind.GridLength : DrawingCssValueKind.Double;
                var literal = DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(attribute.Value, valueKind, out var extension)
                    ? extension : name == size ? CompileLength(attribute.Value) : DrawingXamlValueCompiler.CompileLiteral(attribute.Value, valueKind, true);
                if (name != size && double.TryParse(attribute.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number < 0)
                    throw new FormatException("A track constraint must be non-negative.");
                assignments.Add(name + " = " + literal);
            }
            values.Add($"new global::MicroSugar.Mxui.{definition} {{ {string.Join(", ", assignments)} }}");
        }
        expression = $"new global::MicroSugar.Mxui.{entry.Name.LocalName} {{ {string.Join(", ", values)} }}";
        return true;
    }
    private static void Claim(string name, HashSet<string> seen)
    {
        if (!seen.Add(name)) throw new FormatException($"Duplicate Grid definitions: '{name}'.");
    }
    private static void Add(string variable, string axis, string expression, List<string> lines)
        => lines.Add($"{variable}.{axis}.Add({expression});");

    internal static bool TryAttribute(XAttribute attribute, string type, string variable, HashSet<string> seen, List<string> lines)
    {
        if (!IsGrid(type) || attribute.Name.Namespace != XNamespace.None || !IsAxis(attribute.Name.LocalName)) return false;
        if (attribute.Value.StartsWith('{'))
        {
            if (type.Contains("DrawControls.DrawingGrid", StringComparison.Ordinal)) return false;
            var kind = attribute.Name.LocalName == "RowDefinitions" ? DrawingCssValueKind.RowDefinitions : DrawingCssValueKind.ColumnDefinitions;
            if (!DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(attribute.Value, kind, out var value))
                throw new FormatException("Native Grid collection expressions currently require x:Static; use explicit C# binding for a source model.");
            Claim(attribute.Name.LocalName, seen);
            lines.Add($"{variable}.{attribute.Name.LocalName} = {value};"); return true;
        }
        var axis = attribute.Name.LocalName;
        try
        {
            Claim(axis, seen);
            var parts = attribute.Value.Split(',');
            if (parts.Length > 4096 || parts.Any(part => string.IsNullOrWhiteSpace(part)))
                throw new FormatException("Grid definition shorthand requires 1 to 4096 comma-separated non-empty lengths.");
            var definition = axis == "RowDefinitions" ? "RowDefinition" : "ColumnDefinition";
            foreach (var part in parts)
                Add(variable, axis, $"new global::MicroSugar.Mxui.{definition}({CompileLength(part)})", lines);
            return true;
        }
        catch (FormatException error)
        { throw DrawingXamlObjectCompiler.WithLocation(attribute, error, "XAML", axis, DrawingCompilerDiagnostics.Property); }
    }

    internal static bool TrySection(XElement section, XElement owner, string type, string variable, HashSet<string> seen, List<string> lines,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol>? bindingSources = null,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol>? bindingConverters = null, List<string>? deferred = null)
    {
        if (!IsGrid(type) || section.Name.Namespace != owner.Name.Namespace ||
            !section.Name.LocalName.StartsWith(owner.Name.LocalName + ".", StringComparison.Ordinal)) return false;
        var axis = section.Name.LocalName[(owner.Name.LocalName.Length + 1)..];
        if (!IsAxis(axis)) return false;
        if (!section.HasElements && section.Value.Trim().StartsWith('{') && type.Contains("DrawControls.DrawingGrid", StringComparison.Ordinal)) return false;
        try
        {
            Claim(axis, seen);
            if (section.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
                throw new FormatException("Grid definition collections do not accept attributes.");
            if (!section.HasElements && section.Value.Trim().StartsWith('{'))
            {
                var kind = axis == "RowDefinitions" ? DrawingCssValueKind.RowDefinitions : DrawingCssValueKind.ColumnDefinitions;
                if (!DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(section.Value.Trim(), kind, out var value))
                    throw new FormatException("Native Grid collection expressions currently require x:Static; use explicit C# binding for a source model.");
                lines.Add($"{variable}.{axis} = {value};"); return true;
            }
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
            var row = axis == "RowDefinitions";
            var definition = row ? "RowDefinition" : "ColumnDefinition";
            var size = row ? "Height" : "Width";
            if (section.Elements().Count() == 1 && TryCollectionResource(section.Elements().Single(), out var collectionKind, out var collection))
            {
                if (collectionKind != (row ? DrawingCssValueKind.RowDefinitions : DrawingCssValueKind.ColumnDefinitions))
                    throw new FormatException("Wrong definition collection axis.");
                lines.Add($"{variable}.{axis} = {collection};"); return true;
            }
            if (section.Elements().Take(4097).Count() > 4096)
                throw new FormatException("A Grid definition collection supports at most 4096 tracks.");
            foreach (var entry in section.Elements())
            {
                try
                {
                    if (entry.Name.LocalName != definition || !IsCoreNamespace(entry.Name.NamespaceName))
                        throw new FormatException($"'{axis}' accepts only shared Core {definition} elements.");
                    DrawingXamlStyleCompiler.RequireWhitespaceOnly(entry);
                    if (entry.HasElements) throw new FormatException("A track definition cannot contain child elements.");
                    var assignments = new List<string>();
                    var expressions = new List<(string Name, string Value)>();
                    foreach (var attribute in entry.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
                    {
                        var name = attribute.Name.LocalName;
                        // SharedSizeGroup: a literal group name (standard DefinitionBase naming rule: letters, digits, '_').
                        if (attribute.Name.Namespace == XNamespace.None && name == "SharedSizeGroup")
                        {
                            var group = attribute.Value.Trim();
                            if (group.Length == 0 || char.IsDigit(group[0]) || !group.All(c => char.IsLetterOrDigit(c) || c == '_'))
                                throw new FormatException("'SharedSizeGroup' requires a name of letters, digits and '_' that does not start with a digit.");
                            assignments.Add($"SharedSizeGroup = \"{group}\""); continue;
                        }
                        if (attribute.Name.Namespace != XNamespace.None || name != size && name != "Min" + size && name != "Max" + size)
                            throw new FormatException($"Unknown {definition} property '{attribute.Name}'.");
                        string literal;
                        if (attribute.Value.StartsWith('{'))
                        {
                            if (DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(attribute.Value,
                                name == size ? DrawingCssValueKind.GridLength : DrawingCssValueKind.Double, out literal))
                            { assignments.Add($"{name} = {literal}"); continue; }
                            if (!type.Contains("DrawControls.DrawingGrid", StringComparison.Ordinal))
                                throw new FormatException("Native definition expressions require explicit C# binding; a native DataContext is not yet defined.");
                            expressions.Add((name, attribute.Value)); continue;
                        }
                        if (name == size) literal = CompileLength(attribute.Value);
                        else
                        {
                            if (!double.TryParse(attribute.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var bound) ||
                                !double.IsFinite(bound) || bound < 0)
                                throw new FormatException($"'{name}' requires a finite non-negative number; zero keeps the existing unbounded/default semantics.");
                            literal = bound.ToString("R", CultureInfo.InvariantCulture) + "d";
                        }
                        assignments.Add($"{name} = {literal}");
                    }
                    var expression = $"new global::MicroSugar.Mxui.{definition} {{ {string.Join(", ", assignments)} }}";
                    if (expressions.Count == 0) Add(variable, axis, expression, lines);
                    else
                    {
                        var track = variable + "_track" + lines.Count;
                        lines.Add($"var {track} = {expression};"); Add(variable, axis, track, lines);
                        foreach (var option in expressions)
                        {
                            using var resourceLocation = DrawingXamlResourceKeys.EnterLocation(entry);
                            var field = $"global::MicroSugar.Mxui.{definition}.{option.Name}Property";
                            var kind = option.Name == size ? DrawingCssValueKind.GridLength : DrawingCssValueKind.Double;
                            var output = deferred ?? lines;
                            if (option.Value.StartsWith("{Binding ", StringComparison.Ordinal))
                            {
                                var binding = DrawingXamlObjectCompiler.ParseBindingExpression(option.Value);
                                if (binding.Mode is "TwoWay" or "OneWayToSource" || binding.HasExternalSource || binding.ElementName is not null || binding.RelativeSource is not null)
                                    throw new FormatException("Definition declarations support OneWay/OneTime DataContext bindings.");
                                var args = DrawingXamlObjectCompiler.CompileBindingArguments(option.Value, kind,
                                    bindingSources ?? new Dictionary<string, DrawingXamlBindingSourceSymbol>(),
                                    bindingConverters ?? new Dictionary<string, DrawingXamlBindingConverterSymbol>(), variable,
                                    new Dictionary<string, DrawingCssValueKind?>());
                                output.Add($"{variable}.BindDefinition({track}, {field}, {args});");
                            }
                            else if (option.Value.StartsWith("{DynamicResource ", StringComparison.Ordinal) && option.Value.EndsWith('}'))
                                output.Add($"{variable}.BindDefinitionResource({track}, {field}, {DrawingXamlResourceKeys.Reference(option.Value, entry).Expression});");
                            else if (option.Value.StartsWith("{StaticResource ", StringComparison.Ordinal) && option.Value.EndsWith('}'))
                                output.Add($"{track}.SetValue({field}, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ResolveStatic({variable}, {DrawingXamlResourceKeys.Reference(option.Value, entry).Expression}, typeof({DrawingCssCompiler.ScalarType(kind)})));");
                            else throw new FormatException($"Unsupported definition expression '{option.Value}'.");
                        }
                    }
                }
                catch (FormatException error)
                { throw DrawingXamlObjectCompiler.WithLocation(entry, error, "XAML", definition, DrawingCompilerDiagnostics.Property); }
            }
            return true;
        }
        catch (FormatException error)
        { throw DrawingXamlObjectCompiler.WithLocation(section, error, "XAML", axis, DrawingCompilerDiagnostics.Property); }
    }

    internal static bool TryNativeCell(XAttribute attribute, string variable,
        IReadOnlyDictionary<string, NativeXamlObjectSymbol> objects, HashSet<string> seen, List<string> lines)
    {
        var name = attribute.Name.LocalName;
        if (name is not ("Grid.Row" or "Grid.Column" or "Grid.RowSpan" or "Grid.ColumnSpan")) return false;
        try
        {
            if (!objects.Values.Any(symbol => symbol.TypeName.Replace("global::", "", StringComparison.Ordinal) == "MicroSugar.Mxui.Grid") ||
                attribute.Name.Namespace != XNamespace.None &&
                (!MixedXamlCompiler.TryResolveNative(attribute.Name.Namespace + "Grid", objects, out var owner) ||
                    owner.TypeName.Replace("global::", "", StringComparison.Ordinal) != "MicroSugar.Mxui.Grid"))
                throw new FormatException("The native Grid attached-property owner is not registered in this namespace.");
            Claim(name, seen);
            var literal = DrawingXamlValueCompiler.CompileLiteral(attribute.Value, DrawingCssValueKind.Integer, stringAttribute: true);
            var value = int.Parse(literal, CultureInfo.InvariantCulture);
            if (value < 0 || name.EndsWith("Span", StringComparison.Ordinal) && value == 0)
                throw new FormatException("Grid indexes must be non-negative and spans must be positive.");
            lines.Add($"global::MicroSugar.Mxui.Grid.Set{name[5..]}({variable}, {literal});");
            return true;
        }
        catch (FormatException error)
        { throw DrawingXamlObjectCompiler.WithLocation(attribute, error, "XAML", name, DrawingCompilerDiagnostics.Property); }
    }
}
