namespace MicroSugar.Mxui;

/// <summary>Stable portable document formats. These names do not load their optional controls.</summary>
public static class DataTransferFormats
{
    public const string RichText = "application/vnd.mxui.richtext+xml";
    public const string Flow = "application/vnd.mxui.flow+xml";
    public const string Ink = "application/vnd.mxui.ink+xml";
    public const string BlockDocument = "application/vnd.mxui.document+xml";
    public const string Markdown = "text/markdown";
    private const string ApplicationPrefix = "application/x-mxui-app.";
    private const int MaximumApplicationIdLength = 96;

    /// <summary>The portable format name for an application's own data, for example "arc-markdown" gives
    /// "application/x-mxui-app.arc-markdown". Clipboard and drag-and-drop accept it on every platform, and any Mxui
    /// application that uses the same identifier can read it.</summary>
    /// <param name="id">1 to 96 ASCII letters, digits, '.' or '-'. Case is ignored.</param>
    public static string Application(string id)
    {
        if (id is null) throw new ArgumentNullException(nameof(id));
        if (!IsApplicationId(id))
            throw new ArgumentException($"\"{id}\" is not an application format identifier. Use 1 to {MaximumApplicationIdLength} ASCII letters, digits, '.' or '-'.", nameof(id));
        return ApplicationPrefix + id.ToLowerInvariant();
    }

    /// <summary>Gets the lower-case identifier of a name made by <see cref="Application"/>. Returns false for any other name.</summary>
    public static bool TryGetApplicationId(string format, out string? id)
    {
        id = null;
        if (format is null || !format.StartsWith(ApplicationPrefix, StringComparison.OrdinalIgnoreCase)) return false;
        var value = format.Substring(ApplicationPrefix.Length);
        if (!IsApplicationId(value)) return false;
        id = value.ToLowerInvariant();
        return true;
    }

    private static bool IsApplicationId(string value) => value.Length is > 0 and <= MaximumApplicationIdLength &&
        value.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '-');

    public static IReadOnlyList<string> Default { get; } = Array.AsReadOnly(new[] { DataTransferPackage.Text, DataTransferPackage.Html, DataTransferPackage.Rtf, RichText, Flow, Ink, BlockDocument, Markdown, TransferUriList.Format });
    public static IReadOnlyList<string> GetDataFormats(this IDragDropProvider provider) => provider is IDragDropDataFormats formats ? formats.DataFormats : Default;
}
/// <summary>Optional OS drop registration list; use a provider factory to add application MIME formats.</summary>
public interface IDragDropDataFormats { IReadOnlyList<string> DataFormats { get; } }
