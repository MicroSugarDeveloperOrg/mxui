namespace MicroSugar.Mxui;

/// <summary>Text-only clipboard capability for controls that must not depend on
/// the native Controls assembly. Calls start on the UI thread; implementations may
/// complete asynchronously and report rejection with false or null.</summary>
public interface ITextClipboard
{
    bool IsTextSupported { get; }
    Task<bool> SetTextAsync(string? text);
    Task<string?> GetTextAsync();
}
