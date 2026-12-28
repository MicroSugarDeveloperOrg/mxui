namespace MicroSugar.Mxui.DrawControls;

/// <summary>Indexed accessibility access. Queries realize one viewport, never the whole source.</summary>
public interface IDrawingSemanticTableElement : IDrawingSemanticElement
{
    int SemanticRowCount { get; }
    int SemanticColumnCount { get; }
    bool SemanticCanSelectMultiple { get; }
    IDrawingSemanticTableCellElement? GetSemanticCell(int row, int column);
}

public interface IDrawingSemanticTablePartElement : IDrawingSemanticElement
{
    IDrawingSemanticTableElement? SemanticTable { get; }
    /// <summary>Zero-based data indices; -1 denotes the header row or no column.</summary>
    int SemanticRowIndex { get; }
    int SemanticColumnIndex { get; }
    bool SemanticIsSelected { get; }
    bool SelectSemantic(bool selected, bool addToSelection = false);
}

public interface IDrawingSemanticTableCellElement : IDrawingSemanticTablePartElement
{
    string SemanticValue { get; }
    bool SemanticIsReadOnly { get; }
    /// <summary>The keyboard current cell, not simply a live/recycled container.</summary>
    bool SemanticIsCurrent { get; }
    bool SetSemanticValue(string value);
}

/// <summary>Optional error owned by a live cell edit, independent of the editor template.</summary>
public interface IDrawingSemanticTableCellValidation : IDrawingSemanticTableCellElement
{
    string? GetSemanticEditError(IDrawingTextEditorPart editor);
}

/// <summary>Optional occurrence generation. A changed source retires recycled cell IDs even at identical coordinates.</summary>
public interface IDrawingSemanticTableVersion
{
    long SemanticTableVersion { get; }
}
