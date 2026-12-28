namespace MicroSugar.Mxui.DrawControls;

public static partial class DrawingTree
{
    /// <summary>Move one visually presented child between framework collections as one committed change.</summary>
    public static void MoveVisual(IDrawingElement child, DrawingElementCollection destination, int index)
    {
        if (child is null) throw new ArgumentNullException(nameof(child));
        if (destination is null) throw new ArgumentNullException(nameof(destination));
        if (child.VisualParent is not IDrawingContainer owner ||
            owner.Children is not DrawingElementCollection source || source.IndexOf(child) < 0)
            throw new InvalidOperationException("Child must belong to a DrawingElementCollection.");
        destination.MoveFrom(source, child, index);
    }

    /// <summary>Move logical ownership without altering visual presentation.</summary>
    public static void MoveLogical(IDrawingElement child, DrawingLogicalElementCollection destination, int index)
    {
        if (child is null) throw new ArgumentNullException(nameof(child));
        if (destination is null) throw new ArgumentNullException(nameof(destination));
        if (child.LogicalParent is not IDrawingLogicalContainer owner ||
            owner.LogicalOnlyChildren is not DrawingLogicalElementCollection source || source.IndexOf(child) < 0)
            throw new InvalidOperationException("Child must belong to a DrawingLogicalElementCollection.");
        destination.MoveFrom(source, child, index);
    }

    internal static long GetVisualVersion(IDrawingElement element)
        => TryGetLinks(element, out var links) ? links.VisualVersion : 0;

    internal static long GetLogicalVersion(IDrawingElement element)
        => TryGetLinks(element, out var links) ? links.LogicalVersion : 0;

    internal static long GetTemplatedVersion(IDrawingElement element)
        => TryGetLinks(element, out var links) ? links.TemplatedVersion : 0;

    public static IDrawingRoot? GetVisualRoot(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        return TryGetLinks(element, out var links) ? links.VisualRoot : null;
    }

    public static IDrawingRoot? GetLogicalRoot(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        return TryGetLinks(element, out var links) ? links.LogicalRoot : null;
    }

    /// <summary>Custom root implementations call this from their host mount/unmount lifecycle.
    /// DrawingElement roots do so automatically from OnLoaded/OnUnloaded. UI-thread only.</summary>
    public static void SetRootMounted(IDrawingRoot root, bool mounted)
    {
        if (root is null) throw new ArgumentNullException(nameof(root));
        if (_mutating) throw new InvalidOperationException("Cannot mount a root during structural mutation.");
        if (root.IsDisposed && mounted) throw new ObjectDisposedException(nameof(root));
        var links = GetLinks(root);
        if (links.Mounted == mounted) return;
        links.Mounted = mounted;
        RefreshRoots(root);
    }

    private static void TrackDependent(IDrawingElement parent, IDrawingElement child)
    {
        var parentLinks = GetLinks(parent);
        var dependents = parentLinks.Dependents ??= new();
        // The key belongs to the weak-table Links, not GetHashCode or user equality.
        // Multiple visual/logical/template edges register once in O(1), without
        // retaining the child or rescanning all siblings during page construction.
        var identity = GetLinks(child).Identity;
        if (dependents.Count >= parentLinks.NextDependentPrune)
        {
            // Amortized cleanup of dead weak entries, rather than an O(siblings)
            // scan for each new child. Root reconciliation also removes stale edges.
            foreach (var pair in dependents.ToArray())
                if (!pair.Value.TryGetTarget(out _)) dependents.Remove(pair.Key);
            parentLinks.NextDependentPrune = (int)Math.Min(int.MaxValue, Math.Max(64L, dependents.Count * 2L));
        }
        if (!dependents.ContainsKey(identity)) dependents.Add(identity, new WeakReference<IDrawingElement>(child));
    }

    private static IDrawingRoot? ResolveRoot(IDrawingElement element, bool logical,
        Dictionary<IDrawingElement, IDrawingRoot?> resolved,
        HashSet<IDrawingElement> visited, List<IDrawingElement> path)
    {
        if (resolved.TryGetValue(element, out var cached)) return cached;
        visited.Clear();
        path.Clear();
        IDrawingRoot? result = null;
        for (IDrawingElement? current = element; current is not null;
            current = logical ? current.LogicalParent ?? current.TemplatedParent : current.VisualParent)
        {
            if (resolved.TryGetValue(current, out result)) break;
            if (current.IsDisposed || !visited.Add(current)) { result = null; break; }
            path.Add(current);
            if (current is IDrawingRoot root)
            {
                result = TryGetLinks(root, out var links) && links.Mounted ? root : null;
                break;
            }
        }
        foreach (var node in path) resolved[node] = result;
        return result;
    }

    // Missing deferred resources must not interrupt the element's attachment
    // events. Each nested mount owns its own first failure.
    [ThreadStatic] private static (bool Active, KeyNotFoundException? First) _mountErrors;

    internal static void ReportMissingStaticResource(KeyNotFoundException error)
    {
        if (!_mountErrors.Active) throw error;
        _mountErrors.First ??= error;
    }

    /// <summary>Resources that are missing during a nested wait do not belong to the mount around it.</summary>
    internal static Action? SuspendMountErrors()
    {
        if (!_mountErrors.Active) return null;
        var outer = _mountErrors;
        _mountErrors = default;
        return () => _mountErrors = outer;
    }

    internal static void RefreshRoots(params IDrawingElement[] starts)
    {
        // Disposed nodes already reconciled their dependent roots in Dispose.
        // Collection removal and final template unlink cannot change a root
        // inherited through that dead node. Keep live starts (including borrowed
        // content and mixed replacement batches) on the complete refresh path.
        var hasLiveStart = false;
        foreach (var start in starts)
            if (!start.IsDisposed || TryGetLinks(start, out var existing) &&
                (existing.VisualRoot is not null || existing.LogicalRoot is not null))
            { hasLiveStart = true; break; }
        if (!hasLiveStart) return;
        var visualRoots = new Dictionary<IDrawingElement, IDrawingRoot?>(DrawingElementIdentityComparer.Instance);
        var logicalRoots = new Dictionary<IDrawingElement, IDrawingRoot?>(DrawingElementIdentityComparer.Instance);
        var path = new List<IDrawingElement>();
        var pathVisited = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        // A dependent can change its inherited root through this edge only when
        // the start's root changes. Detached template construction repeatedly joins
        // unrooted subtrees; avoid rediscovering every descendant's same null roots.
        var rootsChanged = false;
        foreach (var start in starts)
        {
            var links = GetLinks(start);
            var visual = ResolveRoot(start, false, visualRoots, pathVisited, path);
            var logical = ResolveRoot(start, true, logicalRoots, pathVisited, path);
            rootsChanged |= !ReferenceEquals(links.VisualRoot, visual) || !ReferenceEquals(links.LogicalRoot, logical);
        }
        if (!rootsChanged) return;
        var nodes = new List<IDrawingElement>();
        var visited = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        var queue = new Queue<IDrawingElement>(starts);
        while (queue.Count > 0)
        {
            var element = queue.Dequeue();
            if (!visited.Add(element)) continue;
            nodes.Add(element);
            if (!TryGetLinks(element, out var links) || links.Dependents is null) continue;
            foreach (var pair in links.Dependents.ToArray())
            {
                if (!pair.Value.TryGetTarget(out var child) ||
                    !(ReferenceEquals(child.VisualParent, element) || ReferenceEquals(child.LogicalParent, element) ||
                      ReferenceEquals(child.TemplatedParent, element)))
                { links.Dependents.Remove(pair.Key); continue; }
                queue.Enqueue(child);
            }
        }

        // Resolve first: a foreign relationship getter can fail. Keep the old snapshots
        // intact rather than leaving half the subtree updated without notifications.
        var changes = new List<(IDrawingElement Element, Links Links, IDrawingRoot? Visual, IDrawingRoot? Logical)>();
        // A whole page shares ancestry paths. Resolve each path once per committed
        // refresh instead of walking the same deep template ancestors for every node.
        foreach (var element in nodes)
        {
            var links = GetLinks(element);
            var visual = ResolveRoot(element, false, visualRoots, pathVisited, path);
            var logical = ResolveRoot(element, true, logicalRoots, pathVisited, path);
            changes.Add((element, links, visual, logical));
        }

        var notifications = new List<(IDrawingRootAware Target, Links Links, long Version,
            IDrawingRoot? OldRoot, IDrawingRoot? NewRoot, bool Visual)>();
        // Commit all affected root snapshots before the first user callback.
        HashSet<DrawingScene>? retiredInputRoots = null;
        foreach (var (element, links, visual, logical) in changes)
        {
            var oldVisual = links.VisualRoot;
            var oldLogical = links.LogicalRoot;
            if (ReferenceEquals(visual, oldVisual) && ReferenceEquals(logical, oldLogical)) continue;
            links.VisualRoot = visual; links.LogicalRoot = logical;
            var version = ++links.RootVersion;
            if (!ReferenceEquals(visual, oldVisual) && oldVisual is DrawingScene { HasPointerInput: true } scene)
                (retiredInputRoots ??= new()).Add(scene);
            if (element is not IDrawingRootAware aware) continue;
            if (!ReferenceEquals(visual, oldVisual))
                notifications.Add((aware, links, version, oldVisual, visual, true));
            if (!ReferenceEquals(logical, oldLogical))
                notifications.Add((aware, links, version, oldLogical, logical, false));
        }
        var batch = new DrawingNotificationBatch();
        if (retiredInputRoots is not null)
            foreach (var scene in retiredInputRoots)
                batch.Run(scene, static root => root.RetireDetachedPointerInput());
        var outer = _mountErrors;
        _mountErrors = (true, null);
        try
        {
            foreach (var notify in notifications)
                batch.Run(notify, static notification =>
                {
                    if (notification.Links.RootVersion != notification.Version) return;
                    var args = new DrawingRootChangedEventArgs(notification.OldRoot, notification.NewRoot);
                    if (notification.Visual) notification.Target.OnVisualRootChanged(args);
                    else notification.Target.OnLogicalRootChanged(args);
                });
            if (_mountErrors.First is { } missing)
                batch.Run(missing, static error => throw error);
        }
        finally { _mountErrors = outer; }
        batch.ThrowIfAny();
    }

    internal static void RefreshDisposedRoots(IDrawingElement element)
    {
        // Root snapshots are committed for the entire dependent subtree on detach.
        // Disposing an already-unrooted node cannot remove another inherited root:
        // dependents through it are unrooted too; independently rooted dependents
        // resolve through their own root/other ownership chain and are unaffected.
        // Avoid rebuilding the same null snapshots for every generated part during
        // owner-first teardown. Ordinary attach/move/mount paths still refresh fully.
        if (!TryGetLinks(element, out var links) ||
            links.VisualRoot is null && links.LogicalRoot is null) return;
        RefreshRoots(element);
    }
}
