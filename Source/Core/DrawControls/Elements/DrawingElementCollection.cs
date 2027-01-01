using System.Collections;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.ExceptionServices;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

internal sealed class DrawingMembershipChange(int after, IDrawingElement[] removed, IDrawingElement? added) : EventArgs
{
    internal int Before => unchecked(after - 1);
    internal int After => after;
    internal IDrawingElement[] Removed => removed;
    internal IDrawingElement? Added => added;
}

/// <summary>Borrowed, reference-identity children for an interface-defined container. Parent must delegate to DrawingTree.
/// Mutations commit before ancestry/invalidation notifications; notification failures do not roll back the tree.
/// <b>Notifications run outside the structural-mutation window</b>, so a callback (OnLoaded / OnUnloaded /
/// OnAncestryChanged / Disposed) <b>may</b> mutate the tree — see the note above the Item overrides.
/// Removing a child releases drawing resources but never disposes it.</summary>
public sealed class DrawingElementCollection : Collection<IDrawingElement>, IDrawingElementCollection, IDrawingCollectionChangeNotifier, IDrawingChildSnapshotProvider
{
    /// <summary>Membership changed after the structural mutation committed.</summary>
    public event EventHandler? ContentsChanged;
    internal IDrawingElement Owner => _owner;
    private void NotifyContentsChanged(DrawingNotificationBatch batch, int version, IDrawingElement[] removed, IDrawingElement? added)
    {
        if (ContentsChanged is null) return;
        var change = new DrawingMembershipChange(version, removed, added);
        foreach (EventHandler handler in ContentsChanged.GetInvocationList())
            batch.Run((Collection: this, Handler: handler, Change: change), static state => state.Handler(state.Collection, state.Change));
    }
    private readonly IDrawingContainer _owner;
    private readonly EventHandler _changedHandler;
    private readonly EventHandler _disposedHandler;
    private readonly EventHandler _focusRequestedHandler;
    private DrawingChildRelationship _relationships;
    private bool _loaded;

    // —— 版本号与快照缓存（渲染热路径专用，UI 线程）——
    //
    // 每帧绘制/命中测试都要拿到"稳定的子元素快照"，原实现每次 OrderBy().ToArray() /
    // ToArray()，在几十个容器 × 60fps 的树上就是每帧几百次数组分配。改为：
    // 结构变更时递增版本，快照按版本惰性重建 —— 稳态零分配，且迭代期间回调改树的
    // 安全前提不变（本帧内拿到的仍是同一份数组，重建只发生在下一次取用时）。
    //
    // OrderVersion 额外覆盖子元素 ZIndex 变更（DrawingElement 属性变更钩子里调用
    // InvalidateChildOrder）：绘制顺序只取决于结构与 ZIndex，两者任一变化都使排序快照失效。

    /// <summary>结构（成员增删/移动）版本，任何变更路径都会递增。</summary>
    internal int StructureVersion { get; private set; }
    /// <summary>绘制顺序版本，结构或子元素 ZIndex 变更都会递增。</summary>
    internal int OrderVersion { get; private set; }
    private IDrawingElement[]? _snapshot;
    private IReadOnlyList<IDrawingElement>? _snapshotView;
    private int _snapshotVersion = -1;
    private IDrawingElement[]? _paintOrder;
    private int _paintOrderVersion = -1;

    private void BumpVersions()
    {
        StructureVersion++; OrderVersion++;
        DrawingInputPolicyRevision.Invalidate();
        // Existing readers own their immutable arrays; the collection need not
        // retain removed pages until another paint/layout asks for a new snapshot.
        _snapshot = _paintOrder = null;
        _snapshotView = null;
        // Commit the scene topology revision before any public invalidation or
        // collection callback can synchronously render the changed tree.
        for (IDrawingElement? parent = _owner; parent is not null; parent = parent.VisualParent)
            if (parent is DrawingScene scene) { scene.VisualTreeChanged(_owner); break; }
            else if (parent is IDrawingTreeRevisionHost host) { host.VisualTreeChanged(); break; }
    }
    /// <summary>子元素 ZIndex 变更后调用：只影响绘制顺序，不影响结构快照。</summary>
    internal void InvalidateChildOrder() => OrderVersion++;

    private static readonly IReadOnlyList<IDrawingElement> EmptySnapshotView = Array.AsReadOnly(Array.Empty<IDrawingElement>());

    /// <summary>稳定的子元素快照，供"迭代期间回调可能改树"的场景使用
    /// （UpdateLayout / 生命周期广播等）。重建只发生在版本变化后的首次取用。</summary>
    internal IDrawingElement[] GetSnapshot()
    {
        if (_snapshot is null || _snapshotVersion != StructureVersion)
        {
            if (Count == 0) _snapshot = Array.Empty<IDrawingElement>();
            else
            {
                var items = new IDrawingElement[Count];
                for (var i = 0; i < items.Length; i++) items[i] = this[i];
                _snapshot = items;
            }
            _snapshotVersion = StructureVersion;
        }
        return _snapshot;
    }
    IDrawingElement[] IDrawingChildSnapshotProvider.GetChildSnapshot() => GetSnapshot();
    internal IReadOnlyList<IDrawingElement> GetSnapshotView()
        => _snapshotView ??= Count == 0 ? EmptySnapshotView : Array.AsReadOnly(GetSnapshot());

    /// <summary>绘制/命中测试顺序的子元素快照（ZIndex 升序、同序稳定）。
    /// 排序只在版本变化后发生一次，稳态返回缓存数组。</summary>
    internal IDrawingElement[] GetPaintOrder()
    {
        if (_paintOrder is null || _paintOrderVersion != OrderVersion)
        {
            _paintOrder = GetSnapshot().OrderBy(static element =>
                element is IDrawingVisualState state ? state.ZIndex : 0).ToArray();
            _paintOrderVersion = OrderVersion;
        }
        return _paintOrder;
    }

    /// <summary>持有接口类型的调用点走这里：具体集合用缓存快照，自定义实现回退一次性拷贝。</summary>
    internal static IDrawingElement[] SnapshotOf(IDrawingElementCollection children)
        => DrawingChildSnapshots.Get(children);
    public DrawingElementCollection(IDrawingContainer owner)
        : this(owner, DrawingChildRelationship.VisualAndLogical) { }
    internal void UseVisualOnly()
    {
        if (Count != 0) throw new InvalidOperationException("Only an empty generated panel can change its child relationship policy.");
        _relationships = DrawingChildRelationship.Visual;
    }
    public DrawingElementCollection(IDrawingContainer owner, DrawingChildRelationship relationships)
        : base(new IdentityList())
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _changedHandler = Changed;
        _disposedHandler = Disposed;
        _focusRequestedHandler = FocusRequested;
        if ((relationships & DrawingChildRelationship.Visual) == 0 ||
            (relationships & ~DrawingChildRelationship.VisualAndLogical) != 0)
            throw new ArgumentOutOfRangeException(nameof(relationships));
        _relationships = relationships;
        _owner.Loaded += (_, _) => _loaded = true;
        _owner.Unloaded += (_, _) => _loaded = false;
    }
    private void Changed(object? sender, EventArgs e)
    {
        // Foreign elements may not use DrawingElement's pre-notification damage hook.
        // Preserve their effect epochs even when the fallback bubbles a full-root invalidation.
        if (sender is IDrawingElement element && sender is not DrawingElement) DrawingUpdates.Record(element);
        if (sender is DrawingElement && _owner is DrawingElement owner)
            owner.InvalidateVisualFromDescendant();
        else _owner.InvalidateVisual();
    }
    private void Disposed(object? sender, EventArgs e) { if (sender is IDrawingElement element) Remove(element); }
    private void FocusRequested(object? sender, EventArgs e) { if (sender is IDrawingElement element) _owner.OnFocusRequested(element); }
    private void Validate(IDrawingElement item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        if (!ReferenceEquals(_owner.Children, this)) throw new InvalidOperationException("Collection is not the owner's Children collection.");
        if (_owner.IsDisposed || item.IsDisposed) throw new ObjectDisposedException(nameof(IDrawingElement));
        if (item.VisualParent != null || DrawingTree.GetVisualParent(item) != null || item is IDrawingRoot)
            throw new InvalidOperationException("Element already has a visual parent or is a scene root.");
        if ((_relationships & DrawingChildRelationship.Logical) != 0 && item.LogicalParent != null)
            throw new InvalidOperationException("Element already has a logical parent.");
        if ((_relationships & DrawingChildRelationship.Logical) != 0)
            for (IDrawingElement? p = _owner; p != null; p = p.LogicalParent ?? p.TemplatedParent)
                if (ReferenceEquals(p, item)) throw new InvalidOperationException("Inheritance tree cycle.");
        for (IDrawingElement? p = _owner; p != null; p = DrawingTree.GetVisualParent(p))
            if (ReferenceEquals(p, item)) throw new InvalidOperationException("Drawing tree cycle.");
    }
    private void Attach(IDrawingElement item)
    {
        try
        {
            DrawingTree.AttachVisual(item, _owner);
            if ((_relationships & DrawingChildRelationship.Logical) != 0)
                DrawingTree.AttachLogical(item, _owner);
            if (!ReferenceEquals(item.VisualParent, _owner))
                throw new InvalidOperationException("VisualParent must return DrawingTree.GetVisualParent(this).");
            if ((_relationships & DrawingChildRelationship.Logical) != 0 && !ReferenceEquals(item.LogicalParent, _owner))
                throw new InvalidOperationException("LogicalParent must return DrawingTree.GetLogicalParent(this).");
            item.Invalidated += _changedHandler; item.Disposed += _disposedHandler; item.FocusRequested += _focusRequestedHandler;
        }
        catch (Exception attachError)
        {
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() =>
            {
                if (ReferenceEquals(DrawingTree.GetVisualParent(item), _owner))
                    DrawingTree.DetachVisual(item, _owner);
            });
            cleanup.Run(() =>
            {
                if ((_relationships & DrawingChildRelationship.Logical) != 0 &&
                    ReferenceEquals(DrawingTree.GetLogicalParent(item), _owner))
                    DrawingTree.DetachLogical(item, _owner);
            });
            cleanup.Run(() => item.Invalidated -= _changedHandler);
            cleanup.Run(() => item.Disposed -= _disposedHandler);
            cleanup.Run(() => item.FocusRequested -= _focusRequestedHandler);
            try { cleanup.ThrowIfAny(); }
            catch (Exception cleanupError) { throw new AggregateException(attachError, cleanupError); }
            ExceptionDispatchInfo.Capture(attachError).Throw();
            throw;
        }
    }
    private void Detach(IDrawingElement item)
    {
        var cleanup = new DrawingNotificationBatch();
        var state = (Collection: this, Item: item);
        cleanup.Run(state, static value => DrawingTree.DetachVisual(value.Item, value.Collection._owner));
        if ((_relationships & DrawingChildRelationship.Logical) != 0)
            cleanup.Run(state, static value => DrawingTree.DetachLogical(value.Item, value.Collection._owner));
        cleanup.Run(state, static value => value.Item.Invalidated -= value.Collection._changedHandler);
        cleanup.Run(state, static value => value.Item.Disposed -= value.Collection._disposedHandler);
        cleanup.Run(state, static value => value.Item.FocusRequested -= value.Collection._focusRequestedHandler);
        cleanup.ThrowIfAny();
    }
    private void PrepareDetach(IDrawingElement item)
    {
        if ((_relationships & DrawingChildRelationship.Logical) != 0)
            (item as DrawingElement)?.PrepareDrawingInheritanceChange();
    }
    private void ValidateMove(DrawingElementCollection source, IDrawingElement item, int index)
    {
        if (!ReferenceEquals(_owner.Children, this) || !ReferenceEquals(source._owner.Children, source))
            throw new InvalidOperationException("Both collections must belong to their owners.");
        if (_owner.IsDisposed || source._owner.IsDisposed || item.IsDisposed)
            throw new ObjectDisposedException(nameof(IDrawingElement));
        if (item is IDrawingRoot || !ReferenceEquals(item.VisualParent, source._owner) ||
            !ReferenceEquals(DrawingTree.GetVisualParent(item), source._owner))
            throw new InvalidOperationException("Child has no matching visual owner.");
        if (index < 0 || index > Count) throw new ArgumentOutOfRangeException(nameof(index));
        if ((_relationships & DrawingChildRelationship.Logical) != 0 && item.LogicalParent is not null &&
            !((source._relationships & DrawingChildRelationship.Logical) != 0 &&
              ReferenceEquals(item.LogicalParent, source._owner)))
            throw new InvalidOperationException("Child already has another logical owner.");
        for (IDrawingElement? parent = _owner; parent is not null; parent = parent.VisualParent)
            if (ReferenceEquals(parent, item)) throw new InvalidOperationException("Visual tree cycle.");
        if ((_relationships & DrawingChildRelationship.Logical) != 0)
            for (IDrawingElement? parent = _owner; parent is not null;
                 parent = parent.LogicalParent ?? parent.TemplatedParent)
                if (ReferenceEquals(parent, item)) throw new InvalidOperationException("Inheritance tree cycle.");
    }

    internal void MoveFrom(DrawingElementCollection source, IDrawingElement item, int index)
    {
        var sourceIndex = source.IndexOf(item);
        if (sourceIndex < 0) throw new InvalidOperationException("Child is absent from the source collection.");
        if (ReferenceEquals(source, this))
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
            if (sourceIndex == index) return;
            DrawingTree.BeginMutation();
            try { Items.RemoveAt(sourceIndex); Items.Insert(index, item); BumpVersions(); }
            finally { DrawingTree.EndMutation(); }
            var reorderVersion = StructureVersion;
            _owner.InvalidateMeasure();
            var changed = new DrawingNotificationBatch();
            NotifyContentsChanged(changed, reorderVersion, [], null);
            changed.ThrowIfAny();
            return;
        }

        var oldRoot = DrawingTree.GetVisualRoot(item);
        DrawingTree.BeginMutation();
        try
        {
            ValidateMove(source, item, index);
            source.PrepareDetach(item);
            if ((_relationships & DrawingChildRelationship.Logical) != 0)
                (item as DrawingElement)?.PrepareDrawingInheritanceChange();
            source.Items.RemoveAt(sourceIndex);
            try
            {
                source.Detach(item);
                Attach(item);
                Items.Insert(index, item);
                // Both cached child snapshots/paint orders changed. Without these
                // versions a move can make scope reconciliation see neither parent,
                // and rendering can keep using the source's stale child order.
                source.BumpVersions();
                BumpVersions();
            }
            catch (Exception moveError)
            {
                try
                {
                    if (ReferenceEquals(DrawingTree.GetVisualParent(item), _owner)) Detach(item);
                    source.Attach(item);
                    source.Items.Insert(sourceIndex, item);
                }
                catch (Exception rollbackError) { throw new AggregateException(moveError, rollbackError); }
                throw;
            }
        }
        finally { DrawingTree.EndMutation(); }

        var fromVersion = source.StructureVersion;
        var toVersion = StructureVersion;
        var visualVersion = DrawingTree.GetVisualVersion(item);
        var logicalVersion = DrawingTree.GetLogicalVersion(item);
        bool CurrentVisual() => ReferenceEquals(item.VisualParent, _owner) &&
            DrawingTree.GetVisualVersion(item) == visualVersion;
        bool CurrentLogical() => DrawingTree.GetLogicalVersion(item) == logicalVersion;
        var batch = new DrawingNotificationBatch();
        batch.Run(() => DrawingTree.RefreshRoots(item));
        if (CurrentVisual() && item is DrawingElement drawing) batch.Run(drawing.RefreshDrawingInheritanceParent);
        var newRoot = DrawingTree.GetVisualRoot(item);
        var rootChanged = !ReferenceEquals(oldRoot, newRoot);
        if (CurrentVisual()) batch.Run(() => item.OnVisualParentChanged(new DrawingParentChangedEventArgs(source._owner, _owner)));
        if (CurrentVisual() && CurrentLogical() &&
            ((source._relationships & DrawingChildRelationship.Logical) != 0 ||
             (_relationships & DrawingChildRelationship.Logical) != 0))
            batch.Run(() => item.OnLogicalParentChanged(new DrawingParentChangedEventArgs(
                (source._relationships & DrawingChildRelationship.Logical) != 0 ? source._owner : null,
                (_relationships & DrawingChildRelationship.Logical) != 0 ? _owner : null)));
        if (CurrentVisual() && source._loaded && (rootChanged || !_loaded)) batch.Run(item.OnUnloaded);
        if (CurrentVisual()) batch.Run(item.ReleaseDrawingResources);
        if (CurrentVisual()) batch.Run(item.OnAncestryChanged);
        if (CurrentVisual() && _loaded && (rootChanged || !source._loaded)) batch.Run(item.OnLoaded);
        batch.Run(source._owner.InvalidateMeasure);
        batch.Run(_owner.InvalidateMeasure);
        source.NotifyContentsChanged(batch, fromVersion, [item], null);
        NotifyContentsChanged(batch, toVersion, [], item);
        batch.ThrowIfAny();
    }
    private void Notify(IDrawingElement[] removed, IDrawingElement? added = null)
    {
        var committedVersion = StructureVersion;
        using var update = DrawingUpdates.Begin(_owner);
        using var styles = !DrawingStyleUpdateBatch.IsActive ? DrawingStyles.BeginUpdate() : null;
        // Most mutations detach a single template part. Capture its versions
        // without a LINQ iterator/second array, still before any user callback.
        var singleVisual = removed.Length == 1 ? DrawingTree.GetVisualVersion(removed[0]) : 0;
        var singleLogical = removed.Length == 1 ? DrawingTree.GetLogicalVersion(removed[0]) : 0;
        (long Visual, long Logical)[]? removedVersions = null;
        if (removed.Length > 1)
        {
            removedVersions = new (long Visual, long Logical)[removed.Length];
            for (var index = 0; index < removed.Length; index++)
                removedVersions[index] = (DrawingTree.GetVisualVersion(removed[index]), DrawingTree.GetLogicalVersion(removed[index]));
        }
        var addedVisual = added is null ? 0 : DrawingTree.GetVisualVersion(added);
        var addedLogical = added is null ? 0 : DrawingTree.GetLogicalVersion(added);
        var batch = new DrawingNotificationBatch();
        var roots = removed;
        if (added is not null)
        {
            roots = new IDrawingElement[removed.Length + 1];
            Array.Copy(removed, roots, removed.Length); roots[removed.Length] = added;
        }
        batch.Run(roots, static items => DrawingTree.RefreshRoots(items));
        for (var index = 0; index < removed.Length; index++)
        {
            var versions = removedVersions is null ? (singleVisual, singleLogical) : removedVersions[index];
            NotifyRemoved(removed[index], versions.Item1, versions.Item2, batch);
        }
        if (added != null)
        {
            bool VisualAttached() => ReferenceEquals(added.VisualParent, _owner) &&
                DrawingTree.GetVisualVersion(added) == addedVisual;
            bool LogicalAttached() => ReferenceEquals(added.LogicalParent, _owner) &&
                DrawingTree.GetLogicalVersion(added) == addedLogical;
            if (VisualAttached())
            {
                if (added is DrawingElement drawing) batch.Run(drawing, static element => element.RefreshDrawingInheritanceParent());
                var state = (Item: added, Owner: _owner);
                if (VisualAttached()) batch.Run(state, static value => value.Item.OnVisualParentChanged(new DrawingParentChangedEventArgs(null, value.Owner)));
                if ((_relationships & DrawingChildRelationship.Logical) != 0 && LogicalAttached())
                    batch.Run(state, static value => value.Item.OnLogicalParentChanged(new DrawingParentChangedEventArgs(null, value.Owner)));
                if (VisualAttached()) batch.Run(added, static element => element.OnAncestryChanged());
                if (_loaded && VisualAttached()) batch.Run(added, static element => element.OnLoaded());
            }
        }
        batch.Run(_owner, static owner => owner.InvalidateMeasure());
        NotifyContentsChanged(batch, committedVersion, removed, added);
        batch.ThrowIfAny();
    }
    private void NotifyRemoved(IDrawingElement item, long visualVersion, long logicalVersion, DrawingNotificationBatch batch)
    {
        // Re-check after each notification: the callback may have reattached
        // the item. Do not release resources or send stale detached events.
        bool VisualDetached() => item.VisualParent is null && DrawingTree.GetVisualVersion(item) == visualVersion;
        bool LogicalDetached() => item.LogicalParent is null && DrawingTree.GetLogicalVersion(item) == logicalVersion;
        if (!VisualDetached()) return;
        if (item is DrawingElement drawing) batch.Run(drawing, static element => element.RefreshDrawingInheritanceParent());
        var state = (Item: item, Owner: _owner);
        if (VisualDetached()) batch.Run(state, static value => value.Item.OnVisualParentChanged(new DrawingParentChangedEventArgs(value.Owner, null)));
        if ((_relationships & DrawingChildRelationship.Logical) != 0 && LogicalDetached())
            batch.Run(state, static value => value.Item.OnLogicalParentChanged(new DrawingParentChangedEventArgs(value.Owner, null)));
        if (VisualDetached()) batch.Run(item, static element => element.OnUnloaded());
        if (VisualDetached()) batch.Run(item, static element => element.ReleaseDrawingResources());
        if (VisualDetached()) batch.Run(item, static element => element.OnAncestryChanged());
    }
    // ⚠️ 四个 Item 覆写里的 `Notify(...)` **必须在 `EndMutation()` 之后**，不要为了"看起来紧凑"
    //    挪回 try 里面。`Notify` 会跑用户回调（OnLoaded / OnUnloaded / OnAncestryChanged），
    //    而回调里改树是**正当**用法 —— 最典型的是"元素在 Loaded 里 Dispose 自己"：
    //    `DrawingElement.OnDispose` 会 `container.Children.Clear()`，同时本集合还订阅了该元素的
    //    `Disposed` 事件（见 Disposed 处理器）去把它摘掉。这两条路都要能进 `BeginMutation`。
    //    放在区间内会命中重入门禁抛 InvalidOperationException，而**结构已经提交** ⇒
    //    调用方看到异常、树却已经改了（异常安全被破坏），且已 Dispose 的元素会滞留在 Children 里。
    //    （2026-09-22 用探针复现过：Add 抛异常但 Count 已 +1。）
    protected override void InsertItem(int index, IDrawingElement item)
    {
        if (_owner is DrawingContentPresenter && Count >= (_owner is DrawingAdornerDecorator ? 2 : 1))
            throw new InvalidOperationException("A drawing content presenter supports one visual child (plus its owned adorner layer, when applicable).");
        DrawingTree.BeginMutation();
        try
        {
            Validate(item);
            if (index < 0 || index > Count) throw new ArgumentOutOfRangeException(nameof(index));
            Attach(item); base.InsertItem(index, item); BumpVersions();
        }
        finally { DrawingTree.EndMutation(); }
        Notify(Array.Empty<IDrawingElement>(), item);
    }
    protected override void SetItem(int index, IDrawingElement item)
    {
        IDrawingElement old;
        DrawingTree.BeginMutation();
        try
        {
            old = this[index]; if (ReferenceEquals(old, item)) return;
            Validate(item); PrepareDetach(old); Attach(item); base.SetItem(index, item); BumpVersions(); Detach(old);
        }
        finally { DrawingTree.EndMutation(); }
        Notify(new[] { old }, item);
    }
    protected override void RemoveItem(int index)
    {
        IDrawingElement old;
        DrawingTree.BeginMutation();
        try { old = this[index]; PrepareDetach(old); base.RemoveItem(index); BumpVersions(); Detach(old); }
        finally { DrawingTree.EndMutation(); }
        Notify(new[] { old });
    }
    protected override void ClearItems()
    {
        var old = GetSnapshot();
        DrawingTree.BeginMutation();
        try
        {
            foreach (var item in old) PrepareDetach(item);
            base.ClearItems(); BumpVersions(); foreach (var item in old) Detach(item);
        }
        finally { DrawingTree.EndMutation(); }
        Notify(old);
    }
    // Collection<T>.Remove/Contains/IndexOf must not use an element's user-defined Equals override.
    internal sealed class IdentityList : IList<IDrawingElement>
    {
        private readonly List<IDrawingElement> _items = new();
        public IDrawingElement this[int index] { get => _items[index]; set => _items[index] = value; }
        public int Count => _items.Count;
        public bool IsReadOnly => false;
        public int IndexOf(IDrawingElement item) { for (var i = 0; i < Count; i++) if (ReferenceEquals(_items[i], item)) return i; return -1; }
        public bool Contains(IDrawingElement item) => IndexOf(item) >= 0;
        public bool Remove(IDrawingElement item) { var index = IndexOf(item); if (index < 0) return false; RemoveAt(index); return true; }
        public void Add(IDrawingElement item) => _items.Add(item);
        public void Clear() => _items.Clear();
        public void Insert(int index, IDrawingElement item) => _items.Insert(index, item);
        public void RemoveAt(int index) => _items.RemoveAt(index);
        public void CopyTo(IDrawingElement[] array, int index) => _items.CopyTo(array, index);
        public IEnumerator<IDrawingElement> GetEnumerator() => _items.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
