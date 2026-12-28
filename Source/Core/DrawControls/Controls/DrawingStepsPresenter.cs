using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional template-independent step realization and layout. Generated containers belong to this presenter.</summary>
public class DrawingStepsPresenter : DrawingPanel, IDrawingStepsPresenter
{
    public static readonly BindableProperty<DrawingStepsPresenter, bool> IsUniformProperty =
        BindableProperty<DrawingStepsPresenter, bool>.Create(nameof(IsUniform), true, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingStepsPresenter, double> ResponsiveBreakpointProperty =
        BindableProperty<DrawingStepsPresenter, double>.Create(nameof(ResponsiveBreakpoint), 0d,
            validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsMeasure);
    public bool IsUniform { get => GetValue(IsUniformProperty); set => SetValue(IsUniformProperty, value); }
    public double ResponsiveBreakpoint { get => GetValue(ResponsiveBreakpointProperty); set => SetValue(ResponsiveBreakpointProperty, value); }
    public Orientation EffectiveOrientation { get; private set; }
    public IReadOnlyList<DrawingStepsItem> Containers => _containers.AsReadOnly();
    private readonly List<DrawingStepsItem> _containers = new();
    private IDrawingStepsPresentationContext? _context;
    private bool _synchronizing, _pending;
    public IDisposable Attach(IDrawingStepsPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingStepsPresenter));
        Detach(); _context = context; EffectiveOrientation = context.Owner.Orientation;
        try { Synchronize(); return new Attachment(this, context); } catch { Detach(); throw; }
    }
    private sealed class Attachment(DrawingStepsPresenter owner, IDrawingStepsPresentationContext context) : IDisposable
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
                var unused = new List<DrawingStepsItem>(_containers); var next = new List<DrawingStepsItem>(); var structureChanged = false;
                foreach (var state in states)
                {
                    if (IsDisposed || !ReferenceEquals(context, _context) || !context.IsActive) break;
                    var container = unused.FirstOrDefault(item => ReferenceEquals(item.Item, state.Item) ||
                        item.Item is not null && item.Item.GetType().IsValueType && item.Item.Equals(state.Item));
                    var created = container is null;
                    container ??= new DrawingStepsItem(); unused.Remove(container);
                    try
                    {
                        if (created) { _containers.Add(container); DrawingTree.SetTemplateOwner(container, context.Owner as DrawingTemplatedControl); }
                        container.Update(context, state, EffectiveOrientation);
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
                    if (structureChanged) InvalidateMeasure();
                }
                else foreach (var item in next) if (!_containers.Contains(item)) Retire(item);
                if (++passes > 16 && _pending) throw new InvalidOperationException("Step containers did not settle.");
            } while (_pending && !IsDisposed);
        }
        finally { _synchronizing = false; }
    }
    private void SetOrientation(double width)
    {
        if (_context?.IsActive != true) return;
        var owner = _context.Owner;
        var orientation = owner.Orientation == Orientation.Horizontal && owner.IsResponsive && ResponsiveBreakpoint > 0 && width < ResponsiveBreakpoint
            ? Orientation.Vertical : owner.Orientation;
        if (orientation == EffectiveOrientation) return;
        EffectiveOrientation = orientation;
        foreach (var item in _containers) item.SetOrientation(orientation);
    }
    protected override Size MeasureOverride(Size constraint)
    {
        SetOrientation(constraint.Width);
        if (_containers.Count == 0) return Size.Zero;
        if (EffectiveOrientation == Orientation.Vertical)
        {
            double height = 0, width = 0;
            foreach (var item in _containers) { item.Measure(constraint.Width, double.PositiveInfinity); height += item.DesiredSize.Height; width = Math.Max(width, item.DesiredSize.Width); }
            return new(Math.Min(constraint.Width, width), Math.Min(constraint.Height, height));
        }
        if (double.IsInfinity(constraint.Width))
        { foreach (var item in _containers) item.Measure(double.PositiveInfinity, constraint.Height); return new(_containers.Sum(item => item.DesiredSize.Width), _containers.Max(item => item.DesiredSize.Height)); }
        var last = constraint.Width / _containers.Count;
        if (!IsUniform && _containers.Count > 1)
        { _containers[_containers.Count - 1].Measure(double.PositiveInfinity, constraint.Height); last = Math.Min(constraint.Width, _containers[_containers.Count - 1].DesiredSize.Width); }
        var stride = _containers.Count == 1 ? constraint.Width : (constraint.Width - last) / (_containers.Count - 1);
        double cross = 0;
        for (var i = 0; i < _containers.Count; i++)
        { _containers[i].Measure(i == _containers.Count - 1 ? last : stride, constraint.Height); cross = Math.Max(cross, _containers[i].DesiredSize.Height); }
        return new(constraint.Width, Math.Min(constraint.Height, cross));
    }
    protected override void ArrangeOverride(Size size)
    {
        if (_containers.Count == 0) return;
        var vertical = EffectiveOrientation == Orientation.Vertical; double offset = 0;
        var last = IsUniform || _containers.Count == 1 ? size.Width / _containers.Count : Math.Min(size.Width, _containers[_containers.Count - 1].DesiredSize.Width);
        var stride = _containers.Count == 1 ? size.Width : (size.Width - last) / (_containers.Count - 1);
        for (var i = 0; i < _containers.Count; i++)
        {
            var extent = vertical ? _containers[i].DesiredSize.Height : i == _containers.Count - 1 ? last : stride;
            _containers[i].Arrange(vertical ? new Rect(0, offset, size.Width, extent) : new Rect(offset, 0, extent, size.Height)); offset += extent;
        }
    }
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => index >= 0 && index < _containers.Count ? _containers[index] : null;
    private void Retire(DrawingStepsItem item) { try { Children.Remove(item); } finally { DrawingTree.SetTemplateOwner(item, null); item.Dispose(); } }
    private void Detach()
    { _context = null; var old = _containers.ToArray(); _containers.Clear(); var cleanup = new DrawingNotificationBatch(); foreach (var item in old) cleanup.Run(() => Retire(item)); cleanup.ThrowIfAny(); }
    protected override void OnDispose() { try { Detach(); } finally { base.OnDispose(); } }
}
