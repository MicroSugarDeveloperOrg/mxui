using System.Text.Json.Nodes;

namespace MicroSugar.Mxui.AvaloniaConverter;

/// <summary>Effective (inherited) properties and pseudo-classes of Mxui types, from the generated inventory
/// (Data/mxui.inventory.json). Converted output is validated against it so it compiles.</summary>
internal sealed class MxuiInventory
{
    private readonly Dictionary<string, JsonObject> _byName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, JsonObject> _byFullName = new(StringComparer.Ordinal);

    public MxuiInventory(string path)
    {
        var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        foreach (var node in root["types"]!.AsArray())
        {
            var type = node!.AsObject();
            _byName.TryAdd((string)type["name"]!, type);
            _byFullName[(string)type["fullName"]!] = type;
        }
        LoadBindingModes(path);
        LoadAvaloniaTypes(path);
    }

    // (Mxui type short name, Mxui property) -> Avalonia's default binding mode, where it differs from Mxui's; from the gap data
    // beside the inventory (gap-<version>.json, "mode <Avalonia> ≠ <Mxui>").
    private readonly Dictionary<(string Type, string Property), string> _sourceModes = new();
    private void LoadBindingModes(string inventoryPath)
    {
        var gap = Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(inventoryPath))!, "gap-*.json").OrderBy(file => file, StringComparer.Ordinal).LastOrDefault();
        if (gap is null) return;
        foreach (var type in JsonNode.Parse(File.ReadAllText(gap))!["types"] as JsonArray ?? [])
        {
            if ((string?)type!["mxui"] is not { } mxui) continue;
            var shortName = mxui[(mxui.LastIndexOf('.') + 1)..];
            foreach (var property in type["properties"] as JsonArray ?? [])
                foreach (var difference in property!["differences"] as JsonArray ?? [])
                    if ((string?)difference is { } text && text.StartsWith("mode ", StringComparison.Ordinal) && text.IndexOf('≠') is var at and > 0)
                        _sourceModes[(shortName, (string?)property["mxuiName"] ?? (string)property["name"]!)] = text[5..at].Trim();
        }
    }
    // Avalonia type name -> base type name, from the Avalonia inventory beside this one (avalonia-<version>.inventory.json).
    private readonly Dictionary<string, string?> _avaloniaBases = new(StringComparer.Ordinal);
    private readonly HashSet<string> _avaloniaConcrete = new(StringComparer.Ordinal);
    private void LoadAvaloniaTypes(string inventoryPath)
    {
        var source = Directory.EnumerateFiles(Path.GetDirectoryName(Path.GetFullPath(inventoryPath))!, "avalonia-*.inventory.json").OrderBy(file => file, StringComparer.Ordinal).LastOrDefault();
        if (source is null) return;
        foreach (var node in JsonNode.Parse(File.ReadAllText(source))!["types"] as JsonArray ?? [])
        {
            var name = (string)node!["name"]!;
            var baseType = (string?)node["baseType"];
            _avaloniaBases.TryAdd(name, baseType?[(baseType.LastIndexOf('.') + 1)..]);
            if (node["isAbstract"]?.GetValue<bool>() != true && node["xamlVisible"]?.GetValue<bool>() != false) _avaloniaConcrete.Add(name);
        }
    }
    /// <summary>Concrete Avalonia types deriving from <paramref name="avaloniaType"/> (itself excluded).</summary>
    public IEnumerable<string> AvaloniaDescendants(string avaloniaType)
    {
        foreach (var name in _avaloniaConcrete)
            for (var current = _avaloniaBases.GetValueOrDefault(name); current is not null; current = _avaloniaBases.GetValueOrDefault(current))
                if (current == avaloniaType) { yield return name; break; }
    }
    /// <summary>Whether Avalonia type <paramref name="type"/> is <paramref name="baseType"/> or derives from it.</summary>
    public bool AvaloniaDerives(string type, string baseType)
    {
        for (string? current = type; current is not null; current = _avaloniaBases.GetValueOrDefault(current))
            if (current == baseType) return true;
        return false;
    }
    /// <summary>Whether Mxui type <paramref name="type"/> is <paramref name="baseType"/> or derives from it.</summary>
    public bool Derives(string type, string baseType) => Chain(type).Any(entry => (string)entry["name"]! == baseType);

    /// <summary>Avalonia's default binding mode for an effective property when it differs from Mxui's, else null.</summary>
    public string? SourceBindingMode(string type, string property)
    {
        foreach (var entry in Chain(type))
            if (_sourceModes.TryGetValue(((string)entry["name"]!, property), out var mode)) return mode;
        return null;
    }

    public bool HasType(string name) => _byName.ContainsKey(name);
    /// <summary>Only controls carry style classes (columns and other declarations do not).</summary>
    public bool IsControl(string name) => Chain(name).Any(entry => (string)entry["name"]! == "DrawingControl");

    private IEnumerable<JsonObject> Chain(string name)
    {
        for (var type = _byName.GetValueOrDefault(name); type is not null;
             type = type["baseType"] is { } baseType ? _byFullName.GetValueOrDefault((string)baseType!) : null)
            yield return type;
    }

    /// <summary>Writable properties only, unless <paramref name="allowReadOnly"/> (property elements fill read-only collections).</summary>
    public bool HasProperty(string type, string property, bool allowReadOnly = false) =>
        Chain(type).Any(entry => (entry["properties"] as JsonArray ?? []).Any(p => (string)p!["name"]! == property && (allowReadOnly || p["isReadOnly"]?.GetValue<bool>() != true)));

    /// <summary>The value type name of an effective property (nullable marker and namespace removed), or null.</summary>
    public string? PropertyValueType(string type, string property)
    {
        foreach (var entry in Chain(type))
            foreach (var p in entry["properties"] as JsonArray ?? [])
                if ((string)p!["name"]! == property && (string?)p["valueType"] is { } valueType)
                    return valueType.TrimEnd('?')[(valueType.TrimEnd('?').LastIndexOf('.') + 1)..];
        return null;
    }

    public bool IsPropertyNullable(string type, string property)
    {
        foreach (var entry in Chain(type))
            foreach (var p in entry["properties"] as JsonArray ?? [])
                if ((string)p!["name"]! == property && (string?)p["valueType"] is { } valueType)
                    return valueType.EndsWith("?", StringComparison.Ordinal);
        return false;
    }

    /// <summary>Attached properties are recorded on their target type, not their owner; match by name.</summary>
    public bool HasAttachedProperty(string name) =>
        _byName.Values.Any(entry => (entry["attachedProperties"] as JsonArray ?? []).Any(p => (string)p!["name"]! == name));

    public bool HasPseudoClass(string type, string state)
    {
        foreach (var entry in Chain(type))
        {
            if ((entry["pseudoClasses"] as JsonArray ?? []).Any(p => (string)p! == state)) return true;
            if (entry["pseudoClassesReplaceBase"] is JsonValue replace && (bool)replace) return false;
        }
        return false;
    }
}
