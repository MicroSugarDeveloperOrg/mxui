using System.Text.Json;
using System.Text.Json.Nodes;
using MicroSugar.Mxui.Drawing.Css.Compiler;

namespace MicroSugar.Mxui.LanguageServer;

public sealed record LanguageType(string Name, string ClrName, IReadOnlySet<string> Properties, bool Native)
{
    public IReadOnlyDictionary<string, string>? CollectionMembers { get; init; }
}
public sealed class LanguageCatalog
{
    // Match build-time discovery's CLR-property alias spelling, including digits/acronyms.
    internal static string PropertyAlias(string name) => System.Text.RegularExpressions.Regex.Replace(name,
        "([a-z])([A-Z])", "$1-$2", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50)).ToLowerInvariant();
    public Dictionary<string, LanguageType> Types { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Properties { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string[]> Namespaces { get; } = new(StringComparer.Ordinal);
    public JsonObject Metadata { get; }
    private long _bytes;
    public LanguageCatalog(IEnumerable<string>? files = null)
    {
        using var builtin = BuiltInCompilerMetadata.Merge();
        Metadata = JsonNode.Parse(builtin.RootElement.GetRawText())!.AsObject();
        var packaged = Path.Combine(AppContext.BaseDirectory, "framework-catalog.json");
        if (File.Exists(packaged)) MergeFile(packaged);
        foreach (var file in files ?? []) MergeFile(file);
        Validate();
        foreach (var table in new[] { "objects", "nativeObjects" })
            foreach (var entry in Metadata[table] as JsonObject ?? [])
            {
                var item = entry.Value!; var properties = item["properties"];
                var names = properties is JsonArray array ? array.Select(n => n!.GetValue<string>()) :
                    properties is JsonObject map ? map.Select(n => n.Key) : [];
                Types[entry.Key] = new(entry.Key, item["type"]!.GetValue<string>(), names.ToHashSet(StringComparer.Ordinal), table == "nativeObjects")
                {
                    CollectionMembers = (item["collections"] as JsonObject)?.ToDictionary(slot => slot.Key,
                        slot => slot.Value!["member"]!.GetValue<string>(), StringComparer.Ordinal)
                };
            }
        foreach (var entry in Metadata["types"] as JsonObject ?? [])
            Types.TryAdd(entry.Key, new(entry.Key, entry.Value!.GetValue<string>(), new HashSet<string>(), false));
        foreach (var entry in Metadata["properties"] as JsonObject ?? [])
            Properties[entry.Key] = entry.Value?["kind"]?.GetValue<string>() ?? "Object";
        foreach (var mapping in Metadata["xmlnsDefinitions"] as JsonArray ?? [])
        {
            var uri = mapping!["xmlNamespace"]!.GetValue<string>(); var clr = mapping["clrNamespace"]!.GetValue<string>();
            Namespaces[uri] = Namespaces.GetValueOrDefault(uri, []).Append(clr).Distinct().ToArray();
        }
    }
    private void Validate()
    {
        foreach (var name in new[] { "types", "properties", "objects", "nativeObjects", "attachedProperties" })
            if (Metadata[name] is { } table && table is not JsonObject) throw new FormatException("Catalog table must be an object: " + name);
        foreach (var table in new[] { "objects", "nativeObjects" })
            foreach (var entry in Metadata[table] as JsonObject ?? [])
            {
                if (entry.Value is not JsonObject item || item["type"] is not JsonValue identity || !identity.TryGetValue<string>(out _))
                    throw new FormatException("Invalid type catalog entry: " + entry.Key);
                if (item["properties"] is JsonArray properties)
                {
                    foreach (var property in properties)
                        if (property is not JsonValue value || !value.TryGetValue<string>(out _)) throw new FormatException("Invalid property name in " + entry.Key);
                }
                else if (item["properties"] is not JsonObject && item["properties"] is not null) throw new FormatException("Invalid type properties: " + entry.Key);
                if (item["collections"] is { } collections)
                {
                    if (collections is not JsonObject slots) throw new FormatException("Invalid type collections: " + entry.Key);
                    foreach (var slot in slots)
                        if (slot.Value is not JsonObject description || description["member"] is not JsonValue member ||
                            !member.TryGetValue<string>(out var name) || string.IsNullOrWhiteSpace(name))
                            throw new FormatException("Invalid collection member: " + entry.Key + "." + slot.Key);
                }
            }
        foreach (var entry in Metadata["types"] as JsonObject ?? [])
            if (entry.Value is not JsonValue value || !value.TryGetValue<string>(out _)) throw new FormatException("Invalid type identity: " + entry.Key);
        foreach (var entry in Metadata["properties"] as JsonObject ?? [])
            if (entry.Value is not JsonObject property || property["kind"] is not JsonValue kind || !kind.TryGetValue<string>(out _))
                throw new FormatException("Invalid property kind: " + entry.Key);
        if (Metadata["xmlnsDefinitions"] is { } mappings && mappings is not JsonArray) throw new FormatException("xmlnsDefinitions must be an array.");
        foreach (var mapping in Metadata["xmlnsDefinitions"] as JsonArray ?? [])
            if (mapping is not JsonObject item || item["xmlNamespace"] is not JsonValue uri || !uri.TryGetValue<string>(out _) ||
                item["clrNamespace"] is not JsonValue clr || !clr.TryGetValue<string>(out _)) throw new FormatException("Invalid namespace mapping.");
    }
    private void MergeFile(string path)
    {
        var info = new FileInfo(path);
        _bytes += info.Length;
        if (info.Length > 8 * 1024 * 1024 || _bytes > 32 * 1024 * 1024) throw new FormatException("Language catalogs exceed the 8 MiB per-file / 32 MiB aggregate budget: " + path);
        var root = JsonNode.Parse(File.ReadAllText(path), documentOptions: new JsonDocumentOptions { MaxDepth = 64 })?.AsObject()
            ?? throw new FormatException("Invalid language catalog: " + path);
        if (root.ContainsKey("Version"))
        {
            if (root["Version"]!.GetValue<int>() != 1) throw new FormatException("Unsupported metadata index version.");
            root = root["Symbols"]!.AsObject();
        }
        foreach (var table in root)
            if (table.Value is JsonObject values)
            {
                if (Metadata[table.Key] is not JsonObject target) Metadata[table.Key] = target = new JsonObject();
                foreach (var item in values) target[item.Key] = item.Value?.DeepClone();
            }
            else if (table.Key == "xmlnsDefinitions" && table.Value is JsonArray definitions)
            {
                if (Metadata[table.Key] is not JsonArray target) Metadata[table.Key] = target = new JsonArray();
                foreach (var item in definitions) target.Add(item?.DeepClone());
            }
    }
    public LanguageType? Resolve(string qualifiedName, IReadOnlyDictionary<string, string> prefixes)
    {
        var colon = qualifiedName.IndexOf(':');
        var prefix = colon < 0 ? "" : qualifiedName[..colon]; var name = qualifiedName[(colon + 1)..];
        if (!prefixes.TryGetValue(prefix, out var uri)) return colon < 0 ? Types.GetValueOrDefault(name) : null;
        if (Types.TryGetValue("{" + uri + "}" + name, out var exact)) return exact;
        var candidates = uri.StartsWith("using:", StringComparison.Ordinal) ? new[] { uri[6..] } : Namespaces.GetValueOrDefault(uri, []);
        foreach (var ns in candidates)
            if (Types.Values.FirstOrDefault(t => t.ClrName == "global::" + ns + "." + name) is { } result) return result;
        if (uri is "urn:mxui:drawing" or "urn:mxui:drawing-resources" or "urn:mxui:drawing-styles" or "urn:mxui:native" or "http://www.microsugar.com/mxui")
            return Types.GetValueOrDefault(name);
        return null;
    }
    /// <summary>Bindable fields that declare a property: the owner's own field, else the shared
    /// field, else every owner's field. Exported catalogs omit owners that use the shared field.</summary>
    public IReadOnlyList<string> DefinitionFields(string property, string? ownerClrName)
    {
        if (Metadata["properties"]?[property] is not JsonObject entry) return [];
        var owners = entry["owners"] as JsonObject;
        if (ownerClrName is not null && owners?[ownerClrName] is { } owned) return [owned.GetValue<string>()];
        if (entry["field"] is JsonValue field && field.TryGetValue<string>(out var shared) && !string.IsNullOrWhiteSpace(shared)) return [shared];
        return owners is null ? [] : owners.Select(owner => owner.Value!.GetValue<string>()).ToArray();
    }
    internal void MergeSourceProperties(CSharpModel model)
    {
        var discovered = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var entry in Types.ToArray())
        {
            var clrName = entry.Value.ClrName.Replace("global::", "", StringComparison.Ordinal);
            if (!discovered.TryGetValue(clrName, out var names))
                discovered[clrName] = names = model.Members(clrName).Where(member => member.Kind == "property" && member.IndexType is null).Select(member => member.Id.Split('.').Last()).ToArray();
            Types[entry.Key] = entry.Value with { Properties = entry.Value.Properties.Concat(names).ToHashSet(StringComparer.Ordinal) };
        }
    }
    public IEnumerable<string> Attributes(LanguageType? type) => type is { Properties.Count: > 0 } ? type.Properties : Properties.Keys.Where(p => !p.Contains('-'));
}
