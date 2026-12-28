using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>One-shot or project batch compiler; mutable front-end scopes remain per source.</summary>
public static class DrawingCompilerDriver
{
    public static int Run(string[] args)
    {
        if (args is ["--batch", var batch]) return RunBatch(batch);
        if (args is ["--signature", var context, var output])
        {
            try
            {
                var signature = SymbolSignature(MxuiTypeDiscovery.Declarations(context));
                if (!File.Exists(output) || File.ReadAllText(output) != signature) File.WriteAllText(output, signature);
                return 0;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or ArgumentException or XmlException)
            { DrawingCompilerDiagnostics.Report(error, context); return 1; }
        }
        return RunSingle(args, null, false, null);
    }
    internal static int RunBatch(string path, Dictionary<string, MxuiTypeDiscovery>? discoveries = null,
        IReadOnlyCollection<string>? changedInputs = null, bool writeOnlyWhenDifferent = false,
        Dictionary<string, DrawingCompilerSymbols>? symbolCache = null, DrawingCompilerSymbolPool? symbolPool = null)
    {
        try
        {
            var lines = File.ReadAllLines(path);
            if (lines.Length == 0 || lines[0] != "V|1") throw new FormatException("Invalid compiler batch version.");
            var resources = new List<string>(); var metadata = new List<string>(); var requests = new List<string[]>();
            var context = ""; var outputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in lines.Skip(1))
            {
                if (line.StartsWith("R|", StringComparison.Ordinal)) resources.Add(line[2..]);
                else if (line.StartsWith("M|", StringComparison.Ordinal)) metadata.Add(line[2..]);
                else if (line.StartsWith("T|", StringComparison.Ordinal)) context = line[2..];
                else if (line.StartsWith("S|", StringComparison.Ordinal))
                {
                    var fields = line[2..].Split('|');
                    if (fields.Length != 6 || !outputs.Add(Path.GetFullPath(fields[2]))) throw new FormatException("Invalid or duplicate compiler batch output.");
                    requests.Add(fields);
                }
                else if (line.Length != 0) throw new FormatException("Unknown compiler batch record.");
            }
            var standalone = discoveries is null && symbolCache is null && changedInputs is null;
            discoveries ??= new Dictionary<string, MxuiTypeDiscovery>(StringComparer.OrdinalIgnoreCase);
            symbolCache ??= new Dictionary<string, DrawingCompilerSymbols>(StringComparer.Ordinal);
            var batch = new Batch(resources, metadata, context, symbolPool ?? new DrawingCompilerSymbolPool(), standalone ? path + ".catalog.cache" : null);
            var logs = new DrawingCompilerDiagnostics.BatchLog[requests.Count];
            var results = new int[requests.Count];
            Parallel.For(0, requests.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(Environment.ProcessorCount, 6) }, i =>
            {
                using var log = logs[i] = new DrawingCompilerDiagnostics.BatchLog();
                var request = requests[i];
                if (changedInputs is { Count: > 0 } && changedInputs.All(input =>
                    string.Equals(Path.GetExtension(input), ".mxcss", StringComparison.OrdinalIgnoreCase)) &&
                    !changedInputs.Any(input => SamePath(input, request[0]) ||
                        !string.IsNullOrWhiteSpace(request[5]) && SamePath(input, request[5]))) return;
                results[i] = RunSingle([.. request, batch.Resources, batch.Metadata, context], discoveries,
                    writeOnlyWhenDifferent, symbolCache, batch, standalone ? path + "." + SymbolSignature([Path.GetFullPath(request[2])]) + ".cache" : null);
            });
            foreach (var log in logs) log.Flush();
            var failed = results.Any(result => result != 0);
            return failed ? 1 : 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or ArgumentException or XmlException or JsonException)
        { DrawingCompilerDiagnostics.Report(error, path); return 1; }
    }
    private sealed class Batch(List<string> resources, List<string> metadata, string context, DrawingCompilerSymbolPool symbolPool, string? catalogFile)
    {
        // Only separate compiler processes need it; the language server keeps the catalog in memory.
        internal readonly string? CatalogFile = catalogFile;
        internal readonly DrawingCompilerSymbolPool SymbolPool = symbolPool;
        // Expensive construction for unrelated signatures must not share the
        // output-cache lock. Failed builds are not cached as shared exceptions.
        internal readonly ConcurrentDictionary<string, object> SymbolGates = new(StringComparer.Ordinal);
        internal readonly string Resources = string.Join(';', resources);
        internal readonly string Metadata = string.Join(';', metadata);
        internal readonly MxuiResourceAssets Assets = new(resources);
        internal readonly string MetadataKey = SymbolSignature(metadata.SelectMany(file => new[] { Path.GetFullPath(file), File.ReadAllText(file) }));
        internal readonly Dictionary<string, string> Configurations = new(StringComparer.Ordinal);
        internal readonly bool HasContext = !string.IsNullOrWhiteSpace(context) &&
            File.ReadLines(context).Any(line => line is ['R' or 'S' or 'X', '|', ..]);
    }

    internal static string SymbolSignature(IEnumerable<string?> values)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var value in values)
        {
            var bytes = Encoding.UTF8.GetBytes(value ?? "");
            hash.AppendData(BitConverter.GetBytes(bytes.Length));
            hash.AppendData(bytes);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
    // The factories of nested resources, templates and themes are numbered in source order. Their names change with
    // every edit, so only the class of the file and the style sheet of its page belong to the public API.
    internal static string HideHelpers(string generated, string className) => HelperDeclaration.Replace(generated, match =>
        match.Groups[1].Value is var name && (name == className || name == className + "_PageStyle") ? match.Value : "internal static class " + name);
    private static readonly Regex HelperDeclaration = new(@"^public static class (\w+)", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    private static bool SamePath(string first, string second) => string.Equals(Path.GetFullPath(first), Path.GetFullPath(second),
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    private static int RunSingle(string[] args, Dictionary<string, MxuiTypeDiscovery>? discoveries, bool writeOnlyWhenDifferent,
        Dictionary<string, DrawingCompilerSymbols>? symbolCache, Batch? batch = null, string? cache = null)
    {
        if (args.Length == 5 && args[0] == "--asset-index")
        {
            try
            {
                MxuiResourceAssets.Export(args[1], args[2], args[3], args[4].Split(';', StringSplitOptions.RemoveEmptyEntries));
                return 0;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
            {
                DrawingCompilerDiagnostics.Report(error, args[3]);
                return 1;
            }
        }
        if (args.Length == 4 && args[0] == "--metadata-index")
        {
            try
            {
                MxuiCompilerMetadata.Export(args[1], args[2], args[3].Split(';', StringSplitOptions.RemoveEmptyEntries));
                return 0;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or FormatException or ArgumentException)
            {
                DrawingCompilerDiagnostics.Report(error, args[2]);
                return 1;
            }
        }
        if (args.Length is not (5 or 6 or 7 or 8 or 9))
        {
            Console.Error.WriteLine("Usage: style-compiler <input.mxcss|input.mxaml> <symbols.json|-> <output.cs> <namespace> <class> [page.mxcss] [resource-indexes separated by ;] [metadata-indexes separated by ;] [type-discovery context]\n       style-compiler --batch <manifest>\n       style-compiler --asset-index <assembly> <root> <output.json> <files separated by ;>\n       style-compiler --metadata-index <assembly> <output.json> <symbol-files separated by ;>");
            return 2;
        }

        try
        {
            var assets = batch?.Assets ?? new MxuiResourceAssets(args.Length >= 7
                ? args[6].Split(';', StringSplitOptions.RemoveEmptyEntries) : []);
            using var discoveryAssets = assets.Enter();
            var dependencies = new List<string>();
            using var tracking = MxuiResourceAssets.TrackReads(dependencies);
            var input = File.ReadAllText(args[0]);
            using var sourceMaps = DrawingSourceEmitter.Enter(args[0], input);
            XDocument? discoveredDocument = null;
            if (args.Length == 9 && (batch is not null || !string.IsNullOrWhiteSpace(args[8])) &&
                string.Equals(Path.GetExtension(args[0]), ".mxaml", StringComparison.OrdinalIgnoreCase))
                discoveredDocument = DrawingXamlIncludeExpander.ExpandWithOrigins(input, args[0], MxuiResourceAssets.Read, out _);
            var extensions = string.IsNullOrWhiteSpace(args[1]) || args[1] == "-" ? null : File.ReadAllText(args[1]);
            var indexes = args.Length >= 8 ? args[7].Split(';', StringSplitOptions.RemoveEmptyEntries) : [];
            JsonObject configuredExtensions;
            try
            {
                configuredExtensions = extensions is null ? new JsonObject() : JsonNode.Parse(extensions) as JsonObject
                    ?? throw new FormatException("Compiler symbols must be a JSON object.");
            }
            catch (JsonException error)
            {
                var diagnostic = DrawingCompilerDiagnostics.WithCode(new FormatException(error.Message, error),
                    DrawingCompilerDiagnostics.Configuration);
                DrawingCompilerDiagnostics.SetLocation(diagnostic, args[1],
                    (int)(error.LineNumber ?? 0) + 1, (int)(error.BytePositionInLine ?? 0) + 1);
                throw diagnostic;
            }
            if (configuredExtensions.ContainsKey("valueTypes")) throw new FormatException("Custom CLR value contracts must come from type discovery, not a symbol table.");
            configuredExtensions["useBuiltInSymbols"] = false;
            var configuration = configuredExtensions.ToJsonString();
            string ConfiguredSymbols()
            {
                using var merged = BuiltInCompilerMetadata.Merge(configuration, indexes);
                return merged.RootElement.GetRawText();
            }
            string configured;
            if (batch is null) configured = ConfiguredSymbols();
            else lock (batch.Configurations)
            {
                if (!batch.Configurations.TryGetValue(configuration, out configured!))
                    batch.Configurations.Add(configuration, configured = ConfiguredSymbols());
            }
            var discoveryImports = DiscoverIncludedAssets(discoveredDocument, args[0]).ToArray();
            // Legacy CSS-only MSBuild projects may intentionally supply symbols and an empty context.
            // Do not turn that supported workflow into an incomplete Roslyn compilation.
            var hasDiscoveryContext = batch?.HasContext ?? (args.Length == 9 && !string.IsNullOrWhiteSpace(args[8]) &&
                File.ReadLines(args[8]).Any(line => line.StartsWith("R|", StringComparison.Ordinal) || line.StartsWith("S|", StringComparison.Ordinal) || line.StartsWith("X|", StringComparison.Ordinal)));
            MxuiTypeDiscovery? discovery = null;
            if (hasDiscoveryContext)
            {
                var context = Path.GetFullPath(args[8]);
                if (discoveries is null) discovery = MxuiTypeDiscovery.FromContext(context);
                else lock (discoveries)
                {
                    if (!discoveries.TryGetValue(context, out discovery))
                    {
                        discoveries.Add(context, discovery = MxuiTypeDiscovery.FromContext(context));
                        if (batch?.CatalogFile is { } catalogFile) discovery.UseCatalogFile(catalogFile, context);
                    }
                }
            }
            var worker = batch is null ? null : discovery?.CreateWorker();
            var discovered = worker is null
                ? discovery?.Discover(discoveredDocument, JsonNode.Parse(configured) as JsonObject, discoveryImports)
                : worker.DiscoverDocument(discoveredDocument, JsonNode.Parse(configured) as JsonObject, discoveryImports);
            using var discoveredIncludes = DrawingXamlIncludeExpander.EnterDiscovered(discoveryImports);
            // Legacy namespace assemblies are not part of the discovery context's
            // reference stamps; read their namespace mappings afresh.
            var activeSymbolCache = configuredExtensions.ContainsKey("xmlnsAssemblies") ? null : symbolCache;
            var outputKey = Path.GetFullPath(args[2]);
            // The key includes full imported metadata contents, not just timestamps.
            // A scalar edit reuses the catalogue; changed bindings/types/symbols cannot.
            var symbolSignature = activeSymbolCache is null ? "" : SymbolSignature([args[1], extensions, worker?.DocumentKey() ?? discovered?.ToJsonString(),
                batch?.MetadataKey ?? SymbolSignature(indexes.SelectMany(index => new[] { Path.GetFullPath(index), File.ReadAllText(index) }))]);
            // Namespace providers are outside the reference stamps. For XAML,
            // hash the exact transitive reads (including exported resources).
            if (activeSymbolCache is null) cache = null;
            var files = dependencies.Distinct(StringComparer.Ordinal).ToArray();
            var includes = cache is null ? null : SymbolSignature(files.SelectMany(path => new[] { path, MxuiResourceAssets.Read(path) }));
            var discoveryReadCount = dependencies.Count;
            var pageCssPath = args.Length >= 6 && !string.IsNullOrWhiteSpace(args[5]) ? args[5] : null;
            var css = pageCssPath is null ? null : File.ReadAllText(pageCssPath);
            var key = cache is null ? null : SymbolSignature([.. args, typeof(DrawingCompilerDriver).Module.ModuleVersionId.ToString(),
                extensions is null ? null : File.GetLastWriteTimeUtc(args[1]).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),
                input, css, includes, symbolSignature, .. discovery?.CodeDependencyAssemblies ?? []]);
            if (cache is not null && File.Exists(cache) && File.Exists(outputKey) &&
                File.ReadAllText(cache) == key + SymbolSignature([File.ReadAllText(outputKey)]))
                return 0;

            DrawingCompilerSymbols symbols;
            if (activeSymbolCache is null) symbols = new DrawingCompilerSymbols("", extensions, indexes, discovered, args[1], batch?.SymbolPool);
            else
            {
                lock (batch!.SymbolGates.GetOrAdd(symbolSignature, static _ => new object()))
                {
                    DrawingCompilerSymbols? existing;
                    lock (activeSymbolCache)
                        existing = activeSymbolCache.Values.FirstOrDefault(value => value.Signature == symbolSignature);
                    symbols = existing ?? new DrawingCompilerSymbols(symbolSignature, extensions, indexes, discovered, args[1], batch.SymbolPool);
                    lock (activeSymbolCache) activeSymbolCache[outputKey] = symbols;
                }
            }
            using var clrValueScope = DrawingClrValueScope.Enter(symbols.ValueTypes);
            using var pseudoClassScope = DrawingPseudoClassCatalog.Enter(symbols.pseudoClasses);
            using var partAliasScope = DrawingTemplatePartAliases.Enter(symbols.partAliases);
            using var warningScope = DrawingCompilerDiagnostics.CollectWarnings(args[0]);
            using var markupScope = DrawingMarkupCompiler.Enter(discovered?["markupExtensions"] as JsonObject);
            using var converterScope = DrawingXamlConverterScope.Enter(discovered?["converterTypes"] as JsonObject);
            using var untypedPropertyScope = DrawingUntypedPropertyScope.Enter(discovered?["untypedProperties"] as JsonObject);
            using var customTransitionScope = DrawingXamlTransitionScope.Enter(discovered?["transitionTypes"] as JsonObject);
            using var resourceKeys = DrawingXamlResourceKeys.EnterTypes(discovered?["resourceKeyTypes"] is JsonObject keyTypes
                ? keyTypes.ToDictionary(entry => entry.Key, entry => entry.Value!.GetValue<string>(), StringComparer.Ordinal)
                : new Dictionary<string, string>());
            var types = symbols.types;
            var properties = symbols.properties;
            var objects = symbols.objects;
            var nativeObjects = symbols.nativeObjects;
            var borrowedObjects = symbols.borrowedObjects;
            var attachedProperties = symbols.attachedProperties;
            var bindingSources = symbols.bindingSources;
            var bindingConverters = symbols.bindingConverters;
            var staticMembers = symbols.staticMembers;
            var resourceFactories = symbols.resourceFactories;
            var effects = symbols.effects;
            var definitions = symbols.definitions;
            var mappedObjects = symbols.mappedObjects;
            var mappedNativeObjects = symbols.mappedNativeObjects;
            var mappedTypes = symbols.mappedTypes;
            using var transitionScope = DrawingXamlTransitionCompiler.Enter(properties, mappedTypes);
            using var gridNamespaceScope = DrawingXamlGridCompiler.EnterNamespaces(definitions);

            var source = DrawingXamlIncludeExpander.NormalizeCompiledBinding(input);
            XDocument? xamlDocument = discoveredDocument;
            if (string.Equals(Path.GetExtension(args[0]), ".mxaml", StringComparison.OrdinalIgnoreCase))
                xamlDocument ??= DrawingXamlIncludeExpander.ExpandWithOrigins(source, args[0], MxuiResourceAssets.Read, out _);
            using var effectScope = DrawingEffectSymbolScope.Enter(effects);
            if (pageCssPath is not null && !string.Equals(Path.GetExtension(args[0]), ".mxaml", StringComparison.OrdinalIgnoreCase))
                throw new FormatException("PageCss is supported only for a page XAML source.");
            if (pageCssPath is not null && xamlDocument?.Root is { } pageRoot &&
                !MixedXamlCompiler.IsNativeRoot(pageRoot.Name, mappedNativeObjects) &&
                !(pageRoot.Name.LocalName == "DrawingUserControl" &&
                  DrawingXamlObjectCompiler.TryResolveObject(pageRoot.Name, mappedObjects, out _)))
                throw new FormatException("PageCss requires a Window, UserControl, or DrawingUserControl root.");
            var pageCssClassName = pageCssPath is null ? null : args[4] + "_PageStyle";
            using var templateDependencies = DrawingTemplateCodeDependencies.Enter(discovery?.CodeDependencyAssemblies);
            var generated = Path.GetExtension(args[0]).ToLowerInvariant() switch
            {
                ".mxcss" => DrawingCssCompiler.Compile(source, args[3], args[4], types, properties, args[0]),
                ".mxaml" => CompileXaml(xamlDocument!, args[3], args[4], mappedTypes, mappedObjects, mappedNativeObjects, properties,
                    attachedProperties, bindingSources, bindingConverters, borrowedObjects, staticMembers,
                    resourceFactories, pageCssClassName, args[0]),
                _ => throw new FormatException("Style source must have an .mxcss or .mxaml extension.")
            };
            if (pageCssPath is not null)
            {
                var pageStyle = DrawingCssCompiler.Compile(css!, args[3], pageCssClassName!,
                    types, properties, pageCssPath);
                var declaration = pageStyle.IndexOf("public static class ", StringComparison.Ordinal);
                if (declaration < 0) throw new FormatException("PageCss did not generate a style factory.");
                generated += "\n" + pageStyle[declaration..];
            }
            generated = HideHelpers(generated, args[4]);
            var output = Path.GetFullPath(args[2]);
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            // MSBuild invokes us only for an outdated target. Refresh the timestamp even when the
            // generated text is identical (for example after editing only symbol metadata), or the
            // target would remain older than its inputs and run on every subsequent build.
            if (!writeOnlyWhenDifferent || !File.Exists(output) || File.ReadAllText(output) != generated)
                File.WriteAllText(output, generated);
            if (cache is not null && !DrawingCompilerDiagnostics.HasWarnings &&
                dependencies.Skip(discoveryReadCount).All(path => files.Contains(path, StringComparer.Ordinal)))
                File.WriteAllText(cache, key + SymbolSignature([generated]));
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or
            System.BadImageFormatException or System.Reflection.ReflectionTypeLoadException or
            KeyNotFoundException or FormatException or ArgumentException or XmlException)
        {
            DrawingCompilerDiagnostics.Report(error, args[0]);
            return 1;
        }

    }

    static IEnumerable<XDocument> DiscoverIncludedAssets(XDocument? document, string sourcePath)
    {
        if (document?.Root is null) return [];
        var imports = new List<XDocument>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(sourcePath) };
        void Visit(XDocument input, string file)
        {
            foreach (var include in input.Descendants().Where(element => element.Name.LocalName is "ResourceInclude" or "StyleInclude"))
            {
                if (include.Attribute("Source") is not { } source) continue;
                var origin = include.Annotation<DrawingXamlIncludeExpander.SourceOrigin>()?.Path ?? file;
                var resolved = MxuiResourceAssets.Resolve(source.Value, origin, sourcePath);
                if (!Path.GetExtension(resolved).Equals(".mxaml", StringComparison.OrdinalIgnoreCase) || !seen.Add(resolved)) continue;
                var imported = DrawingXamlIncludeExpander.ExpandWithOrigins(MxuiResourceAssets.Read(resolved), resolved, MxuiResourceAssets.Read, out _);
                imports.Add(imported); Visit(imported, resolved);
            }
        }
        Visit(document, sourcePath);
        return imports;
    }

    static string CompileXaml(XDocument document, string namespaceName, string className,
        IReadOnlyDictionary<string, string> types,
        IReadOnlyDictionary<string, DrawingXamlObjectSymbol> objects,
        IReadOnlyDictionary<string, NativeXamlObjectSymbol> nativeObjects,
        IReadOnlyDictionary<string, DrawingCssPropertySymbol> properties,
        IReadOnlyDictionary<string, DrawingXamlAttachedPropertySymbol> attachedProperties,
        IReadOnlyDictionary<string, DrawingXamlBindingSourceSymbol> bindingSources,
        IReadOnlyDictionary<string, DrawingXamlBindingConverterSymbol> bindingConverters,
        IReadOnlyDictionary<string, DrawingXamlBorrowedObjectSymbol> borrowedObjects,
        IReadOnlyDictionary<string, DrawingXamlStaticMemberSymbol> staticMembers,
        IReadOnlyDictionary<string, DrawingXamlFactoryResourceSymbol> resourceFactories,
        string? pageCssClassName, string sourcePath)
    {
        using var resourceInput = DrawingXamlInlineThemeCompiler.EnterInput(sourcePath);
        using var styleBindings = DrawingXamlStyleCompiler.EnterBindings(new(attachedProperties, bindingSources, bindingConverters, objects, properties));
        using var nativeFragments = NativeXamlFragmentScope.EnterSymbols(nativeObjects);
        return document.Root?.Name.NamespaceName switch
        {
            _ when document.Root is { } dataTemplate && DrawingXamlDataTemplateCompiler.IsTemplate(dataTemplate) =>
                DrawingXamlDataTemplateCompiler.Compile(dataTemplate, namespaceName, className, objects, properties, staticMembers, resourceFactories),
            _ when document.Root?.Name.LocalName == "Application" => ApplicationXamlCompiler.Compile(document,
                namespaceName, className, types, objects, properties, resourceFactories, staticMembers,
                sourcePath, MxuiResourceAssets.Read),
            _ when document.Root?.Name.LocalName is "ResourceDictionary" or "Styles" or "Style" => ApplicationXamlCompiler.CompileAsset(document,
                namespaceName, className, types, objects, properties, resourceFactories, staticMembers,
                sourcePath, MxuiResourceAssets.Read, document.Root.Name.LocalName == "ResourceDictionary"),
            MixedXamlCompiler.XmlNamespace => MixedXamlCompiler.Compile(document, namespaceName,
                className, nativeObjects, objects, properties, pageCssClassName, resourceFactories, types, staticMembers, sourcePath,
                attachedProperties, new MixedXamlCompiler.BindingSymbols(bindingSources, bindingConverters, staticMembers)),
            DrawingXamlStyleCompiler.XmlNamespace => DrawingXamlStyleCompiler.Compile(document,
                namespaceName, className, types, properties, staticMembers, objects),
            DrawingXamlThemeCompiler.XmlNamespace => document.Root!.Elements().Any(e => e.Name.LocalName == "ControlTheme.Resources" ||
                e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == "Template") || document.Root.Attribute("BasedOn") is not null ||
                // Setter values that are element trees (DataTemplate, ItemsPanelTemplate, per-target Template) need tree factories.
                document.Root.Descendants().Any(e => e.Name.LocalName is "DataTemplate" or "TreeDataTemplate" or "ItemsPanelTemplate" or "Template" &&
                    e.Ancestors().Any(a => a.Name.LocalName == "Setter"))
                ? DrawingXamlInlineThemeCompiler.CompileStandalone(document.Root, namespaceName, className, types, objects, properties,
                    resourceFactories, staticMembers, sourcePath, MxuiResourceAssets.Read)
                : DrawingXamlThemeCompiler.Compile(document, namespaceName, className, types, properties, staticMembers),
            DrawingXamlResourceCompiler.XmlNamespace => DrawingXamlResourceCompiler.Compile(document,
                namespaceName, className, objects, resourceFactories, staticMembers),
            DrawingXamlObjectCompiler.XmlNamespace when document.Root is { Name.LocalName: "DrawingUserControl" } page &&
                page.Attribute(XName.Get("Class", "http://schemas.microsoft.com/winfx/2006/xaml")) is not null &&
                DrawingXamlObjectCompiler.TryResolveObject(page.Name, objects, out _) =>
                DrawingXamlObjectCompiler.Compile(document, namespaceName, className, objects, properties,
                    attachedProperties, bindingSources, bindingConverters, borrowedObjects, staticMembers,
                    resourceFactories, initializeExistingRoot: true, pageCssClassName: pageCssClassName),
            DrawingXamlObjectCompiler.XmlNamespace => DrawingXamlObjectCompiler.Compile(document,
                namespaceName, className, objects, properties, attachedProperties, bindingSources, bindingConverters,
                borrowedObjects, staticMembers, resourceFactories),
            DrawingXamlTemplateCompiler.XmlNamespace => DrawingXamlTemplateCompiler.Compile(document,
                namespaceName, className, objects, properties, attachedProperties, bindingSources, bindingConverters,
                borrowedObjects, staticMembers, resourceFactories),
            _ when document.Root is { } nativeRoot &&
                MixedXamlCompiler.IsNativeRoot(nativeRoot.Name, nativeObjects) =>
                MixedXamlCompiler.Compile(document, namespaceName, className, nativeObjects, objects, properties,
                    pageCssClassName, resourceFactories, types, staticMembers, sourcePath, attachedProperties,
                    new MixedXamlCompiler.BindingSymbols(bindingSources, bindingConverters, staticMembers)),
            _ when document.Root is { Name.LocalName: "DrawingUserControl" } drawingPage &&
                DrawingXamlObjectCompiler.TryResolveObject(drawingPage.Name, objects, out _) =>
                DrawingXamlObjectCompiler.Compile(document, namespaceName, className, objects, properties,
                    attachedProperties, bindingSources, bindingConverters, borrowedObjects, staticMembers,
                    resourceFactories, initializeExistingRoot: true, pageCssClassName: pageCssClassName),
            _ when document.Root is { } root &&
                DrawingXamlObjectCompiler.TryResolveObject(root.Name, objects, out _) && pageCssClassName is null =>
                DrawingXamlObjectCompiler.Compile(document, namespaceName, className, objects, properties,
                    attachedProperties, bindingSources, bindingConverters, borrowedObjects, staticMembers,
                    resourceFactories),
            _ => throw DrawingXamlObjectCompiler.WithLocation(document.Root!,
                new FormatException($"Unknown drawing XAML root: '{document.Root!.Name}'."),
                "XAML", $"<{document.Root.Name.LocalName}>", DrawingCompilerDiagnostics.Syntax)
        };
    }

}
