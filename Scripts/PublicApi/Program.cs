using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
if (args.Length != 3 || args[0] is not ("write" or "check" or "registered"))
    throw new ArgumentException("Usage: PublicApi write|check|registered <nupkg or feed> <baseline directory>");

var format = new SymbolDisplayFormat(
    typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
    genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeTypeConstraints | SymbolDisplayGenericsOptions.IncludeVariance,
    memberOptions: SymbolDisplayMemberOptions.IncludeAccessibility | SymbolDisplayMemberOptions.IncludeContainingType |
        SymbolDisplayMemberOptions.IncludeExplicitInterface | SymbolDisplayMemberOptions.IncludeModifiers |
        SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeType |
        SymbolDisplayMemberOptions.IncludeConstantValue | SymbolDisplayMemberOptions.IncludeRef,
    delegateStyle: SymbolDisplayDelegateStyle.NameAndSignature,
    parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeName |
        SymbolDisplayParameterOptions.IncludeDefaultValue | SymbolDisplayParameterOptions.IncludeParamsRefOut |
        SymbolDisplayParameterOptions.IncludeExtensionThis | SymbolDisplayParameterOptions.IncludeOptionalBrackets,
    kindOptions: SymbolDisplayKindOptions.IncludeTypeKeyword | SymbolDisplayKindOptions.IncludeMemberKeyword,
    miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers |
        SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier |
        SymbolDisplayMiscellaneousOptions.IncludeNotNullableReferenceTypeModifier);
var typeFormat = format.WithGenericsOptions(SymbolDisplayGenericsOptions.IncludeTypeParameters)
    .WithKindOptions(SymbolDisplayKindOptions.None).WithMemberOptions(SymbolDisplayMemberOptions.None);
// Framework references plus metadata from this feed only.
// Never load a package assembly, invoke its code or probe for adjacent dependencies.
var runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
var framework = new[] { "System.Private.CoreLib", "System.Runtime", "netstandard", "System.ComponentModel.Primitives" }
    .Select(name => MetadataReference.CreateFromFile(Path.Combine(runtime, name + ".dll"))).ToArray();
var compilation = CSharpCompilation.Create("ApiReader", references: framework,
    options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, metadataImportOptions: MetadataImportOptions.Public));
var allCompilation = CSharpCompilation.Create("ApiMetadata", references: framework,
    options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, metadataImportOptions: MetadataImportOptions.All));
var paths = Directory.Exists(args[1]) ? Directory.GetFiles(args[1], "*.nupkg") : [args[1]];
if (paths.Length == 0) throw new InvalidDataException("No packages found.");
var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
var failures = 0;
var batch = new List<(string Id, string Path, PortableExecutableReference Reference)>();
foreach (var path in paths.Order(StringComparer.Ordinal))
{
    using var zip = ZipFile.OpenRead(path);
    using var spec = zip.Entries.Single(e => !e.FullName.Contains('/') && e.Name.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase)).Open();
    var metadata = XDocument.Load(spec).Root!.Elements().Single(e => e.Name.LocalName == "metadata");
    var id = metadata.Elements().Single(e => e.Name.LocalName == "id").Value;
    if (!Regex.IsMatch(id, @"^[A-Za-z0-9_][A-Za-z0-9_.-]{0,99}$") || !ids.Add(id))
        throw new InvalidDataException($"Invalid or duplicate package ID: {id}");
    // The interface of a 0.x package may still change, also in a feed of stable packages.
    if (metadata.Elements().Single(e => e.Name.LocalName == "version").Value.StartsWith("0.", StringComparison.Ordinal)) continue;
    var entries = zip.Entries.Where(e => Regex.IsMatch(e.FullName,
        @"^(?:(?:ref|lib)/[^/]+|runtimes/[^/]+/lib/[^/]+)/[^/]+\.dll$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        .OrderBy(e => e.FullName, StringComparer.Ordinal).ToArray();
    foreach (var entry in entries)
    {
        using var input = entry.Open();
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        batch.Add((id, entry.FullName, MetadataReference.CreateFromImage(buffer.ToArray())));
    }
}

// Resolve symbols only after every package has been indexed. A package can
// ship multiple TFMs (or both ref and lib); never bind two copies at once.
var groups = batch.GroupBy(item => Path.GetFileName(item.Path), StringComparer.OrdinalIgnoreCase).ToArray();
foreach (var id in ids.Order(StringComparer.Ordinal))
{
    var baseline = Path.Combine(args[2], id + ".txt");
    if (args[0] == "registered" && !File.Exists(baseline))
    {
        Console.Error.WriteLine($"No rc.1 API inventory yet: {id}");
        continue;
    }
    var lines = new List<string> { "package " + id };
    var entries = batch.Where(item => item.Id == id).ToArray();
    if (entries.Length == 0 && !File.Exists(baseline)) continue;
    foreach (var entry in entries)
    {
        var tfm = Path.GetDirectoryName(entry.Path);
        var references = groups.Select(group => group
            .OrderByDescending(other => other.Reference == entry.Reference)
            .ThenByDescending(other => Path.GetDirectoryName(other.Path) == tfm)
            .ThenByDescending(other => other.Path.StartsWith("ref/", StringComparison.Ordinal))
            .First().Reference);
        var reader = compilation.AddReferences(references);
        var allReader = allCompilation.AddReferences(references);
        // Keep the original display context for optional parameters and nullable
        // annotations. Binding everything there also turns numeric enum defaults
        // into named constants and changes unrelated '?' annotations.
        var assembly = (IAssemblySymbol)compilation.AddReferences(entry.Reference)
            .GetAssemblyOrModuleSymbol(entry.Reference)!;
        lines.Add("assembly " + entry.Path);
        var members = new List<string>();
        Visit(assembly.GlobalNamespace, members, reader, allReader);
        foreach (var forwarded in assembly.GetForwardedTypes()) members.Add("forward " + Display(forwarded, typeFormat, reader));
        lines.AddRange(members.Order(StringComparer.Ordinal));
    }
    if (args[0] == "write")
    {
        Directory.CreateDirectory(args[2]);
        File.WriteAllText(baseline, string.Join('\n', lines) + "\n");
    }
    else
    {
        string[] expected = File.Exists(baseline) ? File.ReadAllLines(baseline) : [];
        if (!expected.SequenceEqual(lines, StringComparer.Ordinal))
        {
            failures++;
            Console.Error.WriteLine($"API mismatch: {id}. Review changes before updating {baseline}.");
            foreach (var line in expected.Except(lines).Take(10)) Console.Error.WriteLine("- " + line);
            foreach (var line in lines.Except(expected).Take(10)) Console.Error.WriteLine("+ " + line);
            continue;
        }
    }
    Console.WriteLine($"{args[0]} {id}: {lines.Count} lines");
}
return failures == 0 ? 0 : 3;

static bool Visible(ISymbol symbol) => symbol.DeclaredAccessibility is
    Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal;

static string MetadataName(ITypeSymbol type)
{
    var name = type.MetadataName;
    for (var owner = type.ContainingType; owner is not null; owner = owner.ContainingType)
        name = owner.MetadataName + "+" + name;
    return type.ContainingNamespace is { IsGlobalNamespace: false } ns
        ? ns.ToDisplayString() + "." + name
        : name;
}

static bool VisibleType(ITypeSymbol type)
{
    for (ITypeSymbol? current = type; current is not null; current = current.ContainingType)
        if (!Visible(current)) return false;
    return true;
}

static bool VisibleInterface(INamedTypeSymbol contract, CSharpCompilation allReader)
{
    var definition = contract.OriginalDefinition;
    INamedTypeSymbol? resolved = definition is IErrorTypeSymbol
        ? allReader.GetTypeByMetadataName(MetadataName(definition))
        : definition;
    return resolved is null || VisibleType(resolved);
}

static string Marker(ISymbol symbol) => symbol.GetAttributes().Any(a =>
    a.AttributeClass?.ToDisplayString() == "System.ComponentModel.EditorBrowsableAttribute" &&
    a.ConstructorArguments is [{ Value: 1 }]) ? "[EditorBrowsable(Never)] " : "";

static ISymbol? TypeBeforeMarker(System.Collections.Immutable.ImmutableArray<SymbolDisplayPart> parts, int marker)
{
    int depth = 0;
    for (int i = marker - 1; i >= 0; --i)
    {
        if (parts[i].Kind == SymbolDisplayPartKind.Punctuation)
        {
            if (parts[i].ToString() == ">") { ++depth; continue; }
            if (parts[i].ToString() == "<") { --depth; continue; }
        }
        if (depth == 0) return parts[i].Symbol;
    }
    return null;
}

static string Display(ISymbol symbol, SymbolDisplayFormat format, CSharpCompilation reader)
{
    var parts = symbol.ToDisplayParts(format);
    var result = new System.Text.StringBuilder();
    for (int i = 0; i < parts.Length; i++)
    {
        // Only discard Roslyn's synthetic reference annotation on a missing type
        // now known to be a value type. Nullable<T>'s own '?' follows that marker.
        var part = parts[i];
        if (part.Kind == SymbolDisplayPartKind.Punctuation && part.ToString() is "!" or "?" && i > 0 &&
            TypeBeforeMarker(parts, i) is IErrorTypeSymbol missing &&
            (part.ToString() == "!" || missing.NullableAnnotation == NullableAnnotation.Annotated))
        {
            var type = missing;
            var name = missing.MetadataName;
            while (type.ContainingType is IErrorTypeSymbol owner)
            {
                name = owner.MetadataName + "+" + name;
                type = owner;
            }
            if (type.ContainingNamespace is { IsGlobalNamespace: false } ns)
                name = ns.ToDisplayString() + "." + name;
            if (reader.GetTypeByMetadataName(name)?.IsValueType == true) continue;
        }
        result.Append(part.ToString());
    }
    return result.ToString();
}

void Visit(INamespaceOrTypeSymbol parent, List<string> lines, CSharpCompilation reader, CSharpCompilation allReader)
{
    foreach (var symbol in parent.GetMembers())
    {
        if (symbol is INamespaceSymbol ns) { Visit(ns, lines, reader, allReader); continue; }
        if (!Visible(symbol) || symbol is IMethodSymbol { AssociatedSymbol: not null }) continue;
        var text = Marker(symbol) + Display(symbol, format, reader);
        if (symbol is INamedTypeSymbol type)
        {
            var visibility = type.DeclaredAccessibility switch
            {
                Accessibility.Protected => "protected ",
                Accessibility.ProtectedOrInternal => "protected internal ",
                _ => "public "
            };
            var modifiers = type.TypeKind == TypeKind.Class ?
                (type.IsStatic ? "static " : type.IsAbstract ? "abstract " : type.IsSealed ? "sealed " : "") : "";
            text = visibility + modifiers + (type.IsReadOnly ? "readonly " : "") + (type.IsRefLikeType ? "ref " : "") + text;
            if (type.EnumUnderlyingType is { } underlying) text += " : " + Display(underlying, typeFormat, reader);
            if (type.BaseType is { SpecialType: SpecialType.None } baseType) text += " base " + Display(baseType, typeFormat, reader);
            foreach (var contract in type.Interfaces.Where(i => VisibleInterface(i, allReader)).Select(i => Display(i, typeFormat, reader)).Order(StringComparer.Ordinal))
                text += " implements " + contract;
            Visit(type, lines, reader, allReader);
        }
        if (symbol is IPropertySymbol property)
        {
            text += " {";
            foreach (var accessor in new[] { property.GetMethod, property.SetMethod })
            {
                if (accessor is null || !Visible(accessor)) continue;
                text += " " + Marker(accessor);
                if (accessor.DeclaredAccessibility != property.DeclaredAccessibility)
                    text += accessor.DeclaredAccessibility == Accessibility.ProtectedOrInternal ? "protected internal " : "protected ";
                text += accessor == property.GetMethod ? "get;" : accessor.IsInitOnly ? "init;" : "set;";
            }
            text += " }";
        }
        if (symbol is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true }) text = "required " + text;
        lines.Add(text);
    }
}
