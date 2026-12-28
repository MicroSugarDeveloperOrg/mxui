using System.Text.Json;
using NuGet.Versioning;

if (args.Length < 2)
    throw new ArgumentException("Expected the restored package list and at least one advisory data file.");

using var restored = JsonDocument.Parse(File.ReadAllText(args[0]));
var packages = restored.RootElement.EnumerateArray().Select(package =>
{
    string id = package.GetProperty("id").GetString()!;
    string version = package.GetProperty("version").GetString()!;
    return (Id: id, Version: version, Parsed: NuGetVersion.Parse(version));
}).ToArray();
var matches = new Dictionary<(string Id, string Version, string Url), (int Severity, string Range)>();
foreach (string path in args.Skip(1))
{
    using var advisories = JsonDocument.Parse(File.ReadAllText(path));
    if (advisories.RootElement.ValueKind != JsonValueKind.Object)
        throw new InvalidDataException($"An advisory dataset must be an object: {path}");
    foreach (var package in packages)
    {
        if (!advisories.RootElement.TryGetProperty(package.Id.ToLowerInvariant(), out var entries)) continue;
        foreach (var entry in entries.EnumerateArray())
        {
            string range = entry.GetProperty("versions").GetString()!;
            if (!VersionRange.Parse(range).Satisfies(package.Parsed)) continue;
            string url = entry.GetProperty("url").GetString()!;
            matches[(package.Id, package.Version, url)] = (entry.GetProperty("severity").GetInt32(), range);
        }
    }
}

using var output = new Utf8JsonWriter(Console.OpenStandardOutput());
output.WriteStartArray();
foreach (var hit in matches.OrderBy(hit => hit.Key.Id, StringComparer.Ordinal)
    .ThenBy(hit => hit.Key.Version, StringComparer.Ordinal).ThenBy(hit => hit.Key.Url, StringComparer.Ordinal))
{
    output.WriteStartObject();
    output.WriteString("id", hit.Key.Id);
    output.WriteString("version", hit.Key.Version);
    output.WriteString("url", hit.Key.Url);
    output.WriteNumber("severity", hit.Value.Severity);
    output.WriteString("affectedVersions", hit.Value.Range);
    output.WriteEndObject();
}
output.WriteEndArray();
