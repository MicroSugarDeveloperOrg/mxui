using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time frontend for a standalone, statically created drawing resource dictionary.</summary>
public static class DrawingXamlResourceCompiler
{
    public const string XmlNamespace = "urn:mxui:drawing-resources";
    private static readonly XNamespace Ns = XmlNamespace;
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    public static string Compile(string xaml, string namespaceName, string className,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? resourceFactories = null,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers = null,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol>? properties = null)
    {
        using var transitionScope = properties is null ? null : DrawingXamlTransitionCompiler.Enter(properties,
            objects.ToDictionary(entry => entry.Key, entry => entry.Value.TypeName));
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
                new FormatException("Invalid drawing resource XAML.", error), DrawingCompilerDiagnostics.Syntax);
        }
        return Compile(document, namespaceName, className, objects, resourceFactories, staticMembers);
    }

    internal static string Compile(XDocument document, string namespaceName, string className,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? resourceFactories = null,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? staticMembers = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(objects);
        DrawingCssCompiler.ValidateFactoryName(namespaceName, className);
        using var resourceScope = DrawingXamlFactoryResource.Enter(resourceFactories);
        using var staticScope = DrawingXamlStaticMemberScope.Enter(staticMembers);
        var root = document.Root;
        if (root is null || root.Name != Ns + "ResourceDictionary")
            throw DrawingCompilerDiagnostics.WithCode(
                new FormatException("The root must be a drawing ResourceDictionary."),
                DrawingCompilerDiagnostics.Syntax);
        try
        {
            if (root.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration))
                throw new FormatException("ResourceDictionary does not accept attributes.");
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(root);
            var lines = new List<string>();
            var localKeys = new HashSet<string>(StringComparer.Ordinal);
            var variants = new HashSet<string>(StringComparer.Ordinal);
            var index = 0;
            foreach (var entry in root.Elements())
            {
                if (entry.Name != Ns + "ThemeDictionary")
                {
                    CompileEntry(entry, "resources", objects, localKeys, lines);
                    continue;
                }
                try
                {
                    if (entry.Attributes().Count(attribute => !attribute.IsNamespaceDeclaration) != 1 ||
                        entry.Attribute("Variant") is not { } variantAttribute)
                        throw new FormatException("ThemeDictionary requires only a Variant attribute.");
                    DrawingXamlStyleCompiler.RequireWhitespaceOnly(entry);
                    var variant = variantAttribute.Value.Trim();
                    if (variant.Length == 0 || variant.Any(char.IsWhiteSpace) || !variants.Add(variant))
                        throw new FormatException($"Invalid or duplicate theme variant: '{variant}'.");
                    var variable = "theme" + index++;
                    lines.Add($"var {variable} = new global::MicroSugar.Mxui.DrawControls.DrawingResourceDictionary();");
                    var themeKeys = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var themedEntry in entry.Elements())
                        CompileEntry(themedEntry, variable, objects, themeKeys, lines);
                    lines.Add($"resources.ThemeDictionaries.Add({DrawingCssCompiler.Quote(variant)}, {variable});");
                }
                catch (FormatException error)
                {
                    if (DrawingXamlObjectCompiler.IsLocated(error)) throw;
                    throw DrawingXamlObjectCompiler.WithLocation(entry, error, "XAML", "<ThemeDictionary>",
                        DrawingCompilerDiagnostics.Resource);
                }
            }
            var body = string.Join("\n        ", lines);
            return $"// <auto-generated/>\nnamespace {namespaceName};\n\n" +
                $"public static class {className}\n{{\n" +
                "    public static global::MicroSugar.Mxui.DrawControls.DrawingResourceDictionary Create()\n" +
                "    {\n        var resources = new global::MicroSugar.Mxui.DrawControls.DrawingResourceDictionary();\n" +
                (body.Length == 0 ? "" : "        " + body + "\n") +
                "        return resources;\n    }\n}\n";
        }
        catch (FormatException error)
        {
            if (DrawingXamlObjectCompiler.IsLocated(error)) throw;
            throw DrawingXamlObjectCompiler.WithLocation(root, error, "XAML", "<ResourceDictionary>",
                DrawingCompilerDiagnostics.Resource);
        }
    }

    private static void CompileEntry(XElement entry, string variable,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        HashSet<string> keys, List<string> lines)
    {
        try
        {
            if (DrawingXamlFactoryResource.TryCompile(entry, objects, out var factory, variable))
            {
                if (!keys.Add(factory.Identity)) throw new FormatException("Duplicate resource key.");
                lines.Add($"{variable}.Add({factory.KeyExpression}, {factory.ValueExpression});");
                lines.Add(DrawingSourceEmitter.Xml(variable, entry, factory.KeyExpression));
                return;
            }
            if (entry.Attribute(XamlNs + "Key") is not { } keyAttribute)
                throw new FormatException("A resource requires x:Key.");
            var (key, keyExpression) = DrawingXamlFactoryResource.CompileKey(entry, keyAttribute.Value, objects);
            if (!keys.Add(key)) throw new FormatException($"Duplicate resource key: '{key}'.");
            string value;
            if (DrawingXamlGridCompiler.TryCollectionResource(entry, out _, out var tracks)) value = tracks;
            // Discovery also registers media types. Keep their native MXAML syntax ahead of CLR constructors.
            else if (DrawingXamlBrushCompiler.IsBrushElement(entry))
                value = DrawingXamlBrushCompiler.Compile(entry, allowKey: true);
            else if (DrawingClrValueScope.TryResource(entry.Name, out _)) value = DrawingClrValueScope.Element(entry, allowKey: true);
            else if (DrawingXamlObjectCompiler.TryResourceKind(entry.Name, out var kind))
            {
                value = DrawingXamlValueCompiler.Element(entry, kind, allowKey: true);
            }
            else throw new FormatException($"Unsupported resource type: '{entry.Name}'.");
            lines.Add($"{variable}.Add({keyExpression}, {value});");
            lines.Add(DrawingSourceEmitter.Xml(variable, entry, keyExpression));
        }
        catch (FormatException error)
        {
            if (DrawingXamlObjectCompiler.IsLocated(error)) throw;
            throw DrawingXamlObjectCompiler.WithLocation(entry, error, "XAML", $"<{entry.Name.LocalName}>",
                DrawingCompilerDiagnostics.Resource);
        }
    }
}
