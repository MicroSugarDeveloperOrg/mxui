using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Local drawing Styles use the same static asset compiler as Application.Styles.</summary>
internal static class DrawingXamlElementStyleCompiler
{
    internal sealed record CompiledStyles(string Factory, DrawingXamlStyleCompiler.ResourceTypes Types);
    internal static string Prepare(XDocument document, string ns, string name,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol>? factories,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol>? members)
    {
        var declarations = new List<string>();
        foreach (var section in document.Descendants().Where(element => element.Name.LocalName.EndsWith(".Styles", StringComparison.Ordinal) &&
            !element.Ancestors().Any(parent => parent.Name.LocalName is "ControlTemplate" or "DataTemplate" or "ControlTheme" or "Styles" or "Style")).ToArray())
        {
            if (section.Parent is not { } owner || !DrawingXamlObjectCompiler.TryResolveObject(owner.Name, objects, out _) ||
                section.Name != owner.Name.Namespace + (owner.Name.LocalName + ".Styles")) continue;
            if (section.Attributes().Any(a => !a.IsNamespaceDeclaration)) throw new FormatException("Styles property elements cannot have attributes.");
            DrawingXamlStyleCompiler.RequireWhitespaceOnly(section);
            var styles = section.Elements().Count() == 1 && section.Elements().Single().Name.LocalName == "Styles"
                ? DrawingXamlInlineThemeCompiler.CopyWithNamespaces(section.Elements().Single())
                : new XElement("Styles", section.Elements().Select(DrawingXamlInlineThemeCompiler.CopyWithNamespaces));
            var factory = name + "_LocalStyles" + declarations.Count;
            var sourcePath = section.Annotation<DrawingXamlIncludeExpander.SourceOrigin>()?.Path ?? Path.GetFullPath(name + ".mxaml");
            var localTypes = new DrawingXamlStyleCompiler.ResourceTypes();
            var generated = ApplicationXamlCompiler.CompileAsset(new XDocument(styles), ns, factory,
                DrawingXamlTransitionCompiler.CurrentTypes ?? objects.ToDictionary(entry => entry.Key, entry => entry.Value.TypeName), objects, properties,
                factories ?? new Dictionary<string, DrawingXamlFactoryResourceSymbol>(),
                members ?? new Dictionary<string, DrawingXamlStaticMemberSymbol>(), sourcePath, MxuiResourceAssets.Read, resources: false, localTypes);
            declarations.Add(generated[generated.IndexOf("public static class ", StringComparison.Ordinal)..]);
            section.AddAnnotation(new CompiledStyles(factory, localTypes));
        }
        return string.Join("\n", declarations);
    }
}
