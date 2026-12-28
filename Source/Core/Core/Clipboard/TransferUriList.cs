using System.Text;

namespace MicroSugar.Mxui;

/// <summary>RFC 2483 URI-list metadata, never an authority to open a URI.</summary>
public static class TransferUriList
{
    public const string Format = "text/uri-list";
    public const int MaximumItems = 128;
    public const int MaximumCharacters = 65536;
    public static IReadOnlyList<Uri> Parse(string? text)
    {
        if (text is null) return Array.Empty<Uri>();
        if (text.Length > MaximumCharacters) throw new FormatException("URI list exceeds its budget.");
        var result = new List<Uri>(); var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in text.Split('\n'))
        {
            var value = line.Trim(); if (value.Length == 0 || value[0] == '#') continue;
            if (value.Any(char.IsControl) || !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                uri.IsFile && !value.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrEmpty(uri.UserInfo) || uri.Scheme is "javascript" or "data" or "about")
                throw new FormatException("Invalid import URI.");
            if (!unique.Add(uri.AbsoluteUri)) continue;
            if (result.Count == MaximumItems) throw new FormatException("Too many import URIs.");
            result.Add(uri);
        }
        return result.AsReadOnly();
    }
    public static string Encode(IEnumerable<Uri> uris)
    {
        if (uris is null) throw new ArgumentNullException(nameof(uris));
        var text = new StringBuilder(); var count = 0;
        foreach (var uri in uris)
        {
            if (++count > MaximumItems || uri is null || !uri.IsAbsoluteUri) throw new ArgumentException("Invalid URI list.", nameof(uris));
            text.Append(uri.AbsoluteUri).Append("\r\n");
            if (text.Length > MaximumCharacters) throw new ArgumentException("URI list exceeds its budget.", nameof(uris));
        }
        var value = text.ToString(); Parse(value); return value;
    }
    public static DataTransferPackage WithUris(this DataTransferPackage data, IEnumerable<Uri> uris) => data.WithText(Encode(uris), Format);
}
