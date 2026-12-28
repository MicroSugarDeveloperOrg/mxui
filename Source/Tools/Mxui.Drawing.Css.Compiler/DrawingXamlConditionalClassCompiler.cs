using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

internal static class DrawingXamlConditionalClassCompiler
{
    internal const string Prefix = "Classes.";
    private const string Styleable = "global::MicroSugar.Mxui.DrawControls.IStyleable";
    private static readonly Regex ClassName = new(@"^(?:[A-Za-z_]|-(?:[A-Za-z_]|-))[A-Za-z0-9_-]*$", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> ThemeVariants = new(StringComparer.Ordinal)
    {
        "primary", "text", "link", "dashed", "ghost", "error", "warning", "success", "icon-only",
    };

    internal static bool TryAttribute(XElement element, XAttribute attribute, DrawingXamlObjectSymbol owner,
        string variable, List<string> bindings, bool template,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> sources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> converters,
        IReadOnlyDictionary<string, DrawingCssValueKind?> resources,
        IReadOnlyDictionary<string, string>? declarationLiterals = null)
    {
        if (attribute.Name.Namespace != XNamespace.None || !attribute.Name.LocalName.StartsWith(Prefix, StringComparison.Ordinal))
            return false;

        var name = attribute.Name.LocalName[Prefix.Length..];
        var markup = DrawingXamlBindingShorthand.Normalize(attribute.Value);
        DrawingXamlObjectCompiler.CompileXamlProperty(attribute, element.Name.LocalName, attribute.Name.LocalName, markup, () =>
        {
            if (owner.Collections?.ContainsKey("Classes") != true &&
                owner.AssignableTypes?.Contains(Styleable, StringComparer.Ordinal) != true)
                throw new FormatException("Conditional classes require a styleable drawing element.");
            if (!ClassName.IsMatch(name)) throw new FormatException($"Invalid CSS class name: '{name}'.");
            if (!markup.StartsWith("{Binding ", StringComparison.Ordinal))
                throw new FormatException("A conditional class needs a Boolean data-context Binding.");
            var binding = DrawingXamlObjectCompiler.ParseBindingExpression(markup);
            if (binding.HasExternalSource || binding.ElementName is not null || binding.RelativeSource is not null ||
                binding.Priority is not null || binding.StringFormat is not null || binding.Mode is "TwoWay" or "OneWayToSource")
                throw new FormatException("Conditional classes use one-way data-context Binding.");
            if (!sources.ContainsKey(binding.Path))
                throw new FormatException($"Conditional class '{name}' needs a readable binding and x:DataType.");
            var arguments = DrawingXamlObjectCompiler.CompileBindingArguments(markup, DrawingCssValueKind.Boolean,
                sources, converters, variable, resources, declarationLiterals);
            var property = $"global::MicroSugar.Mxui.DrawControls.StyleClass.ConditionProperty({DrawingCssCompiler.Quote(name)})";
            bindings.Add(template
                ? $"context.BindDataContext({variable}, {property}, {arguments});"
                : $"{variable}.SetDataContextBinding({property}, {arguments});");
            if (ThemeVariants.Contains(name))
                DrawingCompilerDiagnostics.Warn(DrawingCompilerDiagnostics.ConditionalThemeClass,
                    $"<{element.Name.LocalName}>.{attribute.Name.LocalName} uses the existing theme class '{name}'.");
        });
        return true;
    }
}
