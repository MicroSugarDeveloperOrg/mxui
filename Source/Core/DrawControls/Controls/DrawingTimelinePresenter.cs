namespace MicroSugar.Mxui.DrawControls;
/// <summary>Theme-independent occurrence realization and rail layout. Owns only its generated containers.</summary>
public class DrawingTimelinePresenter : DrawingPanel, IDrawingTimelinePresenter
{
    public IReadOnlyList<DrawingTimelineItem> Containers => _containers.AsReadOnly();
    private readonly List<DrawingTimelineItem> _containers = new();
    private IDrawingTimelinePresentationContext? _context;
    private bool _synchronizing, _pending;
    public IDisposable Attach(IDrawingTimelinePresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingTimelinePresenter));
        Detach(); _context = context;
        try { Synchronize(); return new Attachment(this, context); } catch { Detach(); throw; }
    }
    private sealed class Attachment(DrawingTimelinePresenter owner, IDrawingTimelinePresentationContext context) : IDisposable
    { public void Dispose() { if (ReferenceEquals(owner._context, context)) owner.Detach(); } }
    public void Synchronize()
    {
        if (IsDisposed || _context?.IsActive != true) return;
        if (_synchronizing) { _pending = true; return; }
        _synchronizing = true;
        try
        {
            using var update = DrawingUpdates.Begin(this);
            using var styles = new DrawingStyleUpdateBatch();
            var passes = 0;
            do
            {
                _pending = false; var context = _context; if (context?.IsActive != true) break;
                var states = Enumerable.Range(0, context.Count).Select(context.GetState).ToArray();
                var unused = new List<DrawingTimelineItem>(_containers); var next = new List<DrawingTimelineItem>(); var structureChanged = false;
                foreach (var state in states)
                {
                    if (IsDisposed || !ReferenceEquals(context, _context) || !context.IsActive) break;
                    var container = unused.FirstOrDefault(item => ReferenceEquals(item.Item, state.Item) ||
                        item.Item is not null && item.Item.GetType().IsValueType && item.Item.Equals(state.Item));
                    var created = container is null;
                    container ??= new DrawingTimelineItem(); unused.Remove(container);
                    try
                    {
                        if (created) { _containers.Add(container); DrawingTree.SetTemplateOwner(container, context.Owner as DrawingTemplatedControl); }
                        container.Update(context, state);
                        if (IsDisposed || !ReferenceEquals(context, _context) || !context.IsActive)
                        { if (created) { _containers.Remove(container); Retire(container); } break; }
                        if (created) { Children.Add(container); structureChanged = true; }
                        next.Add(container);
                    }
                    catch { if (created) { _containers.Remove(container); Retire(container); } throw; }
                }
                if (ReferenceEquals(context, _context) && context.IsActive && !IsDisposed)
                {
                    structureChanged |= unused.Count > 0 || !_containers.SequenceEqual(next);
                    _containers.Clear(); _containers.AddRange(next); foreach (var old in unused) Retire(old);
                    if (structureChanged)
                    {
                        // Keep paint, focus traversal and visible DOM order in the
                        // same sequence as layout without retiring reused entries.
                        for (var index = 0; index < next.Count; index++)
                            if (!ReferenceEquals(Children[index], next[index]))
                                DrawingTree.MoveVisual(next[index], Children, index);
                        InvalidateMeasure();
                    }
                }
                else foreach (var item in next) if (!_containers.Contains(item)) Retire(item);
                if (++passes > 16 && _pending) throw new InvalidOperationException("Timeline containers did not settle.");
            } while (_pending && !IsDisposed);
        }
        finally { _synchronizing = false; }
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (_containers.Count == 0) return Size.Zero;
        var vertical = _context?.Owner.Orientation != Orientation.Horizontal;
        var width = vertical || double.IsInfinity(constraint.Width) ? constraint.Width : constraint.Width / _containers.Count;
        double main = 0, cross = 0;
        foreach (var item in _containers)
        {
            item.Measure(width, double.PositiveInfinity);
            main += vertical ? item.DesiredSize.Height : item.DesiredSize.Width;
            cross = Math.Max(cross, vertical ? item.DesiredSize.Width : item.DesiredSize.Height);
        }
        return vertical ? new(Math.Min(constraint.Width, cross), Math.Min(constraint.Height, main)) : new(Math.Min(constraint.Width, main), Math.Min(constraint.Height, cross));
    }
    protected override void ArrangeOverride(Size size)
    {
        if (_containers.Count == 0) return;
        var vertical = _context?.Owner.Orientation != Orientation.Horizontal; double offset = 0;
        foreach (var item in _containers)
        {
            var extent = vertical ? item.DesiredSize.Height : size.Width / _containers.Count;
            item.Arrange(vertical ? new Rect(0, offset, size.Width, extent) : new Rect(offset, 0, extent, size.Height)); offset += extent;
        }
    }
    private void Retire(DrawingTimelineItem item) { try { Children.Remove(item); } finally { DrawingTree.SetTemplateOwner(item, null); item.Dispose(); } }
    private void Detach()
    { _context = null; var old = _containers.ToArray(); _containers.Clear(); var cleanup = new DrawingNotificationBatch(); foreach (var item in old) cleanup.Run(() => Retire(item)); cleanup.ThrowIfAny(); }
    protected override void OnDispose() { try { Detach(); } finally { base.OnDispose(); } }
}
