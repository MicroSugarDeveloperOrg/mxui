using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Handler-free text editor. Text input is a separate platform service,
/// not inferred from physical key codes. Text/selection semantics are shared with native editors.</summary>
public interface IDrawingTextBox : IDrawingTemplatedControl, IDrawingTextEditorPart
{
    Rendering.TextLayoutWrapping Wrapping { get; set; }
    Rendering.TextLayoutDirection Direction { get; set; }
    Rendering.TextLayoutAlignment TextAlignment { get; set; }
    double? LineHeight { get; set; }
    string? Placeholder { get; set; }
    /// <summary>Accessible name; when unset the placeholder is used.</summary>
    string? AutomationName { get; set; }
    FontDescriptor TextStyle { get; set; }
    Thickness Padding { get; set; }
    Brush? Foreground { get; set; }
    Brush? CaretBrush { get; set; }
    Brush? SelectionBrush { get; set; }
    Brush? PlaceholderBrush { get; set; }
    bool CanUndo { get; }
    bool CanRedo { get; }
    /// <summary>Restore the previous committed text edit, including its caret and selection.</summary>
    bool Undo();
    /// <summary>Reapply an undone committed text edit.</summary>
    bool Redo();
    /// <summary>Copy committed selected text through the scene's optional text clipboard.</summary>
    Task<bool> CopyAsync();
    /// <summary>Write selected text to the clipboard, then delete it only on success.</summary>
    Task<bool> CutAsync();
    /// <summary>Read and insert clipboard text according to AcceptsReturn at the current selection.</summary>
    Task<bool> PasteAsync();
}
