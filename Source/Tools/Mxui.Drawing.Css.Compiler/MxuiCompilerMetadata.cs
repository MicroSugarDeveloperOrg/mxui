using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Explicit build-only metadata exchange; no CLR discovery or code execution.</summary>
public static class MxuiCompilerMetadata
{
    private static readonly HashSet<string> Tables = new(StringComparer.Ordinal)
    { "types", "properties", "objects", "nativeObjects", "borrowedObjects", "attachedProperties",
      "bindingSources", "bindingConverters", "staticMembers", "resourceFactories", "effects" };

    public static void Export(string assembly, string output, IEnumerable<string> files)
    {
        ValidateAssembly(assembly);
        var symbols = new JsonObject();
        foreach (var file in files.OrderBy(p => p, StringComparer.Ordinal))
        {
            var fragment = ReadSymbols(File.ReadAllText(file), file);
            Combine(symbols, fragment, null, file);
        }
        var index = new JsonObject { ["Version"] = 1, ["Assembly"] = assembly, ["Symbols"] = symbols };
        var text = index.ToJsonString();
        output = Path.GetFullPath(output);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        if (!File.Exists(output) || File.ReadAllText(output) != text) File.WriteAllText(output, text);
    }

    internal static JsonObject ReadIndexes(IEnumerable<string> paths, JsonObject overrides)
    {
        var result = new JsonObject();
        var assemblies = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            var index = JsonNode.Parse(File.ReadAllText(path)) as JsonObject
                ?? throw new FormatException("Metadata index must be an object: " + path);
            if (index["Version"] is not JsonValue version || !version.TryGetValue<int>(out var number) || number != 1 ||
                index["Assembly"] is not JsonValue identity || !identity.TryGetValue<string>(out var assembly) ||
                index["Symbols"] is not JsonObject symbols)
                throw new FormatException("Invalid or unsupported metadata index: " + path);
            ValidateAssembly(assembly);
            if (!assemblies.Add(assembly)) throw new FormatException("Duplicate metadata assembly: " + assembly);
            Combine(result, ReadSymbols(symbols.ToJsonString(), path), overrides, path);
        }
        return result;
    }

    private static JsonObject ReadSymbols(string source, string origin)
    {
        var symbols = JsonNode.Parse(source) as JsonObject ?? throw new FormatException("Metadata must be an object: " + origin);
        foreach (var entry in symbols)
        {
            if (entry.Key == "xmlnsDefinitions")
            {
                if (entry.Value is not JsonArray definitions) throw new FormatException("xmlnsDefinitions must be an array: " + origin);
                var mappings = new Dictionary<string, List<string>>();
                foreach (var definition in definitions)
                {
                    if (definition is not JsonObject mapping || mapping["xmlNamespace"] is not JsonValue uri ||
                        !uri.TryGetValue<string>(out var xml) || mapping["clrNamespace"] is not JsonValue clr || !clr.TryGetValue<string>(out var ns))
                        throw new FormatException("Invalid namespace definition: " + origin);
                    XamlNamespaceMappings.Add(mappings, xml, ns);
                }
                continue;
            }
            if (!Tables.Contains(entry.Key) || entry.Value is not JsonObject table)
                throw new FormatException("Library metadata requires a known symbol table; useBuiltInSymbols and xmlnsAssemblies are application-only: " + entry.Key + " in " + origin);
            foreach (var symbol in table)
            {
                if (string.IsNullOrWhiteSpace(symbol.Key) || symbol.Value is null ||
                    (entry.Key == "types" ? symbol.Value is not JsonValue type || !type.TryGetValue<string>(out var name) ||
                        !DrawingCssCompiler.IsValidQualifiedType(name) : symbol.Value is not JsonObject))
                    throw new FormatException("Invalid metadata entry: " + entry.Key + "." + symbol.Key + " in " + origin);
                if (symbol.Value is JsonObject body) ValidateEntry(entry.Key, symbol.Key, body, origin);
            }
        }
        return symbols;
    }

    private static void ValidateEntry(string table, string key, JsonObject body, string origin)
    {
        FormatException Invalid() => new("Invalid library declaration: " + table + "." + key + " in " + origin);
        string Text(string member) => body[member] is JsonValue value && value.TryGetValue<string>(out var text) ? text : throw Invalid();
        if (body.ContainsKey("type") && !DrawingCssCompiler.IsValidQualifiedType(Text("type"))) throw Invalid();
        if (table is "objects" or "nativeObjects" or "borrowedObjects" or "resourceFactories" or "effects" or "bindingConverters")
        {
            if (!DrawingCssCompiler.IsValidQualifiedType(Text("type"))) throw Invalid();
        }
        if (table == "resourceFactories" && !DrawingCssCompiler.IsValidQualifiedType(Text("factory"))) throw Invalid();
        if (table == "bindingSources")
        {
            if (!Enum.TryParse<DrawingCssValueKind>(Text("kind"), false, out var sourceKind) ||
                !DrawingCssCompiler.IsBindingKind(sourceKind)) throw Invalid();
            if (body.TryGetPropertyValue("nullable", out var optionalSource) &&
                (optionalSource is not JsonValue flag || !flag.TryGetValue<bool>(out _))) throw Invalid();
        }
        if (table is "properties" or "attachedProperties")
        {
            if (!Enum.TryParse<DrawingCssValueKind>(Text("kind"), false, out var kind) || !Enum.IsDefined(kind)) throw Invalid();
            var nullable = false;
            if (body.TryGetPropertyValue("nullable", out var optional) &&
                (optional is not JsonValue flag || !flag.TryGetValue<bool>(out nullable))) throw Invalid();
            if (nullable && !DrawingCssCompiler.IsNullableKind(kind)) throw Invalid();
            var field = Text("field");
            if (body.TryGetPropertyValue("owners", out var owners))
            {
                if (owners is not JsonObject fields || fields.Count == 0 || table == "attachedProperties") throw Invalid();
                foreach (var owner in fields)
                    if (!DrawingCssCompiler.IsValidQualifiedType(owner.Key) || owner.Value is not JsonValue value ||
                        !value.TryGetValue<string>(out var member) || !DrawingCssCompiler.IsValidQualifiedType(member)) throw Invalid();
                var normalized = new JsonObject();
                foreach (var owner in fields)
                {
                    var identity = owner.Key.StartsWith("global::", StringComparison.Ordinal) ? owner.Key : "global::" + owner.Key;
                    var member = owner.Value!.GetValue<string>();
                    member = member.StartsWith("global::", StringComparison.Ordinal) ? member : "global::" + member;
                    if (normalized.TryGetPropertyValue(identity, out var previous) && previous!.GetValue<string>() != member) throw Invalid();
                    normalized[identity] = member;
                }
                body["owners"] = normalized;
                if (field.Length > 0 && !DrawingCssCompiler.IsValidQualifiedType(field)) throw Invalid();
            }
            else if (!DrawingCssCompiler.IsValidQualifiedType(field)) throw Invalid();
            if (body.TryGetPropertyValue("ownerKinds", out var kinds))
            {
                if (table != "properties" || body["owners"] is not JsonObject declared || kinds is not JsonObject options) throw Invalid();
                var normalized = new JsonObject();
                foreach (var owner in options)
                {
                    var identity = owner.Key.StartsWith("global::", StringComparison.Ordinal) ? owner.Key : "global::" + owner.Key;
                    if (!declared.ContainsKey(identity) || owner.Value is not JsonValue value ||
                        !value.TryGetValue<string>(out var text) || !Enum.TryParse<DrawingCssValueKind>(text, out var ownerKind) || !Enum.IsDefined(ownerKind)) throw Invalid();
                    if (normalized.TryGetPropertyValue(identity, out var previous) && previous!.GetValue<string>() != text) throw Invalid();
                    normalized[identity] = text;
                }
                body["ownerKinds"] = normalized;
            }
            if (body.TryGetPropertyValue("ownerNullable", out var nullability))
            {
                if (table != "properties" || body["owners"] is not JsonObject declared ||
                    nullability is not JsonObject options) throw Invalid();
                var normalized = new JsonObject();
                foreach (var owner in options)
                {
                    var identity = owner.Key.StartsWith("global::", StringComparison.Ordinal) ? owner.Key : "global::" + owner.Key;
                    if (!declared.ContainsKey(identity) || owner.Value is not JsonValue value ||
                        !value.TryGetValue<bool>(out var optionalOwner)) throw Invalid();
                    var ownerKind = body["ownerKinds"]?[identity]?.GetValue<string>() is { } ownerKindText
                        ? Enum.Parse<DrawingCssValueKind>(ownerKindText) : kind;
                    if (optionalOwner && !DrawingCssCompiler.IsNullableKind(ownerKind)) throw Invalid();
                    if (normalized.TryGetPropertyValue(identity, out var previous) && previous!.GetValue<bool>() != optionalOwner) throw Invalid();
                    normalized[identity] = optionalOwner;
                }
                body["ownerNullable"] = normalized;
            }
        }
        if (body.TryGetPropertyValue("readOnly", out var readOnlyFlag) &&
            (table != "properties" || readOnlyFlag is not JsonValue readFlag || !readFlag.TryGetValue<bool>(out _))) throw Invalid();
        if (table == "properties" && body.TryGetPropertyValue("ownerReadOnly", out var readOnlyOwners))
        {
            if (body["owners"] is not JsonObject declared || readOnlyOwners is not JsonObject options) throw Invalid();
            var normalized = new JsonObject();
            foreach (var owner in options)
            {
                var identity = owner.Key.StartsWith("global::", StringComparison.Ordinal) ? owner.Key : "global::" + owner.Key;
                if (!declared.ContainsKey(identity) || owner.Value is not JsonValue flag || !flag.TryGetValue<bool>(out var readOnly)) throw Invalid();
                if (normalized.TryGetPropertyValue(identity, out var previous) && previous!.GetValue<bool>() != readOnly) throw Invalid();
                normalized[identity] = readOnly;
            }
            body["ownerReadOnly"] = normalized;
        }
        if (table == "objects")
        {
            if (!Enum.TryParse<DrawingXamlContentKind>(Text("content"), false, out var mode) || !Enum.IsDefined(mode) ||
                body["properties"] is not JsonArray allowed || allowed.Any(item => item is not JsonValue value || !value.TryGetValue<string>(out _))) throw Invalid();
        }
        if (table == "nativeObjects" && (!Enum.TryParse<NativeXamlContentKind>(Text("content"), false, out var nativeMode) ||
            !Enum.IsDefined(nativeMode) || body["properties"] is not JsonObject)) throw Invalid();
    }

    internal static void Combine(JsonObject target, JsonObject source, JsonObject? overrides, string origin)
    {
        foreach (var entry in source)
        {
            if (entry.Value is JsonArray array)
            {
                var destination = target[entry.Key] as JsonArray;
                if (destination is null) target[entry.Key] = destination = new JsonArray();
                foreach (var item in array)
                    if (!destination.Any(existing => JsonNode.DeepEquals(existing, item))) destination.Add(item?.DeepClone());
                continue;
            }
            var additions = (JsonObject)entry.Value!;
            var table = target[entry.Key] as JsonObject;
            if (table is null) target[entry.Key] = table = new JsonObject();
            foreach (var symbol in additions)
            {
                if (table.TryGetPropertyValue(symbol.Key, out var previous) && !JsonNode.DeepEquals(previous, symbol.Value))
                {
                    if (entry.Key == "properties" && TryCombineOwners(previous, symbol.Value, out var combined))
                    { table[symbol.Key] = combined; continue; }
                    if (overrides?[entry.Key] is not JsonObject local || !local.ContainsKey(symbol.Key))
                        throw new FormatException("Conflicting library metadata: " + entry.Key + "." + symbol.Key + " in " + origin + "; provide an explicit application Symbols override.");
                }
                table[symbol.Key] = symbol.Value?.DeepClone();
            }
        }
    }

    internal static bool TryCombineOwners(JsonNode? left, JsonNode? right, out JsonObject combined)
    {
        combined = null!;
        if (left is not JsonObject a || right is not JsonObject b || a["owners"] is not JsonObject first || b["owners"] is not JsonObject second)
            return false;
        var aHeader = (JsonObject)a.DeepClone(); aHeader.Remove("owners");
        var bHeader = (JsonObject)b.DeepClone(); bHeader.Remove("owners");
        aHeader.Remove("ownerNullable"); bHeader.Remove("ownerNullable");
        aHeader.Remove("nullable"); bHeader.Remove("nullable");
        aHeader.Remove("ownerReadOnly"); bHeader.Remove("ownerReadOnly");
        aHeader.Remove("readOnly"); bHeader.Remove("readOnly");
        aHeader.Remove("ownerKinds"); bHeader.Remove("ownerKinds");
        aHeader.Remove("kind"); bHeader.Remove("kind");
        aHeader.Remove("ownerKeywords"); bHeader.Remove("ownerKeywords");
        if (!JsonNode.DeepEquals(aHeader, bHeader)) return false;
        var owners = (JsonObject)first.DeepClone();
        var optionalOwners = new JsonObject();
        var readOwners = new JsonObject();
        var kindOwners = new JsonObject();
        string KindFor(JsonObject entry, string owner) => entry["ownerKinds"]?[owner]?.GetValue<string>() ?? entry["kind"]!.GetValue<string>();
        bool ReadOnlyFor(JsonObject entry, string owner) =>
            entry["ownerReadOnly"] is JsonObject options && options[owner] is JsonValue flag
                ? flag.GetValue<bool>() : entry["readOnly"]?.GetValue<bool>() ?? false;
        bool NullableFor(JsonObject entry, string owner) =>
            entry["ownerNullable"] is JsonObject options && options[owner] is JsonValue flag
                ? flag.GetValue<bool>() : entry["nullable"]?.GetValue<bool>() ?? false;
        foreach (var owner in first) optionalOwners[owner.Key] = NullableFor(a, owner.Key);
        foreach (var owner in first) readOwners[owner.Key] = ReadOnlyFor(a, owner.Key);
        foreach (var owner in first) kindOwners[owner.Key] = KindFor(a, owner.Key);
        foreach (var owner in second)
        {
            if (owners.TryGetPropertyValue(owner.Key, out var previous) && !JsonNode.DeepEquals(previous, owner.Value)) return false;
            if (first.ContainsKey(owner.Key) && NullableFor(a, owner.Key) != NullableFor(b, owner.Key)) return false;
            if (first.ContainsKey(owner.Key) && ReadOnlyFor(a, owner.Key) != ReadOnlyFor(b, owner.Key)) return false;
            if (first.ContainsKey(owner.Key) && KindFor(a, owner.Key) != KindFor(b, owner.Key)) return false;
            owners[owner.Key] = owner.Value?.DeepClone();
            optionalOwners[owner.Key] = NullableFor(b, owner.Key);
            readOwners[owner.Key] = ReadOnlyFor(b, owner.Key);
            kindOwners[owner.Key] = KindFor(b, owner.Key);
        }
        // XAML keyword declarations are per owner; an owner keeps one meaning.
        var keywordOwners = (a["ownerKeywords"] as JsonObject)?.DeepClone() as JsonObject ?? new JsonObject();
        foreach (var declared in b["ownerKeywords"] as JsonObject ?? new JsonObject())
        {
            if (keywordOwners.TryGetPropertyValue(declared.Key, out var existing) && !JsonNode.DeepEquals(existing, declared.Value)) return false;
            keywordOwners[declared.Key] = declared.Value?.DeepClone();
        }
        combined = (JsonObject)a.DeepClone(); combined["owners"] = owners;
        if (keywordOwners.Count > 0) combined["ownerKeywords"] = keywordOwners;
        combined["ownerKinds"] = kindOwners;
        combined.Remove("readOnly");
        if (a.ContainsKey("ownerReadOnly") || b.ContainsKey("ownerReadOnly") || a.ContainsKey("readOnly") || b.ContainsKey("readOnly"))
            combined["ownerReadOnly"] = readOwners;
        if (a.ContainsKey("ownerNullable") || b.ContainsKey("ownerNullable") ||
            (a["nullable"]?.GetValue<bool>() ?? false) != (b["nullable"]?.GetValue<bool>() ?? false))
            combined["ownerNullable"] = optionalOwners;
        return true;
    }

    private static void ValidateAssembly(string assembly)
    {
        if (string.IsNullOrWhiteSpace(assembly) || assembly is "." or ".." || assembly.Any(c => !char.IsLetterOrDigit(c) && c is not '.' and not '_' and not '-'))
            throw new FormatException("Invalid metadata assembly name: " + assembly);
    }
}
