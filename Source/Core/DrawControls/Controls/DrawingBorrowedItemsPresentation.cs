namespace MicroSugar.Mxui.DrawControls;

/// <summary>Reusable borrowed-membership bookkeeping for a visual-only container.
/// Delegate PresentItems and IsBorrowedChild here; dispose before the host's base disposal.
/// Does not own the host, template chrome, or items. All calls are on the UI thread.</summary>
public sealed class DrawingBorrowedItemsPresentation : IDisposable
{
    private IDrawingContainer? _host;
    private long _revision;
    private readonly HashSet<IDrawingElement> _borrowed = new(DrawingElementIdentityComparer.Instance);
    public DrawingBorrowedItemsPresentation(IDrawingContainer host)
        => _host = host ?? throw new ArgumentNullException(nameof(host));
    public bool IsBorrowedChild(IDrawingElement child) => _borrowed.Contains(child);

    public void PresentItems(IReadOnlyList<IDrawingElement> items)
    {
        if (items is null) throw new ArgumentNullException(nameof(items));
        var host = _host;
        if (host is null) { if (items.Count == 0) return; throw new ObjectDisposedException(GetType().Name); }
        if (host.IsDisposed && items.Count != 0) throw new ObjectDisposedException(nameof(IDrawingContainer));
        var revision = ++_revision;
        if (items.Count == _borrowed.Count && host.Children.Count >= items.Count)
        {
            var same = true;
            for (var index = 0; index < items.Count; index++)
                if (!ReferenceEquals(host.Children[index], items[index]) || !_borrowed.Contains(items[index]) || items[index].IsDisposed)
                { same = false; break; }
            if (same) return;
        }
        var next = items.ToArray();
        var wanted = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        foreach (var item in next)
        {
            if (item is null || item.IsDisposed || !wanted.Add(item))
                throw new ArgumentException("Borrowed items must be live, distinct elements.", nameof(items));
            var parent = item.VisualParent;
            if (ReferenceEquals(parent, host))
            {
                if (!_borrowed.Contains(item)) throw new InvalidOperationException("Template chrome is not a borrowed item.");
            }
            else if (parent is not null)
                throw new InvalidOperationException("Borrowed item already has an unrelated visual parent.");
        }
        // Identity remains declared during removal callbacks and partial failures.
        foreach (var item in next) _borrowed.Add(item);
        var cleanup = new DrawingNotificationBatch();
        foreach (var item in _borrowed.ToArray())
        {
            if (_revision != revision || !ReferenceEquals(_host, host)) break;
            if (!wanted.Contains(item) && ReferenceEquals(item.VisualParent, host)) cleanup.Run(() => host.Children.Remove(item));
        }
        try
        {
            for (var index = 0; index < next.Length; index++)
            {
                if (_revision != revision || !ReferenceEquals(_host, host) || host.IsDisposed) break;
                var item = next[index];
                if (item.IsDisposed) continue;
                var parent = item.VisualParent;
                if (ReferenceEquals(parent, host) && host.Children.IndexOf(item) == index) continue;
                if (ReferenceEquals(parent, host))
                {
                    if (host.Children is DrawingElementCollection target)
                        target.MoveFrom(target, item, index);
                    else
                    {
                        host.Children.Remove(item);
                        if (_revision == revision && ReferenceEquals(_host, host) && !host.IsDisposed && !item.IsDisposed && item.VisualParent is null)
                            host.Children.Insert(index, item);
                    }
                }
                else if (parent is null) host.Children.Insert(index, item);
                else throw new InvalidOperationException("Borrowed item changed visual parent during presentation.");
            }
        }
        catch (Exception error) { cleanup.Run(() => throw error); }
        finally
        {
            foreach (var item in _borrowed.ToArray())
                if (!ReferenceEquals(item.VisualParent, host)) _borrowed.Remove(item);
        }
        cleanup.ThrowIfAny();
    }

    public void Dispose()
    {
        var host = _host; _host = null;
        _revision++;
        if (host is null) return;
        var cleanup = new DrawingNotificationBatch();
        foreach (var item in _borrowed.ToArray())
            if (ReferenceEquals(item.VisualParent, host)) cleanup.Run(() => host.Children.Remove(item));
        foreach (var item in _borrowed.ToArray())
            if (!ReferenceEquals(item.VisualParent, host)) _borrowed.Remove(item);
        cleanup.ThrowIfAny();
    }
}
