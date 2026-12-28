namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional IME candidate anchor in the source's coordinates. An editor reports local bounds;
/// the scene projects its focused editor's bounds into scene coordinates.</summary>
public interface ITextCaretSource
{
    Rect? CaretBounds { get; }
}
