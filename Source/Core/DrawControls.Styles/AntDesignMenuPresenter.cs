using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Theme-owned disclosure slots. Borrowed nodes retain their logical owners during both enter and leave.</summary>
public sealed partial class AntDesignMenuPresenter : DrawingMenuPresenter, ICompositionContentRequirementsProvider, IDrawingInputPolicyTracking
{
    public Type InputPolicyStateOwner => typeof(AntDesignMenuPresenter);
    public static readonly BindableProperty<AntDesignMenuPresenter, TimeSpan> MotionDurationProperty = BindableProperty<AntDesignMenuPresenter, TimeSpan>.Create(nameof(MotionDuration), TimeSpan.FromMilliseconds(200), validateValue: static (_, value) => value >= TimeSpan.Zero);
    public TimeSpan MotionDuration { get => GetValue(MotionDurationProperty); set => SetValue(MotionDurationProperty, value); }
    private sealed class Row(IDrawingElement item, double from, double target)
    { public IDrawingElement Item = item; public double From = from, Target = target, Value = from; public DrawingElement? Part; }
    private readonly Dictionary<IDrawingElement, Row> _rows = new();
    private readonly object _appearance = new();
    private IReadOnlyList<IDrawingElement> _desired = Array.Empty<IDrawingElement>();
    private IDisposable? _frames;
    private bool _initialized, _unloaded, _finishing, _retargeting;
    private double _elapsed;
    private double _duration = .2;
    public bool IsAnimating => _frames is not null || IsCollapseAnimating;
    public CompositionContentRequirements CompositionRequirements => IsAnimating ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;
    private DrawingMenu? Owner => DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingMenu;
    public AntDesignMenuPresenter() { SetDynamicResource(MotionDurationProperty, AntDesignComponentTokens.MenuMotionDuration.Name); Loaded += (_, _) => _unloaded = false; Unloaded += (_, _) => { _unloaded = true; FinishCollapse(); Finish(); }; }
    public override void PresentItems(IReadOnlyList<IDrawingElement> items)
    {
        _desired = items.ToArray();
        var owner = Owner;
        RetargetCollapse(owner);
        var previous = Children.ToArray();
        // Animate disclosure of retained branches. Replacing an entire data
        // source (for example, search results) is not a submenu expansion.
        var retained = previous.Any(item => !item.IsDisposed && items.Contains(item));
        if (!_initialized || !retained || _unloaded || IsDisposed || !IsMotionEnabled || MotionDuration <= TimeSpan.Zero || Orientation != Orientation.Vertical || owner is not { Mode: DrawingMenuMode.Inline } || VisualRoot is not IDrawingFrameClock clock)
        { _initialized = true; Finish(); return; }
        var wanted = new HashSet<IDrawingElement>(items);
        var union = items.ToList(); IDrawingElement? preceding = null;
        foreach (var item in previous)
        {
            if (!wanted.Contains(item) && item is DrawingMenuItem { IsDisposed: false } menuItem && ReferenceEquals(menuItem.NavigationMenu, owner))
            { var at = preceding is null ? 0 : union.IndexOf(preceding) + 1; union.Insert(Math.Max(0, at), item); }
            if (union.Contains(item)) preceding = item;
        }
        var changed = items.Count != previous.Length || items.Where((item, i) => i >= previous.Length || !ReferenceEquals(item, previous[i])).Any();
        if (!changed && _rows.Count == 0) { base.PresentItems(items); return; }
        var before = _rows.ToDictionary(pair => pair.Key, pair => pair.Value.Value);
        _retargeting = true; try { StopFrames(); } finally { _retargeting = false; } ClearRows(); _elapsed = 0; _duration = MotionDuration.TotalSeconds;
        foreach (var item in union)
        {
            var from = before.TryGetValue(item, out var value) ? value : previous.Contains(item) ? 1d : 0d;
            _rows.Add(item, new Row(item, from, wanted.Contains(item) ? 1 : 0));
        }
        base.PresentItems(union); InvalidateMeasure();
        _frames = clock.SubscribeFrames(this, Advance, Finish, DrawingFrameOptions.CancelWhenHidden);
        if (_frames is null) Finish();
    }
    private bool Advance(TimeSpan delta)
    {
        if (IsDisposed || _unloaded || !IsMotionEnabled || Owner is not { Mode: DrawingMenuMode.Inline }) { Finish(); return false; }
        _elapsed += Math.Max(0, delta.TotalSeconds); var t = Math.Min(1, _elapsed / _duration); var eased = 1 - Math.Pow(1 - t, 3);
        foreach (var row in _rows.Values) row.Value = row.From + (row.Target - row.From) * eased;
        InvalidateMeasure();
        if (t < 1) return true; Finish(); return false;
    }
    protected override double GetItemExtent(IDrawingElement item, Orientation orientation)
        => base.GetItemExtent(item, orientation) * (orientation == Orientation.Vertical && _rows.TryGetValue(item, out var row) ? row.Value : 1);
    protected override Size MeasureOverride(Size constraint)
    {
        var natural = base.MeasureOverride(constraint); if (_rows.Count == 0 || Orientation != Orientation.Vertical) return natural;
        double height = 0; var count = 0;
        foreach (var item in Children) if (!item.IsDisposed && item.IsVisible) height += (count++ == 0 ? 0 : Spacing) + GetItemExtent(item, Orientation.Vertical);
        return new Size(natural.Width, Math.Min(constraint.Height, height));
    }
    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size);
        foreach (var row in _rows.Values)
        {
            if (!ReferenceEquals(row.Item.VisualParent, this)) { Clear(row); continue; }
            var part = (row.Item as DrawingTemplatedControl)?.TemplateRoot as DrawingElement;
            if (!ReferenceEquals(part, row.Part)) { Clear(row); row.Part = part; }
            if (part is null || part.IsDisposed) continue;
            part.SetValueFromProvider(OpacityProperty, row.Value, BindableValuePriority.ThemeTrigger, _appearance);
            if (row.Value < 1) part.SetValueFromProvider(ClipProperty, DrawingGeometry.Rectangle(new Rect(0, 0, Math.Max(.0001, part.LayoutRect.Width), Math.Max(.0001, part.LayoutRect.Height * row.Value))), BindableValuePriority.ThemeTrigger, _appearance);
            else part.ClearValueFromProvider(ClipProperty, _appearance);
        }
    }
    private void Clear(Row row)
    { if (row.Part is { IsDisposed: false } part) { part.ClearValueFromProvider(OpacityProperty, _appearance); part.ClearValueFromProvider(ClipProperty, _appearance); } row.Part = null; }
    private void ClearRows() { foreach (var row in _rows.Values) Clear(row); _rows.Clear(); }
    protected override void ReleaseRetiringItem(IDrawingElement item)
    {
        if (_rows.TryGetValue(item, out var row)) { Clear(row); _rows.Remove(item); }
        base.ReleaseRetiringItem(item);
    }
    private void StopFrames() { var frames = _frames; _frames = null; frames?.Dispose(); }
    private void Finish()
    {
        if (_finishing || _retargeting) return; _finishing = true;
        try { StopFrames(); ClearRows(); base.PresentItems(IsDisposed ? Array.Empty<IDrawingElement>() : _desired.Where(item => !item.IsDisposed).ToArray()); InvalidateMeasure(); }
        finally { _finishing = false; }
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty p, object? old, object? value)
    { base.OnBindablePropertyValueChanged(p, old, value); if ((p == AreAnimationsEnabledProperty || p == IsReducedMotionPreferredProperty) && !IsMotionEnabled) { FinishCollapse(); Finish(); } }
    protected override void OnDispose() { FinishCollapse(); CollapseChanged = null; Finish(); base.OnDispose(); }
}
