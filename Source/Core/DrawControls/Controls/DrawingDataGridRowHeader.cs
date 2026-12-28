using MicroSugar.Mxui.Data;
using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Leading header of a data row, shown when <see cref="DrawingDataGrid.HeadersVisibility"/> includes Row.
/// Shows <see cref="DrawingDataGridRow.Header"/>; clicking selects the row. Themes target this type and its
/// <c>:selected</c> state; the top-left corner above the row headers is the same type with <c>:corner</c>.</summary>
[DrawingPseudoClasses("selected", "corner", "current", "editing", "invalid")]
public class DrawingDataGridRowHeader : DrawingButton
{
    private DrawingDataGrid? _owner;
    private bool _selected;
    internal int Pass;
    public DrawingDataGridRow? Row { get; private set; }
    public bool IsCorner { get; }
    public static readonly BindableProperty<DrawingDataGridRowHeader, bool> AreSeparatorsVisibleProperty =
        BindableProperty<DrawingDataGridRowHeader, bool>.Create(nameof(AreSeparatorsVisible), false);
    public static readonly BindableProperty<DrawingDataGridRowHeader, Media.Brush?> SeparatorBrushProperty =
        BindableProperty<DrawingDataGridRowHeader, Media.Brush?>.Create(nameof(SeparatorBrush), null);
    /// <summary>Whether the template draws the separator below each row header (the theme decides).</summary>
    public bool AreSeparatorsVisible { get => GetValue(AreSeparatorsVisibleProperty); set => SetValue(AreSeparatorsVisibleProperty, value); }
    public Media.Brush? SeparatorBrush { get => GetValue(SeparatorBrushProperty); set => SetValue(SeparatorBrushProperty, value); }
    public DrawingDataGridRowHeader() : this(false) { }
    internal DrawingDataGridRowHeader(bool corner)
    {
        IsCorner = corner; Focusable = false;
        Click += (_, _) => { if (_owner is { IsDisposed: false } owner && Row is { ItemIndex: >= 0 } row && !IsCorner) owner.Select(row.ItemIndex); };
    }

    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (_selected) yield return "selected";
        if (IsCorner) yield return "corner";
        if (Row is not { } row) yield break;
        bool current = false, editing = false;
        foreach (var cell in row.CellSnapshot) { current |= cell.IsCurrent; editing |= cell.IsEditing; }
        if (current) yield return "current";
        if (editing) yield return "editing";
        if (!row.IsValid) yield return "invalid";
    }

    internal void Bind(DrawingDataGrid owner, DrawingDataGridRow row)
    {
        _owner = owner;
        if (!ReferenceEquals(Row, row))
        {
            if (Row is { } previous) previous.PropertyChanged -= RowChanged;
            Row = row; row.PropertyChanged += RowChanged; RaisePropertyChanged(nameof(Row));
        }
        Synchronize();
    }

    private void RowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DrawingDataGridRow.IsSelected) or nameof(DrawingDataGridRow.Header)) Synchronize();
        else if (e.PropertyName == nameof(DrawingDataGridRow.IsValid)) InvalidateVisual();
    }

    private void Synchronize()
    {
        if (IsDisposed || Row is not { } row) return;
        if (!Equals(Content, row.Header)) Content = row.Header;
        if (_selected != row.IsSelected) { _selected = row.IsSelected; InvalidateVisual(); }
    }

    protected override void OnDispose()
    {
        if (Row is { } row) row.PropertyChanged -= RowChanged;
        Row = null; _owner = null;
        base.OnDispose();
    }
}
