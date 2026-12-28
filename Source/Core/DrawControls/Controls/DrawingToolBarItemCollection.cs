using System.Collections.ObjectModel;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Borrowed ToolBar items. Edit the source rather than this collection when ItemsSource is active.</summary>
public sealed class DrawingToolBarItemCollection : Collection<IDrawingElement>, IDrawingElementCollection, IDrawingCollectionChangeNotifier
{
    private readonly DrawingToolBar _owner;
    private bool _changing, _pending, _clearAfterChange;
    private int _updateDepth;
    internal bool SourceManaged, SourceEditing;
    public event EventHandler? ContentsChanged;
    internal DrawingToolBarItemCollection(DrawingToolBar owner) : base(new DrawingElementCollection.IdentityList()) => _owner = owner;
    private void BeginChange()
    {
        if (_changing) throw new InvalidOperationException("Cannot edit ToolBar Items during a structural callback.");
        if (SourceManaged && !SourceEditing && !_owner.IsDisposed)
            throw new InvalidOperationException("Edit ItemsSource while it is active, not Items.");
        _changing = true;
    }
    private void EndChange()
    {
        _changing = false;
        if (_clearAfterChange) { _clearAfterChange = false; ClearItems(); }
    }
    private void Validate(IDrawingElement item)
    {
        if (item is null) throw new ArgumentNullException(nameof(item));
        if (!DrawingContentControl.CanAcceptSlot(_owner, item, null))
            throw new InvalidOperationException("ToolBar items must be detached, live elements, not roots or ancestors.");
    }
    internal IDisposable BeginUpdate() { _updateDepth++; return new Update(this); }
    private sealed class Update(DrawingToolBarItemCollection owner) : IDisposable
    {
        private DrawingToolBarItemCollection? _owner = owner;
        public void Dispose()
        {
            var current = _owner; _owner = null;
            if (current is not null && --current._updateDepth == 0 && current._pending) current.Publish(new());
        }
    }
    private void Publish(DrawingNotificationBatch batch)
    {
        if (_updateDepth != 0) { _pending = true; batch.ThrowIfAny(); return; }
        _pending = false;
        var editing = SourceEditing; SourceEditing = false;
        try
        {
            if (!_owner.IsDisposed) batch.Run(_owner.InvalidateMeasure);
            if (ContentsChanged is { } changed)
                foreach (EventHandler handler in changed.GetInvocationList()) batch.Run(() => handler(this, EventArgs.Empty));
        }
        finally { SourceEditing = editing; }
        batch.ThrowIfAny();
    }
    public void Move(int oldIndex, int newIndex)
    {
        if (newIndex < 0 || newIndex >= Count) throw new ArgumentOutOfRangeException(nameof(newIndex));
        var item = this[oldIndex]; if (oldIndex == newIndex) return;
        BeginChange();
        try { base.RemoveItem(oldIndex); base.InsertItem(newIndex, item); }
        finally { EndChange(); }
        Publish(new());
    }
    protected override void InsertItem(int index, IDrawingElement item)
    {
        if (index < 0 || index > Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (Count >= 1024) throw new InvalidOperationException("ToolBar supports at most 1024 items.");
        Validate(item); BeginChange(); var batch = new DrawingNotificationBatch();
        try
        {
            batch.Run(() => _owner.LogicalOnlyChildren.Add(item));
            if (!_owner.IsDisposed && !item.IsDisposed && ReferenceEquals(item.LogicalParent, _owner))
            { base.InsertItem(index, item); item.Disposed += ItemDisposed; }
        }
        finally { EndChange(); }
        Publish(batch);
    }
    protected override void SetItem(int index, IDrawingElement item)
    {
        var old = this[index]; if (ReferenceEquals(old, item)) return;
        Validate(item); BeginChange(); var batch = new DrawingNotificationBatch();
        try
        {
            batch.Run(() => _owner.LogicalOnlyChildren.Add(item));
            if (!_owner.IsDisposed && !item.IsDisposed && ReferenceEquals(item.LogicalParent, _owner))
            {
                old.Disposed -= ItemDisposed; base.SetItem(index, item); item.Disposed += ItemDisposed;
                batch.Run(() => _owner.LogicalOnlyChildren.Remove(old));
            }
        }
        finally { EndChange(); }
        Publish(batch);
    }
    protected override void RemoveItem(int index)
    {
        var item = this[index]; BeginChange(); var batch = new DrawingNotificationBatch();
        try { item.Disposed -= ItemDisposed; base.RemoveItem(index); batch.Run(() => _owner.LogicalOnlyChildren.Remove(item)); }
        finally { EndChange(); }
        Publish(batch);
    }
    protected override void ClearItems()
    {
        if (_changing && _owner.IsDisposed) { _clearAfterChange = true; return; }
        BeginChange(); var batch = new DrawingNotificationBatch();
        try
        {
            var old = this.ToArray(); base.ClearItems();
            foreach (var item in old) { item.Disposed -= ItemDisposed; batch.Run(() => _owner.LogicalOnlyChildren.Remove(item)); }
        }
        finally { EndChange(); }
        Publish(batch);
    }
    private void ItemDisposed(object? sender, EventArgs args)
    {
        if (_owner.IsDisposed || sender is not IDrawingElement item) return;
        var editing = SourceEditing; SourceEditing = true;
        try { Remove(item); } finally { SourceEditing = editing; }
    }
}
