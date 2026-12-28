using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering;

public sealed partial class DrawingSemanticBridge
{
    /// <summary>Parent in the logical native-query tree. A realized occurrence keeps
    /// the same parent as its offscreen counterpart, regardless of template wrappers.</summary>
    public int GetParent(int id)
    {
        Snapshot();
        if (_virtualItems.ContainsKey(id)) return TryVirtualNode(id, out var logical) ? logical.ParentId : 0;
        return _nodes.TryGetValue(id, out var node) ? node.ParentId : 0;
    }
    /// <summary>Enumerate direct logical child IDs once for native providers that require
    /// an indexed child array. Item bodies/templates remain lazy; ordinary frame snapshots
    /// never perform this enumeration.</summary>
    public int[] GetChildren(int parentId)
    {
        if (!TryGetLogicalChildrenSource(parentId, out var source, out var parentIndex))
        {
            var snapshot = Snapshot();
            var visibleRevision = _revision;
            var children = snapshot.Where(node => GetParent(node.Id) == parentId).Select(node => node.Id).ToArray();
            return _revision == visibleRevision ? children : Array.Empty<int>();
        }
        var ownerId = _virtualItems.TryGetValue(parentId, out var parent) ? parent.OwnerId : parentId;
        if (!_elements.TryGetValue(ownerId, out var owner) || !ReferenceEquals(owner, source)) return Array.Empty<int>();
        var revision = _revision;
        var version = source.SemanticItemsVersion;
        var result = new List<int>();
        for (var index = 0; index < source.SemanticItemCount; index++)
        {
            var exists = source.TryGetSemanticVirtualItem(index, out var item);
            if (_revision != revision || source.SemanticItemsVersion != version) return Array.Empty<int>();
            if (!exists) continue;
            if (item.Hierarchy is null ? parentIndex == -1 : item.Hierarchy.Value.ParentIndex == parentIndex)
                result.Add(VirtualItemId(ownerId, source, index));
        }
        // Preserve independent inputs from custom headers/templates. Visible item
        // occurrences already use the logical IDs above and must not appear twice.
        foreach (var child in Snapshot())
            if (GetParent(child.Id) == parentId &&
                (!_virtualItems.TryGetValue(child.Id, out var occurrence) || occurrence.OwnerId != ownerId))
                result.Add(child.Id);
        return _revision == revision && source.SemanticItemsVersion == version ? result.ToArray() : Array.Empty<int>();
    }
    private void PruneVirtualItems()
    {
        foreach(var ownerId in _virtualOwners.Keys.ToArray()) {
            var cache=_virtualOwners[ownerId];
            if(_elements.TryGetValue(ownerId,out var owner) && owner is IDrawingSemanticVirtualSelection source && source.SemanticItemsVersion==cache.Version)continue;
            foreach(var id in cache.Items.Values)_virtualItems.Remove(id);
            _virtualOwners.Remove(ownerId);
        }
    }
    /// <summary>Native indexed child enumeration; logical peers are created only when queried.</summary>
    private IEnumerable<DrawingSemanticNode> IndependentChildren(int parentId,int ownerId)
        =>Snapshot().Where(node=>GetParent(node.Id)==parentId&&(!_virtualItems.TryGetValue(node.Id,out var item)||item.OwnerId!=ownerId));
    public int GetChildCount(int parentId)
    {
        if(TryGetLogicalChildrenSource(parentId,out var source,out var parentIndex))
        {
            var ownerId=_virtualItems.TryGetValue(parentId,out var parent)?parent.OwnerId:parentId;
            var count=0;
            if(source.SemanticItemCount>0&&source.TryGetSemanticVirtualItem(0,out var first)&&first.Hierarchy is null)count=parentIndex==-1?source.SemanticItemCount:0;
            else for(var index=0;index<source.SemanticItemCount;index++)if(source.TryGetSemanticVirtualItem(index,out var item)&&(item.Hierarchy?.ParentIndex??-1)==parentIndex)count++;
            return count+IndependentChildren(parentId,ownerId).Count();
        }
        return Snapshot().Count(node=>GetParent(node.Id)==parentId);
    }
    public int GetChild(int parentId,int childIndex)
    {
        if(childIndex<0)return 0;
        if(TryGetLogicalChildrenSource(parentId,out var source,out var parentIndex))
        {
            var ownerId=_virtualItems.TryGetValue(parentId,out var parent)?parent.OwnerId:parentId;
            if(source.SemanticItemCount>0&&source.TryGetSemanticVirtualItem(0,out var first)&&first.Hierarchy is null)
            {var count=parentIndex==-1?source.SemanticItemCount:0;if(childIndex<count)return VirtualItemId(ownerId,source,childIndex);childIndex-=count;}
            else for(var index=0;index<source.SemanticItemCount;index++)if(source.TryGetSemanticVirtualItem(index,out var item)&&(item.Hierarchy?.ParentIndex??-1)==parentIndex&&childIndex--==0)return VirtualItemId(ownerId,source,index);
            return IndependentChildren(parentId,ownerId).Skip(childIndex).FirstOrDefault().Id;
        }
        return Snapshot().Where(node=>GetParent(node.Id)==parentId).Skip(childIndex).FirstOrDefault().Id;
    }
    private bool TryGetLogicalChildrenSource(int id,out IDrawingSemanticVirtualSelection source,out int parentIndex)
    {
        Snapshot();source=null!;parentIndex=-1;
        var ownerId=id;
        if(_virtualItems.TryGetValue(id,out var parent)){ownerId=parent.OwnerId;parentIndex=parent.Index;}
        if(_elements.TryGetValue(ownerId,out var owner) && owner is IDrawingSemanticVirtualSelection live &&
            (parentIndex==-1 || _virtualItems[id].Version==live.SemanticItemsVersion &&
             live.TryGetSemanticVirtualItem(parentIndex,out var item) && item.Hierarchy is not null)){source=live;return true;}
        return false;
    }
    public bool TryGetScrollState(int id, out DrawingSemanticScrollState state)
    {
        if (_root is { } root && Find(root, id) is IDrawingSemanticScrollElement element) { state = element.SemanticScrollState; return true; }
        state = default; return false;
    }
    public bool SetScrollPercent(int id, double horizontal, double vertical) => ActionElement(id) is IDrawingSemanticScrollElement scroll && scroll.SetSemanticScrollPercent(horizontal, vertical);
    public bool Scroll(int id, DrawingSemanticScrollAmount horizontal, DrawingSemanticScrollAmount vertical) => ActionElement(id) is IDrawingSemanticScrollElement scroll && scroll.ScrollSemantic(horizontal, vertical);
    private sealed class VirtualOwner { internal long Version; internal readonly Dictionary<int, int> Items = new(); }
    private readonly record struct VirtualItem(int OwnerId, int Index, long Version);
    private readonly Dictionary<int, VirtualOwner> _virtualOwners = new();
    private readonly Dictionary<int, VirtualItem> _virtualItems = new();
    private int VirtualItemId(int ownerId, IDrawingSemanticVirtualSelection source, int index)
    {
        if (!_virtualOwners.TryGetValue(ownerId, out var owner)) _virtualOwners.Add(ownerId, owner = new());
        if (owner.Version != source.SemanticItemsVersion) {
            foreach (var retired in owner.Items.Values) _virtualItems.Remove(retired);
            owner.Items.Clear(); owner.Version = source.SemanticItemsVersion;
        }
        if (!owner.Items.TryGetValue(index, out var id)) {
            owner.Items.Add(index, id = ++_nextId);
            _virtualItems.Add(id, new(ownerId, index, owner.Version));
        }
        return id;
    }
    private bool TryVirtualSource(int id, out IDrawingSemanticVirtualSelection source, out int index)
    {
        source = null!; index = -1;
        if (_root is not { IsDisposed: false } root || !_virtualItems.TryGetValue(id, out var item) ||
            Find(root, item.OwnerId) is not IDrawingSemanticVirtualSelection live ||
            live.SemanticItemsVersion != item.Version || !live.IsInputEnabled || !live.IsVisible ||
            !_nodes.TryGetValue(item.OwnerId, out var owner) || !owner.IsEnabled ||
            !live.TryGetSemanticVirtualItem(item.Index, out _) || live.SemanticItemsVersion != item.Version) return false;
        source = live; index = item.Index; return true;
    }
    private bool TryVirtualNode(int id, out DrawingSemanticNode node)
    {
        node = default;
        if (_root is not { } root || !_virtualItems.TryGetValue(id, out var item) ||
            Find(root, item.OwnerId) is not IDrawingSemanticVirtualSelection source || source.SemanticItemsVersion != item.Version ||
            !source.TryGetSemanticVirtualItem(item.Index, out var state) || source.SemanticItemsVersion != item.Version || !_nodes.TryGetValue(item.OwnerId, out var owner)) return false;
        var parentId = state.Hierarchy is { ParentIndex: >= 0 } hierarchy && hierarchy.ParentIndex < item.Index
            ? VirtualItemId(item.OwnerId, source, hierarchy.ParentIndex) : item.OwnerId;
        node = new(id, parentId, state.Role, state.Name ?? string.Empty, owner.IsEnabled && state.IsEnabled,
            false, true, Rect.Zero, isChecked: state.Role == DrawingSemanticRole.RadioButton ? state.IsSelected : null,
            selectionGroupId: state.Role == DrawingSemanticRole.RadioButton ? GroupIdentity(source, null) : 0,
            rowIndex:source is IDrawingSemanticTableElement?item.Index:-1,tableId:source is IDrawingSemanticTableElement?item.OwnerId:0,isSelected: state.IsSelected, canSelectMultiple: source.SemanticCanSelectMultiple) {
            SelectionOwnerId = item.OwnerId, ItemIndex = item.Index, HierarchyState = state.Hierarchy, ExpansionState = state.Expansion, IsVirtual = true };
        return true;
    }
    /// <summary>Query one occurrence without altering viewport, focus or selection.</summary>
    public int GetVirtualSelectionItem(int ownerId, int index)
    {
        if (_root is not { } root || Find(root, ownerId) is not IDrawingSemanticVirtualSelection source ||
            !source.TryGetSemanticVirtualItem(index, out _)) return 0;
        return VirtualItemId(ownerId, source, index);
    }
    public bool Realize(int id) => TryVirtualSource(id, out var source, out var index) && source.RealizeSemanticVirtualItem(index);
    public bool SetSelectionAll(int ownerId, bool selected) => _root is { } root && Find(root, ownerId) is IDrawingSemanticVirtualSelection source &&
        _nodes.TryGetValue(ownerId, out var owner) && owner.IsEnabled && source.SetSemanticSelectionAll(selected);
    /// <summary>Find the next logical occurrence by ordinal name or selected state.
    /// A query never causes I/O or materializes a visual template.</summary>
    public int FindItem(int ownerId, int afterId = 0, string? name = null, bool? selected = null)
    {
        if (_root is not { } root || Find(root, ownerId) is not IDrawingSemanticVirtualSelection source) return 0;
        var start = 0;
        if (afterId != 0) {
            if (!_virtualItems.TryGetValue(afterId, out var after) || after.OwnerId != ownerId || after.Version != source.SemanticItemsVersion) return 0;
            start = after.Index + 1;
        }
        for (var index = start; index < source.SemanticItemCount; index++)
            if (source.TryGetSemanticVirtualItem(index, out var item) && (name is null || string.Equals(name, item.Name, StringComparison.Ordinal)) &&
                (selected is null || item.IsSelected == selected)) return VirtualItemId(ownerId, source, index);
        return 0;
    }
}
