using System.Collections.ObjectModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Borrowed logical ownership, independent of visual layout, input and resource lifetime.
/// UI-thread only. Parents must delegate relation getters to DrawingTree.</summary>
public sealed class DrawingLogicalElementCollection : Collection<IDrawingElement>, IDrawingElementCollection, IDrawingCollectionChangeNotifier
{
    /// <summary>Membership changed after the structural mutation committed.</summary>
    public event EventHandler? ContentsChanged;
    internal int StructureVersion { get; private set; }
    internal IDrawingElement Owner => _owner;
    private void NotifyContentsChanged(DrawingNotificationBatch batch, int version, IDrawingElement[] removed, IDrawingElement? added)
    {
        if (ContentsChanged is null) return;
        var change = new DrawingMembershipChange(version, removed, added);
        foreach (EventHandler handler in ContentsChanged.GetInvocationList())
            batch.Run(() => handler(this, change));
    }
    private readonly IDrawingLogicalContainer _owner;

    public DrawingLogicalElementCollection(IDrawingLogicalContainer owner)
        : base(new DrawingElementCollection.IdentityList())
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        _owner.Disposed += (_, _) => Clear();
    }

    private void ChildDisposed(object? sender, EventArgs e)
    {
        if (sender is IDrawingElement child) Remove(child);
    }

    private void Validate(IDrawingElement child)
    {
        if (child is null) throw new ArgumentNullException(nameof(child));
        if (!ReferenceEquals(_owner.LogicalOnlyChildren, this))
            throw new InvalidOperationException("Collection must be the owner's LogicalOnlyChildren.");
        if (_owner.IsDisposed || child.IsDisposed) throw new ObjectDisposedException(nameof(IDrawingElement));
        if (child is IDrawingRoot || child.LogicalParent is not null || DrawingTree.GetLogicalParent(child) is not null)
            throw new InvalidOperationException("Element already has a logical parent or is a root.");
        for (IDrawingElement? parent = _owner; parent is not null; parent = parent.LogicalParent ?? parent.TemplatedParent)
            if (ReferenceEquals(parent, child)) throw new InvalidOperationException("Inheritance tree cycle.");
    }

    private void Attach(IDrawingElement child)
    {
        DrawingTree.AttachLogical(child, _owner);
        try
        {
            if (!ReferenceEquals(child.LogicalParent, _owner))
                throw new InvalidOperationException("LogicalParent must delegate to DrawingTree.");
            child.Disposed += ChildDisposed;
        }
        catch (Exception attachError)
        {
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() =>
            {
                if (ReferenceEquals(DrawingTree.GetLogicalParent(child), _owner))
                    DrawingTree.DetachLogical(child, _owner);
            });
            cleanup.Run(() => child.Disposed -= ChildDisposed);
            try { cleanup.ThrowIfAny(); }
            catch (Exception cleanupError) { throw new AggregateException(attachError, cleanupError); }
            throw;
        }
    }

    private void Detach(IDrawingElement child)
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => DrawingTree.DetachLogical(child, _owner));
        cleanup.Run(() => child.Disposed -= ChildDisposed);
        cleanup.ThrowIfAny();
    }
    private static void PrepareDetach(IDrawingElement child)
        => (child as DrawingElement)?.PrepareDrawingInheritanceChange();

    private void ValidateMove(DrawingLogicalElementCollection source, IDrawingElement child, int index)
    {
        if (!ReferenceEquals(_owner.LogicalOnlyChildren, this) ||
            !ReferenceEquals(source._owner.LogicalOnlyChildren, source))
            throw new InvalidOperationException("Both collections must belong to their owners.");
        if (_owner.IsDisposed || source._owner.IsDisposed || child.IsDisposed)
            throw new ObjectDisposedException(nameof(IDrawingElement));
        if (child is IDrawingRoot || !ReferenceEquals(child.LogicalParent, source._owner) ||
            !ReferenceEquals(DrawingTree.GetLogicalParent(child), source._owner))
            throw new InvalidOperationException("Child has no matching logical owner.");
        if (index < 0 || index > Count) throw new ArgumentOutOfRangeException(nameof(index));
        for (IDrawingElement? parent = _owner; parent is not null;
             parent = parent.LogicalParent ?? parent.TemplatedParent)
            if (ReferenceEquals(parent, child)) throw new InvalidOperationException("Inheritance tree cycle.");
    }

    internal void MoveFrom(DrawingLogicalElementCollection source, IDrawingElement child, int index)
    {
        var sourceIndex = source.IndexOf(child);
        if (sourceIndex < 0) throw new InvalidOperationException("Child is absent from the source collection.");
        if (ReferenceEquals(source, this))
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
            if (sourceIndex == index) return;
            DrawingTree.BeginMutation();
            try { Items.RemoveAt(sourceIndex); Items.Insert(index, child); }
            finally { DrawingTree.EndMutation(); }
            var reorderVersion = ++StructureVersion;
            var changed = new DrawingNotificationBatch();
            NotifyContentsChanged(changed, reorderVersion, [], null);
            changed.ThrowIfAny();
            return;
        }

        DrawingTree.BeginMutation();
        try
        {
            ValidateMove(source, child, index);
            PrepareDetach(child);
            source.Items.RemoveAt(sourceIndex);
            try
            {
                source.Detach(child);
                Attach(child);
                Items.Insert(index, child);
            }
            catch (Exception moveError)
            {
                try
                {
                    if (ReferenceEquals(DrawingTree.GetLogicalParent(child), _owner)) Detach(child);
                    source.Attach(child);
                    source.Items.Insert(sourceIndex, child);
                }
                catch (Exception rollbackError) { throw new AggregateException(moveError, rollbackError); }
                throw;
            }
        }
        finally { DrawingTree.EndMutation(); }

        var fromVersion = ++source.StructureVersion;
        var toVersion = ++StructureVersion;
        var version = DrawingTree.GetLogicalVersion(child);
        bool Current() => ReferenceEquals(child.LogicalParent, _owner) &&
            DrawingTree.GetLogicalVersion(child) == version;
        var batch = new DrawingNotificationBatch();
        batch.Run(() => DrawingTree.RefreshRoots(child));
        if (Current() && child is DrawingElement drawing) batch.Run(drawing.RefreshDrawingInheritanceParent);
        if (Current()) batch.Run(() => child.OnLogicalParentChanged(new DrawingParentChangedEventArgs(source._owner, _owner)));
        if (Current() && !child.IsDisposed) batch.Run(child.OnAncestryChanged);
        source.NotifyContentsChanged(batch, fromVersion, [child], null);
        NotifyContentsChanged(batch, toVersion, [], child);
        batch.ThrowIfAny();
    }

    private void Notify(IDrawingElement[] removed, IDrawingElement? added = null)
    {
        var committedVersion = ++StructureVersion;
        using var update = DrawingUpdates.Begin(_owner);
        using var styles = !DrawingStyleUpdateBatch.IsActive ? DrawingStyles.BeginUpdate() : null;
        var removedVersions = removed.Select(child => (Child: child, Version: DrawingTree.GetLogicalVersion(child))).ToArray();
        var addedVersion = added is null ? 0 : DrawingTree.GetLogicalVersion(added);
        var batch = new DrawingNotificationBatch();
        batch.Run(() => DrawingTree.RefreshRoots(added is null ? removed : removed.Concat(new[] { added }).ToArray()));
        foreach (var snapshot in removedVersions)
        {
            var child = snapshot.Child;
            bool Detached() => child.LogicalParent is null && DrawingTree.GetLogicalVersion(child) == snapshot.Version;
            if (!Detached()) continue;
            if (child is DrawingElement drawing) batch.Run(drawing.RefreshDrawingInheritanceParent);
            if (Detached())
                batch.Run(() => child.OnLogicalParentChanged(new DrawingParentChangedEventArgs(_owner, null)));
            if (Detached() && !child.IsDisposed) batch.Run(child.OnAncestryChanged);
        }
        if (added is not null)
        {
            bool Attached() => ReferenceEquals(added.LogicalParent, _owner) &&
                DrawingTree.GetLogicalVersion(added) == addedVersion;
            if (Attached())
            {
                if (added is DrawingElement drawing) batch.Run(drawing.RefreshDrawingInheritanceParent);
                if (Attached())
                    batch.Run(() => added.OnLogicalParentChanged(new DrawingParentChangedEventArgs(null, _owner)));
                if (Attached() && !added.IsDisposed) batch.Run(added.OnAncestryChanged);
            }
        }
        NotifyContentsChanged(batch, committedVersion, removed, added);
        batch.ThrowIfAny();
    }

    protected override void InsertItem(int index, IDrawingElement item)
    {
        DrawingTree.BeginMutation();
        try
        {
            Validate(item);
            if (index < 0 || index > Count) throw new ArgumentOutOfRangeException(nameof(index));
            Attach(item); base.InsertItem(index, item);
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
            old = this[index];
            if (ReferenceEquals(old, item)) return;
            Validate(item); PrepareDetach(old); Attach(item); base.SetItem(index, item); Detach(old);
        }
        finally { DrawingTree.EndMutation(); }
        Notify(new[] { old }, item);
    }

    protected override void RemoveItem(int index)
    {
        IDrawingElement old;
        DrawingTree.BeginMutation();
        try { old = this[index]; PrepareDetach(old); base.RemoveItem(index); Detach(old); }
        finally { DrawingTree.EndMutation(); }
        Notify(new[] { old });
    }

    protected override void ClearItems()
    {
        var removed = this.ToArray();
        DrawingTree.BeginMutation();
        try
        {
            foreach (var child in removed) PrepareDetach(child);
            base.ClearItems(); foreach (var child in removed) Detach(child);
        }
        finally { DrawingTree.EndMutation(); }
        Notify(removed);
    }
}
