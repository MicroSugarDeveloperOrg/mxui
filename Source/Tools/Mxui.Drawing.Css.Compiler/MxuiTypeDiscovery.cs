using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Reads source/reference metadata without loading or executing application assemblies.</summary>
public sealed partial class MxuiTypeDiscovery
{
    /// <summary>Per-compilation bound on discovered value contracts (framework enums / value types count too).</summary>
    internal const int MaxValueContracts = 1024;
    private readonly CSharpCompilation compilation;
    internal string[]? CodeDependencyAssemblies =>
        compilation.GetTypeByMetadataName("MicroSugar.Mxui.DrawControls.DrawingControlTemplate") is { } template &&
        template.InstanceConstructors.Any(ctor => ctor.Parameters.Length == 4 && ctor.Parameters[2].Type.ToDisplayString() == "System.Type")
            ? compilation.SourceModule.ReferencedAssemblySymbols.Select(assembly => assembly.Identity.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.Ordinal).ToArray() : null;
    private readonly Dictionary<string, INamedTypeSymbol> types = new(StringComparer.Ordinal);
    private JsonObject catalog = new();
    private JsonObject? baseCatalog;
    private Dictionary<string, DrawingCssValueKind>? baseKinds;
    private string[]? baseAmbiguousNames;
    private readonly Dictionary<string, DrawingCssValueKind> valueKinds = new(StringComparer.Ordinal);
    private readonly HashSet<string> ambiguousNames = new(StringComparer.Ordinal);
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    // Workers share only immutable Roslyn data and the serialized base. Each
    // JsonObject materializes its own nodes on demand, including nested edits.
    private JsonElement? batchBase;
    private string? batchBaseKey;
    private readonly HashSet<string>? documentTables;
    private MxuiTypeDiscovery(MxuiTypeDiscovery source)
    {
        compilation = source.compilation;
        types = source.types;
        related = source.related;
        catalog = JsonObject.Create(source.batchBase!.Value)!;
        batchBaseKey = source.batchBaseKey;
        valueKinds = new(source.baseKinds!, StringComparer.Ordinal);
        ambiguousNames = new(source.baseAmbiguousNames!, StringComparer.Ordinal);
        documentTables = new(StringComparer.Ordinal);
    }

    internal MxuiTypeDiscovery CreateWorker()
    {
        lock (types)
        {
            if (batchBase is null)
            {
                if (baseCatalog is null && LoadBaseCatalog() is { } saved) batchBase = saved;
                else
                {
                    if (baseCatalog is null) BuildBaseCatalog(freezeForBatch: true);
                    var snapshot = JsonSerializer.SerializeToElement(baseCatalog);
                    batchBaseKey = DrawingCompilerDriver.SymbolSignature([snapshot.GetRawText()]);
                    batchBase = snapshot;
                    SaveBaseCatalog(snapshot);
                }
            }
        }
        return new(this);
    }

    // All document writes go through Table. Include every acquired table,
    // even if it was only read, so the signature covers nested mutations.
    internal string DocumentKey() => DrawingCompilerDriver.SymbolSignature(
        new[] { batchBaseKey }.Concat(documentTables!.Order(StringComparer.Ordinal).SelectMany(name => new[] { name, catalog[name]!.ToJsonString() })));

    private JsonObject Table(string name)
    {
        documentTables?.Add(name);
        if (catalog[name] is not JsonObject table) catalog[name] = table = new JsonObject();
        return table;
    }
    public MxuiTypeDiscovery(IEnumerable<string> references, IEnumerable<string> sources, IEnumerable<string>? xamlSources = null, IEnumerable<string>? defines = null,
        IEnumerable<string>? analyzers = null, string? languageVersion = null, IEnumerable<string>? additionalFiles = null,
        IEnumerable<string>? analyzerConfigs = null, string? assemblyName = null, string? nullable = null, string? outputType = null, bool allowUnsafe = false,
        bool declarationsOnly = false)
    {
        var version = LanguageVersion.Default;
        if (!string.IsNullOrEmpty(languageVersion) && !LanguageVersionFacts.TryParse(languageVersion, out version))
            throw new FormatException("Invalid XAML discovery C# language version: " + languageVersion);
        var parseOptions = new CSharpParseOptions(version, preprocessorSymbols: defines ?? []);
        var metadata = references.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(Reference).ToArray();
        var trees = sources.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), parseOptions, path: path)).ToList();
        foreach (var path in xamlSources ?? [])
        {
            var root = XDocument.Load(path).Root;
            var name = root?.Attribute(Xaml + "Class")?.Value;
            if (name is null || root is null) continue;
            var dot = name.LastIndexOf('.');
            if (dot < 1 || !DrawingCssCompiler.IsValidQualifiedType(name)) continue;
            var ns = root.Name.NamespaceName;
            var baseType = ns.StartsWith("using:", StringComparison.Ordinal) ? ns[6..] + "." + root.Name.LocalName :
                root.Name.LocalName is "Window" or "UserControl" ? "MicroSugar.Mxui." + root.Name.LocalName :
                root.Name.LocalName == "DrawingUserControl" ? "MicroSugar.Mxui.DrawControls.DrawingUserControl" : null;
            if (baseType is not null) trees.Add(CSharpSyntaxTree.ParseText($"namespace {name[..dot]} {{ public partial class {name[(dot + 1)..]} : global::{baseType} {{ }} }}", parseOptions));
        }
        var kind = outputType?.ToLowerInvariant() switch { "exe" => OutputKind.ConsoleApplication, "winexe" => OutputKind.WindowsApplication, _ => OutputKind.DynamicallyLinkedLibrary };
        var nullableContext = nullable?.ToLowerInvariant() switch { "enable" => NullableContextOptions.Enable, "annotations" => NullableContextOptions.Annotations, "warnings" => NullableContextOptions.Warnings, _ => NullableContextOptions.Disable };
        compilation = CSharpCompilation.Create(string.IsNullOrEmpty(assemblyName) ? "MxuiDiscovery" : assemblyName, trees, metadata,
            new CSharpCompilationOptions(kind, allowUnsafe: allowUnsafe, nullableContextOptions: nullableContext));
        compilation = GenerateDiscoverySources(compilation, parseOptions, analyzers ?? [], additionalFiles ?? [], analyzerConfigs ?? []);
        if (declarationsOnly) return;
        // A failed restore can leave only project DLLs in ReferencePath. Roslyn then exposes
        // unreadable attribute constants, which must not become empty CSS functions/XML namespaces.
        foreach (var required in new[] { SpecialType.System_Object, SpecialType.System_String })
            if (compilation.GetSpecialType(required).TypeKind == TypeKind.Error)
                throw new FormatException("Incomplete XAML type-discovery references: cannot resolve " +
                    required + ". Restore the project dependencies and regenerate its mxui-types.txt context before compiling XAML.");
        Collect(compilation.Assembly.GlobalNamespace);
        foreach (var assembly in new[] { compilation.Assembly }.Concat(metadata.Select(reference => compilation.GetAssemblyOrModuleSymbol(reference)).OfType<IAssemblySymbol>()))
            {
                Collect(assembly.GlobalNamespace);
                foreach (var attribute in assembly.GetAttributes())
                    if (attribute.AttributeClass?.ToDisplayString() == "MicroSugar.Mxui.Markup.XmlnsDefinitionAttribute" &&
                        attribute.ConstructorArguments.Length == 2)
                    {
                        if (catalog["xmlnsDefinitions"] is not JsonArray definitions) catalog["xmlnsDefinitions"] = definitions = new JsonArray();
                        definitions.Add(new JsonObject { ["xmlNamespace"] = attribute.ConstructorArguments[0].Value?.ToString(),
                            ["clrNamespace"] = attribute.ConstructorArguments[1].Value?.ToString() });
                    }
            }
    }
    // Decoded reference metadata is reused by every discovery in this process (repeated page compiles, the language
    // server, tests). A changed file (size or write time) gets a fresh reference; nothing is held across processes.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (long Length, DateTime Written, MetadataReference Reference)> References =
        new(StringComparer.OrdinalIgnoreCase);
    private static MetadataReference Reference(string path)
    {
        var file = new FileInfo(path);
        if (References.TryGetValue(path, out var cached) && cached.Length == file.Length && cached.Written == file.LastWriteTimeUtc) return cached.Reference;
        var reference = MetadataReference.CreateFromFile(path);
        References[path] = (file.Length, file.LastWriteTimeUtc, reference);
        return reference;
    }
    // Include generated declarations too. A generator may legitimately change
    // the visible API in response to a method-body edit.
    internal static IEnumerable<string> Declarations(string context)
    {
        // This runs after every source edit, so it only parses: no reference metadata, no type catalog.
        var discovery = FromContext(context, declarationsOnly: true);
        yield return File.ReadAllText(context);
        foreach (var tree in discovery.compilation.SyntaxTrees)
        {
            var text = new System.Text.StringBuilder();
            foreach (var token in tree.GetRoot().DescendantTokens(node => !IsBody(node), descendIntoTrivia: false))
            {
                // Comments and layout do not matter. A nullable directive changes the types of the declarations after it.
                foreach (var trivia in token.LeadingTrivia)
                    if (trivia.IsKind(SyntaxKind.NullableDirectiveTrivia)) text.Append(trivia.ToString()).Append('\n');
                text.Append(token.Text).Append(' ');
            }
            yield return text.ToString();
        }
        static bool IsBody(SyntaxNode node) =>
            node is BlockSyntax or ArrowExpressionClauseSyntax &&
            node.Parent is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or PropertyDeclarationSyntax or IndexerDeclarationSyntax;
    }

    public static MxuiTypeDiscovery FromContext(string file) => FromContext(file, false);
    private static MxuiTypeDiscovery FromContext(string file, bool declarationsOnly)
    {
        var lines = File.ReadAllLines(file).Where(line => line.Length > 2).ToArray();
        var discovery = new MxuiTypeDiscovery(lines.Where(line => line.StartsWith("R|", StringComparison.Ordinal)).Select(line => line[2..]),
            lines.Where(line => line.StartsWith("S|", StringComparison.Ordinal)).Select(line => line[2..]),
            lines.Where(line => line.StartsWith("X|", StringComparison.Ordinal)).Select(line => line[2..]),
            lines.Where(line => line.StartsWith("D|", StringComparison.Ordinal)).Select(line => line[2..]),
            lines.Where(line => line.StartsWith("A|", StringComparison.Ordinal)).Select(line => line[2..])
                .Where(path => !declarationsOnly || !DependsOnDeclarationsOnly(path)),
            lines.FirstOrDefault(line => line.StartsWith("L|", StringComparison.Ordinal))?[2..],
            lines.Where(line => line.StartsWith("T|", StringComparison.Ordinal)).Select(line => line[2..]),
            lines.Where(line => line.StartsWith("C|", StringComparison.Ordinal)).Select(line => line[2..]),
            lines.FirstOrDefault(line => line.StartsWith("B|", StringComparison.Ordinal))?[2..],
            lines.FirstOrDefault(line => line.StartsWith("N|", StringComparison.Ordinal))?[2..],
            lines.FirstOrDefault(line => line.StartsWith("O|", StringComparison.Ordinal))?[2..],
            string.Equals(lines.FirstOrDefault(line => line.StartsWith("U|", StringComparison.Ordinal))?[2..], "true", StringComparison.OrdinalIgnoreCase), declarationsOnly);
        if (declarationsOnly) return discovery;
        foreach (var line in lines.Where(line => line.StartsWith("F|", StringComparison.Ordinal)))
        {
            var parts = line.Split('|');
            if (parts.Length != 4) throw new FormatException("Invalid XAML factory discovery context.");
            var root = XDocument.Load(parts[3]).Root;
            var result = root?.Name.LocalName switch
            {
                "ControlTemplate" => "MicroSugar.Mxui.DrawControls.DrawingControlTemplate",
                "DataTemplate" => "MicroSugar.Mxui.DrawControls.DrawingDataTemplate",
                "TreeDataTemplate" => "MicroSugar.Mxui.DrawControls.DrawingTreeDataTemplate",
                "ItemsPanelTemplate" => "MicroSugar.Mxui.DrawControls.DrawingItemsPanelTemplate",
                "ControlTheme" => "MicroSugar.Mxui.DrawControls.DrawingControlTheme",
                "Styles" => "MicroSugar.Mxui.DrawControls.DrawingStyleSheet",
                "ResourceDictionary" => "MicroSugar.Mxui.DrawControls.DrawingResourceDictionary",
                _ => null
            };
            if (result is not null) discovery.Table("resourceFactories")[parts[2]] = new JsonObject
                { ["type"] = "global::" + result, ["factory"] = "global::" + parts[1] + "." + parts[2] + ".Create" };
        }
        return discovery;
    }
    private void Collect(INamespaceSymbol ns)
    {
        foreach (var child in ns.GetNamespaceMembers()) Collect(child);
        foreach (var type in ns.GetTypeMembers())
            if (type.DeclaredAccessibility == Accessibility.Public && type.Arity == 0)
                types.TryAdd(type.ToDisplayString(), type);
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ITypeSymbol, string> FullNames = new();
    private static string Full(ITypeSymbol type) => FullNames.GetValue(type, static symbol => symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).TrimEnd('?'));
    // Display names are formatted once per symbol: the base catalog checks every referenced public type against a few
    // well-known framework bases, walking each base chain.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ITypeSymbol, string> DisplayNames = new();
    private static string Display(ITypeSymbol type) => DisplayNames.GetValue(type, static symbol => symbol.ToDisplayString());
    private static bool Is(ITypeSymbol type, string name) => Display(type).TrimEnd('?') == name;
    private static bool Derives(INamedTypeSymbol type, string name)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
            if (Is(current, name)) return true;
        return false;
    }
    private static IEnumerable<ISymbol> Members(INamedTypeSymbol type)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
            foreach (var member in current.GetMembers())
                if (member.DeclaredAccessibility == Accessibility.Public && names.Add(member.Name)) yield return member;
    }
    private static bool Nullable(ITypeSymbol type) => type.NullableAnnotation == NullableAnnotation.Annotated ||
        type is INamedTypeSymbol named && named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
    // An array exposes System.Array's public properties, not its collection interfaces'
    // explicit implementations. A type parameter has only the members of its constraints.
    internal static IEnumerable<INamedTypeSymbol> BindingOwners(ITypeSymbol type, Compilation compilation)
    {
        if (type is IArrayTypeSymbol)
        {
            yield return compilation.GetSpecialType(SpecialType.System_Array);
            yield break;
        }
        if (type is ITypeParameterSymbol parameter)
        {
            foreach (var constraint in parameter.ConstraintTypes)
                foreach (var owner in BindingOwners(constraint, compilation))
                    yield return owner;
        }
        if (type is INamedTypeSymbol named) yield return named;
        foreach (var contract in type.AllInterfaces) yield return contract;
    }

    private static ITypeSymbol Unwrap(ITypeSymbol type) => type is INamedTypeSymbol named &&
        named.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T ? named.TypeArguments[0] : type;
    private DrawingCssValueKind? Kind(ITypeSymbol type)
    {
        type = Unwrap(type);
        if (valueKinds.TryGetValue(Full(type), out var custom)) return custom;
        if (type is INamedTypeSymbol collection)
            foreach (var contract in collection.AllInterfaces.Prepend(collection))
                if (contract.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.IList<T>" && contract.TypeArguments.Length == 1)
                {
                    if (Is(contract.TypeArguments[0], "MicroSugar.Mxui.RowDefinition")) return DrawingCssValueKind.RowDefinitions;
                    if (Is(contract.TypeArguments[0], "MicroSugar.Mxui.ColumnDefinition")) return DrawingCssValueKind.ColumnDefinitions;
                }
        return type.ToDisplayString().TrimEnd('?') switch
        {
            "string" => DrawingCssValueKind.String, "double" => DrawingCssValueKind.Double,
            "decimal" => DrawingCssValueKind.Decimal, "System.DateTime" => DrawingCssValueKind.DateTime, "System.TimeSpan" => DrawingCssValueKind.TimeSpan, "System.Uri" => DrawingCssValueKind.Uri,
            "object" => DrawingCssValueKind.Object,
            "MicroSugar.Mxui.WindowInputRegion" or "MicroSugar.Mxui.DrawControls.DrawingTreeDataGridIndexPath" or "MicroSugar.Mxui.DrawControls.DrawingTreeDataGridCellIndex" or "MicroSugar.Mxui.DrawControls.DrawingTreeDataGridSource" or "MicroSugar.Mxui.DrawControls.DrawingTreeDataGridRows" or "MicroSugar.Mxui.DrawControls.DrawingTreeDataGridColumns" or "MicroSugar.Mxui.DrawControls.DrawingTreeDataGridElementFactory" or "MicroSugar.Mxui.DrawControls.DrawingTreeDataGridBinding" or "MicroSugar.Mxui.DrawControls.DrawingTreeDataGridSelectionModel" or "MicroSugar.Mxui.DrawControls.IDrawingTreeDataGridCellModel" => DiscoverReference((INamedTypeSymbol)type),
            "MicroSugar.Mxui.Imaging.ImageRequest" or "MicroSugar.Mxui.Rendering.DrawingImage" => DiscoverReference((INamedTypeSymbol)type),
            "System.Windows.Input.ICommand" => DrawingCssValueKind.Command,
            _ when type is INamedTypeSymbol command && command.AllInterfaces.Any(contract => Is(contract, "System.Windows.Input.ICommand"))
                => DrawingCssValueKind.Command,
            "int" => DrawingCssValueKind.Integer, "bool" => DrawingCssValueKind.Boolean, "char" => DrawingCssValueKind.Character,
            "MicroSugar.Mxui.Media.Color" => DrawingCssValueKind.Color,
            "MicroSugar.Mxui.Media.Brush" => DrawingCssValueKind.Brush,
            "MicroSugar.Mxui.ImageSource" => DrawingCssValueKind.ImageSource,
            "MicroSugar.Mxui.Typography.FontFamily" => DrawingCssValueKind.FontFamily,
            "MicroSugar.Mxui.Typography.FontWeight" => DrawingCssValueKind.FontWeight,
            "MicroSugar.Mxui.Typography.FontStyle" => DrawingCssValueKind.FontStyle,
            "MicroSugar.Mxui.Thickness" => DrawingCssValueKind.Thickness,
            "MicroSugar.Mxui.CornerRadius" => DrawingCssValueKind.CornerRadius,
            "MicroSugar.Mxui.GridLength" => DrawingCssValueKind.GridLength,
            "MicroSugar.Mxui.Orientation" => DrawingCssValueKind.Orientation,
            "MicroSugar.Mxui.HorizontalAlignment" => DrawingCssValueKind.HorizontalAlignment,
            "MicroSugar.Mxui.VerticalAlignment" => DrawingCssValueKind.VerticalAlignment,
            "MicroSugar.Mxui.Media.ImageStretch" => DrawingCssValueKind.ImageStretch,
            "MicroSugar.Mxui.Media.ImageSampling" => DrawingCssValueKind.ImageSampling,
            "MicroSugar.Mxui.Rendering.TextLayoutWrapping" => DrawingCssValueKind.TextLayoutWrapping,
            "MicroSugar.Mxui.Rendering.TextLayoutAlignment" => DrawingCssValueKind.TextLayoutAlignment,
            "MicroSugar.Mxui.Rendering.TextLayoutTrimming" => DrawingCssValueKind.TextLayoutTrimming,
            "MicroSugar.Mxui.Rendering.TextLayoutDirection" => DrawingCssValueKind.TextLayoutDirection,
            "MicroSugar.Mxui.DrawControls.DrawingPageTransition" => DrawingCssValueKind.PageTransition,
            "MicroSugar.Mxui.DrawControls.DrawingSlideNavigationTransitionEffect" => DrawingCssValueKind.SlideNavigationTransitionEffect,
            "MicroSugar.Mxui.Rendering.DrawingTransform" => DrawingCssValueKind.Transform,
            "MicroSugar.Mxui.Rendering.RelativePoint" => DrawingCssValueKind.RelativePoint,
            "MicroSugar.Mxui.Point" => DrawingCssValueKind.Point,
            "MicroSugar.Mxui.Size" => DrawingCssValueKind.Size,
            "MicroSugar.Mxui.Rendering.Transform" => DrawingCssValueKind.TransformSource,
            "MicroSugar.Mxui.Rendering.IDrawingEffectChain" => DrawingCssValueKind.Effects,
            "MicroSugar.Mxui.Rendering.DrawingBoxShadowCollection" => DrawingCssValueKind.BoxShadow,
            "MicroSugar.Mxui.DrawControls.IDrawingDataTemplate" => DrawingCssValueKind.DataTemplate,
            "MicroSugar.Mxui.DrawControls.IDrawingItemsPanelTemplate" => DrawingCssValueKind.ItemsPanelTemplate,
            "MicroSugar.Mxui.DrawControls.Transitions" => DrawingCssValueKind.Transitions,
            "MicroSugar.Mxui.DrawControls.CacheMode" or "MicroSugar.Mxui.DrawControls.BitmapCache" => DrawingCssValueKind.CacheMode,
            "MicroSugar.Mxui.DrawControls.DrawingControlTheme" or "MicroSugar.Mxui.DrawControls.IDrawingTemplate" => DrawingCssValueKind.Object,
            "System.Collections.IEnumerable" => DrawingCssValueKind.Object,
            _ when type is INamedTypeSymbol drawing && (Is(drawing, "MicroSugar.Mxui.DrawControls.IDrawingElement") ||
                drawing.AllInterfaces.Any(contract => Is(contract, "MicroSugar.Mxui.DrawControls.IDrawingElement"))) => DrawingCssValueKind.Object,
            _ when type is INamedTypeSymbol sequence && sequence.AllInterfaces.Any(contract => Is(contract, "System.Collections.IEnumerable"))
                => DrawingCssValueKind.Object,
            _ when type is INamedTypeSymbol { TypeKind: TypeKind.Enum, DeclaredAccessibility: Accessibility.Public } enumeration
                => DiscoverEnum(enumeration),
            _ => null
        };
    }
    // Binding/resource transport needs a CLR contract, not a CSS string parser.
    // Discover opaque public values from the actual property type instead of adding
    // every framework or third-party model to Kind's literal-grammar table.
    private DrawingCssValueKind? BindingKind(ITypeSymbol type)
    {
        if (Kind(type) is { } known) return known;
        type = Unwrap(type);
        if (type is IArrayTypeSymbol array && compilation.IsSymbolAccessibleWithin(array.ElementType, compilation.Assembly))
            return DrawingCssValueKind.Object;
        return type is INamedTypeSymbol named && !named.IsRefLikeType && !named.IsUnboundGenericType &&
            named.TypeKind is TypeKind.Class or TypeKind.Struct or TypeKind.Interface or TypeKind.Delegate &&
            compilation.IsSymbolAccessibleWithin(named, compilation.Assembly)
            ? DiscoverReference(named) : null;
    }
    private DrawingCssValueKind DiscoverEnum(INamedTypeSymbol type)
    {
        var table = Table("valueTypes");
        if (table.Count >= MaxValueContracts) throw new FormatException($"At most {MaxValueContracts} custom XAML value contracts are supported.");
        var id = 1000;
        while (table.ContainsKey(id.ToString(System.Globalization.CultureInfo.InvariantCulture)) || valueKinds.Values.Contains((DrawingCssValueKind)id)) id++;
        var kind = (DrawingCssValueKind)id;
        valueKinds[Full(type)] = kind;
        // Public enum members are a complete statically discoverable conversion contract.
        // No user annotation, symbol file, Enum.Parse or runtime reflection is needed.
        var spec = new JsonObject {
            ["type"] = Full(type), ["css"] = "mxui-enum-" + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(Full(type))).ToLowerInvariant(),
            ["valueType"] = true,
            ["xmlNames"] = new JsonArray("{using:" + type.ContainingNamespace.ToDisplayString() + "}" + type.Name),
            ["members"] = new JsonArray(type.GetMembers().OfType<IFieldSymbol>().Where(field => field.HasConstantValue)
                .Select(field => (JsonNode?)JsonValue.Create(field.Name)).ToArray())
        };
        if (type.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == "System.FlagsAttribute")) spec["flags"] = true;
        table[id.ToString(System.Globalization.CultureInfo.InvariantCulture)] = spec;
        return kind;
    }
    private DrawingCssValueKind DiscoverReference(INamedTypeSymbol type)
    {
        if (valueKinds.TryGetValue(Full(type), out var existing)) return existing;
        var table = Table("valueTypes");
        if (table.Count >= MaxValueContracts) throw new FormatException($"At most {MaxValueContracts} custom XAML value contracts are supported.");
        var id = 1000;
        while (table.ContainsKey(id.ToString(System.Globalization.CultureInfo.InvariantCulture)) || valueKinds.Values.Contains((DrawingCssValueKind)id)) id++;
        var kind = (DrawingCssValueKind)id; valueKinds[Full(type)] = kind;
        table[id.ToString(System.Globalization.CultureInfo.InvariantCulture)] = new JsonObject
        {
            ["type"] = Full(type), ["css"] = Is(type, "MicroSugar.Mxui.WindowInputRegion") ? "window-input-region" :
                "mxui-reference-" + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(Full(type))).ToLowerInvariant(),
            ["valueType"] = type.IsValueType, ["bindingOnly"] = true,
            ["xmlNames"] = new JsonArray("{using:" + type.ContainingNamespace.ToDisplayString() + "}" + type.Name)
        };
        if(Is(type,"MicroSugar.Mxui.DrawControls.DrawingTreeDataGridIndexPath")||Is(type,"MicroSugar.Mxui.DrawControls.DrawingTreeDataGridCellIndex"))
        {var spec=(JsonObject)table[id.ToString(System.Globalization.CultureInfo.InvariantCulture)]!;spec["bindingOnly"]=false;spec["factory"]="Parse";}
        return kind;
    }
    private INamedTypeSymbol Resolve(XElement element, string token)
    {
        if (token.StartsWith("{x:Type ", StringComparison.Ordinal) && token.EndsWith('}')) token = token[8..^1].Trim();
        var colon = token.IndexOf(':');
        var ns = colon < 0 ? element.GetDefaultNamespace().NamespaceName : element.GetNamespaceOfPrefix(token[..colon])?.NamespaceName;
        var name = colon < 0 ? token : token[(colon + 1)..];
        if (name == "String" && (ns == "using:System" || ns == Xaml.NamespaceName))
            return compilation.GetSpecialType(SpecialType.System_String);
        if (ns?.StartsWith("using:", StringComparison.Ordinal) == true)
            return types.TryGetValue(ns[6..] + "." + name, out var exact) ? exact :
                throw new FormatException($"Unknown XAML type '{ns[6..]}.{name}'.");
        if (catalog["xmlnsDefinitions"] is JsonArray definitions)
        {
            var mappedTypes = definitions.OfType<JsonObject>().Where(mapping => mapping["xmlNamespace"]?.GetValue<string>() == ns)
                .Select(mapping => types.GetValueOrDefault(mapping["clrNamespace"]!.GetValue<string>() + "." + name))
                .OfType<INamedTypeSymbol>().DistinctBy(type => Full(type)).ToArray();
            if (mappedTypes.Length == 1) return mappedTypes[0];
            if (mappedTypes.Length > 1) throw new FormatException($"Ambiguous XAML type '{token}'. Use an explicit using: namespace.");
        }
        var matches = types.Values.Where(type => type.Name == name).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : throw new FormatException($"Unknown or ambiguous XAML type '{token}'. Use an explicit using: namespace.");
    }
    public JsonObject Discover(XDocument? document = null, JsonObject? configured = null, IEnumerable<XDocument>? imports = null)
    {
        if (baseCatalog is not null)
        {
            catalog = (JsonObject)baseCatalog.DeepClone();
            valueKinds.Clear(); foreach (var pair in baseKinds!) valueKinds.Add(pair.Key, pair.Value);
            ambiguousNames.Clear(); foreach (var name in baseAmbiguousNames!) ambiguousNames.Add(name);
        }
        else BuildBaseCatalog();
        return DiscoverDocument(document, configured, imports);
    }

    internal JsonObject DiscoverDocument(XDocument? document, JsonObject? configured, IEnumerable<XDocument>? imports)
    {
        using var valueScope = DrawingClrValueScope.Enter(Table("valueTypes"));
        _assignments.Clear();
        var documents = new[] { document }.Concat(imports ?? []).OfType<XDocument>().ToArray();
        foreach (var input in documents) DiscoverMarkups(input);
        foreach (var root in documents.Select(input => input.Root).OfType<XElement>())
        {
            DiscoverAttachedUses(root);
            ResourceKeyTypes(root);
            Bindings(root, null, configured);
            DiscoverStaticUses(root, configured);
        }
        // The next discovery starts from a fresh clone of baseCatalog. This result
        // already has its own ownership; neither later calls nor callers mutate the base.
        return catalog;
    }
    // Types that can take part in the Mxui catalog (elements, MxObjects, converters, attached properties, factories): those
    // of the source and of assemblies that reference the Mxui core, directly or through another such assembly. Framework
    // and unrelated libraries cannot derive from or declare Mxui types. Order follows the type table.
    private List<INamedTypeSymbol>? related;
    private IReadOnlyList<INamedTypeSymbol> Related => related ??= ComputeRelated();
    private List<INamedTypeSymbol> ComputeRelated()
    {
        var core = compilation.GetTypeByMetadataName("MicroSugar.Mxui.MxObject")?.ContainingAssembly;
        if (core is null) return types.Values.ToList();
        var names = new HashSet<string>(StringComparer.Ordinal) { core.Identity.Name };
        var assemblies = compilation.SourceModule.ReferencedAssemblySymbols;
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var assembly in assemblies)
                if (!names.Contains(assembly.Identity.Name) && assembly.Modules.Any(module => module.ReferencedAssemblies.Any(reference => names.Contains(reference.Name))))
                { names.Add(assembly.Identity.Name); changed = true; }
        }
        return types.Values.Where(type => SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly) ||
            names.Contains(type.ContainingAssembly.Identity.Name)).ToList();
    }
    private void BuildBaseCatalog(bool freezeForBatch = false)
    {
        DiscoverValues();
        using var valueScope = DrawingClrValueScope.Enter(Table("valueTypes"));
        var related = new HashSet<INamedTypeSymbol>(Related, SymbolEqualityComparer.Default);
        foreach (var type in types.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value).Where(related.Contains))
        {
            Attached(type);
            // Generated containers may only be constructed by the items host. They are
            // still public selector targets. Do not put them in the object factory table.
            if (type.DeclaredAccessibility == Accessibility.Public &&
                Derives(type, "MicroSugar.Mxui.DrawControls.DrawingItemContainer"))
                RegisterType(type);
            foreach (var method in type.GetMembers("Create").OfType<IMethodSymbol>().Where(method => method.IsStatic &&
                method.DeclaredAccessibility == Accessibility.Public && method.Parameters.Length == 0))
                if (method.ReturnType.ToDisplayString() is "MicroSugar.Mxui.DrawControls.DrawingControlTemplate" or
                    "MicroSugar.Mxui.DrawControls.DrawingControlTheme" or "MicroSugar.Mxui.DrawControls.DrawingStyleSheet" or
                    "MicroSugar.Mxui.DrawControls.DrawingResourceDictionary" or "MicroSugar.Mxui.DrawControls.DrawingDataTemplate" or
                    "MicroSugar.Mxui.DrawControls.IDrawingDataTemplate" or "MicroSugar.Mxui.DrawControls.DrawingItemsPanelTemplate" or
                    "MicroSugar.Mxui.DrawControls.IDrawingItemsPanelTemplate")
                    Table("resourceFactories")[type.Name] = new JsonObject { ["type"] = Full(method.ReturnType), ["factory"] = Full(type) + ".Create" };
            if (type.IsAbstract || type.TypeKind != TypeKind.Class ||
                !type.InstanceConstructors.Any(ctor => ctor.DeclaredAccessibility == Accessibility.Public && ctor.Parameters.Length == 0) &&
                !Is(type, "MicroSugar.Mxui.Rendering.Hosting.DrawingContentView")) continue;
            if (type.DeclaredAccessibility == Accessibility.Public && type.AllInterfaces.Any(contract => Is(contract, "MicroSugar.Mxui.Data.IValueConverter")))
            {
                var members = new JsonObject();
                foreach (var property in Members(type).OfType<IPropertySymbol>().Where(property => !property.IsStatic &&
                             !property.IsIndexer && property.SetMethod?.DeclaredAccessibility == Accessibility.Public))
                    if (Is(property.Type, "MicroSugar.Mxui.Data.IValueConverter"))
                        members[property.Name] = new JsonObject { ["converter"] = true };
                    else if (Kind(property.Type) is { } kind)
                        members[property.Name] = new JsonObject { ["kind"] = (int)kind, ["nullable"] = Nullable(property.Type) };
                var converter = new JsonObject { ["type"] = Full(type), ["properties"] = members };
                Table("converterTypes")["{using:" + type.ContainingNamespace.ToDisplayString() + "}" + type.Name] = converter;
                if (catalog["xmlnsDefinitions"] is JsonArray definitions)
                    foreach (var definition in definitions.OfType<JsonObject>().Where(definition =>
                        definition["clrNamespace"]?.GetValue<string>() == type.ContainingNamespace.ToDisplayString()))
                        Table("converterTypes")["{" + definition["xmlNamespace"]!.GetValue<string>() + "}" + type.Name] = converter.DeepClone();
            }
            if (type.DeclaredAccessibility == Accessibility.Public &&
                type.ContainingNamespace.ToDisplayString() != "MicroSugar.Mxui.DrawControls" &&
                Derives(type, "MicroSugar.Mxui.DrawControls.TransitionBase"))
            {
                DiscoverCustomTransition(type);
            }
            if (Derives(type, "MicroSugar.Mxui.DrawControls.DrawingElement")) Drawing(type);
            else if (Derives(type, "MicroSugar.Mxui.DrawControls.DrawingDataGridColumn") || Derives(type, "MicroSugar.Mxui.DrawControls.DrawingTreeDataGridColumn")) Drawing(type);
            else if (Derives(type, "MicroSugar.Mxui.MxObject")) Native(type);
        }
        baseCatalog = freezeForBatch ? catalog : (JsonObject)catalog.DeepClone();
        baseKinds = new(valueKinds, StringComparer.Ordinal); baseAmbiguousNames = ambiguousNames.ToArray();
    }
    private void DiscoverCustomTransition(INamedTypeSymbol type)
    {
        DrawingCssValueKind? valueKind = null;
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.OriginalDefinition.ToDisplayString() == "MicroSugar.Mxui.DrawControls.Transition<T>" &&
                current.TypeArguments.Length == 1)
            {
                valueKind = Kind(current.TypeArguments[0]);
                break;
            }
        }
        if (valueKind is not { } resolvedKind) return;

        var props = new JsonObject();
        foreach (var member in Members(type).OfType<IPropertySymbol>())
        {
            if (member.IsStatic || member.IsIndexer || member.DeclaredAccessibility != Accessibility.Public ||
                member.SetMethod is null || member.SetMethod.DeclaredAccessibility != Accessibility.Public)
                continue;
            if (member.Name is "Property" or "Duration" or "Delay" or "Easing" or "EasingFunction" or "DurationResourceKey")
                continue;
            if (props.ContainsKey(member.Name)) continue;

            var pt = member.Type;
            if (pt.SpecialType == SpecialType.System_Double)
                props[member.Name] = new JsonObject { ["kind"] = "Double" };
            else if (pt.SpecialType == SpecialType.System_Int32)
                props[member.Name] = new JsonObject { ["kind"] = "Int32" };
            else if (pt.SpecialType == SpecialType.System_Boolean)
                props[member.Name] = new JsonObject { ["kind"] = "Boolean" };
            else if (pt.SpecialType == SpecialType.System_String)
                props[member.Name] = new JsonObject { ["kind"] = "String" };
            else if (pt.ToDisplayString() == "System.TimeSpan")
                props[member.Name] = new JsonObject { ["kind"] = "TimeSpan" };
            else if (pt.TypeKind == TypeKind.Enum && pt is INamedTypeSymbol enumType && enumType.DeclaredAccessibility == Accessibility.Public)
            {
                var enumMembers = new JsonArray(enumType.GetMembers().OfType<IFieldSymbol>()
                    .Where(f => f.HasConstantValue && f.DeclaredAccessibility == Accessibility.Public)
                    .Select(f => (JsonNode?)JsonValue.Create(f.Name)).ToArray());
                props[member.Name] = new JsonObject
                {
                    ["kind"] = "Enum",
                    ["enumType"] = Full(enumType),
                    ["members"] = enumMembers
                };
            }
        }

        var entry = new JsonObject
        {
            ["type"] = Full(type),
            ["valueKind"] = resolvedKind.ToString(),
            ["properties"] = props
        };
        Table("transitionTypes")["{using:" + type.ContainingNamespace.ToDisplayString() + "}" + type.Name] = entry;
        if (catalog["xmlnsDefinitions"] is JsonArray definitions)
            foreach (var definition in definitions.OfType<JsonObject>().Where(definition =>
                definition["clrNamespace"]?.GetValue<string>() == type.ContainingNamespace.ToDisplayString()))
                Table("transitionTypes")["{" + definition["xmlNamespace"]!.GetValue<string>() + "}" + type.Name] = (JsonObject)entry.DeepClone();
    }

    private void DiscoverStaticUses(XElement root, JsonObject? configured)
    {
            foreach (var element in root.DescendantsAndSelf())
            foreach (var expression in element.Attributes().Select(attribute => (Value: attribute.Value, Set: (Action<string>)(value => attribute.Value = value)))
                .Concat(element.HasElements ? [] : new[] { (Value: element.Value, Set: (Action<string>)(value => element.Value = value)) }))
            {
              var text = expression.Value;
              foreach (Match match in Regex.Matches(expression.Value, @"\{x:Static\s+([^{}\s]+)\}"))
              {
                var alias = match.Groups[1].Value;
                if (configured?["staticMembers"] is JsonObject knownMembers && knownMembers.ContainsKey(alias)) continue;
                var dot = alias.LastIndexOf('.');
                if (dot < 1) continue;
                var owner = alias[..dot] is "StringConverters" or "ObjectConverters" or "BoolConverters"
                    ? compilation.GetTypeByMetadataName("MicroSugar.Mxui.Data." + alias[..dot]) ?? Resolve(element, alias[..dot])
                    : Resolve(element, alias[..dot]);
                var member = owner.GetMembers(alias[(dot + 1)..]).FirstOrDefault(member => member.IsStatic && member.DeclaredAccessibility == Accessibility.Public &&
                    (member is IFieldSymbol || member is IPropertySymbol { GetMethod.DeclaredAccessibility: Accessibility.Public }));
                var memberType = member is IPropertySymbol property ? property.Type : member is IFieldSymbol field ? field.Type : null;
                if (memberType is null)
                    throw new FormatException(owner.GetMembers(alias[(dot + 1)..]).Length == 0
                        ? $"Unknown x:Static member '{alias}'."
                        : $"'{alias}' must be a public static field or a publicly readable static property.");
                if (element.Attribute("Converter")?.Value == match.Value || Regex.IsMatch(expression.Value[..match.Index], @"Converter\s*=\s*$"))
                {
                    var required = element.Name.LocalName == "MultiBinding" ? "IMultiValueConverter" : "IValueConverter";
                    var contract = compilation.GetTypeByMetadataName("MicroSugar.Mxui.Data." + required);
                    if (!SymbolEqualityComparer.Default.Equals(memberType, contract) &&
                        !memberType.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, contract)))
                        throw new FormatException($"Static converter '{alias}' must implement {required}.");
                }
                var kind = Kind(memberType) ?? DrawingCssValueKind.Object;
                var entry = new JsonObject { ["type"] = Full(owner), ["member"] = member!.Name, ["kind"] = kind.ToString() };
                var scopedAlias = alias;
                if (Table("staticMembers")[alias] is { } previous && !JsonNode.DeepEquals(previous, entry))
                {
                    scopedAlias = "MxuiStatic" + Table("staticMembers").Count;
                    text = text.Replace(match.Value, "{x:Static " + scopedAlias + "}", StringComparison.Ordinal);
                }
                Table("staticMembers")[scopedAlias] = entry;
              }
              if (text != expression.Value) expression.Set(text);
            }
    }
    // An attribute class that cannot be resolved - its assembly is missing from the discovery context -
    // still reports its full metadata name through ToDisplayString() but exposes no constructor arguments.
    // Such an attribute carries no readable contract, so it is not a declaration; reading it anyway would
    // crash the compiler before the missing reference can be reported. Both shipped constructors take the
    // CSS function, so a real declaration never has zero arguments.
    private static bool ValueContract(AttributeData attribute) => attribute.ConstructorArguments.Length > 0 &&
        attribute.AttributeClass?.ToDisplayString() is
            "MicroSugar.Mxui.Markup.XamlValueAttribute" or "MicroSugar.Mxui.Markup.XamlCollectionAttribute";
    private void DiscoverValues()
    {
        var declared = types.Values.Where(type => type.GetAttributes().Any(ValueContract))
            .OrderBy(Full, StringComparer.Ordinal).ToArray();
        if (declared.Length > MaxValueContracts) throw new FormatException($"At most {MaxValueContracts} custom XAML value contracts are supported.");
        for (var index = 0; index < declared.Length; index++) valueKinds[Full(declared[index])] = (DrawingCssValueKind)(1000 + index);
        foreach (var type in declared)
        {
            var attributes = type.GetAttributes().Where(ValueContract).ToArray();
            if (attributes.Length != 1 || type.IsAbstract || type.IsStatic || type.IsRefLikeType || type.TypeKind is not (TypeKind.Class or TypeKind.Struct or TypeKind.Enum) ||
                Derives(type, "MicroSugar.Mxui.DrawControls.DrawingElement") || Derives(type, "MicroSugar.Mxui.MxObject"))
                throw new FormatException($"Invalid XAML value contract on '{Full(type)}'.");
            var attribute = attributes[0];
            var css = attribute.ConstructorArguments[0].Value?.ToString() ?? "";
            if (!DrawingClrValueScope.ValidFunction(css)) throw new FormatException($"Invalid or reserved CSS value function '{css}'.");
            var names = new JsonArray("{using:" + type.ContainingNamespace.ToDisplayString() + "}" + type.Name);
            if (catalog["xmlnsDefinitions"] is JsonArray definitions)
                foreach (var definition in definitions.OfType<JsonObject>().Where(definition => definition["clrNamespace"]?.GetValue<string>() == type.ContainingNamespace.ToDisplayString()))
                    names.Add("{" + definition["xmlNamespace"]!.GetValue<string>() + "}" + type.Name);
            var spec = new JsonObject { ["type"] = Full(type), ["css"] = css, ["valueType"] = type.IsValueType, ["xmlNames"] = names };
            var constructors = type.GetMembers().OfType<IMethodSymbol>().Where(method => method.GetAttributes().Any(a =>
                a.AttributeClass?.ToDisplayString() == "MicroSugar.Mxui.Markup.XamlConstructorAttribute")).ToArray();
            if (constructors.Length > 0 && (constructors.Length != 1 || type.TypeKind == TypeKind.Enum || attribute.AttributeClass!.Name == "XamlCollectionAttribute"))
                throw new FormatException($"XamlConstructor on '{Full(type)}' must select exactly one constructor or factory; enums and collections cannot select one.");
            if (attribute.AttributeClass!.Name == "XamlCollectionAttribute")
            {
                var contracts = type.AllInterfaces.Where(iface => iface.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.IList<T>").ToArray();
                if (type.TypeKind != TypeKind.Class || contracts.Length != 1 || Kind(contracts[0].TypeArguments[0]) is not { } element ||
                    !type.InstanceConstructors.Any(ctor => ctor.DeclaredAccessibility == Accessibility.Public && ctor.Parameters.Length == 0) ||
                    !Members(type).OfType<IMethodSymbol>().Any(method => method.Name == "Add" && !method.IsStatic && !method.IsGenericMethod && method.ReturnsVoid &&
                        method.Parameters.Length == 1 && method.Parameters[0].RefKind == RefKind.None && SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, contracts[0].TypeArguments[0])))
                    throw new FormatException($"XAML collection '{Full(type)}' requires one supported IList<T>, a public constructor and void Add(T).");
                if (valueKinds.ContainsKey(Full(contracts[0].TypeArguments[0])) && declared.Any(other => SymbolEqualityComparer.Default.Equals(other, contracts[0].TypeArguments[0]) &&
                    other.GetAttributes().Any(a => a.AttributeClass?.Name == "XamlCollectionAttribute")))
                    throw new FormatException("Nested custom collections are not supported.");
                spec["elementKind"] = element.ToString();
            }
            else if (type.TypeKind == TypeKind.Enum)
            {
                spec["members"] = new JsonArray(type.GetMembers().OfType<IFieldSymbol>().Where(field => field.HasConstantValue)
                    .Select(field => (JsonNode?)JsonValue.Create(field.Name)).ToArray());
                if (type.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == "System.FlagsAttribute"))
                    spec["flags"] = true;
            }
            else if (constructors.Length == 1)
            {
                var method = constructors[0];
                var constructor = method.MethodKind == MethodKind.Constructor && !method.IsStatic;
                if (method.DeclaredAccessibility != Accessibility.Public || method.IsGenericMethod || method.IsVararg ||
                    method.ReturnsByRef || method.ReturnsByRefReadonly || method.Parameters.Length > 16 ||
                    (!constructor && (method.MethodKind != MethodKind.Ordinary || !method.IsStatic ||
                        !DrawingCssCompiler.IsValidIdentifier(method.Name) || !SymbolEqualityComparer.Default.Equals(method.ReturnType, type) ||
                        method.ReturnType.NullableAnnotation == NullableAnnotation.Annotated)))
                    throw new FormatException($"Invalid XamlConstructor on '{Full(type)}': select a public constructor or static factory returning the exact non-null type, with at most 16 parameters.");
                var arguments = new JsonArray();
                var argumentNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var parameter in method.Parameters)
                {
                    if (!argumentNames.Add(parameter.Name)) throw new FormatException($"Ambiguous XamlConstructor parameter names on '{Full(type)}'.");
                    var parameterType = Unwrap(parameter.Type);
                    var kind = Kind(parameter.Type);
                    if (parameter.RefKind != RefKind.None || parameter.IsParams || parameter.IsOptional || kind is null ||
                        !(parameterType.SpecialType is SpecialType.System_String or SpecialType.System_Int32 or SpecialType.System_Double or SpecialType.System_Boolean ||
                          parameterType.TypeKind == TypeKind.Enum || DrawingCssCompiler.ConstructorArgumentFunction(kind.Value) is not null))
                        throw new FormatException($"Unsupported XamlConstructor parameter '{parameter.Name}' on '{Full(type)}'; use a supported scalar, enum or shared framework value, without optional/params/ref parameters.");
                    arguments.Add(new JsonObject { ["name"] = parameter.Name, ["kind"] = kind.Value.ToString(), ["nullable"] = Nullable(parameter.Type) });
                }
                spec["constructor"] = constructor;
                if (!constructor) spec["factory"] = method.Name;
                spec["arguments"] = arguments;
            }
            else
            {
                var factory = attribute.ConstructorArguments[1].Value?.ToString() ?? "Parse";
                var methods = type.GetMembers(factory).OfType<IMethodSymbol>().Where(method => method.DeclaredAccessibility == Accessibility.Public &&
                    method.IsStatic && !method.IsGenericMethod && method.Parameters.Length == 1 && method.Parameters[0].RefKind == RefKind.None &&
                    method.Parameters[0].Type.SpecialType == SpecialType.System_String && SymbolEqualityComparer.Default.Equals(method.ReturnType, type) &&
                    method.ReturnType.NullableAnnotation != NullableAnnotation.Annotated).ToArray();
                if (!DrawingCssCompiler.IsValidIdentifier(factory) || methods.Length != 1)
                    throw new FormatException($"XAML value '{Full(type)}' requires public static {type.Name} {factory}(string).");
                spec["factory"] = factory;
            }
            Table("valueTypes")[valueKinds[Full(type)].ToString()] = spec;
        }
    }
    private void RegisterType(INamedTypeSymbol type)
    {
        var table = Table("types");
        var name = type.Name;
        if (table[name] is JsonValue previous && previous.GetValue<string>() != Full(type))
        {
            table.Remove(name);
            Table("objects").Remove(name);
            Table("nativeObjects").Remove(name);
            ambiguousNames.Add(name);
        }
        else if (!ambiguousNames.Contains(name)) table[name] = Full(type);
        table["{using:" + type.ContainingNamespace.ToDisplayString() + "}" + type.Name] = Full(type);
    }
    private static bool HasExplicitContentProperty(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
            if (current.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() ==
                "MicroSugar.Mxui.Markup.ContentPropertyAttribute" && attribute.ConstructorArguments.Length == 1)) return true;
        return false;
    }
    private string Content(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
            foreach (var attribute in current.GetAttributes())
                if (attribute.AttributeClass?.ToDisplayString() == "MicroSugar.Mxui.Markup.ContentPropertyAttribute" && attribute.ConstructorArguments.Length == 1)
                    return attribute.ConstructorArguments[0].Value?.ToString() ?? "";
        var members = Members(type).OfType<IPropertySymbol>().Where(property => !property.IsIndexer).ToArray();
        return members.Any(member => member.Name == "Children") ? "Children" :
            members.Any(member => member.Name == "Content") ? "Content" : "";
    }
    // [XamlKeywords(Auto = ..., Unlimited = ...)] on a BindableProperty field: "Auto,Unlimited" (XamlKeywordValue member names).
    private static string? Keywords(IFieldSymbol field)
    {
        var attribute = field.GetAttributes().FirstOrDefault(candidate => candidate.AttributeClass?.ToDisplayString() == "MicroSugar.Mxui.Data.XamlKeywordsAttribute");
        if (attribute is null) return null;
        string Name(string member) => attribute.NamedArguments.FirstOrDefault(argument => argument.Key == member).Value.Value is int value && value is >= 0 and < 6
            ? new[] { "Invalid", "Zero", "NaN", "Null", "Unset", "PositiveInfinity" }[value] : "Invalid";
        return Name("Auto") + "," + Name("Unlimited");
    }
    private static bool IsUntyped(IFieldSymbol field)
        => field.Type is INamedTypeSymbol { Name: "BindableProperty", TypeArguments.Length: 0 } && Is(field.Type, "MicroSugar.Mxui.Data.BindableProperty");
    private static string UntypedMessage(string subject, IFieldSymbol field, ITypeSymbol owner, ITypeSymbol value)
        => $"{subject} is declared by an untyped field. Declare '{field.ContainingType.Name}.{field.Name}' as BindableProperty<" +
           $"{owner.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}, {value.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}>.";
    private void Attached(INamedTypeSymbol type)
    {
        foreach (var field in type.GetMembers().OfType<IFieldSymbol>().Where(field => field.IsStatic && field.DeclaredAccessibility == Accessibility.Public && field.Name.EndsWith("Property", StringComparison.Ordinal)))
        {
            if (IsUntyped(field))
            {
                // Only an attached property has a public static getter; the field alone may belong to an ordinary property.
                var attachedName = field.Name[..^8];
                if (type.GetMembers("Get" + attachedName).OfType<IMethodSymbol>().FirstOrDefault(method => method.IsStatic &&
                    method.DeclaredAccessibility == Accessibility.Public && method.Parameters.Length == 1) is not { } accessor) continue;
                var message = UntypedMessage($"Attached property '{type.Name}.{attachedName}'", field, accessor.Parameters[0].Type, accessor.ReturnType);
                Table("untypedProperties")["{using:" + type.ContainingNamespace.ToDisplayString() + "}" + type.Name + "." + attachedName] = message;
                Table("untypedProperties").TryAdd(type.Name + "." + attachedName, message);
                continue;
            }
            if (field.Type is not INamedTypeSymbol generic || generic.Name != "BindableProperty" || generic.TypeArguments.Length != 2 ||
                generic.TypeArguments[0] is not INamedTypeSymbol owner || BindingKind(generic.TypeArguments[1]) is not { } kind) continue;
            var name = field.Name[..^8];
            // Public Get/Set methods describe the attached-property contract in source and referenced assemblies alike.
            var getter = type.GetMembers("Get" + name).OfType<IMethodSymbol>().Any(method => method.IsStatic && method.DeclaredAccessibility == Accessibility.Public &&
                method.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, owner) && SymbolEqualityComparer.Default.Equals(method.ReturnType, generic.TypeArguments[1]));
            var setter = type.GetMembers("Set" + name).OfType<IMethodSymbol>().Any(method => method.IsStatic && method.DeclaredAccessibility == Accessibility.Public &&
                method.Parameters.Length == 2 && SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, owner) && SymbolEqualityComparer.Default.Equals(method.Parameters[1].Type, generic.TypeArguments[1]));
            if (!getter) continue;
            // A getter-only attached property can be observed in selectors, never assigned.
            if (!setter)
            {
                var readOnly = new JsonObject { ["field"] = Full(type) + "." + field.Name, ["kind"] = kind.ToString(), ["readOnly"] = true };
                Table("properties").TryAdd(type.Name + "." + name, readOnly);
                continue;
            }
            var targets = new JsonArray(Related.Where(candidate =>
                (Derives(candidate, "MicroSugar.Mxui.DrawControls.DrawingElement") || Derives(candidate, "MicroSugar.Mxui.MxObject")) &&
                (Derives(candidate, owner.ToDisplayString()) || candidate.AllInterfaces.Any(iface => SymbolEqualityComparer.Default.Equals(iface, owner))))
                .Select(candidate => candidate.Name).Distinct().Select(target => (JsonNode?)JsonValue.Create(target)).ToArray());
            var property = new JsonObject { ["field"] = Full(type) + "." + field.Name, ["kind"] = kind.ToString() };
            if (Keywords(field) is { } attachedKeywords) property["keywords"] = attachedKeywords;
            if (DrawingCssCompiler.IsNullableKind(kind)) property["nullable"] = Nullable(generic.TypeArguments[1]);
            var entry = (JsonObject)property.DeepClone(); entry["targets"] = targets;
            var full = "{using:" + type.ContainingNamespace.ToDisplayString() + "}" + type.Name + "." + name;
            Table("attachedProperties")[full] = entry;
            Table("properties")[full] = property;
            var shortName = type.Name + "." + name;
            if (!Table("attachedProperties").ContainsKey(shortName))
            { Table("attachedProperties")[shortName] = entry.DeepClone(); Table("properties")[shortName] = property.DeepClone(); }
        }
    }
    // Per-document conversion symbols share the converter lookup used by every binding site.
    // Only pairs that occur in markup are classified. No scan of the type cross product.
    private readonly Dictionary<(string, string), string> _assignments = new();

    private string? RegisterAssignment(ITypeSymbol source, ITypeSymbol destination)
    {
        if (SymbolEqualityComparer.Default.Equals(source, destination)) return null;
        var pair = (source.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            destination.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
        if (_assignments.TryGetValue(pair, out var existing)) return existing;
        var from = Unwrap(source);
        var to = Unwrap(destination);
        var conversion = compilation.ClassifyConversion(from, to);
        var kind = conversion switch
        {
            { IsUserDefined: true } => "Incompatible",
            { IsIdentity: true } or { IsBoxing: true } or { IsUnboxing: true } or { IsReference: true } => "Assignable",
            { IsNumeric: true, IsImplicit: true } => "Widen",
            _ => "Incompatible"
        };
        var table = Table("bindingConverters");
        var key = "__mxuiAssignment" + table.Count;
        table[key] = new JsonObject { ["assignment"] = kind, ["source"] = pair.Item1, ["destination"] = pair.Item2 };
        _assignments.Add(pair, key);
        return key;
    }

    private ITypeSymbol? IdentityTarget(INamedTypeSymbol control, string name)
    {
        if (Table("attachedProperties")[name]?["field"]?.GetValue<string>() is { } fieldName)
        {
            // Discovery has already rewritten the namespace prefix into a per-document alias.
            var dot = fieldName.LastIndexOf('.');
            if (dot <= 0) return null;
            var owner = compilation.GetTypeByMetadataName(fieldName[..dot].Replace("global::", ""));
            return owner?.GetMembers(fieldName[(dot + 1)..]).OfType<IFieldSymbol>().FirstOrDefault()?.Type
                is INamedTypeSymbol { Name: "BindableProperty", TypeArguments.Length: 2 } field ? field.TypeArguments[1] : null;
        }
        return Members(control).OfType<IPropertySymbol>().FirstOrDefault(p => p.Name == name && !p.IsStatic)?.Type;
    }

    // Canonicalize before looking up bindings and emitting code. Never add aliases
    // to a shared catalog: TextPresenter is valid only inside a text box template.
    private void NormalizeDrawingNames(XElement element)
    {
        const string drawing = "MicroSugar.Mxui.DrawControls.";
        if (element.Name.LocalName is "TextPresenter" or "DrawingTextPresenter" &&
            element.Name.NamespaceName is "using:MicroSugar.Mxui.DrawControls" or "urn:mxui:drawing" or
                "urn:mxui:drawing-template" or "http://www.microsugar.com/mxui" &&
            element.Ancestors().FirstOrDefault(e => e.Name.LocalName is "ControlTemplate" or "DataTemplate") is { Name.LocalName: "ControlTemplate" } &&
            BindingTarget(element, templateOwner: true) is { } target && Derives(target, drawing + "DrawingTextBox"))
            element.Name = XName.Get("DrawingTextBoxPresenter", "using:MicroSugar.Mxui.DrawControls");

        INamedTypeSymbol? owner = null;
        for (var current = element.FirstAttribute; current is not null; )
        {
            var attribute = current;
            current = current.NextAttribute;
            if (attribute.IsNamespaceDeclaration || attribute.Name.NamespaceName is not ("" or "using:MicroSugar.Mxui.DrawControls")) continue;
            bool setter = attribute.Name == "Property" && element.Name.LocalName == "Setter";
            var name = setter ? attribute.Value.Trim() : attribute.Name.LocalName;
            if (setter && name.Contains(':'))
            {
                var colon = name.IndexOf(':');
                if (colon == 0 || element.GetNamespaceOfPrefix(name[..colon])?.NamespaceName != "using:MicroSugar.Mxui.DrawControls") continue;
                name = name[(colon + 1)..];
            }
            var dot = name.IndexOf('.');
            var property = dot < 0 ? name : name[(dot + 1)..];
            if (property is not ("FontSize" or "FontFamily" or "FontWeight" or "FontStyle" or "AllowAutoHide" or "TextWrapping" or "TextTrimming")) continue;
            if (dot < 0 && property.StartsWith("Font", StringComparison.Ordinal)) continue;
            var prefix = dot < 0 ? "" : name[..dot];
            try
            {
                owner ??= setter ? BindingTarget(element) :
                    Resolve(element, element.GetPrefixOfNamespace(element.Name.Namespace) is { Length: > 0 } ns
                        ? ns + ":" + element.Name.LocalName : element.Name.LocalName);
            }
            catch (FormatException) { continue; }
            if (owner is null || !Derives(owner, drawing + "DrawingElement")) continue;
            var canonical = (prefix, property) switch
            {
                ("TextElement" or "DrawingTextElement", "FontSize" or "FontFamily" or "FontWeight" or "FontStyle") => property,
                ("ScrollViewer" or "DrawingScrollViewer", "AllowAutoHide") => "DrawingScrollViewer.AutoHideScrollBars",
                ("", "AllowAutoHide") when Derives(owner, drawing + "DrawingScrollViewer") => "AutoHideScrollBars",
                ("" or "TextBlock" or "DrawingTextBlock", "TextWrapping" or "TextTrimming")
                    when Derives(owner, drawing + "DrawingTextBlock") => property[4..],
                _ => null
            };
            if (canonical is null) continue;
            if (setter) { attribute.Value = canonical; continue; }
            if (element.Attribute(canonical) is not null)
                throw new FormatException($"Duplicate XAML property: '{canonical}'.");
            attribute.Remove();
            element.Add(new XAttribute(canonical, attribute.Value));
        }
    }

    private void DiscoverAttachedUses(XElement root)
    {
        void Alias(XElement element, string token)
        {
            var dot = token.LastIndexOf('.');
            if (dot < 1) return;
            INamedTypeSymbol helper;
            try { helper = Resolve(element, token[..dot]); } catch (FormatException) { return; }
            var full = "{using:" + helper.ContainingNamespace.ToDisplayString() + "}" + helper.Name + token[dot..];
            if (Table("attachedProperties")[full] is not JsonObject entry) return;
            if (Table("attachedProperties")[token] is { } previous && !JsonNode.DeepEquals(previous, entry))
                throw new FormatException("Ambiguous attached property: " + token);
            Table("attachedProperties")[token] = entry.DeepClone();
            var property = (JsonObject)entry.DeepClone(); property.Remove("targets"); Table("properties")[token] = property;
        }
        foreach (var element in root.DescendantsAndSelf())
        {
            NormalizeDrawingNames(element);
            foreach (var attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration).ToArray())
            {
                if (attribute.Name.Namespace != XNamespace.None && attribute.Name.LocalName.Contains('.') && element.GetPrefixOfNamespace(attribute.Name.Namespace) is { } prefix)
                {
                    var token = prefix + ":" + attribute.Name.LocalName; Alias(element, token);
                    if (Table("attachedProperties")[token] is { } entry)
                    {
                        var generated = "MxuiAttached" + Table("attachedProperties").Count + "." + attribute.Name.LocalName.Split('.').Last();
                        Table("attachedProperties")[generated] = entry.DeepClone();
                        var property = (JsonObject)entry.DeepClone(); property.Remove("targets"); Table("properties")[generated] = property;
                        attribute.Remove(); element.Add(new XAttribute(generated, attribute.Value));
                    }
                }
                if (attribute.Name.LocalName == "Property") Alias(element, attribute.Value.Trim());
                foreach (Match match in Regex.Matches(attribute.Value, @"\{TemplateBinding\s+([^{},\s]+)")) Alias(element, match.Groups[1].Value);
                if (attribute.Name.LocalName == "Selector")
                    foreach (Match match in Regex.Matches(attribute.Value, @"\[\s*\(([^)]+)\)\s*=")) Alias(element, match.Groups[1].Value.Replace('|', ':'));
            }
        }
    }
    private void Untyped(INamedTypeSymbol type, IFieldSymbol field, IPropertySymbol? member)
    {
        if (member?.GetMethod?.DeclaredAccessibility != Accessibility.Public) return;
        Table("untypedProperties")[Full(type) + "." + member.Name] =
            UntypedMessage($"Property '{member.Name}' on '{type.Name}'", field, field.ContainingType, member.Type);
    }
    // Converter and transition properties are assigned in object initializers.
    // Controls and binding sources are written after construction, even for required members.
    private static bool CanWriteAfterConstruction(IPropertySymbol? property) =>
        property?.SetMethod is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false };

    private void Drawing(INamedTypeSymbol type)
    {
        // One member walk per type: fields and the property behind each are looked up, not re-enumerated per field.
        var members = Members(type).ToArray();
        var propertiesByName = new Dictionary<string, IPropertySymbol>(StringComparer.Ordinal);
        foreach (var property in members.OfType<IPropertySymbol>()) propertiesByName.TryAdd(property.Name, property);
        RegisterType(type);
        var allowed = new List<string>();
        foreach (var field in members.OfType<IFieldSymbol>().Where(field => field.IsStatic && field.Name.EndsWith("Property", StringComparison.Ordinal)))
        {
            if (IsUntyped(field)) { Untyped(type, field, propertiesByName.GetValueOrDefault(field.Name[..^8])); continue; }
            if (field.Type is not INamedTypeSymbol generic || generic.Name != "BindableProperty" || generic.TypeArguments.Length != 2) continue;
            var kind = BindingKind(generic.TypeArguments[1]);
            if (kind is null) continue;
            var name = field.Name[..^8];
            var member = propertiesByName.GetValueOrDefault(name);
            if (member?.GetMethod?.DeclaredAccessibility != Accessibility.Public) continue;
            var readOnly = !CanWriteAfterConstruction(member);
            var alias = Regex.Replace(name, "([a-z])([A-Z])", "$1-$2").ToLowerInvariant();
            foreach (var key in new[] { name, alias }.Distinct(StringComparer.Ordinal))
            {
                allowed.Add(key);
                var properties = Table("properties");
                if (properties[key] is not JsonObject entry)
                    properties[key] = entry = new JsonObject { ["field"] = "", ["kind"] = kind.ToString(), ["owners"] = new JsonObject() };
                // Third-party controls may use the same property name with a different CLR type.
                // Keep conversion and field lookup scoped to the statically known target owner.
                if (entry["ownerKinds"] is not JsonObject ownerKinds) entry["ownerKinds"] = ownerKinds = new JsonObject();
                ownerKinds[Full(type)] = kind.ToString();
                if (Keywords(field) is { } keywords)
                {
                    if (entry["ownerKeywords"] is not JsonObject keywordOwners) entry["ownerKeywords"] = keywordOwners = new JsonObject();
                    keywordOwners[Full(type)] = keywords;
                }
                if (name == "Text")
                {
                    if (entry["ownerBindingModes"] is not JsonObject modes) entry["ownerBindingModes"] = modes = new JsonObject();
                    modes[Full(type)] = Derives(type, "MicroSugar.Mxui.DrawControls.DrawingTextBox") ? "TwoWay" : "OneWay";
                }
                ((JsonObject)entry["owners"]!)[Full(type)] = Full(field.ContainingType.IsGenericType ? type : field.ContainingType) + "." + field.Name;
                if (readOnly)
                {
                    if (entry["ownerReadOnly"] is not JsonObject readOwners) entry["ownerReadOnly"] = readOwners = new JsonObject();
                    readOwners[Full(type)] = true;
                }
                if (name == "IsChecked" && (Derives(type, "MicroSugar.Mxui.DrawControls.DrawingToggleButton") ||
                    Is(type, "MicroSugar.Mxui.DrawControls.DrawingCheckIndicator"))) entry["defaultBindingMode"] = "TwoWay";
                if ((name is "SelectedIndex" or "SelectedItem" && (Derives(type, "MicroSugar.Mxui.DrawControls.DrawingListBox") || Derives(type,"MicroSugar.Mxui.DrawControls.DrawingTreeDataGrid"))) ||
                    (name == "IsSelected" && Derives(type, "MicroSugar.Mxui.DrawControls.DrawingListBoxItem")) ||
                    (name == "Value" && Derives(type, "MicroSugar.Mxui.DrawControls.DrawingRangeBase")) ||
                    (name == "IsExpanded" && Derives(type, "MicroSugar.Mxui.DrawControls.DrawingExpander")) ||
                    (name == "IsDropDownOpen" && Derives(type, "MicroSugar.Mxui.DrawControls.DrawingComboBox")) ||
                    (name == "ExpandedRowDetailsSource" && Derives(type, "MicroSugar.Mxui.DrawControls.DrawingDataGrid")) ||
                    (name == "IsClosed" && (Derives(type, "MicroSugar.Mxui.DrawControls.DrawingAlert") || Derives(type, "MicroSugar.Mxui.DrawControls.DrawingTag"))) ||
                    (name == "CurrentIndex" && Derives(type, "MicroSugar.Mxui.DrawControls.DrawingBreadcrumb")) ||
                    (name is "IsChecked" or "IsSubMenuOpen" && Derives(type, "MicroSugar.Mxui.DrawControls.DrawingMenuItem"))) entry["defaultBindingMode"] = "TwoWay";
                if (DrawingCssCompiler.IsNullableKind(kind.Value))
                {
                    if (entry["ownerNullable"] is not JsonObject options) entry["ownerNullable"] = options = new JsonObject();
                    // Markup assigns the bindable property, so its value type decides. The CLR wrapper's
                    // annotation only refines the same type: a derived control may hide the wrapper with another
                    // type (Avalonia-compat `new CompatTransform? RenderTransform`) without changing the property.
                    var valueType = generic.TypeArguments[1];
                    var sameType = SymbolEqualityComparer.Default.Equals(
                        Unwrap(member.Type).WithNullableAnnotation(NullableAnnotation.None),
                        Unwrap(valueType).WithNullableAnnotation(NullableAnnotation.None));
                    options[Full(type)] = Nullable(valueType) || sameType && Nullable(member.Type);
                }
            }
        }
        var content = Content(type);
        var slot = propertiesByName.GetValueOrDefault(content);
        var isElementCollection = slot?.Type is INamedTypeSymbol sequence && sequence.AllInterfaces.Any(iface =>
            iface.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.IList<T>" &&
            iface.TypeArguments.Length == 1 && Is(iface.TypeArguments[0], "MicroSugar.Mxui.DrawControls.IDrawingElement"));
        // An items control's data collection (IList<object?>): markup children are declared items, compiled in
        // Children mode into that collection, with primitive children (x:String …) as values.
        var isItemCollection = !isElementCollection && slot?.Type is INamedTypeSymbol items && items.AllInterfaces.Any(iface =>
            iface.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.IList<T>" &&
            iface.TypeArguments.Length == 1 && iface.TypeArguments[0].SpecialType == SpecialType.System_Object);
        var mode = content == "Children" || isElementCollection || isItemCollection ? "Children" : content == "Content" &&
            (Derives(type, "MicroSugar.Mxui.DrawControls.DrawingContentControl") || Derives(type, "MicroSugar.Mxui.DrawControls.DrawingContentPresenter")) ? "Content" : slot?.Type is INamedTypeSymbol child &&
            (Derives(child, "MicroSugar.Mxui.DrawControls.DrawingElement") || child.AllInterfaces.Any(iface => iface.Name == "IDrawingElement") || child.Name == "IDrawingElement") ? "Content" :
            // A native view slot (DrawingNativeViewHost.Content): the child is compiled as native markup.
            slot?.Type is INamedTypeSymbol native && Derives(native, "MicroSugar.Mxui.View") ? "Native" : "None";
        // A conventional CLR property named Content may contain unrelated payloads
        // (for example DrawingViewport3D.IRender3DContent). Do not make merely
        // referencing that assembly reject every unrelated XAML page. Only an
        // explicit ContentProperty declaration promises a markup child slot.
        if (content.Length != 0 && mode == "None" && HasExplicitContentProperty(type) &&
            !Derives(type,"MicroSugar.Mxui.DrawControls.DrawingTreeDataGrid") && !Derives(type,"MicroSugar.Mxui.DrawControls.DrawingTreeDataGridColumn"))
            throw new FormatException($"Unsupported content property '{Full(type)}.{content}'; use DrawingElement content or the Children collection.");
        var body = new JsonObject { ["type"] = Full(type), ["content"] = mode,
            ["properties"] = new JsonArray(allowed.Distinct().Select(name => (JsonNode?)JsonValue.Create(name)).ToArray()) };
        if (mode == "Children" && content != "Children") body["contentPropertyName"] = content;
        if (isItemCollection) body["itemContent"] = true;
        // [DrawingPseudoClasses] along the base chain, read at build time (no runtime reflection).
        var pseudoClasses = new SortedSet<string>(StringComparer.Ordinal);
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
            foreach (var attribute in current.GetAttributes().Where(a => a.AttributeClass?.ToDisplayString() == "MicroSugar.Mxui.DrawControls.DrawingPseudoClassesAttribute"))
                foreach (var argument in attribute.ConstructorArguments)
                    foreach (var value in argument.Kind == TypedConstantKind.Array ? argument.Values : [argument])
                        if (value.Value is string state) pseudoClasses.Add(state);
        if (pseudoClasses.Count != 0) body["pseudoClasses"] = new JsonArray(pseudoClasses.Select(state => (JsonNode?)JsonValue.Create(state)).ToArray());
        if (Derives(type, "MicroSugar.Mxui.DrawControls.DrawingControl"))
            body["collections"] = new JsonObject { ["Classes"] = new JsonObject { ["member"] = "StyleClasses", ["kind"] = "String" } };
        foreach (var member in Members(type).OfType<IPropertySymbol>().Where(member => !member.IsStatic && !member.IsIndexer && member.GetMethod?.DeclaredAccessibility == Accessibility.Public))
            if (Kind(member.Type) is { } collectionKind && DrawingClrValueScope.Get(collectionKind)?["elementKind"] is { } element)
            {
                if (body["collections"] is not JsonObject slots) body["collections"] = slots = new JsonObject();
                slots[member.Name] = new JsonObject { ["member"] = member.Name, ["kind"] = element.GetValue<string>(),
                    ["collectionType"] = Full(member.Type), ["assign"] = CanWriteAfterConstruction(member) };
            }
        // Element collections other than the content property (CommandBar.SecondaryCommands, …): property elements
        // whose children are compiled as elements and added in order.
        foreach (var member in Members(type).OfType<IPropertySymbol>().Where(member => !member.IsStatic && !member.IsIndexer &&
            member.Name != content && !member.Name.EndsWith("Children", StringComparison.Ordinal) &&
            member.GetMethod?.DeclaredAccessibility == Accessibility.Public && member.Type is INamedTypeSymbol))
        {
            var collectionType = (INamedTypeSymbol)member.Type;
            var itemType = collectionType.AllInterfaces.Concat(collectionType.TypeKind == TypeKind.Interface ? [collectionType] : [])
                .FirstOrDefault(iface => iface.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.ICollection<T>")?.TypeArguments[0];
            if (itemType is not INamedTypeSymbol item || !(Is(item, "MicroSugar.Mxui.DrawControls.IDrawingElement") ||
                item.AllInterfaces.Any(iface => Is(iface, "MicroSugar.Mxui.DrawControls.IDrawingElement")))) continue;
            if (body["collections"] is not JsonObject slots) body["collections"] = slots = new JsonObject();
            if (slots.ContainsKey(member.Name)) continue;
            slots[member.Name] = new JsonObject { ["member"] = member.Name, ["kind"] = "Object", ["collectionType"] = Full(member.Type), ["assign"] = false };
        }
        if (mode == "Content")
        {
            var field = members.OfType<IFieldSymbol>().FirstOrDefault(field => field.Name == content + "Property");
            if (field is not null) body["contentProperty"] = Full(field.ContainingType) + "." + field.Name;
            else
            {
                if (!CanWriteAfterConstruction(slot)) throw new FormatException($"Content property '{Full(type)}.{content}' needs a public setter.");
                body["clrContent"] = true;
            }
            body["contentNullable"] = Nullable(slot!.Type);
            body["contentPropertyName"] = content;
        }
        foreach (var member in Members(type).OfType<IPropertySymbol>().Where(member => !member.IsStatic && !member.IsIndexer &&
            member.Name != content && CanWriteAfterConstruction(member) &&
            member.Type is INamedTypeSymbol element && (Is(element, "MicroSugar.Mxui.DrawControls.IDrawingElement") ||
                element.AllInterfaces.Any(iface => Is(iface, "MicroSugar.Mxui.DrawControls.IDrawingElement")))))
        {
            if (body["objectProperties"] is not JsonObject slots) body["objectProperties"] = slots = new JsonObject();
            slots[member.Name] = new JsonObject { ["member"] = member.Name, ["nullable"] = Nullable(member.Type) };
        }
        // Settable CLR properties of simple literal kinds that are not bindable (TextBox.CaretIndex, …): literal values
        // compile to plain assignments. Bindable properties and element/collection slots keep their own paths.
        var bindableNames = new HashSet<string>(allowed, StringComparer.Ordinal);
        foreach (var member in Members(type).OfType<IPropertySymbol>().Where(member => !member.IsStatic && !member.IsIndexer &&
            member.Name != content && !bindableNames.Contains(member.Name) &&
            CanWriteAfterConstruction(member) && member.GetMethod?.DeclaredAccessibility == Accessibility.Public &&
            member.GetAttributes().All(attribute => attribute.AttributeClass?.Name != "ObsoleteAttribute")))
        {
            if (Kind(member.Type) is not { } clrKind || clrKind is not (DrawingCssValueKind.String or DrawingCssValueKind.Double or DrawingCssValueKind.Integer or
                DrawingCssValueKind.Boolean or DrawingCssValueKind.Character or DrawingCssValueKind.TimeSpan or DrawingCssValueKind.Color or DrawingCssValueKind.Brush)) continue;
            if (body["clrProperties"] is not JsonObject slots) body["clrProperties"] = slots = new JsonObject();
            if (!slots.ContainsKey(member.Name)) slots[member.Name] = new JsonObject { ["member"] = member.Name, ["kind"] = clrKind.ToString(), ["nullable"] = Nullable(member.Type) };
        }
        // object-typed slots (Header, Pane, …) accept an element written as a property element.
        foreach (var member in Members(type).OfType<IPropertySymbol>().Where(member => !member.IsStatic && !member.IsIndexer &&
            member.Name != content && CanWriteAfterConstruction(member) &&
            member.Type.SpecialType == SpecialType.System_Object))
        {
            if (body["objectProperties"] is not JsonObject slots) body["objectProperties"] = slots = new JsonObject();
            if (slots.ContainsKey(member.Name)) continue;
            slots[member.Name] = new JsonObject { ["member"] = member.Name, ["nullable"] = true, ["anyObject"] = true };
        }
        var assignable = new List<string> { Full(type) };
        for (var parent = type.BaseType; parent is not null; parent = parent.BaseType) assignable.Add(Full(parent));
        assignable.AddRange(type.AllInterfaces.Select(Full));
        body["assignableTypes"] = new JsonArray(assignable.Distinct().Select(value => (JsonNode?)JsonValue.Create(value)).ToArray());
        // An explicit derived contract replaces the nearest base contract. ComboBox must not inherit ListBox's presenter.
        for (var contract = type; contract is not null; contract = contract.BaseType)
        {
            var attributes = contract.GetAttributes();
            var parts = attributes.Where(attribute => attribute.AttributeClass?.ToDisplayString() == "MicroSugar.Mxui.DrawControls.DrawingTemplatePartAttribute").ToArray();
            if (parts.Length == 0 && !attributes.Any(attribute => attribute.AttributeClass?.ToDisplayString() == "MicroSugar.Mxui.DrawControls.DrawingTemplateContractAttribute")) continue;
            var entries = new JsonArray();
            var partNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in parts)
            {
                // Missing references can leave Roslyn with an unresolved attribute constructor.
                // Keep discovery usable so the relevant binding/type diagnostic reports that reference.
                if (part.ConstructorArguments.Length < 2) continue;
                var partName = part.ConstructorArguments[0].Value as string;
                var partType = part.ConstructorArguments[1].Value as INamedTypeSymbol;
                var requirement = part.ConstructorArguments.Length > 2 ? System.Convert.ToInt32(part.ConstructorArguments[2].Value) : 0;
                var condition = part.NamedArguments.FirstOrDefault(pair => pair.Key == "RequiredWhen").Value.Value as string;
                var compatible = part.NamedArguments.FirstOrDefault(pair => pair.Key == "CompatibleType").Value.Value as INamedTypeSymbol;
                var partAlias = part.NamedArguments.FirstOrDefault(pair => pair.Key == "Alias").Value.Value as string;
                if (string.IsNullOrWhiteSpace(partName) || !partNames.Add(partName) || partType is null ||
                    !(Is(partType, "MicroSugar.Mxui.DrawControls.IDrawingElement") || partType.AllInterfaces.Any(iface => Is(iface, "MicroSugar.Mxui.DrawControls.IDrawingElement"))) ||
                    compatible is not null && !(Is(compatible, "MicroSugar.Mxui.DrawControls.IDrawingElement") || compatible.AllInterfaces.Any(iface => Is(iface, "MicroSugar.Mxui.DrawControls.IDrawingElement"))) ||
                    requirement is < 0 or > 2 || requirement == 2 && string.IsNullOrWhiteSpace(condition))
                    throw new FormatException("Invalid template part declaration on " + Full(contract));
                entries.Add(new JsonObject { ["name"] = partName, ["type"] = Full(partType),
                    ["requirement"] = new[] { "Optional", "Required", "Conditional" }[requirement], ["requiredWhen"] = condition,
                    ["compatibleType"] = compatible is null ? null : Full(compatible), ["alias"] = partAlias });
            }
            body["templateParts"] = entries;
            break;
        }
        Table("objects")["{using:" + type.ContainingNamespace.ToDisplayString() + "}" + type.Name] = body.DeepClone();
        if (Table("types")[type.Name] is not null) Table("objects")[type.Name] = body;
    }
    private void Native(INamedTypeSymbol type)
    {
        RegisterType(type);
        var properties = new JsonObject();
        var nullableProperties = new JsonArray();
        var fields = new JsonObject();
        foreach (var property in Members(type).OfType<IPropertySymbol>().Where(property => !property.IsStatic && !property.IsIndexer && CanWriteAfterConstruction(property)))
            if (BindingKind(property.Type) is { } kind && DrawingCssCompiler.IsBindingKind(kind))
            {
                properties[property.Name] = kind.ToString();
                if (Nullable(property.Type)) nullableProperties.Add(property.Name);
                var field = Members(type).OfType<IFieldSymbol>().FirstOrDefault(field => field.IsStatic && field.Name == property.Name + "Property" &&
                    field.Type is INamedTypeSymbol generic && generic.Name == "BindableProperty" && generic.TypeArguments.Length == 2);
                if (field is not null) fields[property.Name] = Full(field.ContainingType) + "." + field.Name;
                else if (Members(type).OfType<IFieldSymbol>().FirstOrDefault(field => field.IsStatic && field.Name == property.Name + "Property" && IsUntyped(field)) is { } untyped)
                    Untyped(type, untyped, property);
            }
        var content = Content(type);
        var mode = Derives(type, "MicroSugar.Mxui.Rendering.Hosting.DrawingContentView") ? "DrawingContent" : content is "Children" or "Content" ? content : "None";
        var body = new JsonObject { ["type"] = Full(type), ["content"] = mode, ["properties"] = properties, ["nullableProperties"] = nullableProperties, ["fields"] = fields };
        Table("nativeObjects")["{using:" + type.ContainingNamespace.ToDisplayString() + "}" + type.Name] = body.DeepClone();
        if (Table("types")[type.Name] is not null) Table("nativeObjects")[type.Name] = body;
    }
    private void Bindings(XElement element, INamedTypeSymbol? context, JsonObject? configured, INamedTypeSymbol? columnHostContext=null)
    {
        ITypeSymbol? treeItemsType=null;
        INamedTypeSymbol? treeModelType=null;
        // Name/Classes are author-facing style identity, not a new runtime style system.
        INamedTypeSymbol? control = null;
        try { control = Resolve(element, element.GetPrefixOfNamespace(element.Name.Namespace) is { Length: > 0 } prefix
            ? prefix + ":" + element.Name.LocalName : element.Name.LocalName); }
        catch (FormatException) { }
        if (control is not null && Derives(control, "MicroSugar.Mxui.DrawControls.DrawingControl"))
        {
            if (element.Attribute("Name") is { } publicName)
            {
                if (element.Attribute(Xaml + "Name") is not null) throw new FormatException("Name and x:Name cannot be combined.");
                element.SetAttributeValue(Xaml + "Name", publicName.Value); publicName.Remove();
            }
            var declared = configured?["objects"]?[element.Name.ToString()] ?? configured?["objects"]?[element.Name.LocalName];
            var acceptsStyleId = declared is not JsonObject description || description["type"]?.GetValue<string>() != Full(control) ||
                description["properties"] is not JsonArray allowed || allowed.Any(value => value?.GetValue<string>() == "StyleId");
            if (acceptsStyleId && element.Attribute(Xaml + "Name") is { } name && element.Attribute("StyleId") is null)
                element.SetAttributeValue("StyleId", name.Value);
            if (element.Attribute("Classes") is { } classes)
            {
                var names = classes.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (names.Any(name => !Regex.IsMatch(name, @"^[A-Za-z_][A-Za-z0-9_-]*$"))) throw new FormatException("Invalid style class name.");
                var section = new XElement(element.Name.Namespace + (element.Name.LocalName + ".Classes"),
                    names.Distinct().Select(name => new XElement(Xaml + "String", name)));
                element.AddFirst(section); classes.Remove();
            }
        }
        if ((element.Attribute(Xaml + "DataType") ?? (element.Name.LocalName is "DataTemplate" or "TreeDataTemplate" ? element.Attribute("DataType") : null)) is { } dataType)
        {
            context = Resolve(element, DrawingXamlInlineThemeCompiler.TypeToken(dataType.Value));
            if (element.Name.LocalName is not ("DataTemplate" or "TreeDataTemplate")) dataType.Remove();
        }
        if (context is not null) element.AddAnnotation(new BindingDataType(context));
        if (context is null && element.Attributes().FirstOrDefault(attribute =>
                attribute.Name.Namespace == XNamespace.None &&
                attribute.Name.LocalName.StartsWith(DrawingXamlConditionalClassCompiler.Prefix, StringComparison.Ordinal)) is { } condition)
            throw DrawingXamlObjectCompiler.WithLocation(condition, new FormatException("A conditional class requires x:DataType."),
                "Binding", $"<{element.Name.LocalName}>.{condition.Name.LocalName}", DrawingCompilerDiagnostics.Binding);
        if (element.Name.LocalName == "Setter") control = BindingTarget(element);
        foreach (var section in element.Elements().ToArray())
        {
            var direct = element.Name.LocalName == "Setter" && section.Name.LocalName == "Binding";
            if (!direct && (!section.Name.LocalName.StartsWith(element.Name.LocalName + ".", StringComparison.Ordinal)
                || section.Elements().Count() != 1 || section.Elements().Single().Name.LocalName != "Binding")) continue;
            var name = direct ? "Value" : section.Name.LocalName[(element.Name.LocalName.Length + 1)..];
            if (element.Attribute(name) is not null) throw new FormatException("Duplicate binding: " + name);
            var child = direct ? section : section.Elements().Single();
            if (child.HasElements) throw new FormatException("Binding uses attributes.");
            element.SetAttributeValue(name, DrawingXamlMultiBindingCompiler.ChildMarkup(child));
            section.Remove();
        }
        if (element.Name.LocalName == "Binding" && element.Parent?.Name.LocalName == "MultiBinding")
        {
            var owner = element.Parent.Parent;
            if (owner?.Name.LocalName.Contains('.') == true) owner = owner.Parent;
            if (owner is not null)
                control = owner.Name.LocalName == "Setter" ? BindingTarget(owner) :
                    Resolve(owner, owner.GetPrefixOfNamespace(owner.Name.Namespace) is { Length: > 0 } prefix
                        ? prefix + ":" + owner.Name.LocalName : owner.Name.LocalName);
            element.SetAttributeValue("__mxuiBinding", DrawingXamlMultiBindingCompiler.ChildMarkup(element));
        }
        // Discover the collection first even when DisplayMemberPath comes first in markup.
        var displayPath = element.Attribute("DisplayMemberPath");
        var displayBinding = element.Attribute("DisplayMemberBinding");
        if (displayPath is not null && string.IsNullOrWhiteSpace(displayPath.Value))
        {
            displayPath.Remove();
            displayPath = null;
        }
        INamedTypeSymbol? displayItemType = null;
        if ((displayPath ?? displayBinding) is { } display)
        {
            FormatException Invalid(string message) => DrawingXamlObjectCompiler.WithLocation(display,
                new FormatException(message), "Binding", $"<{element.Name.LocalName}>.{display.Name}", DrawingCompilerDiagnostics.Binding);
            if (control is null || !Members(control).Any(member => member.Name == "DisplayMemberBinding"))
                throw Invalid("DisplayMemberPath requires an item host.");
            if (displayPath is not null && displayBinding is not null)
                throw Invalid("Choose either DisplayMemberPath or DisplayMemberBinding.");
            if (element.Attribute("ItemTemplate") is not null ||
                element.Elements().Any(e => e.Name.LocalName.EndsWith(".ItemTemplate", StringComparison.Ordinal)))
                throw Invalid("An item display path cannot be combined with ItemTemplate.");
            if (element.Attribute(Xaml + "ItemType") is { } declaredItemType)
            {
                displayItemType = Resolve(element, DrawingXamlInlineThemeCompiler.TypeToken(declaredItemType.Value));
                declaredItemType.Remove();
            }
            if (displayPath is not null)
            {
                DrawingBindingPathSyntax.Parse(displayPath.Value.Trim());
                displayPath.Value = "{Binding " + displayPath.Value.Trim() + "}";
            }
            else if (!display.Value.StartsWith("{Binding ", StringComparison.Ordinal))
                throw Invalid("DisplayMemberBinding requires an item Binding.");
        }
        var expressions = element.Attributes().Where(attribute => attribute.Value == "{Binding}" || attribute.Value.StartsWith("{Binding,", StringComparison.Ordinal) || attribute.Value.StartsWith("{Binding ", StringComparison.Ordinal) || attribute.Value.StartsWith("{TemplateBinding ", StringComparison.Ordinal))
            .Select(attribute => (Value: attribute.Value, Set: (Action<string>)(value => attribute.Value = value), Target: attribute.Name.LocalName, Location: (XObject)attribute))
            .Concat(element.Elements().Where(child => !child.HasElements && child.Name.LocalName.Contains('.') && (child.Value.Trim() == "{Binding}" || child.Value.Trim().StartsWith("{Binding,", StringComparison.Ordinal) || child.Value.Trim().StartsWith("{Binding ", StringComparison.Ordinal) || child.Value.Trim().StartsWith("{TemplateBinding ", StringComparison.Ordinal)))
                .Select(child => (Value: child.Value.Trim(), Set: (Action<string>)(value => child.Value = value), Target: child.Name.LocalName.Split('.').Last(), Location: (XObject)child)));
        foreach (var expression in displayItemType is null && (displayPath ?? displayBinding) is not null
            ? expressions.OrderBy(e => e.Target is "DisplayMemberPath" or "DisplayMemberBinding") : expressions)
        {
            var expressionText = DrawingXamlBindingShorthand.Normalize(expression.Value);
            if (expressionText != expression.Value) expression.Set(expressionText);
            var isTemplateBinding = expression.Value.StartsWith("{TemplateBinding ", StringComparison.Ordinal);
            var binding = isTemplateBinding ? DrawingXamlTemplateCompiler.ParseTemplateBindingExpression(expressionText)
                : DrawingXamlObjectCompiler.ParseBindingExpression(expressionText);

            var targetName = element.Name.LocalName == "Setter" ? element.Attribute("Property")?.Value ?? expression.Target : expression.Target;
            var propertyMetadata = configured?["properties"]?[targetName] ?? catalog["properties"]?[targetName];
            var defaultMode = (control is not null ? propertyMetadata?["ownerBindingModes"]?[Full(control)]?.GetValue<string>() : null)
                ?? propertyMetadata?["defaultBindingMode"]?.GetValue<string>();
            var useDefaultMode = !isTemplateBinding && element.Name.LocalName != "Setter" && !binding.HasExplicitMode && defaultMode is not null and not "OneWay";
            if (useDefaultMode)
            {
                expressionText = expressionText[..^1] + ", Mode=" + defaultMode + "}";
                binding = DrawingXamlObjectCompiler.ParseBindingExpression(expressionText);
                expression.Set(expressionText);
            }
            var bindingContext = columnHostContext is not null&&control is not null&&Derives(control,"MicroSugar.Mxui.DrawControls.DrawingTreeDataGridColumn")&&expression.Target is not ("Binding" or "ChildrenBinding" or "HasChildrenBinding" or "IsExpandedBinding" or "TextSearchBinding")?columnHostContext:context;
            if (expression.Target is "DisplayMemberPath" or "DisplayMemberBinding")
            {
                if (binding.HasExternalSource || binding.ElementName is not null || binding.RelativeSource is not null ||
                    binding.Mode is "TwoWay" or "OneWayToSource")
                    throw DrawingXamlObjectCompiler.WithLocation(expression.Location, new FormatException(
                        "Display members require a read-only item binding."), "Binding", expression.Target, DrawingCompilerDiagnostics.Binding);
                bindingContext = displayItemType ?? throw DrawingXamlObjectCompiler.WithLocation(expression.Location,
                    new FormatException("Cannot infer display item type. Specify x:ItemType."), "Binding", expression.Target, DrawingCompilerDiagnostics.Binding);
            }
            var inputBindingOwner = element.Name.LocalName is "KeyBinding" or "PointerBinding" &&
                element.Parent is { } inputSection &&
                inputSection.Name.LocalName.EndsWith(".InputBindings", StringComparison.Ordinal)
                ? inputSection.Parent : null;
            var bindingOrigin = inputBindingOwner ?? element;
            XElement? bindingElement = null;
            if (isTemplateBinding || binding.RelativeSource == "TemplatedParent") bindingContext = BindingTarget(bindingOrigin, templateOwner: true);
            else if (binding.ElementName is { } elementName)
            { bindingContext = NamedBindingType(bindingOrigin, elementName); bindingElement = NamedBindingElement(bindingOrigin, elementName); }
            else if (binding.RelativeSource == "Self")
            { bindingContext = inputBindingOwner is not null ? BindingElementType(inputBindingOwner) : control; bindingElement = bindingOrigin; }
            else if (binding.RelativeSource == "Ancestor")
            {
                bindingContext = Resolve(element, binding.AncestorType!);
                bindingElement = AncestorBindingElement(bindingOrigin, bindingContext, binding.AncestorLevel ?? 1);
                var alias = AncestorAlias(bindingContext, configured);
                expressionText = Regex.Replace(expressionText, @"(AncestorType\s*=\s*)(?:\{x:Type\s+[^}]+\}|[^,}\s]+)", match => match.Groups[1].Value + alias);
                binding = DrawingXamlObjectCompiler.ParseBindingExpression(expressionText);
            }
            if (binding.StaticSourceMember is { } staticSource)
            {
                var dot = staticSource.LastIndexOf('.');
                if (dot < 1) throw new FormatException("Static Binding Source uses Type.Member.");
                var staticOwner = Resolve(element, staticSource[..dot]);
                var staticMember = staticOwner.GetMembers(staticSource[(dot + 1)..]).FirstOrDefault(member => member.IsStatic && member.DeclaredAccessibility == Accessibility.Public);
                bindingContext = Unwrap(staticMember is IPropertySymbol staticProperty ? staticProperty.Type : staticMember is IFieldSymbol staticField ? staticField.Type :
                    throw new FormatException("Static Binding Source requires a public field or property.")) as INamedTypeSymbol;
            }
            if (bindingContext is null || binding.ResourceSourceKey is not null) continue;
            void RecordAssignment(ITypeSymbol? source)
            {
                if (source is null || binding.Converter is not null || binding.StringFormat is not null ||
                    binding.Negate || control is null || IdentityTarget(control, targetName) is not { } destination ||
                    destination.SpecialType is SpecialType.System_String or SpecialType.System_Object) return;
                // Column bindings describe a row accessor. Its result is object, not the accessor itself.
                if (expression.Target is "DisplayMemberBinding" or "DisplayMemberPath" ||
                    Is(destination, "MicroSugar.Mxui.DrawControls.IDrawingDataGridValueAccessor") ||
                    Is(destination, "MicroSugar.Mxui.DrawControls.DrawingTreeDataGridBinding")) return;
                var key = RegisterAssignment(source, destination);
                if (key is not null) expressionText = expressionText[..^1] + ", Converter=" + key + "}";
            }
            if (isTemplateBinding && binding.Converter is null)
            {
                RecordAssignment(IdentityTarget(bindingContext, binding.Path));
                if (expressionText != expression.Value) expression.Set(expressionText);
                continue;
            }
            // Identity references use the statically resolved name/ancestor type directly.
            if (binding.Path == ".")
            {
                RecordAssignment(bindingContext);
                if (binding.ElementName is null && binding.RelativeSource is null)
                {
                    var identityKind = Kind(bindingContext) ?? DrawingCssValueKind.Object;
                    var entry = new JsonObject { ["type"] = Full(bindingContext), ["property"] = "__identity", ["kind"] = identityKind.ToString(), ["nullable"] = Nullable(bindingContext) };
                    var path = ".";
                    if (Table("bindingSources")[path] is { } previous && !JsonNode.DeepEquals(previous, entry))
                    {
                        path = "__mxuiIdentity" + Table("bindingSources").Count;
                        expressionText = Regex.Replace(expressionText, @"(\{Binding\s+|Path\s*=\s*)\.(?=\s*[,}])", match => match.Groups[1].Value + path);
                    }
                    Table("bindingSources")[path] = entry;
                }
                if (expressionText != expression.Value) expression.Set(expressionText);
                continue;
            }
            var configuredKind = ConfiguredBindingKind(configured, bindingContext, binding, isTemplateBinding);
            DrawingCssValueKind kind;
            if (binding.RelativeSource is "Ancestor" or "Self" && binding.Path.StartsWith('('))
            {
                var token = binding.Path[1..^1];
                var dot = token.LastIndexOf('.');
                var helper = Resolve(element, token[..dot]);
                var name = token[(dot + 1)..];
                var field = helper.GetMembers(name + "Property").OfType<IFieldSymbol>().FirstOrDefault();
                if (field?.Type is not INamedTypeSymbol propertyType || propertyType.TypeArguments.Length != 2 ||
                    !compilation.ClassifyConversion(bindingContext, propertyType.TypeArguments[0]).IsImplicit ||
                    Table("properties")[helper.Name + "." + name] is not JsonObject metadata ||
                    metadata["field"]?.GetValue<string>() != Full(helper) + "." + field.Name ||
                    BindingKind(propertyType.TypeArguments[1]) is not { } attachedKind)
                    throw new FormatException($"Unknown or incompatible attached Binding path '{binding.Path}'.");
                if (binding.Mode is "TwoWay" or "OneWayToSource" && metadata["readOnly"]?.GetValue<bool>() == true)
                    throw new FormatException($"Attached Binding path '{binding.Path}' is read-only.");
                RecordAssignment(propertyType.TypeArguments[1]);
                kind = attachedKind;
                // Use the regular typed relative binding, including notification and converter handling.
                var key = "__mxuiAttached" + Table("properties").Count;
                Table("properties")[key] = metadata.DeepClone();
                var owner = binding.RelativeSource == "Self" ? bindingContext.Name : binding.AncestorType!;
                if (Table("objects")[owner]?["properties"] is not JsonArray owned)
                    throw new FormatException($"Attached Binding path '{binding.Path}' needs a known control type instead of '{owner}'.");
                owned.Add(key);
                expressionText = Regex.Replace(expressionText, @"(\{Binding\s+|Path\s*=\s*)" + Regex.Escape(binding.Path) + @"(?=\s*[,}])",
                    match => match.Groups[1].Value + key);
            }
            else if (configuredKind is { } declaredKind)
            {
                RecordAssignment(IdentityTarget(bindingContext, binding.Path));
                kind = declaredKind;
            }
            else
            {
                var segments = new JsonArray();
                ITypeSymbol current = bindingContext;
                var writablePath = bindingContext.IsReferenceType;
                IPropertySymbol? property = null;
                ITypeSymbol? resultType = null;
                var finalWritable = false;
                var steps = DrawingBindingPathSyntax.Parse(binding.Path);
                var placementContextMember = steps.Count > 1 && steps[0] is { Name: "PlacementTarget", IsIndexer: false } &&
                    steps[1] is { Name: "Tag" or "DataContext", IsIndexer: false } &&
                    bindingContext.AllInterfaces.Any(type => Is(type, "MicroSugar.Mxui.DrawControls.IDrawingPopup"))
                    ? steps[1].Name : null;
                foreach (var step in steps)
                {
                    var segmentOwner = current;
                    var part = step.IsIndexer ? $"[{step.Index}]" : step.Name;
                    if (step.IsIndexer && current is IArrayTypeSymbol array)
                    {
                        if (array.Rank != 1 || step.IndexLiteral.StartsWith('"')) throw new FormatException($"Binding path '{binding.Path}' at '{part}': array bindings require a single integer index on a one-dimensional array.");
                        property = null; resultType = array.ElementType; finalWritable = true;
                    }
                    else
                    {
                        property = BindingOwners(current, compilation).SelectMany(Members).OfType<IPropertySymbol>().FirstOrDefault(candidate => !candidate.IsStatic &&
                            (step.IsIndexer ? candidate.IsIndexer && candidate.Parameters.Length == 1 &&
                                candidate.Parameters[0].Type.SpecialType == (step.IndexLiteral.StartsWith('"') ? SpecialType.System_String : SpecialType.System_Int32) :
                                !candidate.IsIndexer && candidate.Name == step.Name));
                        if (property?.GetMethod?.DeclaredAccessibility != Accessibility.Public) throw new FormatException($"Binding path '{binding.Path}' at '{part}' is not readable on '{current}'.");
                        if (step.IsIndexer || current is ITypeParameterSymbol ||
                            property.ContainingType.TypeKind == TypeKind.Interface && current.TypeKind != TypeKind.Interface)
                            segmentOwner = property.ContainingType;
                        resultType = property.Type; finalWritable = CanWriteAfterConstruction(property);
                    }
                    if (Unwrap(resultType).TypeKind == TypeKind.Error)
                        throw new FormatException($"Binding path '{binding.Path}' at '{part}' has the unresolved type '{Unwrap(resultType).Name}'; its assembly is missing from the compiler reference list.");
                    var segment = new JsonObject { ["type"] = Full(segmentOwner), ["property"] = step.Name };
                    if (step.Index is { } argument) segment["index"] = argument;
                    segments.Add(segment);
                    writablePath &= current.IsReferenceType;
                    current = Unwrap(resultType);
                    if (segments.Count == 1 && placementContextMember == "Tag" &&
                        Is(current, "MicroSugar.Mxui.DrawControls.IDrawingElement"))
                    {
                        // Tag is declared on DrawingControl, not on IDrawingElement.
                        // The generated path checks this type before reading it.
                        current = types["MicroSugar.Mxui.DrawControls.DrawingControl"];
                    }
                    else if (segments.Count == 2 && placementContextMember is not null &&
                             current.SpecialType == SpecialType.System_Object && steps.Count > 2)
                        current = (ITypeSymbol?)PlacementTargetDataType(bindingElement, placementContextMember) ?? context ?? current;
                    else if (step.Name == "DataContext" && !step.IsIndexer && segments.Count == 1 && bindingElement is not null)
                        current = (ITypeSymbol?)SourceDataType(bindingElement) ?? current;
                }
                var discoveredKind = resultType is null ? null : BindingKind(resultType);
                if (discoveredKind is null && resultType is not null && control is not null && expression.Target == "Content" &&
                    Derives(control, "MicroSugar.Mxui.DrawControls.DrawingContentControl")) discoveredKind = DrawingCssValueKind.Object;
                if (resultType is null || discoveredKind is null) throw new FormatException($"Unsupported Binding path type: '{binding.Path}'.");
                if ((displayPath ?? displayBinding) is not null && expression.Target == "ItemsSource" && displayItemType is null)
                {
                    if (resultType is IArrayTypeSymbol arrayType)
                        displayItemType = Unwrap(arrayType.ElementType) as INamedTypeSymbol;
                    else if (resultType is INamedTypeSymbol sequence)
                    {
                        var types = sequence.AllInterfaces.Prepend(sequence)
                            .Where(t => t.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
                            .Select(t => Unwrap(t.TypeArguments[0])).Distinct(SymbolEqualityComparer.Default).ToArray();
                        if (types.Length == 1) displayItemType = types[0] as INamedTypeSymbol;
                    }
                }
                if (element.Name.LocalName == "TreeDataTemplate" && expression.Target == "ItemsSource" &&
                    resultType is INamedTypeSymbol childSource && !Is(childSource, "System.Collections.IEnumerable") &&
                    !childSource.AllInterfaces.Any(iface => Is(iface, "System.Collections.IEnumerable")))
                    throw new FormatException("TreeDataTemplate.ItemsSource must return IEnumerable.");
                if(control is not null&&Derives(control,"MicroSugar.Mxui.DrawControls.DrawingTreeDataGrid"))
                {if(expression.Target=="ItemsSource")treeItemsType=resultType;else if(expression.Target=="Source")for(var sourceType=Unwrap(resultType) as INamedTypeSymbol;sourceType is not null;sourceType=sourceType.BaseType)if(sourceType.Name=="DrawingTreeDataGridSource"&&sourceType.TypeArguments.Length==1){treeModelType=Unwrap(sourceType.TypeArguments[0]) as INamedTypeSymbol;break;}}
                RecordAssignment(resultType);
                kind = discoveredKind.Value;
                if (binding.Mode is "TwoWay" or "OneWayToSource" && !finalWritable)
                    throw DrawingXamlObjectCompiler.WithLocation(expression.Location,
                        new FormatException($"Binding path '{binding.Path}' requires a public setter." +
                            (useDefaultMode ? " Write Mode=OneWay to display it only." : "")),
                        "Binding", $"<{element.Name.LocalName}>.{expression.Target}", DrawingCompilerDiagnostics.Configuration);
                var entry = new JsonObject { ["type"] = Full(bindingContext), ["property"] = property?.Name ?? "Item", ["kind"] = kind.ToString(), ["nullable"] = Nullable(resultType) };
                if (kind == DrawingCssValueKind.Object || binding.Mode is "TwoWay" or "OneWayToSource")
                    entry["valueType"] = resultType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                entry["writable"] = writablePath && finalWritable;
                if (segments.Count > 1 || segments[0]?["index"] is not null || binding.ElementName is not null || binding.RelativeSource is not null) entry["segments"] = segments;
                var path = binding.Path;
                if (!isTemplateBinding && Table("bindingSources")[path] is { } previous && !JsonNode.DeepEquals(previous, entry))
                {
                    path = "__mxuiPath" + Table("bindingSources").Count;
                    expressionText = Regex.Replace(expressionText, @"(\{Binding\s+|Path\s*=\s*)" + Regex.Escape(binding.Path) + @"(?=\s*[,}])", match => match.Groups[1].Value + path);
                }
                if (!isTemplateBinding) Table("bindingSources")[path] = entry;
            }
            if (binding.Converter is { } converter)
            {
                if (converter.StartsWith("{StaticResource ", StringComparison.Ordinal) || converter.StartsWith("{x:Static ", StringComparison.Ordinal))
                {
                    if (expressionText != expression.Value) expression.Set(expressionText);
                    continue;
                }
                if (configured?["bindingConverters"] is JsonObject knownConverters && knownConverters.ContainsKey(converter))
                {
                    if (expressionText != expression.Value) expression.Set(expressionText);
                    continue;
                }
                var dot = converter.LastIndexOf('.');
                if (dot < 1) throw new FormatException("Discovered converters use a Type.Method name.");
                var owner = Resolve(element, converter[..dot]);
                var methods = owner.GetMembers(converter[(dot + 1)..]).OfType<IMethodSymbol>().Where(method => method.IsStatic && !method.IsGenericMethod && method.Parameters.All(parameter => parameter.RefKind == RefKind.None) && method.DeclaredAccessibility == Accessibility.Public && method.Parameters.Length is 1 or 2 && Kind(method.Parameters[0].Type) == kind).ToArray();
                if (methods.Length != 1 || Kind(methods[0].ReturnType) is not { } target) throw new FormatException($"Unknown or ambiguous converter '{converter}'.");
                var method = methods[0];
                var converterEntry = new JsonObject { ["type"] = Full(owner), ["method"] = method.Name, ["from"] = kind.ToString(), ["to"] = target.ToString(), ["inputNullable"] = Nullable(method.Parameters[0].Type) };
                if (method.Parameters.Length == 2)
                {
                    if (Kind(method.Parameters[1].Type) is not { } parameterKind) throw new FormatException("Unsupported converter parameter type.");
                    converterEntry["parameterKind"] = parameterKind.ToString(); converterEntry["parameterNullable"] = Nullable(method.Parameters[1].Type);
                }
                var reverseMethods = owner.GetMembers(method.Name + "Back").OfType<IMethodSymbol>().Where(reverse => reverse.IsStatic && !reverse.IsGenericMethod && reverse.Parameters.All(parameter => parameter.RefKind == RefKind.None) && reverse.DeclaredAccessibility == Accessibility.Public && reverse.Parameters.Length == method.Parameters.Length && Kind(reverse.ReturnType) == kind && Kind(reverse.Parameters[0].Type) == target && (method.Parameters.Length == 1 || SymbolEqualityComparer.IncludeNullability.Equals(reverse.Parameters[1].Type, method.Parameters[1].Type))).ToArray();
                if (reverseMethods.Length > 1) throw new FormatException($"Ambiguous reverse converter '{converter}Back'.");
                if (reverseMethods.Length == 1)
                {
                    converterEntry["convertBack"] = method.Name + "Back";
                    converterEntry["reverseInputNullable"] = Nullable(reverseMethods[0].Parameters[0].Type);
                }
                var scopedConverter = converter;
                if (Table("bindingConverters")[converter] is { } previousConverter && !JsonNode.DeepEquals(previousConverter, converterEntry))
                {
                    scopedConverter = "MxuiConverter" + Table("bindingConverters").Count;
                    expressionText = Regex.Replace(expressionText, @"(Converter\s*=\s*)" + Regex.Escape(converter) + @"(?=\s*[,}])", match => match.Groups[1].Value + scopedConverter);
                }
                Table("bindingConverters")[scopedConverter] = converterEntry;
            }
            if (expressionText != expression.Value) expression.Set(expressionText);
        }
        if(treeItemsType is IArrayTypeSymbol treeArray)treeModelType=Unwrap(treeArray.ElementType) as INamedTypeSymbol;
        else if(treeItemsType is INamedTypeSymbol treeSequence)treeModelType=treeSequence.AllInterfaces.Prepend(treeSequence).FirstOrDefault(contract=>contract.OriginalDefinition.ToDisplayString()=="System.Collections.Generic.IEnumerable<T>")?.TypeArguments.FirstOrDefault() is { } itemType?Unwrap(itemType) as INamedTypeSymbol:null;
        foreach (var child in element.Elements()) Bindings(child, treeModelType is not null&&(child.Name.LocalName.StartsWith("DrawingTreeDataGrid",StringComparison.Ordinal)||child.Name.LocalName.EndsWith(".Columns",StringComparison.Ordinal))?treeModelType:child.Name.LocalName.EndsWith(".Header",StringComparison.Ordinal)?columnHostContext??context:context, configured,treeModelType is not null?context:columnHostContext);
    }
}
