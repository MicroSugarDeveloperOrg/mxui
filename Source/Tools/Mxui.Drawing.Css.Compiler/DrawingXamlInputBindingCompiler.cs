using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Compiles Avalonia-shaped InputBindings sections to static nonvisual Core declarations.</summary>
internal static class DrawingXamlInputBindingCompiler
{
    private static readonly IReadOnlyDictionary<string, DrawingXamlObjectSymbol> EmptyObjects =
        new Dictionary<string, DrawingXamlObjectSymbol>(StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, DrawingCssValueKind?> EmptyResources =
        new Dictionary<string, DrawingCssValueKind?>(StringComparer.Ordinal);

    internal static bool TrySection(XElement section, XElement owner, string variable, HashSet<string> seen,
        List<string> lines, IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> sources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> converters, List<string>? deferred = null, bool native = false,
        DrawingXamlObjectSymbol? ownerSymbol = null,
        DrawingXamlObjectSymbol? templateTargetSymbol = null,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol>? namedObjects = null,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol>? objects = null,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol>? properties = null,
        IReadOnlyDictionary<string, DrawingCssValueKind?>? resourceKinds = null,
        IReadOnlyDictionary<string, string>? declarationLiterals = null)
    {
        if (section.Name != owner.Name.Namespace + (owner.Name.LocalName + ".InputBindings")) return false;
        try
        {
            if (!seen.Add("InputBindings") || section.Attributes().Any(a => !a.IsNamespaceDeclaration))
                throw new FormatException("InputBindings can be declared once, without attributes.");
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
            foreach (var entry in section.Elements())
            {
                var type = entry.Name.LocalName;
                var pointer = type == "PointerBinding";
                if (pointer && native)
                    throw new FormatException("Native views do not dispatch PointerBinding gestures.");
                if (type is not ("KeyBinding" or "PointerBinding") || !(entry.Name.NamespaceName is "urn:mxui:drawing" or "urn:mxui:drawing-template" ||
                    DrawingXamlGridCompiler.IsMappedNamespace(entry.Name.NamespaceName, "MicroSugar.Mxui.Input")))
                    throw new FormatException("InputBindings requires Core KeyBinding or PointerBinding declarations.");
                if (entry.HasElements) throw new FormatException($"{type} uses attributes only.");
                DrawingXamlStyleCompiler.RequireWhitespaceOnly(entry);
                var declaration = variable + "_key" + lines.Count;
                lines.Add($"var {declaration} = new global::MicroSugar.Mxui.Input.{type}();");
                lines.Add($"{variable}.InputBindings.Add({declaration});");
                foreach (var attribute in entry.Attributes().Where(a => !a.IsNamespaceDeclaration))
                {
                    var name = attribute.Name.LocalName;
                    if (attribute.Name.Namespace != XNamespace.None) throw new FormatException($"{type} attributes must be unqualified.");
                    if (name == "Gesture")
                    {
                        // Validate at build time too, without importing runtime control assemblies.
                        ValidateGesture(attribute.Value, pointer);
                        lines.Add($"{declaration}.Gesture = global::MicroSugar.Mxui.Input.{(pointer ? "PointerGesture" : "KeyGesture")}.Parse({DrawingCssCompiler.Quote(attribute.Value)});");
                        continue;
                    }
                    var kind = name switch { "Command" => DrawingCssValueKind.Command, "CommandParameter" => DrawingCssValueKind.Object,
                        "IsEnabled" => DrawingCssValueKind.Boolean, "AllowRepeat" when !pointer => DrawingCssValueKind.Boolean, _ => throw new FormatException($"Unknown {type} property: " + name) };
                    var field = "global::MicroSugar.Mxui.Input.InputBinding." + name + "Property";
                    var output = deferred ?? lines;
                    var expression = attribute.Value == "{Binding}" ? "{Binding .}" : attribute.Value;
                    if (expression.StartsWith("{Binding ", StringComparison.Ordinal) || expression.StartsWith("{Binding,", StringComparison.Ordinal))
                    {
                        if (native) throw new FormatException("Native InputBindings use explicit-source TypedBinding or a markup extension; native views have no drawing DataContext.");
                        var binding = DrawingXamlObjectCompiler.ParseBindingExpression(expression);
                        if (binding.Mode is "TwoWay" or "OneWayToSource")
                            throw new FormatException($"{type} currently accepts OneWay/OneTime bindings.");
                        var targetNullable = name is "Command" or "CommandParameter";
                        if (binding.ElementName is not null || binding.RelativeSource is not null)
                        {
                            if (ownerSymbol is null || objects is null || properties is null)
                                throw new FormatException($"{type} source binding requires a drawing element context.");
                            var sourceArgs = DrawingXamlObjectCompiler.CompileSourceBindingArguments(binding, kind, variable,
                                ownerSymbol, templateTargetSymbol, namedObjects ?? EmptyObjects, objects, properties,
                                sources, converters, resourceKinds ?? EmptyResources, declarationLiterals, targetNullable: targetNullable);
                            output.Add($"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({declaration}, {field}, global::MicroSugar.Mxui.DrawControls.DrawingStyleBinding.Source({sourceArgs}));");
                        }
                        else if (binding.HasExternalSource)
                        {
                            var resourceArgs = DrawingXamlObjectCompiler.CompileBindingArguments(expression, kind, sources, converters, variable,
                                resourceKinds ?? EmptyResources, declarationLiterals, targetNullable: targetNullable);
                            output.Add($"global::MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal({declaration}, {field}, global::MicroSugar.Mxui.DrawControls.DrawingStyleBinding.ResourceSource({resourceArgs}));");
                        }
                        else
                        {
                            var args = DrawingXamlObjectCompiler.CompileBindingArguments(expression, kind, sources, converters, variable,
                                new Dictionary<string, DrawingCssValueKind?>(), targetNullable: targetNullable);
                            output.Add($"{variable}.BindInputBinding({declaration}, {field}, {args});");
                        }
                    }
                    else if (attribute.Value.StartsWith("{StaticResource ", StringComparison.Ordinal) && attribute.Value.EndsWith('}'))
                        output.Add(native
                            ? $"{declaration}.SetValue({field}, {variable}.FindResource({DrawingXamlResourceKeys.Reference(attribute.Value, entry).Expression}));"
                            : $"{declaration}.SetValue({field}, global::MicroSugar.Mxui.DrawControls.DrawingBindingResource.ResolveStatic({variable}, {DrawingXamlResourceKeys.Reference(attribute.Value, entry).Expression}, typeof({DrawingCssCompiler.ScalarType(kind)})));");
                    else if (native && DrawingMarkupCompiler.TryFactory(attribute.Value, out var factory))
                        output.Add($"{variable}.BindInputBindingValue({declaration}, {field}, {factory}.WithRoot(this));");
                    else
                    {
                        var literal = DrawingXamlObjectCompiler.TryCompileScalarLiteralExtension(attribute.Value, kind, out var extension,
                            nullable: name is "Command" or "CommandParameter") ? extension :
                            kind == DrawingCssValueKind.Object ? DrawingCssCompiler.Quote(attribute.Value) :
                            DrawingXamlValueCompiler.CompileLiteral(attribute.Value, kind, stringAttribute: true);
                        lines.Add($"{declaration}.SetValue({field}, {literal});");
                    }
                }
                if (entry.Attribute("Gesture") is null) throw new FormatException($"{type} requires Gesture.");
            }
            return true;
        }
        catch (FormatException error) { throw DrawingXamlObjectCompiler.WithLocation(section, error, "XAML", "<InputBindings>", DrawingCompilerDiagnostics.Binding); }
    }
    private static void ValidateGesture(string text, bool pointer)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Split('+').Any(string.IsNullOrWhiteSpace))
            throw new FormatException("A valid gesture is required.");
        var parts = text.Split('+').Select(part => part.Trim().ToUpperInvariant()).ToArray();
        var modifiers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in parts.Take(parts.Length - 1))
        {
            var canonical = part switch
            {
                "OPTION" when pointer => "ALT", "COMMAND" when pointer => "CMD",
                "PRIMARY" or "MOD" when pointer => "PRIMARY", "ANY" when pointer => "ANY",
                "CTRL" or "CONTROL" => "CTRL", "CMD" or "META" => "CMD", "ALT" => "ALT", "SHIFT" => "SHIFT",
                _ => throw new FormatException("Unknown key gesture modifier: " + part)
            };
            if (!modifiers.Add(canonical)) throw new FormatException("Duplicate key gesture modifier.");
        }
        var key = parts[^1];
        if (pointer)
        {
            if ((modifiers.Contains("ANY") && modifiers.Count != 1) ||
                (modifiers.Contains("PRIMARY") && (modifiers.Contains("CTRL") || modifiers.Contains("CMD"))))
                throw new FormatException("Conflicting pointer gesture modifiers.");
            if (key is "WHEEL" or "LEFTCLICK" or "RIGHTCLICK" or "MIDDLECLICK" or
                "LEFTDOUBLECLICK" or "RIGHTDOUBLECLICK" or "MIDDLEDOUBLECLICK") return;
            throw new FormatException("PointerBinding requires a click, double click or wheel gesture.");
        }
        if (key.Length == 1 && (key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9')) return;
        if (key.Length == 2 && key[0] == 'D' && key[1] is >= '0' and <= '9') return;
        if (key.Length == 7 && key.StartsWith("NUMPAD", StringComparison.Ordinal) && key[6] is >= '0' and <= '9') return;
        if (key.Length >= 2 && key[0] == 'F' && int.TryParse(key[1..], System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var number) && number is >= 1 and <= 24) return;
        if (key is "ENTER" or "RETURN" or "SPACE" or "ESC" or "ESCAPE" or "TAB" or "BACK" or "BACKSPACE" or
            "DELETE" or "DEL" or "INSERT" or "HOME" or "END" or "PAGEUP" or "PAGEDOWN" or "UP" or "DOWN" or
            "LEFT" or "RIGHT" or "APPS" or "PLUS" or "OEMPLUS" or "MINUS" or "OEMMINUS") return;
        throw new FormatException("Unknown key gesture key: " + key);
    }
}
