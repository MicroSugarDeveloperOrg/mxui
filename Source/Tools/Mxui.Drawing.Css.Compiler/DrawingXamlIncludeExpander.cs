using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Build-time-only relative XAML includes. No include path reaches the runtime.</summary>
public static class DrawingXamlIncludeExpander
{
    internal sealed record SourceOrigin(string Path, int Line = 0, int Column = 0);
    private static readonly AsyncLocal<IReadOnlyDictionary<string, XDocument>?> Discovered = new();

    /// <summary>Keep Roslyn's scoped binding rewrites when StyleInclude/ResourceInclude reopens an asset.</summary>
    internal static IDisposable EnterDiscovered(IEnumerable<XDocument> documents)
    {
        var previous = Discovered.Value;
        Discovered.Value = documents.Where(document => document.Root?.Annotation<SourceOrigin>() is not null)
            .ToDictionary(document => document.Root!.Annotation<SourceOrigin>()!.Path, document => document,
                OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        return new DiscoveredLease(() => Discovered.Value = previous);
    }
    private sealed class DiscoveredLease(Action restore) : IDisposable { public void Dispose() => restore(); }
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    public static string Expand(string source, string sourcePath, Func<string, string> readFile)
    {
        var document = ExpandWithOrigins(source, sourcePath, readFile, out var expanded);
        return expanded ? document.ToString(SaveOptions.DisableFormatting) : source;
    }

    internal static XDocument ExpandWithOrigins(string source, string sourcePath,
        Func<string, string> readFile, out bool expanded)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sourcePath);
        ArgumentNullException.ThrowIfNull(readFile);
        var fullPath = Path.GetFullPath(sourcePath);
        if (Discovered.Value?.TryGetValue(fullPath, out var discovered) == true)
        {
            var clone = new XDocument(discovered);
            foreach (var pair in discovered.Descendants().Zip(clone.Descendants()))
            {
                foreach (var annotation in pair.First.Annotations<object>()) pair.Second.AddAnnotation(annotation);
                foreach (var attributes in pair.First.Attributes().Zip(pair.Second.Attributes()))
                    foreach (var annotation in attributes.First.Annotations<object>()) attributes.Second.AddAnnotation(annotation);
            }
            expanded = true;
            return clone;
        }
        var rootDirectory = Path.GetDirectoryName(fullPath)!;
        var stack = new HashSet<string>(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal) { fullPath };
        var document = Parse(source, fullPath, isIncluded: false);
        expanded = document.Root is { } parsedRoot &&
            parsedRoot.DescendantsAndSelf().Any(element => element.Name == XamlNs + "Include");
        if (expanded) ExpandDocument(document, fullPath, rootDirectory, readFile, stack);
        return document;
    }

    internal static string NormalizeCompiledBinding(string value) =>
        // Same length, so diagnostics keep their line/column positions.
        System.Text.RegularExpressions.Regex.Replace(value, @"\{CompiledBinding(?=[\s}])", "{Binding        ");

    private static XDocument Parse(string source, string path, bool isIncluded)
    {
        try
        {
            using var reader = XmlReader.Create(new StringReader(source), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            }, new Uri(path).AbsoluteUri);
            var document = XDocument.Load(reader, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo | LoadOptions.SetBaseUri);
            if (document.Root is { } root)
                foreach (var element in root.DescendantsAndSelf())
                {
                    var elementLine = (IXmlLineInfo)element;
                    element.AddAnnotation(new SourceOrigin(path, elementLine.LineNumber, elementLine.LinePosition));
                    foreach (var attribute in element.Attributes())
                    {
                        var attributeLine = (IXmlLineInfo)attribute;
                        attribute.AddAnnotation(new SourceOrigin(path, attributeLine.LineNumber, attributeLine.LinePosition));
                        // Standard XAML {CompiledBinding} is a compiled {Binding}; every Mxui binding is compiled.
                        if (attribute.Value.Contains("{CompiledBinding", StringComparison.Ordinal)) attribute.Value = NormalizeCompiledBinding(attribute.Value);
                    }
                }
            return document;
        }
        catch (XmlException error)
        {
            var code = isIncluded ? DrawingCompilerDiagnostics.Include : DrawingCompilerDiagnostics.Syntax;
            var located = new FormatException(
                $"{code}: Invalid drawing XAML document at '{path}' line {error.LineNumber}, column {error.LinePosition}: {error.Message}", error);
            located.Data["Mxui.XamlLocated"] = true;
            located.Data["Mxui.DiagnosticCode"] = code;
            DrawingCompilerDiagnostics.SetLocation(located, path, error.LineNumber, error.LinePosition);
            throw located;
        }
    }

    private static void ExpandDocument(XDocument document, string currentPath, string rootDirectory,
        Func<string, string> readFile, HashSet<string> stack)
    {
        if (document.Root is not { } root) throw new FormatException("An included XAML document needs a root.");
        foreach (var include in root.DescendantsAndSelf().Where(element => element.Name == XamlNs + "Include").ToArray())
        {
            try
            {
            if (include.Parent is null || include.HasElements ||
                include.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)) ||
                include.Attributes().Count(attribute => !attribute.IsNamespaceDeclaration) != 1 ||
                include.Attribute("Source") is not { } sourceAttribute)
                throw new FormatException("x:Include requires only a Source attribute and no content.");

            var relative = sourceAttribute.Value;
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) ||
                Uri.TryCreate(relative, UriKind.Absolute, out _) ||
                !string.Equals(Path.GetExtension(relative), ".mxaml", StringComparison.OrdinalIgnoreCase))
                throw new FormatException($"Invalid x:Include path: '{relative}'.");
            var resolved = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(currentPath)!, relative));
            var relativeToRoot = Path.GetRelativePath(rootDirectory, resolved);
            if (Path.IsPathRooted(relativeToRoot) || relativeToRoot == ".." ||
                relativeToRoot.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new FormatException($"x:Include escapes its source directory: '{relative}'.");
            if (!stack.Add(resolved))
                throw new FormatException($"Circular x:Include: '{resolved}'.");
            try
            {
                var imported = Parse(readFile(resolved), resolved, isIncluded: true);
                ExpandDocument(imported, resolved, rootDirectory, readFile, stack);
                var importedRoot = imported.Root!;
                XElement[] replacements;
                if (importedRoot.Name == XamlNs + "Fragment")
                {
                    if (importedRoot.Attributes().Any(attribute => !attribute.IsNamespaceDeclaration) ||
                        importedRoot.Nodes().OfType<XText>().Any(node => !string.IsNullOrWhiteSpace(node.Value)))
                        throw DrawingXamlObjectCompiler.WithLocation(importedRoot,
                            new FormatException("x:Fragment accepts only elements."), "XAML", "<x:Fragment>",
                            DrawingCompilerDiagnostics.Include);
                    replacements = importedRoot.Elements().ToArray();
                }
                else replacements = [importedRoot];
                foreach (var replacement in replacements) replacement.Remove();
                include.ReplaceWith(replacements);
            }
            finally { stack.Remove(resolved); }
            }
            catch (FormatException error)
            {
                if (DrawingXamlObjectCompiler.IsLocated(error)) throw;
                throw DrawingXamlObjectCompiler.WithLocation(include, error, "XAML", "<x:Include>",
                    DrawingCompilerDiagnostics.Include);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                throw DrawingXamlObjectCompiler.WithLocation(include,
                    new FormatException(error.Message, error), "XAML", "<x:Include>",
                    DrawingCompilerDiagnostics.Include);
            }
        }
    }
}
