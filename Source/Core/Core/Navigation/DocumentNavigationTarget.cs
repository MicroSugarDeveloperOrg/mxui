using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui;
/// <summary>Immutable logical location. Contains no editor, native handle or rendering resource.</summary>
public sealed class DocumentNavigationTarget
{
    public const string TextKind="text";
    public TextSelection SourceRange { get; }
    public string Kind { get; }
    public IReadOnlyList<string> ItemIds { get; }
    public DocumentNavigationTarget(TextSelection sourceRange,string kind=TextKind,IEnumerable<string>? itemIds=null)
    {
        if(string.IsNullOrWhiteSpace(kind)||kind.Length>128)throw new ArgumentException(nameof(kind));
        var ids=(itemIds??Array.Empty<string>()).Take(10001).ToArray();
        if(ids.Length>10000||ids.Any(id=>string.IsNullOrEmpty(id)||id.Length>4096))throw new ArgumentException(nameof(itemIds));
        SourceRange=sourceRange;Kind=kind;ItemIds=Array.AsReadOnly(ids.Distinct(StringComparer.Ordinal).ToArray());
    }
}
