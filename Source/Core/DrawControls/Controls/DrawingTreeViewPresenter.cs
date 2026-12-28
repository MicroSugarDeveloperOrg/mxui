using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Default tree viewport. The base ListBox stays a generic selector; this specialized
/// presenter owns only the template-local translation between visible rows and tree context.</summary>
public class DrawingTreeViewPresenter : DrawingListBox, IDrawingTreeViewPresenter
{
    private DrawingTreeViewListPresentation? _session;
    public IDisposable Attach(IDrawingTreeViewPresentationContext context)
    {
        if (_session is not null) throw new InvalidOperationException("Presenter is already attached.");
        var session = new DrawingTreeViewListPresentation(this, context); _session = session;
        return new Lease(this, session);
    }
    private sealed class Lease(DrawingTreeViewPresenter owner, DrawingTreeViewListPresentation session) : IDisposable
    {
        private DrawingTreeViewPresenter? _owner = owner;
        public void Dispose()
        {
            var current = _owner; _owner = null;
            if (current is null) return;
            if (ReferenceEquals(current._session, session)) current._session = null;
            session.Dispose();
        }
    }
    public void Synchronize() => _session?.Synchronize();
    public void SynchronizeSelection() => _session?.SynchronizeSelection();
    protected override void HandleKey(KeyEventArgs key)
    { if (_session is not null) _session.HandleKey(key); else base.HandleKey(key); }
    public IDrawingItemsViewport? ItemsViewport => _session?.ItemsViewport;
    IDrawingSemanticSelectionItemElement? IDrawingTreeViewPresenter.GetSemanticItem(int index) => _session?.GetSemanticItem(index);
    protected override void OnDispose()
    {
        var session = _session; _session = null;
        var cleanup = new DrawingNotificationBatch(); cleanup.Dispose(session); cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }
}

/// <summary>Optional generic-list presentation helper for custom tree templates. Owns subscriptions
/// and generated tree rows, never the borrowed ListBox or source nodes. It does not own hierarchy/I/O.</summary>
public sealed class DrawingTreeViewListPresentation : IDisposable
{
    private DrawingListBox? _list;
    private IDrawingTreeViewPresentationContext? _context;
    private bool _synchronizing;
    public DrawingTreeViewListPresentation(DrawingListBox list, IDrawingTreeViewPresentationContext context)
    {
        if (list is null) throw new ArgumentNullException(nameof(list));
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (list.IsDisposed || !context.IsActive) throw new ObjectDisposedException(nameof(DrawingTreeViewListPresentation));
        _list = list; _context = context;
        try
        {
            list.ItemTemplate = new DrawingDataTemplate(item => new DrawingTreeViewRow(context, (DrawingTreeRow)item!));
            list.SelectionChanged += SelectionChanged; context.Changed += ContextChanged;
            Synchronize();
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error); cleanup.Run(Dispose); cleanup.ThrowIfAny(); throw;
        }
    }
    public IDrawingItemsViewport? ItemsViewport => _list is { IsDisposed: false } list
        ? list.TemplateNameScope?.Find<IDrawingItemsViewport>("PART_ItemsPresenter") : null;
    private void ContextChanged(object? sender, EventArgs args) => SynchronizeSelection();
    private void SelectionChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (_synchronizing || _list is not { IsDisposed: false } list || _context is not { IsActive: true } context) return;
        context.SetVisibleSelection(list.SelectedIndexes.ToArray(), list.SelectedIndex);
        SynchronizeSelection();
    }
    public void Synchronize()
    {
        if (_list is not { IsDisposed: false } list || _context is not { IsActive: true } context) return;
        _synchronizing = true;
        try
        {
            list.ItemExtent = context.ItemExtent;
            list.SelectionMode = context.SelectionMode;
            if (ReferenceEquals(list.ItemsSource, context.Rows)) list.RefreshItems(); else list.ItemsSource = (System.Collections.IEnumerable)context.Rows;
        }
        finally { _synchronizing = false; }
        SynchronizeSelection();
    }
    public void SynchronizeSelection()
    {
        if (_synchronizing || _list is not { IsDisposed: false } list || _context is not { IsActive: true } context) return;
        _synchronizing = true;
        try
        {
            list.SelectionMode = context.SelectionMode;
            list.SelectedIndex = -1;
            // Do not materialize every row descriptor just to synchronize a small selection.
            foreach (var index in context.SelectedVisibleIndexes) list.SetItemSelected(index, true);
        }
        finally { _synchronizing = false; }
    }
    public void ScrollIntoView(int index) => _list?.ScrollIntoView(index);
    public bool HandleKey(KeyEventArgs key) => _context?.HandleKey(key) == true;
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index)
    {
        if (_list is not { IsDisposed: false } list || _context is not { IsActive: true } context ||
            index < 0 || index >= context.Rows.Count) return null;
        var logicalIndex = context.GetSemanticIndex(context.Rows[index]);
        var item = list.GetSemanticItem(index);
        if (item is null) return null;
        var pending = new Stack<IDrawingElement>(); var visited = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        pending.Push(item);
        while (pending.Count > 0)
        {
            var element = pending.Pop();
            if (element.IsDisposed || !visited.Add(element)) continue;
            if (element is IDrawingSemanticSelectionItemElement semantic &&
                ReferenceEquals(semantic.SemanticSelectionOwner, context.SelectionOwner) && semantic.SemanticItemIndex == logicalIndex) return semantic;
            if (element is IDrawingContainer container)
                foreach (var child in DrawingElementCollection.SnapshotOf(container.Children))
                    if (ReferenceEquals(child.VisualParent, element)) pending.Push(child);
        }
        return null;
    }
    public void Dispose()
    {
        var list = _list; _list = null; var context = _context; _context = null;
        var cleanup = new DrawingNotificationBatch();
        if (context is not null) cleanup.Run(() => context.Changed -= ContextChanged);
        if (list is not null)
        {
            cleanup.Run(() => list.SelectionChanged -= SelectionChanged);
            if (!list.IsDisposed)
            {
                cleanup.Run(() => list.ItemsSource = null);
                cleanup.Run(() => list.ItemTemplate = null);
            }
        }
        cleanup.ThrowIfAny();
    }
}

/// <summary>Template-local migration adapter, owned only by TreeView.</summary>
internal sealed class DrawingLegacyTreePresenter(DrawingListBox list) : DrawingElement, IDrawingTreeViewPresenter
{
    private DrawingTreeViewListPresentation? _session;
    public IDisposable Attach(IDrawingTreeViewPresentationContext context) =>
        _session = new DrawingTreeViewListPresentation(list, context);
    public void Synchronize() => _session?.Synchronize();
    public void SynchronizeSelection() => _session?.SynchronizeSelection();
    public void ScrollIntoView(int index) => _session?.ScrollIntoView(index);
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => _session?.GetSemanticItem(index);
    public IDrawingItemsViewport? ItemsViewport => _session?.ItemsViewport;
    protected override void OnDispose()
    {
        var session = _session; _session = null;
        var cleanup = new DrawingNotificationBatch(); cleanup.Dispose(session); cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }
}
