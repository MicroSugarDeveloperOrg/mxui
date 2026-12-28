using System.Collections;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingItemsControl
{
    private int[]? _realizationIndexes;
    private int[]? _indexViewSource;
    private IReadOnlyList<int>? _indexView;
    private (int Start, int Count) _indexViewRange;
    /// <summary>Returns the realized container at a source index without requesting realization.</summary>
    public DrawingItemContainer? ContainerFromIndex(int index)
    {
        if (index < 0 || IsDisposed) return null;
        var slot = _realizationIndexes is null
            ? index - _realizationStart
            : Array.BinarySearch(_realizationIndexes, index);
        return (uint)slot < (uint)_containers.Count ? _containers[slot] : null;
    }

    public IReadOnlyList<int> RealizationIndexes
    {
        get
        {
            var range = (Math.Max(0, RealizationStart), ItemContainers.Count);
            if (_indexView is null || !ReferenceEquals(_indexViewSource, _realizationIndexes) ||
                _realizationIndexes is null && _indexViewRange != range)
            {
                _indexViewSource = _realizationIndexes; _indexViewRange = range;
                _indexView = Array.AsReadOnly(_realizationIndexes ?? Enumerable.Range(range.Item1, range.Item2).ToArray());
            }
            return _indexView;
        }
    }
    /// <summary>Sorted unique indexes for sparse/2D viewports. Containers remain owned here, not by a panel.</summary>
    public void SetRealizationIndexes(IEnumerable<int> indexes)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingItemsControl));
        if (_rebuilding) throw new InvalidOperationException("Cannot realize during an item update.");
        if (ItemsSource is not IList source) throw new InvalidOperationException("Sparse realization requires an indexed IList source.");
        var next = indexes?.ToArray() ?? throw new ArgumentNullException(nameof(indexes));
        for (var i = 0; i < next.Length; i++)
            if (next[i] < 0 || next[i] >= source.Count || i > 0 && next[i] <= next[i - 1]) throw new ArgumentException("Indexes must be sorted, unique and in range.", nameof(indexes));
        // Framework index arrays are immutable once published; avoid copying the
        // old sparse window again on each row/column crossing.
        var oldIndexes = _realizationIndexes ?? RealizationIndexes.ToArray();
        if (oldIndexes.SequenceEqual(next) && _containers.Count == next.Length && next.Select((index, position) => SameItem(source[index], _containers[position].Item)).All(equal => equal)) return;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Items.Sparse.Realize", nameof(DrawingItemsControl));
        using var update = BeginSceneUpdate(); _rebuilding = true; _dirty = false;
        var pending = new List<DrawingItemContainer>();
        try
        {
            // Both index sets are ordered. Retained containers already have the final
            // relative order; moving them individually would only repeat tree work.
            var retained = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
            var present = new bool[next.Length];
            var missing = new List<object?>();
            var old = 0;
            for (var i = 0; i < next.Length; i++)
            {
                while (old < oldIndexes.Length && oldIndexes[old] < next[i]) old++;
                if (old < oldIndexes.Length && old < _containers.Count && oldIndexes[old] == next[i] && SameItem(source[next[i]], _containers[old].Item))
                { present[i] = true; retained.Add(_containers[old]); }
                else missing.Add(source[next[i]]);
            }
            if (RealizationDiagnostics is { } diagnostics)
            { diagnostics.RealizationUpdates++; diagnostics.RetainedContainers += retained.Count; }
            pending = Prepare(missing.ToArray());
            var exiting = new List<DrawingItemContainer>(_containers.Count - retained.Count);
            for (var i = _containers.Count - 1; i >= 0; i--)
            {
                if (retained.Contains(_containers[i])) continue;
                var end = i;
                while (i >= 0 && !retained.Contains(_containers[i])) i--;
                // Preserve the existing right-to-left group notification order, but
                // withdraw all memberships before inspecting any recycling state.
                exiting.AddRange(_containers.GetRange(i + 1, end - i));
                i++;
            }
            RemovePrepared(exiting);
            var added = 0;
            // Horizontal/2D windows have multiple disjoint entering groups. Settle their
            // shared style scope once, after the final membership/index state is published.
            // Exiting rows were already settled together before Reset/recycling above.
            using (DrawingStyles.BeginUpdate())
            {
                for (var i = 0; i < next.Length; i++)
                {
                    if (present[i]) continue;
                    var start = i; var first = added;
                    while (i < next.Length && !present[i]) { added++; i++; }
                    InsertPrepared(start, pending.GetRange(first, added - first));
                    i--;
                }
                _realizationIndexes = next; _realizationStart = next.Length == 0 ? 0 : next[0]; _realizationCount = next.Length;
            }
        }
        finally
        {
            _rebuilding = false;
            foreach (var container in pending) if (!ReferenceEquals(container.VisualParent, ItemsPanelRoot ?? this)) container.Dispose();
        }
        if (_dirty) RefreshItems(); PublishContainerChanges(); OnContainersChanged();
    }
}
