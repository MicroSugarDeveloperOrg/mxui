using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MicroSugar.Mxui.LanguageServer;

/// <summary>Editor-only projection of compiler metadata. Do not ship repeated
/// runtime template/animation factories and owner conversion tables to the IDE.</summary>
public static class LanguageCatalogExporter
{
    public static void Export(JsonElement metadata, string path)
    {
        var source = JsonNode.Parse(metadata.GetRawText())!.AsObject();
        var result = new JsonObject();
        foreach (var name in new[] { "types", "xmlnsDefinitions", "bindingSources" })
            if (source[name] is { } value) result[name] = value.DeepClone();
        foreach (var name in new[] { "objects", "nativeObjects" })
        {
            var table = new JsonObject();
            foreach (var entry in source[name] as JsonObject ?? [])
                table[entry.Key] = Select(entry.Value!.AsObject(), "type", "properties", "collections");
            result[name] = table;
        }
        foreach (var name in new[] { "properties", "attachedProperties", "valueTypes" })
        {
            var table = new JsonObject();
            foreach (var entry in source[name] as JsonObject ?? [])
                table[entry.Key] = name == "valueTypes" ? Select(entry.Value!.AsObject(), "type") :
                    Property(entry.Value!.AsObject());
            result[name] = table;
        }
        var json = result.ToJsonString();
        if (Encoding.UTF8.GetByteCount(json) > 8 * 1024 * 1024)
            throw new FormatException("Exported language catalog exceeds the IDE 8 MiB per-file budget: " +
                string.Join(", ", result.Select(table => table.Key + "=" + Encoding.UTF8.GetByteCount(table.Value!.ToJsonString()))));
        File.WriteAllText(path, json);
    }
    // LanguageCatalog.DefinitionFields falls back to the shared field for an owner
    // without its own entry, so an entry that repeats that field carries no information.
    private static JsonObject Property(JsonObject source)
    {
        var result = Select(source, "kind", "field", "owners");
        if (result["owners"] is not JsonObject owners || result["field"]?.GetValue<string>() is not { } field || string.IsNullOrWhiteSpace(field)) return result;
        foreach (var owner in owners.Where(owner => owner.Value?.GetValue<string>() == field).Select(owner => owner.Key).ToArray()) owners.Remove(owner);
        if (owners.Count == 0) result.Remove("owners");
        return result;
    }
    private static JsonObject Select(JsonObject source, params string[] names)
    {
        var result = new JsonObject();
        foreach (var name in names) if (source[name] is { } value) result[name] = value.DeepClone();
        return result;
    }
}
