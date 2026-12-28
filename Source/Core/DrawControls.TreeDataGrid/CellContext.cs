using System.ComponentModel;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;
/// <summary>Nonvisual display/edit data for a cell template. A visual cell is never used as its own content.</summary>
public sealed class DrawingTreeDataGridCellContext : INotifyPropertyChanged, IDisposable
{
    public DrawingTreeDataGridCell Cell { get; }

    internal DrawingTreeDataGridCellContext(DrawingTreeDataGridCell cell)
    {
        Cell = cell;
        cell.PropertyChanged += Changed;
    }

    public object? Item => Cell.Row?.Model;
    public object? Value => Cell.Model?.Value;
    public string Text => Cell is DrawingTreeDataGridTextCell text ? text.Value : Convert.ToString(Value) ?? string.Empty;
    public string EditText { get => Cell.EditText; set => Cell.EditText = value; }
    public bool IsEditing => Cell.IsEditing;
    public System.Windows.Input.ICommand BeginEditCommand => Cell.BeginEditCommand;
    public System.Windows.Input.ICommand CommitEditCommand => Cell.CommitEditCommand;
    public System.Windows.Input.ICommand CancelEditCommand => Cell.CancelEditCommand;
    public bool IsSelected => Cell.IsEffectivelySelected;
    public string? ValidationError => Cell.ValidationError;
    public Brush? Foreground => Cell.Foreground;
    public TextLayoutAlignment TextAlignment => (Cell as DrawingTreeDataGridTextCell)?.TextAlignment ?? TextLayoutAlignment.Start;
    public TextLayoutTrimming TextTrimming => (Cell as DrawingTreeDataGridTextCell)?.TextTrimming ?? TextLayoutTrimming.None;
    public TextLayoutWrapping TextWrapping => (Cell as DrawingTreeDataGridTextCell)?.TextWrapping ?? TextLayoutWrapping.NoWrap;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        PropertyChanged?.Invoke(this, e);
        if (e.PropertyName is "Value" or "Content" or "Model")
        {
            PropertyChanged?.Invoke(this, new(nameof(Text)));
            PropertyChanged?.Invoke(this, new(nameof(Item)));
        }

        if (e.PropertyName == nameof(DrawingTreeDataGridCell.IsEffectivelySelected))
            PropertyChanged?.Invoke(this, new(nameof(IsSelected)));
    }

    public void Dispose() => Cell.PropertyChanged -= Changed;
}
