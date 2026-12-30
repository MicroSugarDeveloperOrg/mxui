namespace MicroSugar.Mxui.LanguageServer;

// Keep protocol URIs untouched. File identity and filesystem access share the
// same conversion, including the encoded drive separator emitted by VS Code.
internal sealed class DocumentUris : IEqualityComparer<string>
{
    internal static readonly DocumentUris Instance = new();
    private static readonly StringComparer Paths = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal static string LocalPath(Uri uri)
    {
        var path = uri.LocalPath;
        if (OperatingSystem.IsWindows() && path.Length >= 4 && path[0] == '/' &&
            char.IsAsciiLetter(path[1]) && path[2] == ':' && path[3] == '/')
            path = path[1..];
        return Path.GetFullPath(path);
    }

    private static string? Key(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.IsFile ? LocalPath(uri) : null;

    public bool Equals(string? x, string? y) =>
        x == y || (x != null && y != null && Key(x) is { } path && Paths.Equals(path, Key(y)));

    public int GetHashCode(string value) =>
        Key(value) is { } path ? Paths.GetHashCode(path) : StringComparer.Ordinal.GetHashCode(value);
}
