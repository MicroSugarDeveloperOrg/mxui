using System.Collections.ObjectModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Borrowed explicit menu nodes, with reference-identity membership and one logical owner.</summary>
public sealed class DrawingMenuItemCollection : Collection<IDrawingElement>, IDrawingElementCollection, IDrawingCollectionChangeNotifier
{
    internal const int MaximumDepth = 64;
    private readonly DrawingElement _owner;
    private bool _changing, _publishing;
    internal bool SourceManaged { get; set; }
    internal bool SourceEditing { get; set; }
    public event EventHandler? ContentsChanged;
    internal DrawingMenuItemCollection(DrawingElement owner) : base(new DrawingElementCollection.IdentityList()) => _owner = owner;
    private void Validate(IDrawingElement item)
    {
        if (_owner.IsDisposed) throw new ObjectDisposedException(nameof(DrawingMenuItemCollection));
        if (item is not (DrawingMenuItem or DrawingSeparator)) throw new ArgumentException("Menus accept MenuItem and Separator nodes.", nameof(item));
        if (!DrawingContentControl.CanAcceptSlot(_owner, item, null)) throw new InvalidOperationException("Menu node is already owned, disposed, or would form a cycle.");
        var depth = 0;
        for (var parent = _owner; parent is not null; parent = parent.LogicalParent as DrawingElement)
            if (parent is DrawingMenuItem) depth++;
        var pending = new Stack<(IDrawingElement Element, int Depth)>(); pending.Push((item, depth + 1));
        var budget = 16384;
        while (pending.Count > 0)
        {
            var (element, level) = pending.Pop();
            if (level > MaximumDepth || --budget < 0) throw new InvalidOperationException("Menu hierarchy budget exceeded.");
            if (element is DrawingMenuItem child) foreach (var descendant in child.Items) pending.Push((descendant, level + 1));
        }
    }
    private void BeginChange()
    {
        if (_publishing && _owner.IsDisposed) throw new InvalidOperationException("Menu teardown notifications cannot edit the collection.");
        if (SourceManaged && !SourceEditing && !_owner.IsDisposed) throw new InvalidOperationException("Modify ItemsSource while it is active, not Items.");
        if (_changing) throw new InvalidOperationException("Reentrant menu structure edits are not supported during ancestry callbacks; use ContentsChanged.");
        _changing = true;
    }
    public void Move(int oldIndex, int newIndex)
    {
        if (newIndex < 0 || newIndex >= Count) throw new ArgumentOutOfRangeException(nameof(newIndex));
        var item = this[oldIndex]; if (oldIndex == newIndex) return;
        BeginChange();
        try { base.RemoveItem(oldIndex); base.InsertItem(newIndex, item); }
        finally { _changing = false; }
        Publish(new DrawingNotificationBatch());
    }
    private void Publish(DrawingNotificationBatch batch)
    {
        // Internal reconciliation authority must not leak into user notification callbacks.
        var editing = SourceEditing; var publishing = _publishing; SourceEditing = false; _publishing = true;
        try
        {
            batch.Run(_owner.InvalidateMeasure);
            if (ContentsChanged is { } changed)
                foreach (EventHandler handler in changed.GetInvocationList()) batch.Run(() => handler(this, EventArgs.Empty));
        }
        finally { SourceEditing = editing; _publishing = publishing; }
        batch.ThrowIfAny();
    }
    protected override void InsertItem(int index, IDrawingElement item)
    {
        if (index < 0 || index > Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (Count >= 1024) throw new InvalidOperationException("Menu node budget exceeded.");
        Validate(item); BeginChange(); var batch = new DrawingNotificationBatch();
        try
        {
            batch.Run(() => _owner.LogicalOnlyChildren.Add(item));
            // Logical collection notifications may throw after its mutation committed.
            // Publish matching Items membership before forwarding those errors.
            if (!item.IsDisposed && ReferenceEquals(item.LogicalParent, _owner))
            { base.InsertItem(index, item); item.Disposed += ItemDisposed; }
        }
        finally { _changing = false; }
        Publish(batch);
    }
    protected override void SetItem(int index, IDrawingElement item)
    {
        var old = this[index]; if (ReferenceEquals(old, item)) return;
        Validate(item); BeginChange(); var batch = new DrawingNotificationBatch();
        try
        {
            batch.Run(() => _owner.LogicalOnlyChildren.Add(item));
            if (!item.IsDisposed && ReferenceEquals(item.LogicalParent, _owner))
            {
                old.Disposed -= ItemDisposed; base.SetItem(index, item); item.Disposed += ItemDisposed;
                batch.Run(() => DrawingMenuNavigation.Detach(old)); batch.Run(() => _owner.LogicalOnlyChildren.Remove(old));
            }
        }
        finally { _changing = false; }
        Publish(batch);
    }
    protected override void RemoveItem(int index)
    {
        var old = this[index]; BeginChange(); var batch = new DrawingNotificationBatch();
        try
        {
            old.Disposed -= ItemDisposed; base.RemoveItem(index);
            batch.Run(() => DrawingMenuNavigation.Detach(old)); batch.Run(() => _owner.LogicalOnlyChildren.Remove(old));
        }
        finally { _changing = false; }
        Publish(batch);
    }
    protected override void ClearItems()
    {
        BeginChange(); var batch = new DrawingNotificationBatch();
        try
        {
            var removed = this.ToArray(); base.ClearItems();
            foreach (var item in removed)
            {
                item.Disposed -= ItemDisposed;
                batch.Run(() => DrawingMenuNavigation.Detach(item)); batch.Run(() => _owner.LogicalOnlyChildren.Remove(item));
            }
        }
        finally { _changing = false; }
        Publish(batch);
    }
    private void ItemDisposed(object? sender, EventArgs e)
    {
        if (sender is not IDrawingElement item) return;
        var editing = SourceEditing; SourceEditing = true;
        try { Remove(item); }
        finally { SourceEditing = editing; }
    }
}
