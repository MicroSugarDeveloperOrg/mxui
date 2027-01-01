using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Tracks membership of one drawing subtree. Style inputs remain incremental per target.</summary>
internal sealed class DrawingStyleHost : IDisposable
{
    private sealed class Identity<T> : IEqualityComparer<T> where T : class
    {
        internal static readonly Identity<T> Instance = new();
        public bool Equals(T? left, T? right) => ReferenceEquals(left, right);
        public int GetHashCode(T value) => value is BindableObject bindable ? bindable.ReferenceHash : RuntimeHelpers.GetHashCode(value);
    }

    private readonly DrawingStyleSheet _sheet;
    private readonly IDrawingElement _root;
    private readonly IStyleable? _scope;
    private readonly bool _applicationScope;
    private readonly int _scopeDepth;
    private readonly bool _hasVariables;
    private readonly bool _rootOnly;
    internal bool HasVariables => _hasVariables;
    private readonly long _sourceOrder = DrawingStyleSession.NextSourceOrder();
    private readonly HashSet<DrawingControl> _typeCandidates = new(Identity<DrawingControl>.Instance);
    private HashSet<DrawingControl>? _pendingTypeCandidates;
    private readonly Dictionary<DrawingControl, IDisposable> _leases = new(Identity<DrawingControl>.Instance);
    private HashSet<IDrawingCollectionChangeNotifier>? _collections;
    private HashSet<IDrawingElement> _members = new(Identity<IDrawingElement>.Instance);
    private Dictionary<IDrawingCollectionChangeNotifier, (HashSet<IDrawingElement> Children, int Version)>? _membership;
    private Dictionary<IDrawingCollectionChangeNotifier, PendingChange>? _changes;
    private bool _disposed, _reconciling, _dirty;
    private Action? _refreshMembership;
    private IDrawingCollectionChangeNotifier? _pendingCollection;
    private PendingChange _pendingChange;
    private bool _pendingFullMembership;
    private bool _hasUntrackedEdges;

    internal DrawingStyleHost(DrawingStyleSheet sheet, IDrawingElement root, bool applicationScope = false, int scopeDepth = 0)
    {
        _sheet = sheet;
        _root = root ?? throw new ArgumentNullException(nameof(root));
        if (root.IsDisposed) throw new ObjectDisposedException(nameof(root));
        _scope = root as IStyleable;
        _applicationScope = applicationScope;
        _scopeDepth = scopeDepth;
        _hasVariables = sheet.Dependencies.HasVariables;
        _rootOnly = !_hasVariables && _scope is not null && sheet.Dependencies.IsScopeOnly;
        root.Disposed += RootDisposed;
        try { Reconcile(); }
        catch { Dispose(); throw; }
    }

    private void RootDisposed(object? sender, EventArgs e) => Dispose();
    private void CollectionChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        if (_reconciling) { _dirty = true; return; }
        if (sender is not IDrawingCollectionChangeNotifier source ||
            e is not DrawingMembershipChange change || _membership is null || !_membership.TryGetValue(source, out var edge))
            _pendingFullMembership = true;
        else if (_pendingCollection is null || ReferenceEquals(source, _pendingCollection))
        {
            if (_pendingCollection is null)
            {
                _pendingCollection = source;
                _pendingChange.Version = edge.Version;
            }
            _pendingChange.Append(change);
        }
        else
        {
            // Most scopes see just one collection per transaction.
            _changes ??= new(Identity<IDrawingCollectionChangeNotifier>.Instance);
            if (!_changes.TryGetValue(source, out var pending)) pending.Version = edge.Version;
            pending.Append(change);
            _changes[source] = pending;
        }
        if (!DrawingStyleUpdateBatch.Defer(this, _refreshMembership ??= RefreshPendingMembership))
            RefreshPendingMembership();
    }

    private void ClearPendingMembership()
    {
        _pendingCollection = null;
        _pendingChange = default;
        _changes?.Clear();
        _pendingFullMembership = false;
    }

    private void RefreshPendingMembership()
    {
        if (_disposed) return;
        if (_pendingFullMembership || _pendingCollection is { } first && !TryReconcileMembership(first)) Reconcile();
        if (_pendingTypeCandidates is not { Count: > 0 }) return;
        var candidates = _pendingTypeCandidates.ToArray();
        _pendingTypeCandidates.Clear();
        var batch = new DrawingNotificationBatch();
        AddSessions(candidates.Where(target => _members.Contains(target) && _typeCandidates.Contains(target)), batch);
        batch.ThrowIfAny();
    }

    internal void CandidateTypeChanged(DrawingControl target)
    {
        if (_disposed || !_typeCandidates.Contains(target)) return;
        (_pendingTypeCandidates ??= new(Identity<DrawingControl>.Instance)).Add(target);
        if (_reconciling) { _dirty = true; return; }
        if (!DrawingStyleUpdateBatch.Defer(this, _refreshMembership ??= RefreshPendingMembership)) RefreshPendingMembership();
    }

    internal void RemoveTypeCandidate(DrawingControl target)
    {
        _pendingTypeCandidates?.Remove(target);
        if (_typeCandidates.Remove(target)) DrawingStyleCascade.For(target).ReleaseTypeCandidate(this);
    }

    private static readonly HashSet<IDrawingElement> EmptyMembers = new(Identity<IDrawingElement>.Instance);

    private static HashSet<IDrawingElement> ReadMembers(IDrawingElement owner, IDrawingCollectionChangeNotifier collection)
    {
        if (collection is not IEnumerable<IDrawingElement> children ||
            collection is ICollection<IDrawingElement> { Count: 0 } ||
            collection is IReadOnlyCollection<IDrawingElement> { Count: 0 })
            return EmptyMembers;
        HashSet<IDrawingElement>? result = null;
        HashSet<IDrawingElement>? logical = null;
        foreach (var child in children)
            if (ReferenceEquals(child.VisualParent, owner) ||
                (logical ??= new(owner.LogicalChildren, Identity<IDrawingElement>.Instance)).Contains(child) &&
                (ReferenceEquals(child.LogicalParent, owner) || ReferenceEquals(child.TemplatedParent, owner)))
                (result ??= new(Identity<IDrawingElement>.Instance)).Add(child);
        return result ?? EmptyMembers;
    }

    private static IDrawingElement? OwnerOf(IDrawingCollectionChangeNotifier source) => source switch
    {
        DrawingElementCollection visual => visual.Owner,
        DrawingLogicalElementCollection logical => logical.Owner,
        _ => null
    };

    private static int VersionOf(IDrawingCollectionChangeNotifier source) => source switch
    {
        DrawingElementCollection visual => visual.StructureVersion,
        DrawingLogicalElementCollection logical => logical.StructureVersion,
        _ => -1
    };

    // Keep the usual single mutation allocation-free per host. When a batch
    // touches a child repeatedly, only its final relationship matters.
    private struct PendingChange
    {
        internal int Version;
        internal bool Interrupted;
        internal DrawingMembershipChange? Single;
        internal Dictionary<IDrawingElement, bool>? Final;

        internal void Append(DrawingMembershipChange change)
        {
            if (Interrupted || Version != change.Before) { Interrupted = true; return; }
            Version = change.After;
            if (Final is null)
            {
                if (Single is null) { Single = change; return; }
                Final = new(Identity<IDrawingElement>.Instance);
                Record(Single);
                Single = null;
            }
            Record(change);
        }

        private void Record(DrawingMembershipChange change)
        {
            foreach (var removed in change.Removed) Final![removed] = false;
            if (change.Added is { } added) Final![added] = true;
        }
    }

    private static void UpdateEdge(IDrawingElement owner, IDrawingElement child, bool present,
        ref HashSet<IDrawingElement> children, ref List<IDrawingElement>? additions, ref List<IDrawingElement>? removals)
    {
        if (present && (ReferenceEquals(child.VisualParent, owner) ||
            (ReferenceEquals(child.LogicalParent, owner) || ReferenceEquals(child.TemplatedParent, owner)) &&
            owner.LogicalChildren.Contains(child, Identity<IDrawingElement>.Instance)))
        {
            if (ReferenceEquals(children, EmptyMembers)) children = new(Identity<IDrawingElement>.Instance);
            if (children.Add(child)) (additions ??= new()).Add(child);
        }
        else if (children.Count != 0 && children.Remove(child)) (removals ??= new()).Add(child);
    }

    private bool TryReconcileMembership(IDrawingCollectionChangeNotifier first)
    {
        // Append-only changes visit new branches. A visual move also keeps existing
        // leases when every removed child still has a current tracked path to this root
        // (for example through the ItemsControl's logical collection). Detached
        // branches retire their own sessions without rediscovering unrelated pages.
        // Unknown/custom edges continue to use full reconciliation.
        if (_root.IsDisposed || _hasUntrackedEdges || _membership is null || _collections is null) return false;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Membership.Update", nameof(DrawingStyleHost));
        _reconciling = true;
        var completed = false;
        try
        {
            List<IDrawingElement>? additions = null;
            List<IDrawingElement>? removals = null;
            // Read every final edge before checking moves. A destination collection
            // can be another member of this same transaction.
            Update(first, _pendingChange);
            if (_changes is { Count: > 0 })
                foreach (var pair in _changes) Update(pair.Key, pair.Value);
            ClearPendingMembership();

            void Update(IDrawingCollectionChangeNotifier collection, PendingChange pending)
            {
                var owner = OwnerOf(collection)!;
                var previous = _membership[collection];
                var version = VersionOf(collection);
                if (!pending.Interrupted && pending.Version == version)
                {
                    var children = previous.Children;
                    if (pending.Single is { } single)
                    {
                        foreach (var child in single.Removed)
                            UpdateEdge(owner, child, false, ref children, ref additions, ref removals);
                        if (single.Added is { } added)
                            UpdateEdge(owner, added, true, ref children, ref additions, ref removals);
                    }
                    else
                        foreach (var pair in pending.Final!)
                            UpdateEdge(owner, pair.Key, pair.Value, ref children, ref additions, ref removals);
                    _membership[collection] = (children.Count == 0 ? EmptyMembers : children, version);
                    return;
                }
                var current = ReadMembers(owner, collection);
                _membership[collection] = (current, version);
                if (current.Count > 0)
                    foreach (var child in current) if (!previous.Children.Contains(child)) (additions ??= new()).Add(child);
                if (previous.Children.Count > 0)
                    foreach (var child in previous.Children) if (!current.Contains(child)) (removals ??= new()).Add(child);
            }

            HashSet<DrawingControl>? targets = null;
            if (additions is not null)
            {
                targets = new HashSet<DrawingControl>(Identity<DrawingControl>.Instance);
                var collections = new HashSet<IDrawingCollectionChangeNotifier>(Identity<IDrawingCollectionChangeNotifier>.Instance);
                foreach (var child in additions) Visit(child, _members, targets, collections);
                if (_hasUntrackedEdges) return false;
                foreach (var added in collections)
                    if (_membership.ContainsKey(added) && _collections.Add(added)) added.ContentsChanged += CollectionChanged;
            }
            HashSet<IDrawingElement>? retiring = null;
            if (removals is not null)
            {
                retiring = new HashSet<IDrawingElement>(Identity<IDrawingElement>.Instance);
                var visited = new HashSet<IDrawingElement>(Identity<IDrawingElement>.Instance);
                var path = new HashSet<IDrawingElement>(Identity<IDrawingElement>.Instance);
                foreach (var removed in removals) CollectRetiring(removed, retiring, visited, path);
                if (retiring.Count > 0)
                {
                    foreach (var element in retiring)
                    {
                        if (element is IDrawingContainer visual) Untrack(visual.Children, element);
                        if (element is IDrawingLogicalContainer logical) Untrack(logical.LogicalOnlyChildren, element);
                        _members.Remove(element);
                    }
                }
            }
            if (retiring is { Count: > 0 } || targets is { Count: > 0 })
            {
                var batch = new DrawingNotificationBatch();
                if (retiring is { Count: > 0 }) RetireSessions(retiring, batch);
                if (targets is { Count: > 0 }) AddSessions(targets, batch, checkMembership: true);
                batch.ThrowIfAny();
            }
            completed = true;
        }
        catch { _membership.Clear(); ClearPendingMembership(); throw; }
        finally
        {
            _reconciling = false;
            if (completed && _dirty && !_disposed) Reconcile();
        }
        return true;
    }

    private void Untrack(IDrawingElementCollection children, IDrawingElement owner)
    {
        // An empty or already disposed branch still owns its subscription.
        if (children is IDrawingCollectionChangeNotifier source && _membership is not null &&
            ReferenceEquals(OwnerOf(source), owner) && _membership.Remove(source))
        {
            if (_collections is not null && _collections.Remove(source)) source.ContentsChanged -= CollectionChanged;
        }
    }

    private void CollectRetiring(IDrawingElement element, HashSet<IDrawingElement> retiring,
        HashSet<IDrawingElement> visited, HashSet<IDrawingElement> path)
    {
        if (!_members.Contains(element) || !visited.Add(element) || ReferenceEquals(element, _root)) return;
        // Most descendants have only parents already proven to be outside this
        // scope. Shared visual/logical ownership still takes the complete check.
        if (element.VisualParent is { } visualParent && !retiring.Contains(visualParent) ||
            element.LogicalParent is { } logicalParent && !retiring.Contains(logicalParent) ||
            element.TemplatedParent is { } templateParent && !retiring.Contains(templateParent))
        {
            path.Clear();
            if (HasCurrentPathToRoot(element, path)) return;
        }
        retiring.Add(element);
        if (_membership is null) return;
        if (element is IDrawingContainer visual && visual.Children is IDrawingCollectionChangeNotifier children &&
            _membership.TryGetValue(children, out var visualEdge))
            foreach (var child in visualEdge.Children) CollectRetiring(child, retiring, visited, path);
        if (element is IDrawingLogicalContainer logical && logical.LogicalOnlyChildren is IDrawingCollectionChangeNotifier owned &&
            _membership.TryGetValue(owned, out var logicalEdge))
            foreach (var child in logicalEdge.Children) CollectRetiring(child, retiring, visited, path);
    }

    private void RetireSessions(IEnumerable<IDrawingElement> targets, DrawingNotificationBatch batch)
    {
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Membership.Retire", nameof(DrawingStyleHost));
        var items = targets is HashSet<IDrawingElement> ? targets : targets.OfType<DrawingControl>().ToArray();
        using (Rendering.RenderPerformanceDiagnostics.Begin("Styles.Membership.ReleaseTypeCandidates", nameof(DrawingStyleHost)))
            foreach (var element in items)
                if (element is DrawingControl target) RemoveTypeCandidate(target);
        using (Rendering.RenderPerformanceDiagnostics.Begin("Styles.Membership.StopObserving", nameof(DrawingStyleHost)))
            foreach (var element in items)
                if (element is DrawingControl target && _leases.TryGetValue(target, out var current) && current is DrawingStyleSession session)
                    batch.Run(session, static value => value.StopObserving());
        foreach (var element in items)
            if (element is DrawingControl target && _leases.TryGetValue(target, out var lease))
            { _leases.Remove(target); batch.Dispose(lease); }
    }

    private bool HasCurrentPathToRoot(IDrawingElement element, HashSet<IDrawingElement> visited)
    {
        if (element.IsDisposed || !visited.Add(element)) return false;
        if (ReferenceEquals(element, _root)) return true;
        return HasParentPath(element.VisualParent, element, visited) ||
            HasParentPath(element.LogicalParent, element, visited) ||
            HasParentPath(element.TemplatedParent, element, visited);
    }

    private bool HasParentPath(IDrawingElement? parent, IDrawingElement child, HashSet<IDrawingElement> visited)
    {
        if (parent is null || !_members.Contains(parent)) return false;
        var tracked = parent is IDrawingContainer visual && HasCurrentEdge(parent, child, visual.Children) ||
            parent is IDrawingLogicalContainer logical && HasCurrentEdge(parent, child, logical.LogicalOnlyChildren);
        return tracked && HasCurrentPathToRoot(parent, visited);
    }

    private bool HasCurrentEdge(IDrawingElement owner, IDrawingElement child, IDrawingElementCollection children)
    {
        // A committed MoveVisual publishes source and destination notifications
        // separately. The destination's stored snapshot can still be old during
        // the source callback, so check the tracked collection's live membership.
        return children is DrawingElementCollection or DrawingLogicalElementCollection &&
            children is IDrawingCollectionChangeNotifier collection && _membership is not null &&
            ReferenceEquals(OwnerOf(collection), owner) && _membership.ContainsKey(collection) &&
            children.Contains(child);
    }

    private void TrackCollection(IDrawingElement owner, IDrawingCollectionChangeNotifier collection,
        HashSet<IDrawingCollectionChangeNotifier> collections)
    {
        collections.Add(collection);
        if (!ReferenceEquals(OwnerOf(collection), owner))
        {
            _hasUntrackedEdges = true;
            return;
        }
        (_membership ??= new(Identity<IDrawingCollectionChangeNotifier>.Instance))[collection] =
            (ReadMembers(owner, collection), VersionOf(collection));
    }

    private void Visit(IDrawingElement element, HashSet<IDrawingElement> nodes,
        HashSet<DrawingControl> targets, HashSet<IDrawingCollectionChangeNotifier> collections)
    {
        if (element.IsDisposed || _rootOnly && !ReferenceEquals(element, _root) || !nodes.Add(element)) return;
        // A root-only ControlTheme must not allocate a complete rule session for every
        // logical descendant. Variable consumers still need all ancestor declarations.
        if (element is DrawingControl control &&
            (_hasVariables || CanMatch(control))) targets.Add(control);
        if (_rootOnly) return;
        if (element is IDrawingContainer container)
        {
            if (container.Children is IDrawingCollectionChangeNotifier collection)
            {
                TrackCollection(element, collection, collections);
                if (collection is not (DrawingElementCollection or DrawingLogicalElementCollection)) _hasUntrackedEdges = true;
            }
            else _hasUntrackedEdges = true;
            var children = container.Children is DrawingElementCollection builtIn ? builtIn.GetSnapshot() : container.Children.ToArray();
            foreach (var child in children)
                if (ReferenceEquals(child.VisualParent, element)) Visit(child, nodes, targets, collections);
        }
        if (element is IDrawingLogicalContainer logical && logical.LogicalOnlyChildren is IDrawingCollectionChangeNotifier logicalCollection)
        {
            TrackCollection(element, logicalCollection, collections);
            if (logicalCollection is not (DrawingElementCollection or DrawingLogicalElementCollection)) _hasUntrackedEdges = true;
        }
        var logicalChildren = element.LogicalChildren;
        if (logicalChildren.Count == 0 ||
            element is IDrawingContainer { Children: DrawingElementCollection visualChildren } &&
            ReferenceEquals(logicalChildren, visualChildren.GetSnapshotView())) return;
        foreach (var child in logicalChildren.ToArray())
            if (ReferenceEquals(child.LogicalParent, element) || ReferenceEquals(child.TemplatedParent, element))
            {
                if (!(element is IDrawingContainer visual && HasCurrentEdge(element, child, visual.Children)) &&
                    !(element is IDrawingLogicalContainer owner && HasCurrentEdge(element, child, owner.LogicalOnlyChildren)))
                    _hasUntrackedEdges = true;
                Visit(child, nodes, targets, collections);
            }
    }

    private bool CanMatch(DrawingControl target)
    {
        if (_sheet.Dependencies.HasUnrestrictedScopeRule) return true;
        foreach (var rule in _sheet.Rules) if (rule.Selector.CanMatchScope(target, _scope)) return true;
        return false;
    }

    private void Reconcile()
    {
        if (_disposed) return;
        if (_reconciling) { _dirty = true; return; }
        _reconciling = true;
        try
        {
            // 与另外三处收敛循环对齐（DrawingStyleCascade / DrawingControlThemeSession /
            // DrawingElement.Transitions 都是 16 趟后抛可诊断异常）：样式表的 setter 写属性
            // 可能反过来改样式表本身，没有上限就是无上界循环 + UI 线程卡死。
            var passes = 0;
            do
            {
                _dirty = false;
                ReconcileOnce();
                if (++passes > 16 && _dirty)
                    throw new InvalidOperationException(
                        $"Style host for '{_root.GetType().Name}' did not settle after 16 passes.");
            } while (_dirty && !_disposed);
        }
        finally { _reconciling = false; }
    }

    private void ReconcileOnce()
    {
        if (_root.IsDisposed) { Dispose(); return; }
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Membership.Reconcile", nameof(DrawingStyleHost));
        // This immutable scope can only contain its root and never subscribes to
        // child collections. Keep the ordinary session/type-key lifecycle without
        // allocating whole-tree reconciliation workspaces for a single target.
        // Impossible scope identities and foreign roots retain the general path.
        if (_rootOnly && _root is DrawingControl control && CanMatch(control))
        {
            _members.Add(_root);
            var rootBatch = new DrawingNotificationBatch();
            using (Rendering.RenderPerformanceDiagnostics.Begin("Styles.Membership.Add", nameof(DrawingStyleHost)))
                rootBatch.Run((Host: this, Target: control), static state => state.Host.AddSession(state.Target));
            rootBatch.ThrowIfAny();
            return;
        }
        var nodes = new HashSet<IDrawingElement>(Identity<IDrawingElement>.Instance);
        var targets = new HashSet<DrawingControl>(Identity<DrawingControl>.Instance);
        var collections = new HashSet<IDrawingCollectionChangeNotifier>(Identity<IDrawingCollectionChangeNotifier>.Instance);
        _membership?.Clear(); ClearPendingMembership();
        _hasUntrackedEdges = false;
        Visit(_root, nodes, targets, collections);
        _members = nodes;

        if (_collections is not null)
        {
            foreach (var collection in _collections.Except(collections, Identity<IDrawingCollectionChangeNotifier>.Instance).ToArray())
            { collection.ContentsChanged -= CollectionChanged; _collections.Remove(collection); }
        }
        if (collections.Count > 0)
        {
            var tracked = _collections ??= new(Identity<IDrawingCollectionChangeNotifier>.Instance);
            foreach (var collection in collections.Except(tracked, Identity<IDrawingCollectionChangeNotifier>.Instance).ToArray())
            { collection.ContentsChanged += CollectionChanged; tracked.Add(collection); }
        }

        var batch = new DrawingNotificationBatch();
        RetireSessions(_leases.Keys.Concat(_typeCandidates).Where(target => !targets.Contains(target)).Distinct(Identity<DrawingControl>.Instance), batch);
        AddSessions(targets, batch);
        batch.ThrowIfAny();
    }

    private void AddSessions(IEnumerable<DrawingControl> targets, DrawingNotificationBatch batch, bool checkMembership = false)
    {
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Styles.Membership.Add", nameof(DrawingStyleHost));
        foreach (var target in targets)
            if ((!checkMembership || _members.Contains(target)) && !_leases.ContainsKey(target))
                batch.Run((Host: this, Target: target), static state => state.Host.AddSession(state.Target));
    }

    private void AddSession(DrawingControl target)
    {
        // Earlier sessions can replace a template and dispose nodes from this membership snapshot.
        if (_disposed || target.IsDisposed || _leases.ContainsKey(target)) return;
        var needsVariableScope = _hasVariables && DrawingStyleCascade.HasVariableConsumer(target);
        if (!needsVariableScope)
        {
            var key = ((IStyleable)target).StyleKey;
            if (_disposed || target.IsDisposed) return;
            var canMatch = _sheet.CanMatchTarget(target, key);
            if (_disposed || target.IsDisposed) return;
            if (!canMatch)
            {
                if (_typeCandidates.Add(target))
                {
                    DrawingStyleCascade.For(target).ObserveTypeCandidate(this, key);
                    // Publish observation before rechecking: a custom qualifier
                    // getter may have notified while the first read was in flight.
                    if (!_disposed && !target.IsDisposed &&
                        (_sheet.CanMatchTarget(target, ((IStyleable)target).StyleKey) ||
                         _hasVariables && DrawingStyleCascade.HasVariableConsumer(target)))
                        AddSession(target);
                }
                return;
            }
        }
        // Constructing a variable-using session registers it with the target's cascade, which notifies the hosts still observing
        // the target as a type candidate - this one included - before the lease is recorded. That re-entrant AddSession for the
        // same target must not build a second session (it recursed until the stack overflowed, or added the key twice).
        if (!(_creating ??= new(Identity<DrawingControl>.Instance)).Add(target)) return;
        DrawingStyleSession lease;
        try { lease = new DrawingStyleSession(_sheet, target, _scope, _applicationScope, _scopeDepth, _sourceOrder); }
        finally { _creating.Remove(target); }
        if (_disposed || target.IsDisposed) lease.Dispose(); else _leases.Add(target, lease);
        RemoveTypeCandidate(target);
    }
    private HashSet<DrawingControl>? _creating;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DrawingStyleUpdateBatch.Forget(this);
        _root.Disposed -= RootDisposed;
        if (_collections is not null)
        {
            foreach (var collection in _collections) collection.ContentsChanged -= CollectionChanged;
            _collections.Clear();
        }
        _members.Clear(); _membership?.Clear(); ClearPendingMembership();
        foreach (var target in _typeCandidates.ToArray()) RemoveTypeCandidate(target);
        _pendingTypeCandidates?.Clear();
        var batch = new DrawingNotificationBatch();
        var retiring = _leases.Values.ToArray();
        foreach (var session in retiring.OfType<DrawingStyleSession>()) batch.Run(session, static value => value.StopObserving());
        foreach (var lease in retiring) batch.Dispose(lease);
        _leases.Clear();
        batch.ThrowIfAny();
    }
}
