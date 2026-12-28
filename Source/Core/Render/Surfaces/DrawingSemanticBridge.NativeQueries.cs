namespace MicroSugar.Mxui.Rendering;

public sealed partial class DrawingSemanticBridge
{
    private IReadOnlyList<DrawingSemanticNode>? _presentedSnapshot;
    private readonly Dictionary<int, int[]> _presentedChildren = new();
    private int[] PresentedChildren(int parentId)
    {
        var snapshot = Snapshot();
        if (!ReferenceEquals(snapshot, _presentedSnapshot))
        {
            _presentedChildren.Clear();
            foreach (var group in snapshot.Where(node => !node.IsVirtual).GroupBy(node => node.ParentId))
            {
                // Recycled visuals keep their insertion order. AT traversal follows
                // logical row/item order while independent template inputs retain
                // their original slots in the presented tree.
                static bool Occurrence(DrawingSemanticNode node) => node.TableId > 0 && node.RowIndex >= 0 || node.SelectionOwnerId > 0 && node.ItemIndex >= 0;
                var nodes = group.ToArray();
                var ordered = nodes.Where(Occurrence).OrderBy(node => node.TableId > 0 && node.RowIndex >= 0 ? node.RowIndex : node.ItemIndex)
                    .ThenBy(node => node.ColumnIndex).ToArray();
                var next = 0;
                _presentedChildren.Add(group.Key, nodes.Select(node => Occurrence(node) ? ordered[next++].Id : node.Id).ToArray());
            }
            _presentedSnapshot = snapshot;
        }
        return _presentedChildren.TryGetValue(parentId, out var children) ? children : Array.Empty<int>();
    }
    /// <summary>Children currently presented by the semantic snapshot. Use for native
    /// accessibility containers which eagerly walk every advertised child. Logical
    /// collection queries and explicit offscreen realization remain independent.</summary>
    public int GetPresentedChildCount(int parentId) => PresentedChildren(parentId).Length;
    /// <summary>One presented child, without creating an offscreen logical occurrence.</summary>
    public int GetPresentedChild(int parentId, int index)
    {
        var children = PresentedChildren(parentId);
        return index >= 0 && index < children.Length ? children[index] : 0;
    }
    /// <summary>Position in the current presented child array, or -1 when not presented.</summary>
    public int GetPresentedChildIndex(int parentId, int id) => Array.IndexOf(PresentedChildren(parentId), id);

    /// <summary>Native child count including independent template/header inputs. Unlike GetChildren,
    /// flat virtual lists do not allocate IDs for every item merely to report their count.</summary>
    public int GetNativeChildCount(int parentId)
    {
        Snapshot(); var revision = _revision;
        // The indexed query already includes independent template/header inputs.
        // Adding them again would duplicate native children after tree-grid support.
        var count = GetChildCount(parentId);
        return revision == _revision ? count : 0;
    }

    /// <summary>Query one native child by index, creating at most one logical occurrence ID.</summary>
    public int GetNativeChild(int parentId, int index)
    {
        if (index < 0) return 0;
        Snapshot(); var revision = _revision;
        var id = GetChild(parentId, index);
        return revision == _revision && (id == 0 || TryGetNode(id, out _)) ? id : 0;
    }
    public int GetNativeChildIndex(int parentId, int id)
    {
        if (!TryGetNode(id, out var node) || GetParent(id) != parentId) return -1;
        if (_virtualItems.ContainsKey(id) && node.HierarchyState is null) return node.ItemIndex;
        var count = GetNativeChildCount(parentId);
        for (var i = 0; i < count; i++) if (GetNativeChild(parentId, i) == id) return i;
        return -1;
    }

    /// <summary>Explicit bounded AT text query, including loaded logical offscreen items. No templates,
    /// viewport changes or I/O are initiated. An invalidating user getter cancels the entire result.</summary>
    public int[] FindByText(int parentId, string text, int maximumResults = 100, int maximumVisited = 100000)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (maximumResults <= 0 || maximumVisited <= 0) throw new ArgumentOutOfRangeException(nameof(maximumResults));
        Snapshot(); var revision = _revision;
        if (parentId != 0 && !TryGetNode(parentId, out _)) return Array.Empty<int>();
        var pending = new Stack<(int Parent, int Next)>(); pending.Push((parentId, -1));
        var found = new List<int>(); var visited = new HashSet<int>(); var count = 0;
        while (pending.Count > 0 && found.Count < maximumResults && count < maximumVisited)
        {
            var cursor = pending.Pop();
            if (cursor.Next < 0)
            {
                if (cursor.Parent > 0 && visited.Add(cursor.Parent))
                {
                    count++;
                    if (TryGetNode(cursor.Parent, out var node) && (node.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        node.Role == MicroSugar.Mxui.DrawControls.DrawingSemanticRole.TextBox && TryGetTextState(node.Id, out var state) &&
                        state.Text.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0)) found.Add(node.Id);
                }
                pending.Push((cursor.Parent, 0));
            }
            else if (cursor.Next < GetNativeChildCount(cursor.Parent))
            {
                pending.Push((cursor.Parent, cursor.Next + 1));
                var child = GetNativeChild(cursor.Parent, cursor.Next);
                if (child != 0 && !visited.Contains(child)) pending.Push((child, -1));
            }
            if (revision != _revision) return Array.Empty<int>();
        }
        return revision == _revision ? found.ToArray() : Array.Empty<int>();
    }
}
