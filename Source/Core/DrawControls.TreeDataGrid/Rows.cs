using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;
public abstract class DrawingTreeDataGridRows : IReadOnlyList<IDrawingTreeDataGridRowModel>, INotifyCollectionChanged, INotifyPropertyChanged
{
    public abstract int Count { get; }

    public abstract IDrawingTreeDataGridRowModel this[int index] { get; }

    public IEnumerator<IDrawingTreeDataGridRowModel> GetEnumerator()
    {
        for (var i = 0; i < Count; i++)
            yield return this[i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;
    protected internal void PublishReset()
    {
        PropertyChanged?.Invoke(this, new(nameof(Count)));
        PropertyChanged?.Invoke(this, new("Item[]"));
        CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset));
    }
}

internal sealed class TreeGridRowModel(object? model, DrawingTreeDataGridIndexPath path, int depth, bool hasChildren, bool expanded, int positionInSet = 0, int setSize = 0, GridLength? height = null, WeakReference<DrawingTreeDataGridSource>? source = null) : IDrawingTreeDataGridRowModel
{
    public object? Model { get; } = model;
    public DrawingTreeDataGridIndexPath ModelIndexPath { get; } = path;
    public int ModelIndex => ModelIndexPath.Count == 0 ? -1 : ModelIndexPath[ModelIndexPath.Count - 1];
    public object Header => ModelIndexPath.Count == 0 ? string.Empty : string.Join(".", ModelIndexPath.Select(i => i + 1));

    private GridLength _height = height ?? GridLength.Auto;
    public GridLength Height
    {
        get => _height;
        set
        {
            if (double.IsNaN(value.Value) || double.IsInfinity(value.Value) || value.Value < 0)
                throw new ArgumentOutOfRangeException(nameof(value));
            if (_height == value)
                return;
            _height = value;
            if (source?.TryGetTarget(out var owner) == true)
                owner.SetRowHeight(Model, ModelIndexPath, value);
        }
    }

    public int Depth { get; } = depth;
    public int PositionInSet { get; } = positionInSet;
    public int SetSize { get; } = setSize;
    public bool HasChildren { get; } = hasChildren;
    public bool IsExpanded { get; } = expanded;
}
