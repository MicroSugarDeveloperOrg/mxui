namespace MicroSugar.Mxui.Input;

/// <summary>Starts touch selection at local logical coordinates. True consumes the native
/// long press: the source owns selection presentation instead of a native edit menu.
/// Read-only sources need no text input session; editable sources retain their existing editor focus.</summary>
public interface ITextTouchSelectionSource
{
    /// <summary>Suppresses a second native long press while a selection handle is held.</summary>
    bool IsTouchSelectionDragging { get; }
    bool TryBeginTouchSelection(Point point);
}
