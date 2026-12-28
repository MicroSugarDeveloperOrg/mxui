using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time frontend for immutable, AOT-safe DrawingControlTheme factories.</summary>
public static class DrawingXamlThemeCompiler
{
    public const string XmlNamespace = "urn:mxui:drawing-theme";
    private static readonly XNamespace Ns = XmlNamespace;

    public static string Compile(string xaml, string namespaceName, string className,
        IReadOnlyDictionary<string, string> types,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers = null,
        IReadOnlyDictionary<string, DrawingEffectSymbol>? effects = null)
    {
        using var effectScope = DrawingEffectSymbolScope.Enter(effects);
        ArgumentNullException.ThrowIfNull(xaml);
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xaml), new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException error)
        {
            throw DrawingCompilerDiagnostics.WithCode(
                new FormatException("Invalid drawing theme XAML.", error), DrawingCompilerDiagnostics.Syntax);
        }
        return Compile(document, namespaceName, className, types, properties, staticMembers);
    }

    internal static string Compile(XDocument document, string namespaceName, string className,
        IReadOnlyDictionary<string, string> types,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(types);
        ArgumentNullException.ThrowIfNull(properties);
        if (!DrawingCssCompiler.IsValidQualifiedType(namespaceName + "." + className) ||
            !DrawingCssCompiler.IsValidIdentifier(className))
            throw new ArgumentException("A valid C# namespace and class name are required.");
        using var staticScope = DrawingXamlStaticMemberScope.Enter(staticMembers);
        var root = document.Root;
        if (root is null || root.Name != Ns + "ControlTheme")
            throw DrawingCompilerDiagnostics.WithCode(
                new FormatException("The root must be a drawing ControlTheme."),
                DrawingCompilerDiagnostics.Syntax);
        try
        {
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(root);
            var allowed = new HashSet<string>(StringComparer.Ordinal)
            { "TargetType", "TemplateFactory", "BasedOnFactory" };
            if (root.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration &&
                (attribute.Name.Namespace != XNamespace.None || !allowed.Remove(attribute.Name.LocalName))))
                throw new FormatException("A ControlTheme accepts TargetType, TemplateFactory and BasedOnFactory only.");
            var targetName = root.Attribute("TargetType")?.Value.Trim();
            if (string.IsNullOrEmpty(targetName) || !XamlNamespaceMappings.TryResolveType(root, targetName, types, out var targetType) ||
                !DrawingCssCompiler.IsValidQualifiedType(targetType))
                throw new FormatException("ControlTheme.TargetType must name a registered drawing control type.");
            var template = Factory(root, "TemplateFactory");
            var ownerProperties = DrawingCompilerProperties.ForOwner(properties, targetType);
            using var templateBindings = DrawingXamlStyleCompiler.EnterTemplateProperties(ownerProperties);
            using var sourceTypes = DrawingXamlStyleCompiler.EnterSourceTypes(targetType, targetType);
            var basedOn = Factory(root, "BasedOnFactory");
            var elements = root.Elements().ToList();
            var directSetters = elements.Where(element => element.Name == Ns + "Setter").ToList();
            var styles = elements.Where(element => element.Name == Ns + "Style").ToList();
            if (directSetters.Count + styles.Count != elements.Count)
                throw new FormatException("A ControlTheme accepts only Setter and Style children.");
            var rules = new List<string>();
            if (directSetters.Count > 0)
            {
                var setters = DrawingXamlStyleCompiler.CompileSetters(directSetters, ownerProperties, XmlNamespace, types);
                rules.Add(DrawingCssCompiler.CompileRule(
                    "global::MicroSugar.Mxui.DrawControls.DrawingStyleSelector.Any", setters, false, useSelectorSpecificity: false,
                    sourceArguments: DrawingSourceEmitter.XmlArguments(root)));
            }
            if (styles.Count > 0)
            {
                // The style frontend owns selector and setter diagnostics for both XAML dialects.
                rules.AddRange(DrawingXamlStyleCompiler.CompileRules(
                    styles, types, properties, XmlNamespace, parentSelector: "^", ownerType: targetType));
            }
            if (rules.Count == 0 && template is null && basedOn is null)
                throw new FormatException("A ControlTheme needs a Setter, Style, TemplateFactory or BasedOnFactory.");
            var sheet = rules.Count == 0 ? "null" :
                "new global::MicroSugar.Mxui.DrawControls.DrawingStyleSheet(new global::MicroSugar.Mxui.DrawControls.DrawingStyleRule[] { " +
                string.Join(", ", rules) + " })";
            return "// <auto-generated />\nnamespace " + namespaceName + ";\n\n" +
                "public static class " + className + "\n{\n" +
                "    public static global::MicroSugar.Mxui.DrawControls.DrawingControlTheme Create() =>\n" +
                "        new global::MicroSugar.Mxui.DrawControls.DrawingControlTheme(typeof(" + targetType +
                "), " + sheet + ", " + (template is null ? "null" : template + "()") +
                ", " + (basedOn is null ? "null" : basedOn + "()") + ");\n}\n";
        }
        catch (FormatException error)
        {
            if (DrawingXamlObjectCompiler.IsLocated(error)) throw;
            throw DrawingXamlObjectCompiler.WithLocation(root, error, "XAML", "<ControlTheme>");
        }
    }

    private static string? Factory(XElement root, string attributeName)
    {
        var attribute = root.Attribute(attributeName);
        if (attribute is null) return null;
        var value = attribute.Value.Trim();
        if (!DrawingCssCompiler.IsValidQualifiedType(value))
            throw DrawingXamlObjectCompiler.WithLocation(attribute,
                new FormatException($"{attributeName} must be a fully qualified static factory method."),
                "XAML", $"<ControlTheme>.{attributeName}");
        return value;
    }
}
