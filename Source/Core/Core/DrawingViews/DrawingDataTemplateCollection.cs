using System.Collections.ObjectModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>First matching declaration wins. Templates are shared factories, not owned visual nodes.</summary>
public sealed class DrawingDataTemplateCollection : ObservableCollection<IDrawingTypedDataTemplate>
{
    private IDrawingTypedDataTemplate[]? _snapshot;
    public IDrawingDataTemplate? Find(object? item)
    {
        // Freeze declarations for this lookup, not their Match results. A Match
        // callback may edit the collection; that edit affects the next lookup.
        var snapshot = _snapshot ??= this.ToArray();
        foreach (var template in snapshot)
            if (template.Match(item)) return template;
        return null;
    }
    protected override void InsertItem(int index, IDrawingTypedDataTemplate item)
    { if (item is null) throw new ArgumentNullException(nameof(item)); _snapshot = null; base.InsertItem(index, item); }
    protected override void SetItem(int index, IDrawingTypedDataTemplate item)
    { if (item is null) throw new ArgumentNullException(nameof(item)); _snapshot = null; base.SetItem(index, item); }
    protected override void RemoveItem(int index) { _snapshot = null; base.RemoveItem(index); }
    protected override void ClearItems() { _snapshot = null; base.ClearItems(); }
    protected override void MoveItem(int oldIndex, int newIndex) { _snapshot = null; base.MoveItem(oldIndex, newIndex); }
}
