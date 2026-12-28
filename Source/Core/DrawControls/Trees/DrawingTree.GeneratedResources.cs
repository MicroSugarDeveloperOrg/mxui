namespace MicroSugar.Mxui.DrawControls;

public static partial class DrawingTree
{
    /// <summary>Add a borrowed shared resource and remove only this entry when its generated owner is disposed.</summary>
    public static void AddGeneratedSharedResource(IDrawingElement owner, object key, object value)
    {
        if (owner is null) throw new ArgumentNullException(nameof(owner));
        if (owner.IsDisposed) throw new ObjectDisposedException(nameof(owner));
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (value is null) throw new ArgumentNullException(nameof(value));
        if (value is IDrawingElement)
            throw new ArgumentException("Drawing elements need generated ownership, not shared factory resources.", nameof(value));
        if (owner.Resources.ContainsKey(key))
            throw new ArgumentException("The generated shared resource key already exists on this element.", nameof(key));
        void OwnerDisposed(object? sender, EventArgs args)
        {
            owner.Disposed -= OwnerDisposed;
            if (owner.Resources.TryGetValue(key, out var current) && ReferenceEquals(current, value))
                owner.Resources.Remove(key);
        }
        owner.Disposed += OwnerDisposed;
        try
        {
            owner.Resources.Add(key, value);
            if (owner.IsDisposed) OwnerDisposed(owner, EventArgs.Empty);
        }
        catch (Exception addError)
        {
            owner.Disposed -= OwnerDisposed;
            if (owner.Resources.TryGetValue(key, out var current) && ReferenceEquals(current, value))
            {
                try { owner.Resources.Remove(key); }
                catch (Exception cleanupError) { throw new AggregateException(addError, cleanupError); }
            }
            throw;
        }
    }

    /// <summary>Own generated object-collection items, including their initial descendants, until the root is disposed.</summary>
    public static void AttachGeneratedElementOwnership(IDrawingElement root, params IDrawingElement[] items)
    {
        if (root is null) throw new ArgumentNullException(nameof(root));
        if (root.IsDisposed) throw new ObjectDisposedException(nameof(root));
        if (items is null) throw new ArgumentNullException(nameof(items));
        var owned = new List<IDrawingElement>();
        var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        foreach (var item in items)
        {
            if (item is null || item.IsDisposed || item is IDrawingRoot || ReferenceEquals(item, root))
                throw new ArgumentException("A generated collection item must be a live non-root element.", nameof(items));
            foreach (var element in DrawingTemplatedControl.EnumerateGeneratedTree(item))
                if (seen.Add(element)) owned.Add(element);
        }

        void RootDisposed(object? sender, EventArgs args)
        {
            if (root is DrawingElement owner) owner.GeneratedElementsDisposing -= RootDisposed;
            else root.Disposed -= RootDisposed;
            var cleanup = new DrawingNotificationBatch();
            for (var index = owned.Count - 1; index >= 0; index--)
                if (!owned[index].IsDisposed) cleanup.Run(owned[index].Dispose);
            cleanup.ThrowIfAny();
        }

        // Built-in owners release explicit generated ownership before withdrawing their
        // inheritance/template tree. Foreign implementations retain the Disposed fallback.
        if (root is DrawingElement owner) owner.GeneratedElementsDisposing += RootDisposed;
        else root.Disposed += RootDisposed;
    }

    /// <summary>Root-owned, single-use generated object resources; content controls only borrow them.</summary>
    public static void AttachGeneratedResourceOwnership(IDrawingElement root,
        params (IDrawingElement Owner, object Key, IDrawingElement Resource)[] entries)
    {
        if (root is null) throw new ArgumentNullException(nameof(root));
        if (root.IsDisposed) throw new ObjectDisposedException(nameof(root));
        if (entries is null) throw new ArgumentNullException(nameof(entries));
        foreach (var (owner, key, resource) in entries)
        {
            if (owner is null || key is null || resource is null ||
                !owner.Resources.TryGetValue(key, out var current) || !ReferenceEquals(current, resource) ||
                resource.IsDisposed || ReferenceEquals(resource, root))
                throw new ArgumentException("A generated resource entry must belong to the tree and be alive.", nameof(entries));
        }

        void RootDisposed(object? sender, EventArgs args)
        {
            root.Disposed -= RootDisposed;
            var cleanup = new DrawingNotificationBatch();
            for (var index = entries.Length - 1; index >= 0; index--)
            {
                var (owner, key, resource) = entries[index];
                if (owner.Resources.TryGetValue(key, out var current) && ReferenceEquals(current, resource))
                    cleanup.Run(() => owner.Resources.Remove(key));
                cleanup.Run(resource.Dispose);
            }
            cleanup.ThrowIfAny();
        }

        root.Disposed += RootDisposed;
    }
}
