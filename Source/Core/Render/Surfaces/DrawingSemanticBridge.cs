using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Stable, live virtual-node IDs shared by platform accessibility adapters.</summary>
public sealed partial class DrawingSemanticBridge : IDisposable
{
    private sealed class Identity { public int Id; public IDrawingSemanticTableElement? Table; public int Row = -1, Column = -1; public long TableVersion;
        public IDrawingSemanticSelectionElement? Selection; public int Item = -1; }
    private ConditionalWeakTable<IDrawingSemanticElement, Identity> _identities = new();
    private readonly ConditionalWeakTable<IDrawingElement, Dictionary<string, int>> _groupIdentities = new();
    private int _nextGroupId;
    private int GroupIdentity(IDrawingSemanticElement element)
    {
        if (element is not IDrawingSemanticRadioElement radio) return 0;
        return GroupIdentity(radio.SemanticGroupScope, radio.SemanticGroupName);
    }
    private int GroupIdentity(IDrawingElement scope, string? groupName)
    {
        var names = _groupIdentities.GetValue(scope, _ => new Dictionary<string, int>(StringComparer.Ordinal));
        var name = groupName ?? string.Empty;
        if (!names.TryGetValue(name, out var id)) names.Add(name, id = ++_nextGroupId);
        return id;
    }
    private readonly Action _changed;
    private readonly Action<string>? _announce;
    private readonly bool _deferUpdates;
    private bool _pendingUpdate;
    private IDrawingContent? _root;
    private int _nextId;
    private bool _disposed;
    private long _revision;
    private bool _building;
    private readonly BindableInheritedReadScope _inheritedReads = new();
    private int _previousCount;
    private readonly ConditionalWeakTable<IDrawingSemanticElement, Identity>.CreateValueCallback _createIdentity;
    // 快照缓存：任何场景失效（Invalidated）即作废；两次失效之间的重复读取
    // （TryGetNode / 每键文本几何查询等）直接命中，不再 O(n·depth) 全树重走。
    private IReadOnlyList<DrawingSemanticNode>? _snapshot;
    private readonly Dictionary<int, DrawingSemanticNode> _nodes = new();
    private Dictionary<int, IDrawingSemanticElement> _elements = new();
    private Dictionary<int, IDrawingSemanticElement> _candidateElements = new();
    public IDrawingContent? Root => _root;
    public bool HasPendingUpdates => !_disposed && _pendingUpdate;
    public DrawingSemanticBridge(Action changed, bool deferUpdates = false)
        : this(changed, deferUpdates, null) { }
    public DrawingSemanticBridge(Action changed, bool deferUpdates, Action<string>? announce)
    {
        _announce = announce;
        _changed = changed ?? throw new ArgumentNullException(nameof(changed)); _deferUpdates = deferUpdates;
        // GetValue is called for every visible peer on every rebuilt snapshot.
        // Cache this owner-bound callback rather than allocate it per lookup.
        _createIdentity = _ => new Identity { Id = ++_nextId };
    }
    /// <summary>Publish accumulated invalidations after layout/render on the host's UI frame.</summary>
    public void FlushUpdates()
    {
        if (_disposed || !_pendingUpdate) return;
        _pendingUpdate = false;
        using var timing = RenderPerformanceDiagnostics.Begin("Surface.Semantics", _root?.GetType().Name ?? "None");
        _changed();
    }
    /// <summary>Resolve logical text focus without rebuilding the entire semantic tree.</summary>
    public int FocusedTextId => _root is IDrawingScene scene &&
        scene.FocusedElement is IDrawingSemanticTextElement text && DrawingSemanticTree.Contains(_root, text)
        ? IdentityOf(text).Id : 0;
    /// <summary>Get the stable identity of a mounted, visible semantic element without
    /// rebuilding the semantic snapshot. The next snapshot uses this same identity.
    /// Zero denotes a detached, hidden, non-semantic element or a disposed bridge.</summary>
    public int GetElementId(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        return !_disposed && _root is { } root && !ReferenceEquals(root, element) &&
            element is IDrawingSemanticElement semantic && DrawingSemanticTree.Contains(root, element)
            ? IdentityOf(semantic).Id : 0;
    }
    private Identity IdentityOf(IDrawingSemanticElement element)
    {
        if (element is IDrawingSemanticSelectionItemElement item && (element is not IDrawingSemanticTablePartElement || item.SemanticSelectionOwner is IDrawingSemanticVirtualSelection))
            return IdentityOfItem(element, item.SemanticSelectionOwner, item.SemanticItemIndex);
        return element is IDrawingSemanticTablePartElement part
            ? IdentityOfPart(element, part.SemanticTable, part.SemanticRowIndex, part.SemanticColumnIndex)
            : _identities.GetValue(element, _createIdentity);
    }
    private Identity IdentityOfItem(IDrawingSemanticElement element, IDrawingSemanticSelectionElement? owner, int index)
    {
        if (owner is IDrawingSemanticVirtualSelection source && index >= 0)
        {
            var virtualIdentity=_identities.GetValue(element,_createIdentity);
            virtualIdentity.Id=VirtualItemId(IdentityOf(owner).Id,source,index); virtualIdentity.Selection=owner; virtualIdentity.Item=index; return virtualIdentity;
        }
        var identity = _identities.GetValue(element, _createIdentity);
        if (!ReferenceEquals(identity.Selection, owner) || identity.Item != index)
        { identity.Id = ++_nextId; identity.Selection = owner; identity.Item = index; }
        return identity;
    }
    private Identity IdentityOfPart(IDrawingSemanticElement element, IDrawingSemanticTableElement? table, int row, int column)
    {
        var identity = _identities.GetValue(element, _createIdentity);
        var version=(table as IDrawingSemanticTableVersion)?.SemanticTableVersion??0;
        if (!ReferenceEquals(identity.Table, table) || identity.Row != row || identity.Column != column || identity.TableVersion!=version)
        {
            // A recycled visual is a different logical cell. Retired provider IDs cannot act on its new row.
            identity.Id = ++_nextId; identity.Table = table;
            identity.Row = row; identity.Column = column;identity.TableVersion=version;
        }
        return identity;
    }

    public void SetRoot(IDrawingContent? root)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingSemanticBridge));
        if (root?.IsDisposed == true) throw new ObjectDisposedException(nameof(root));
        if (ReferenceEquals(_root, root)) return;
        if (_root != null) { _root.Invalidated -= Changed; _root.Disposed -= RootDisposed; }
        if (_root is IDrawingAnnouncementSource oldSource) oldSource.AnnouncementRequested -= Announce;
        _root = root;
        _revision++;
        _previousCount = 0;
        _identities = new();
        _presentedSnapshot = null; _presentedChildren.Clear();
        _snapshot = null; // 根切换使快照缓存作废（SetRoot 不经 Changed 回调）。
        _nodes.Clear(); _elements.Clear();
        _virtualItems.Clear(); _virtualOwners.Clear();
        _pendingUpdate = _building;
        if (root != null) { root.Invalidated += Changed; root.Disposed += RootDisposed; }
        if (_announce is not null && root is IDrawingAnnouncementSource source) source.AnnouncementRequested += Announce;
        _changed();
    }
    private void Announce(object? sender, DrawingAnnouncementEventArgs args)
    { if (!_disposed && ReferenceEquals(sender, _root) && _root is { } root && DrawingSemanticTree.Contains(root, args.Source)) _announce?.Invoke(args.Text); }
    private void Changed(object? sender, EventArgs e)
    {
        if (_root is IDrawingSemanticInvalidationSource filter && !filter.ConsumeSemanticInvalidation()) return;
        _revision++; _snapshot = null; _nodes.Clear(); _elements.Clear(); if (_deferUpdates || _building) _pendingUpdate = true; else _changed();
    }
    private void RootDisposed(object? sender, EventArgs e) => SetRoot(null);

    public IReadOnlyList<DrawingSemanticNode> Snapshot()
    {
        if (_snapshot is not null) return _snapshot;
        // A user semantic getter can invalidate, reparent, replace the root or
        // synchronously query this bridge. Never publish partially built maps.
        if (_building) return Array.Empty<DrawingSemanticNode>();
        _building = true;
        try
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                using var inheritedReads = _inheritedReads.Enter();
                var revision = _revision;
                var result = new List<DrawingSemanticNode>(_previousCount);
                _candidateElements.Clear();
                if (_root is { IsDisposed: false, IsVisible: true } root)
                {
                    var transform = DrawingPresentation.GetTransform(root);
                    Rect? rootClip = null;
                    if (root.LayoutRect.Width > 0 && root.LayoutRect.Height > 0 &&
                        TryEnclosingBounds(transform, root.LayoutRect.Width, root.LayoutRect.Height, out var rootBounds)) rootClip = rootBounds;
                    if (root is IDrawingGeometryClip { Clip: { } geometry } &&
                        TryEnclosingBounds(transform, geometry.Bounds ?? Rect.Zero, out var geometryBounds))
                        rootClip = rootClip is { } oldClip ? Intersect(oldClip, geometryBounds) : geometryBounds;
                    var focusOwner = SemanticFocusOwner(root);
                    var focusIndex = (focusOwner as IDrawingSemanticSelectionElement)?.SemanticFocusedIndex ?? -1;
                    Append(root, 0, transform, result, revision, rootClip, focusOwner,
                        focusIndex, DrawingSemanticTree.GetActiveScope(root));
                }
                // Publish only committed logical selections, never enumerate popup candidates.
                // DOM/native snapshot consumers need the same peers as on-demand providers.
                var visibleCount = result.Count;
                for (var i = 0; i < visibleCount; i++)
                {
                    var owner = result[i];
                    if (!_candidateElements.TryGetValue(owner.Id, out var element) || element is not IDrawingSemanticSelectionProjection projection) continue;
                    foreach (var index in projection.SemanticSelectedIndexes)
                        if (projection.TryGetSemanticVirtualItem(index, out var item))
                            result.Add(new DrawingSemanticNode(VirtualItemId(owner.Id, projection, index), owner.Id,
                                item.Role, item.Name, owner.IsEnabled && item.IsEnabled, false, false, Rect.Zero,
                                isChecked: item.Role == DrawingSemanticRole.RadioButton ? item.IsSelected : null,
                                selectionGroupId: item.Role == DrawingSemanticRole.RadioButton ? GroupIdentity(element, null) : 0, isSelected: item.IsSelected)
                            { SelectionOwnerId = owner.Id, ItemIndex = index, IsVirtual = true });
                }
                if (revision != _revision) continue;
                // The painted tree is flattened for virtualization; native hierarchy follows
                // visible logical parents. A clipped-out parent falls back to the tree owner.
                Dictionary<(int Owner, int Index), int>? hierarchy = null;
                foreach (var node in result) if (node.HierarchyState.HasValue) {
                    hierarchy ??= new(); hierarchy[(node.SelectionOwnerId, node.ItemIndex)] = node.Id;
                }
                if (hierarchy is not null) for (var index = 0; index < result.Count; index++) {
                    var node = result[index];
                    if (node.HierarchyState is { ParentIndex: >= 0 } state && state.ParentIndex < node.ItemIndex && hierarchy.TryGetValue((node.SelectionOwnerId, state.ParentIndex), out var parentId)) result[index] = node.WithParent(parentId);
                }
                _nodes.Clear();
                foreach (var node in result) _nodes.Add(node.Id, node);
                var oldElements = _elements;
                _elements = _candidateElements;
                _candidateElements = oldElements;
                PruneVirtualItems();
                _snapshot = result;
                _previousCount = result.Count;
                CollectLiveChanges(result);
                return result;
            }
            // A getter that mutates on every read cannot yield a coherent tree.
            // Leave it dirty for the next frame, without an unbounded UI loop.
            _pendingUpdate = true;
            return Array.Empty<DrawingSemanticNode>();
        }
        finally { _candidateElements.Clear(); _building = false; AnnounceLiveChanges(); }
    }
    // Standard AutomationLiveSetting: names of live nodes seen in the previous snapshot; a changed, non-empty name is
    // announced once the snapshot is published (a node appearing for the first time is not announced).
    private Dictionary<int, string> _liveNames = new(), _nextLiveNames = new();
    private List<string>? _liveAnnouncements;
    private void CollectLiveChanges(List<DrawingSemanticNode> nodes)
    {
        if (_announce is null) return;
        _nextLiveNames.Clear();
        foreach (var node in nodes)
        {
            if (node.LiveSetting == AutomationLiveSetting.Off) continue;
            if (_liveNames.TryGetValue(node.Id, out var old) && !string.Equals(old, node.Name, StringComparison.Ordinal) && node.Name.Length > 0)
                (_liveAnnouncements ??= new()).Add(node.Name.Length > 2048 ? node.Name[..2048] : node.Name);
            _nextLiveNames[node.Id] = node.Name;
        }
        (_liveNames, _nextLiveNames) = (_nextLiveNames, _liveNames);
    }
    private void AnnounceLiveChanges()
    {
        if (_liveAnnouncements is not { Count: > 0 } pending || _disposed) return;
        _liveAnnouncements = null;
        foreach (var text in pending) _announce?.Invoke(text);
    }
    // 自顶向下累积变换的快照：一次递归 O(n)，替代旧实现每节点沿父链回溯到根的
    // O(n·depth) 边界映射（含 Contains 的第二次回溯）。沿真实视觉树遍历，避免遗漏
    // 非语义容器的偏移（RenderTransform 先于布局平移；包含根的呈现变换）。
    // ControlTypeOverride: the role of the nearest semantic kind; types without one keep the control's role (platforms read the
    // override itself from the node's Automation info).
    private static DrawingSemanticRole AutomationRole(DrawingSemanticAutomationInfo? automation, DrawingSemanticRole role) => automation?.ControlType switch
    {
        AutomationControlType.Button or AutomationControlType.SplitButton => DrawingSemanticRole.Button,
        AutomationControlType.Image => DrawingSemanticRole.Image, AutomationControlType.Edit => DrawingSemanticRole.TextBox,
        AutomationControlType.CheckBox => DrawingSemanticRole.CheckBox, AutomationControlType.RadioButton => DrawingSemanticRole.RadioButton,
        AutomationControlType.DataGrid or AutomationControlType.Table => DrawingSemanticRole.DataGrid, AutomationControlType.DataItem => DrawingSemanticRole.Row,
        AutomationControlType.HeaderItem => DrawingSemanticRole.ColumnHeader, AutomationControlType.Slider => DrawingSemanticRole.Slider,
        AutomationControlType.ScrollBar => DrawingSemanticRole.ScrollBar, AutomationControlType.ProgressBar => DrawingSemanticRole.ProgressBar,
        AutomationControlType.Spinner => DrawingSemanticRole.SpinButton, AutomationControlType.List => DrawingSemanticRole.List,
        AutomationControlType.ListItem or AutomationControlType.ComboBoxItem => DrawingSemanticRole.ListItem,
        AutomationControlType.Tree => DrawingSemanticRole.Tree, AutomationControlType.TreeItem => DrawingSemanticRole.TreeItem,
        AutomationControlType.Tab => DrawingSemanticRole.Tab, AutomationControlType.TabItem => DrawingSemanticRole.TabItem,
        AutomationControlType.Expander => DrawingSemanticRole.Expander, AutomationControlType.ScrollViewer => DrawingSemanticRole.ScrollViewer,
        AutomationControlType.ComboBox => DrawingSemanticRole.ComboBox, AutomationControlType.Group or AutomationControlType.Pane => DrawingSemanticRole.Group,
        _ => role
    };
    // PositionInSet / SizeOfSet override the control's own set position.
    private static DrawingSemanticHierarchyState? AutomationHierarchy(DrawingSemanticAutomationInfo? automation, DrawingSemanticHierarchyState? state)
        => automation is not { PositionInSet: > 0 } and not { SizeOfSet: > 0 } ? state
            : new DrawingSemanticHierarchyState(state?.Level ?? 0, automation.PositionInSet > 0 ? automation.PositionInSet : state?.PositionInSet ?? 0,
                automation.SizeOfSet > 0 ? automation.SizeOfSet : state?.SetSize ?? 0, state?.ParentIndex ?? -1);
    private static IDrawingSemanticElement? SemanticFocusOwner(IDrawingElement root)
    {
        if (root is not IDrawingScene { FocusedElement: { IsFocused: true } focused }) return null;
        // Transparent wrappers must not swallow accessibility focus. Independent
        // child semantics stop projection before reaching their outer control.
        for (var current = focused; current is not null && !ReferenceEquals(current, root); current = current.VisualParent)
            if (current is IDrawingSemanticElement semantic &&
                DrawingSemanticTree.IsSemanticallyVisible(current))
                return DrawingSemanticTree.Contains(root, current) ? semantic : null;
        return null;
    }
    private void Append(IDrawingElement parent, int parentId, DrawingTransform parentTransform, List<DrawingSemanticNode> result, long revision, Rect? tableClip, IDrawingSemanticElement? focusOwner, int focusItemIndex, IDrawingSemanticScope? scope)
    {
        if (parent is not IDrawingContainer container) return;
        foreach (var child in DrawingChildSnapshots.Get(container.Children))
        {
            if (revision != _revision) return;
            if (child.IsDisposed || !ReferenceEquals(child.VisualParent, parent) || !child.IsVisible ||
                child is IDrawingPopupPresentation { IsOpen: false } || scope?.IsInSemanticScope(child) == false) continue;
            var stateTransform = DrawingPresentation.GetTransform(child);
            // Most semantic peers only add layout translation. Preserve the full
            // affine path for transformed content, without validating/concatenating
            // an extra identity matrix at every ordinary template part.
            var transform = new DrawingTransform(parentTransform.M11, parentTransform.M12, parentTransform.M21, parentTransform.M22,
                parentTransform.M11 * child.LayoutRect.X + parentTransform.M21 * child.LayoutRect.Y + parentTransform.OffsetX,
                parentTransform.M12 * child.LayoutRect.X + parentTransform.M22 * child.LayoutRect.Y + parentTransform.OffsetY);
            if (!stateTransform.IsIdentity) transform = transform.Concat(stateTransform);
            var nextParentId = parentId;
            Rect? childClip = tableClip;
            if ((child.ClipToBounds || child is IDrawingSemanticTableElement) && child.LayoutRect.Width > 0 && child.LayoutRect.Height > 0 &&
                TryEnclosingBounds(transform, child.LayoutRect.Width, child.LayoutRect.Height, out var tableBounds))
                childClip = childClip is { } previousClip ? Intersect(previousClip, tableBounds) : tableBounds;
            if (child is IDrawingGeometryClip { Clip: { } clipGeometry } &&
                TryEnclosingBounds(transform, clipGeometry.Bounds ?? Rect.Zero, out var geometryBounds))
                childClip = childClip is { } previousGeometryClip ? Intersect(previousGeometryClip, geometryBounds) : geometryBounds;
            if (child is IDrawingSemanticElement semantic &&
                DrawingSemanticTree.IsSemanticallyVisible(child) &&
                TryEnclosingBounds(transform, child.LayoutRect.Width, child.LayoutRect.Height, out var rect))
            {
                if (childClip is { } clip)
                {
                    rect = Intersect(rect, clip);
                }
                // A clipped-out semantic container can still have visible overflow children.
                // Keep traversing as a transparent node unless its output clip itself is empty.
                if (childClip is null || !rect.IsEmpty)
                {
                    // Read table coordinates once per projected peer. Identity and
                    // exported indices must describe the same recycled logical cell;
                    // repeated virtual getters also add work to every scroll snapshot.
                    var part = semantic as IDrawingSemanticTablePartElement;
                    var tableOwner = part?.SemanticTable;
                    var rowIndex = part?.SemanticRowIndex ?? -1;
                    var columnIndex = part?.SemanticColumnIndex ?? -1;
                    var selectionItem = semantic as IDrawingSemanticSelectionItemElement;
                    var selectionOwner = selectionItem?.SemanticSelectionOwner;
                    var itemIndex = selectionItem?.SemanticItemIndex ?? -1;
                    var selection = semantic is not IDrawingSemanticTableElement || semantic is IDrawingSemanticVirtualSelection ? semantic as IDrawingSemanticSelectionElement : null;
                    var selected = part?.SemanticIsSelected == true || selectionItem?.SemanticIsSelected == true;
                    var identity = selectionOwner is IDrawingSemanticVirtualSelection ? IdentityOfItem(semantic,selectionOwner,itemIndex) : part is not null ? IdentityOfPart(semantic, tableOwner, rowIndex, columnIndex) : selectionItem is not null ? IdentityOfItem(semantic, selectionOwner, itemIndex) : IdentityOf(semantic);
                    nextParentId = identity.Id;
                    _candidateElements.Add(identity.Id, semantic);
                    // Standard AutomationProperties: name, control type and set position override the control's own semantics.
                    var automation = (semantic as IDrawingSemanticAutomation)?.AutomationInfo;
                    result.Add(new DrawingSemanticNode(identity.Id, parentId, AutomationRole(automation, semantic.SemanticRole),
                        automation?.Name ?? semantic.SemanticName ?? string.Empty, semantic.IsSemanticEnabled && child.IsInputEnabled,
                        child.IsFocused || ReferenceEquals(semantic, focusOwner) ||
                            selectionOwner is not null && ReferenceEquals(selectionOwner, focusOwner) && focusItemIndex == itemIndex ||
                            semantic is IDrawingSemanticTableCellElement { SemanticIsCurrent: true } && tableOwner?.IsFocused == true,
                        child.Focusable || semantic is IDrawingSemanticTableCellElement || selectionOwner is not null, rect,
                        semantic is IDrawingSemanticToggleElement toggle ? toggle.SemanticIsChecked : null, GroupIdentity(semantic),
                        semantic is IDrawingSemanticTableElement table ? table.SemanticRowCount : -1,
                        semantic is IDrawingSemanticTableElement columns ? columns.SemanticColumnCount : -1,
                        rowIndex, columnIndex,
                        selected,
                        tableOwner is { } grid ? IdentityOf(grid).Id : 0,
                        selection?.SemanticCanSelectMultiple == true || semantic is IDrawingSemanticTableElement multiple && multiple.SemanticCanSelectMultiple)
                    {
                        RowSpan = (semantic as IDrawingSemanticSpannedCell)?.SemanticRowSpan ?? 1,
                        ColumnSpan = (semantic as IDrawingSemanticSpannedCell)?.SemanticColumnSpan ?? 1,
                        HierarchyState = AutomationHierarchy(automation, (semantic as IDrawingSemanticHierarchyElement)?.SemanticHierarchyState),
                        Automation = automation is null ? null : automation with { LabeledBy = null,
                            LabeledById = automation.LabeledBy is IDrawingSemanticElement label && !label.IsDisposed ? IdentityOf(label).Id : 0 },
                        RangeState = (semantic as IDrawingSemanticRangeElement)?.SemanticRangeState,
                        ValueState = (semantic as IDrawingSemanticValueElement)?.SemanticValueState,
                        ExpansionState = (semantic as IDrawingSemanticExpandCollapseElement)?.SemanticExpansionState,
                        HasSelection = selection is not null, ItemCount = selection?.SemanticItemCount ?? -1,
                        HasVirtualItems = selection is IDrawingSemanticVirtualSelection,
                        IsSelectionRequired = selection?.SemanticIsSelectionRequired == true,
                        SelectionOwnerId = selectionOwner is not null ? IdentityOf(selectionOwner).Id : 0,
                        IsOffscreen = semantic is IDrawingSemanticAutomation { IsOffscreenBehavior: var offscreen } && offscreen != IsOffscreenBehavior.Default && offscreen != IsOffscreenBehavior.FromClip
                            ? offscreen == IsOffscreenBehavior.Offscreen : rect.IsEmpty,
                        LiveSetting = (semantic as IDrawingSemanticAutomation)?.LiveSetting ?? AutomationLiveSetting.Off,
                        ItemIndex = itemIndex
                    });
                }
            }
            // Transparent semantic containers still contribute their layout/render transform.
            if (childClip is { IsEmpty: true }) continue;
            if (revision != _revision) return;
            if (child is IDrawingSemanticTraversalBoundary { HasSemanticDescendants: false }) continue;
            Append(child, nextParentId, transform, result, revision, childClip, focusOwner, focusItemIndex, scope);
        }
    }
    private static bool TryEnclosingBounds(DrawingTransform transform, double width, double height, out Rect rect)
    {
        rect = default;
        try
        {
            if (transform.M12 == 0 && transform.M21 == 0)
            {
                var x = transform.M11 * width + transform.OffsetX;
                var y = transform.M22 * height + transform.OffsetY;
                if (!Finite(x) || !Finite(y) || !Finite(transform.OffsetX) || !Finite(transform.OffsetY)) return false;
                rect = new Rect(Math.Min(x, transform.OffsetX), Math.Min(y, transform.OffsetY),
                    Math.Abs(x - transform.OffsetX), Math.Abs(y - transform.OffsetY));
                return true;
            }
            var a = transform.TransformPoint(new Point(0, 0));
            var b = transform.TransformPoint(new Point(width, 0));
            var c = transform.TransformPoint(new Point(0, height));
            var d = transform.TransformPoint(new Point(width, height));
            var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
            var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
            var right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
            var bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
            if (!Finite(left) || !Finite(top) || !Finite(right) || !Finite(bottom)) return false;
            rect = new Rect(left, top, right - left, bottom - top);
            return true;
        }
        catch (ArgumentOutOfRangeException) { return false; }
    }
    private static bool TryEnclosingBounds(DrawingTransform transform, Rect local, out Rect rect)
    {
        if (local.IsEmpty) { rect = Rect.Zero; return true; }
        return TryEnclosingBounds(transform.Concat(DrawingTransform.Translation(local.X, local.Y)), local.Width, local.Height, out rect);
    }
    /// <summary>Exact semantic point query in root logical coordinates, including clip holes.</summary>
    public bool ContainsPoint(int id, Point rootPoint)
        => _root is { } root && Find(root, id) is { } element && DrawingSemanticTree.ContainsPoint(root, element, rootPoint);
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    public bool Invoke(int id)
    {
        if (id <= 0 || _root is null) return false;
        if (TryVirtualSource(id, out var source, out var index)) return source is IDrawingSemanticVirtualItemActions actions
            ? actions.InvokeSemanticVirtualItem(index) : source.SelectSemanticVirtualItem(index, true, false);
        return Find(_root, id)?.InvokeSemantic() == true;
    }
    public bool Select(int id)
    {
        if (TryVirtualSource(id, out var source, out var index)) return source.SelectSemanticVirtualItem(index, true, false);
        if (ActionElement(id) is IDrawingSemanticSelectionItemElement item) return item.SelectSemantic(true);
        if (ActionElement(id) is IDrawingSemanticTablePartElement part) return part.SelectSemantic(true);
        if (!TryGetNode(id, out var node) || !node.IsCheckable || !node.IsEnabled) return false;
        return node.IsChecked == true || Invoke(id);
    }
    private static Rect Intersect(Rect left, Rect right)
    {
        var x = Math.Max(left.Left, right.Left); var y = Math.Max(left.Top, right.Top);
        return new Rect(x, y, Math.Max(0, Math.Min(left.Right, right.Right) - x), Math.Max(0, Math.Min(left.Bottom, right.Bottom) - y));
    }
    public bool SelectTableItem(int id, bool selected, bool add = false)
        => id > 0 && _root is not null && Find(_root, id) is IDrawingSemanticTablePartElement part && part.SelectSemantic(selected, add);
    private IDrawingSemanticElement? ActionElement(int id) => id > 0 && _root is not null && Find(_root, id) is { } element &&
        _nodes.TryGetValue(id, out var node) && node.IsEnabled && element.IsInputEnabled ? element : null;
    public bool SelectItem(int id, bool selected, bool add = false) => TryVirtualSource(id, out var source, out var index)
        ? source.SelectSemanticVirtualItem(index, selected, add) : ActionElement(id) is { } element &&
        (element is IDrawingSemanticSelectionItemElement item ? item.SelectSemantic(selected, add) : element is IDrawingSemanticTablePartElement part && part.SelectSemantic(selected, add));
    public bool SetRangeValue(int id, double value) => Finite(value) && ActionElement(id) is IDrawingSemanticRangeElement range &&
        _nodes[id].RangeState is { IsReadOnly: false, IsIndeterminate: false } state && value >= state.Minimum && value <= state.Maximum && range.SetSemanticRangeValue(value);
    /// <summary>Adjusts a mutable range using its small increment without exceeding its bounds.</summary>
    public bool AdjustRangeValue(int id, int direction)
    {
        if (direction == 0 || !TryGetNode(id, out var node) || node.RangeState is not { IsReadOnly: false } range ||
            !node.IsEnabled || range.IsIndeterminate || range.SmallChange <= 0) return false;
        var value = range.HasValue ? range.Value : range.Minimum;
        var next = Math.Min(range.Maximum, Math.Max(range.Minimum, value + (direction > 0 ? range.SmallChange : -range.SmallChange)));
        return next != value && SetRangeValue(id, next);
    }
    public bool SetExpanded(int id, bool expanded) => TryVirtualSource(id, out var source, out var index)
        ? source.ExpandSemanticVirtualItem(index, expanded) : ActionElement(id) is IDrawingSemanticExpandCollapseElement disclosure &&
        _nodes[id].ExpansionState is DrawingSemanticExpansionState.Collapsed or DrawingSemanticExpansionState.Expanded && disclosure.SetSemanticExpanded(expanded);
    /// <summary>Selected logical peers for virtual sources, otherwise visible selected peers.
    /// A native query never materializes all rows or opens a picker.</summary>
    public int[] GetSelection(int id) => _root is { } root && Find(root, id) is IDrawingSemanticVirtualSelection source
        ? source.SemanticSelectedIndexes.Select(index => GetVirtualSelectionItem(id, index)).Where(item => item > 0).ToArray()
        : Snapshot().Where(node => node.SelectionOwnerId == id && node.IsSelected).Select(node => node.Id).ToArray();
    public IReadOnlyList<int> GetSelectedIndexes(int id) => id > 0 && _root is not null &&
        Find(_root, id) is IDrawingSemanticSelectionElement selection ? selection.SemanticSelectedIndexes : Array.Empty<int>();
    public int GetSelectionItem(int id, int index)
    {
        if (id <= 0 || _root is null || Find(_root, id) is not IDrawingSemanticSelectionElement selection || selection.GetSemanticItem(index) is not { } item) return 0;
        Snapshot(); var itemId = IdentityOf(item).Id; return _elements.ContainsKey(itemId) ? itemId : 0;
    }
    public int GetTableCell(int id, int row, int column)
    {
        if (id <= 0 || _root is null || Find(_root, id) is not IDrawingSemanticTableElement table || table.GetSemanticCell(row, column) is not { } cell) return 0;
        Snapshot(); var cellId = IdentityOf(cell).Id;
        return _elements.ContainsKey(cellId) ? cellId : 0;
    }
    public bool TryGetTableCellValue(int id, out string value, out bool readOnly)
    {
        if (id > 0 && _root is not null && Find(_root, id) is IDrawingSemanticTableCellElement cell)
        { value = cell.SemanticValue; readOnly = cell.SemanticIsReadOnly; return true; }
        value = string.Empty; readOnly = true; return false;
    }
    public bool SetTableCellValue(int id, string value)
        => id > 0 && _root is not null && Find(_root, id) is IDrawingSemanticTableCellElement cell && cell.SetSemanticValue(value);
    public bool Focus(int id)
    {
        if (id <= 0 || _root is null) return false;
        if (TryVirtualSource(id, out var source, out var index)) return source is IDrawingSemanticVirtualItemActions actions
            ? actions.FocusSemanticVirtualItem(index) : source.SelectSemanticVirtualItem(index, true, false) && Realize(id) && source.Focus();
        var element = Find(_root, id);
        if (element is IDrawingSemanticSelectionItemElement item) return item.SelectSemantic(true);
        return element is IDrawingSemanticTablePartElement { SemanticRowIndex: >= 0 } part ? part.SelectSemantic(true) : element?.Focus() == true;
    }
    public bool TryGetTextState(int id, out DrawingSemanticTextState state)
    {
        if (id > 0 && _root is not null && Find(_root, id) is IDrawingSemanticTextElement text)
        { state = text.SemanticTextState; return true; }
        state = default;
        return false;
    }
    public bool TryGetValueState(int id, out DrawingSemanticValueState state)
    {
        if (id > 0 && _root is not null && Find(_root, id) is IDrawingSemanticValueElement value)
        { state = value.SemanticValueState; return true; }
        state = default; return false;
    }
    public bool SetValue(int id, string value) => ActionElement(id) is IDrawingSemanticValueElement element &&
        !element.SemanticValueState.IsReadOnly && element.SetSemanticValue(value);
    public bool TryGetTextGeometry(int id, out DrawingSemanticTextGeometry geometry)
    {
        if (id > 0 && _root is not null && Find(_root, id) is IDrawingSemanticTextGeometryElement text &&
            text.TryGetSemanticTextGeometry(out geometry) && geometry.Text == text.SemanticTextState.Text)
            return true;
        geometry = null!;
        return false;
    }
    public bool TryGetTextEditingGeometry(int id, out DrawingSemanticTextGeometry geometry)
    {
        if (id > 0 && _root is not null &&
            Find(_root, id) is IDrawingSemanticTextEditingGeometryElement text &&
            text.TryGetSemanticTextEditingGeometry(out geometry) &&
            geometry.Text == text.EditingState?.Text)
            return true;
        geometry = null!;
        return false;
    }
    public bool TryMapTextBounds(int id, Rect localBounds, out Rect rootBounds)
    {
        if (id > 0 && _root is not null && Find(_root, id) is IDrawingSemanticTextGeometryElement text &&
            DrawingSemanticTree.GetBounds(_root, text, localBounds) is { IsEmpty: false } mapped)
        { rootBounds = mapped; return true; }
        rootBounds = Rect.Zero;
        return false;
    }
    public bool ScrollTextRangeIntoView(int id, int start, int end)
        => id > 0 && _root is not null && Find(_root, id) is IDrawingSemanticTextGeometryElement text &&
            text.ScrollSemanticTextRangeIntoView(start, end);
    public bool SetText(int id, string value, int? caret = null)
        => id > 0 && _root is not null && Find(_root, id) is IDrawingSemanticTextElement text &&
            (text.SemanticTextState.IsPassword && text is IDrawingProtectedTextTarget protectedText
                ? protectedText.SetMaskedSemanticText(value, caret) : text.SetSemanticText(value));
    public bool ReplaceTextRange(int id, int start, int length, string replacement)
        => id > 0 && _root is not null && Find(_root, id) is IDrawingSemanticTextRangeEditor text &&
            text.ReplaceSemanticTextRange(start, length, replacement);
    public bool ReplaceTextEditingRange(int id, int start, int length, string replacement)
        => id > 0 && _root is not null &&
            Find(_root, id) is IDrawingSemanticTextEditingRangeEditor text &&
            text.ReplaceSemanticEditingRange(start, length, replacement);
    public bool SetSelection(int id, int anchor, int caret)
        => id > 0 && _root is not null && Find(_root, id) is IDrawingSemanticTextElement text &&
            text.SetSemanticSelection(anchor, caret);
    public bool TryGetTextEditor(int id, out IDrawingTextBox editor)
    {
        if (id > 0 && _root is not null && Find(_root, id) is IDrawingTextBox live)
        { editor = live; return true; }
        editor = null!;
        return false;
    }
    /// <summary>Resolve the functional editor without requiring TextBox appearance or history.
    /// Optional semantic range/geometry capabilities are queried separately.</summary>
    public bool TryGetTextEditorPart(int id, out IDrawingTextEditorPart editor)
    {
        if (id > 0 && _root is not null && Find(_root, id) is IDrawingTextEditorPart live)
        { editor = live; return true; }
        editor = null!; return false;
    }
    public bool TryGetNode(int id, out DrawingSemanticNode node)
    {
        Snapshot();
        return _nodes.TryGetValue(id, out node) || TryVirtualNode(id, out node);
    }
    private IDrawingSemanticElement? Find(IDrawingElement parent, int id)
    {
        Snapshot();
        return _elements.TryGetValue(id, out var element) ? element : null;
    }
    public void Dispose()
    {
        if (_disposed) return;
        SetRoot(null);
        _disposed = true;
    }
}

public readonly struct DrawingSemanticNode : IEquatable<DrawingSemanticNode>
{
    public bool IsVirtual { get; init; }
    public bool HasVirtualItems { get; init; }
    /// <summary>Standard AutomationProperties set on the element (null when none); LabeledById names the labelling node.</summary>
    public DrawingSemanticAutomationInfo? Automation { get; init; }
    /// <summary>Standard IsOffscreen (from IsOffscreenBehavior: clipped bounds empty, or forced).</summary>
    public bool IsOffscreen { get; init; }
    /// <summary>Standard AutomationLiveSetting: the bridge announces name changes of live nodes.</summary>
    public AutomationLiveSetting LiveSetting { get; init; }
    public DrawingSemanticHierarchyState? HierarchyState { get; init; }
    public DrawingSemanticRangeState? RangeState { get; init; }
    public DrawingSemanticValueState? ValueState { get; init; }
    public DrawingSemanticExpansionState? ExpansionState { get; init; }
    public bool HasSelection { get; init; }
    public int SelectionOwnerId { get; init; }
    public int ItemCount { get; init; }
    public int ItemIndex { get; init; }
    public bool IsSelectionRequired { get; init; }
    public int Id { get; }
    public int ParentId { get; }
    public DrawingSemanticRole Role { get; }
    public string Name { get; }
    public bool IsEnabled { get; }
    public bool IsFocused { get; }
    public bool IsFocusable { get; }
    public Rect Bounds { get; }
    public bool IsCheckable => Role is DrawingSemanticRole.ToggleButton or DrawingSemanticRole.CheckBox or DrawingSemanticRole.RadioButton;
    public bool? IsChecked { get; }
    public int SelectionGroupId { get; }
    public int RowCount { get; }
    public int ColumnCount { get; }
    public int RowSpan { get; init; } = 1;
    public int ColumnSpan { get; init; } = 1;
    public int RowIndex { get; }
    public int ColumnIndex { get; }
    public bool IsSelected { get; }
    public int TableId { get; }
    public bool CanSelectMultiple { get; }
    public bool Equals(DrawingSemanticNode other) => Id == other.Id && ParentId == other.ParentId &&
        Role == other.Role && Name == other.Name && IsEnabled == other.IsEnabled &&
        IsFocused == other.IsFocused && IsFocusable == other.IsFocusable && Bounds.Equals(other.Bounds) &&
        IsChecked == other.IsChecked && SelectionGroupId == other.SelectionGroupId && RowCount == other.RowCount &&
        RowSpan == other.RowSpan && ColumnSpan == other.ColumnSpan && ColumnCount == other.ColumnCount && RowIndex == other.RowIndex && ColumnIndex == other.ColumnIndex && IsSelected == other.IsSelected && TableId == other.TableId && CanSelectMultiple == other.CanSelectMultiple &&
        Nullable.Equals(HierarchyState, other.HierarchyState) && Nullable.Equals(RangeState, other.RangeState) && Nullable.Equals(ValueState, other.ValueState) && ExpansionState == other.ExpansionState && HasSelection == other.HasSelection &&
        SelectionOwnerId == other.SelectionOwnerId && ItemCount == other.ItemCount && ItemIndex == other.ItemIndex && IsSelectionRequired == other.IsSelectionRequired && IsVirtual == other.IsVirtual && HasVirtualItems == other.HasVirtualItems &&
        IsOffscreen == other.IsOffscreen && LiveSetting == other.LiveSetting && Equals(Automation, other.Automation);
    internal DrawingSemanticNode WithParent(int parentId) => new(Id, parentId, Role, Name, IsEnabled, IsFocused, IsFocusable, Bounds,
        IsChecked, SelectionGroupId, RowCount, ColumnCount, RowIndex, ColumnIndex, IsSelected, TableId, CanSelectMultiple) {
        RowSpan = RowSpan, ColumnSpan = ColumnSpan, RangeState = RangeState, ValueState = ValueState, ExpansionState = ExpansionState, HasSelection = HasSelection, SelectionOwnerId = SelectionOwnerId,
        ItemCount = ItemCount, ItemIndex = ItemIndex, IsSelectionRequired = IsSelectionRequired, HierarchyState = HierarchyState, IsVirtual = IsVirtual, HasVirtualItems = HasVirtualItems, IsOffscreen = IsOffscreen, LiveSetting = LiveSetting, Automation = Automation };
    public override bool Equals(object? obj) => obj is DrawingSemanticNode other && Equals(other);
    public override int GetHashCode() => Id.GetHashCode();
    public DrawingSemanticNode(int id, int parentId, DrawingSemanticRole role, string name,
        bool isEnabled, bool isFocused, bool isFocusable, Rect bounds, bool? isChecked = null, int selectionGroupId = 0,
        int rowCount = -1, int columnCount = -1, int rowIndex = -1, int columnIndex = -1, bool isSelected = false, int tableId = 0, bool canSelectMultiple = false)
    { Id = id; ParentId = parentId; Role = role; Name = name; IsEnabled = isEnabled;
      IsFocused = isFocused; IsFocusable = isFocusable; Bounds = bounds; IsChecked = isChecked; SelectionGroupId = selectionGroupId;
      RowCount = rowCount; ColumnCount = columnCount; RowIndex = rowIndex; ColumnIndex = columnIndex; IsSelected = isSelected; TableId = tableId; CanSelectMultiple = canSelectMultiple; }
}
