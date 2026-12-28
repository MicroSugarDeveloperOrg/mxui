using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional, handler-free accessibility semantics for a self-drawn element.</summary>
public interface IDrawingSemanticElement : IDrawingElement
{
    DrawingSemanticRole SemanticRole { get; }
    string? SemanticName { get; }
    bool IsSemanticEnabled { get; }
    /// <summary>Perform the element's primary action; return false when unavailable.</summary>
    bool InvokeSemantic();
}

/// <summary>Optional visibility of an element in the accessibility tree.
/// Hidden semantic containers remain transparent to their children.</summary>
public interface IDrawingSemanticVisibility
{
    bool IsSemanticVisible { get; }
}

/// <summary>Optional filter allowing a scene to suppress redundant semantic snapshots
/// on pure appearance invalidations (brushes, borders, opacity, cursor).</summary>
public interface IDrawingSemanticInvalidationSource
{
    bool ConsumeSemanticInvalidation();
}

/// <summary>Optional root-local accessibility scope. It filters navigation, geometry and
/// retained actions without changing visual visibility or application property values.
/// Scope changes must invalidate the root. Transparent ancestors needed to reach allowed
/// content are members too; independent anchored child popups may also belong to the scope.</summary>
public interface IDrawingSemanticScope
{
    bool IsSemanticScopeActive { get; }
    bool IsInSemanticScope(IDrawingElement element);
}

/// <summary>Optional editable-text semantics for a self-drawn element. Text offsets are UTF-16;
/// implementations snap selection endpoints to text-element boundaries.</summary>
public interface IDrawingSemanticTextElement : IDrawingSemanticElement
{
    DrawingSemanticTextState SemanticTextState { get; }
    bool SetSemanticText(string text);
    bool SetSemanticSelection(int anchor, int caret);
}

/// <summary>Optional atomic range edit for native text services. Offsets are UTF-16 and must
/// identify complete text elements; rejected edits leave the document and selection unchanged.</summary>
public interface IDrawingSemanticTextRangeEditor : IDrawingSemanticTextElement
{
    bool ReplaceSemanticTextRange(int start, int length, string replacement);
}

/// <summary>Optional atomic edit of the visible document. During composition this commits
/// the preview and the requested replacement together; offsets use visible UTF-16 text.</summary>
public interface IDrawingSemanticTextEditingRangeEditor : IDrawingSemanticTextRangeEditor,
    ITextEditingStateSource
{
    bool ReplaceSemanticEditingRange(int start, int length, string replacement);
}

/// <summary>Optional retained geometry for a self-drawn text editor. A missing snapshot means
/// that the current backend has not measured the committed text in a live drawing session.</summary>
public interface IDrawingSemanticTextGeometryElement : IDrawingSemanticTextElement
{
    bool TryGetSemanticTextGeometry(out DrawingSemanticTextGeometry geometry);
    bool ScrollSemanticTextRangeIntoView(int start, int end);
}

/// <summary>Optional geometry for the visible editor document, including an active IME preview.
/// This is separate from committed-text accessibility geometry.</summary>
public interface IDrawingSemanticTextEditingGeometryElement : IDrawingSemanticTextGeometryElement,
    ITextEditingStateSource
{
    bool TryGetSemanticTextEditingGeometry(out DrawingSemanticTextGeometry geometry);
}

public readonly record struct DrawingSemanticTextState(string Text, TextSelection Selection,
    int Caret, bool IsReadOnly)
{
    public bool AcceptsReturn { get; init; }
    public bool IsPassword { get; init; }
}

public interface IDrawingSemanticToggleElement : IDrawingSemanticElement
{
    bool? SemanticIsChecked { get; }
}

/// <summary>Optional semantic traversal boundary. False promises that the current
/// visual subtree contains no semantic descendants. Dynamic content must invalidate
/// the scene when this answer changes; unknown/custom containers are traversed normally.</summary>
public interface IDrawingSemanticTraversalBoundary
{
    bool HasSemanticDescendants { get; }
}

/// <summary>Selection groups use logical scope identity, not process-global names.</summary>
public interface IDrawingSemanticRadioElement : IDrawingSemanticToggleElement
{
    IDrawingElement SemanticGroupScope { get; }
    string? SemanticGroupName { get; }
}

public enum DrawingSemanticRole { Button, Image, TextBox, ToggleButton, CheckBox, RadioButton, DataGrid, Row, Cell, ColumnHeader,
    Slider, ScrollBar, ProgressBar, SpinButton, List, ListItem, Tree, TreeItem, Tab, TabItem, Expander, ScrollViewer, ComboBox, TreeGrid, Group }
