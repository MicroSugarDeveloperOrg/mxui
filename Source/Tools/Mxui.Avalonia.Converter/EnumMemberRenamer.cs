namespace MicroSugar.Mxui.AvaloniaConverter;

/// <summary>
/// Seed "enumMembers" applied to attribute / setter values: for a Mxui property whose value type is an enum mapped from
/// an Avalonia enum (seed "valueTypes", or the same name), Avalonia member names become the Mxui ones. Flags
/// combinations (',' or '|') are renamed member by member.
/// </summary>
internal sealed class EnumMemberRenamer(MappingSeed seed, MxuiInventory inventory)
{
    private readonly Dictionary<string, Dictionary<string, string>> _byMxuiType = seed.EnumMembers
        .GroupBy(entry => Short(seed.ValueTypes.GetValueOrDefault(entry.Key) ?? entry.Key), StringComparer.Ordinal)
        .ToDictionary(group => group.Key,
            group => group.SelectMany(entry => entry.Value).GroupBy(pair => pair.Key).ToDictionary(pair => pair.Key, pair => pair.First().Value, StringComparer.Ordinal),
            StringComparer.Ordinal);

    private static string Short(string name) => name[(name.LastIndexOf('.') + 1)..];

    public string? Rename(string mxType, string mxProperty, string value)
    {
        if (inventory.PropertyValueType(mxType, mxProperty) is not { } valueType || !_byMxuiType.TryGetValue(valueType, out var members)) return null;
        var parts = value.Split(new[] { ',', '|' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !parts.Any(members.ContainsKey)) return null;
        return string.Join(", ", parts.Select(part => members.GetValueOrDefault(part) ?? part));
    }
}
