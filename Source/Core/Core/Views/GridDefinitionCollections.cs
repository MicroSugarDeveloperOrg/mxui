using System.Collections.ObjectModel;

namespace MicroSugar.Mxui;

/// <summary>Observable, caller-owned track collection. Definitions may be shared across grids.</summary>
public abstract class GridTrackCollection<T> : ObservableCollection<T> where T : BindableObject
{
    private void Validate(T item, int replacing = -1)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));
        if (replacing < 0 && Count >= 4096) throw new InvalidOperationException("A grid supports at most 4096 tracks.");
        for (var i = 0; i < Count; i++)
            if (i != replacing && ReferenceEquals(this[i], item)) throw new InvalidOperationException("Duplicate grid definition.");
    }
    protected override void InsertItem(int index, T item) { Validate(item); base.InsertItem(index, item); }
    protected override void SetItem(int index, T item) { Validate(item, index); base.SetItem(index, item); }
}

public sealed class RowDefinitionCollection : GridTrackCollection<RowDefinition> { }
public sealed class ColumnDefinitionCollection : GridTrackCollection<ColumnDefinition> { }
