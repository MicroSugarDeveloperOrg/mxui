using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional template navigation surface. Metrics and button appearance belong to its theme.</summary>
public class DrawingCarouselNavigation : DrawingPanel
{
    public static readonly BindableProperty<DrawingCarouselNavigation, double> DotGapProperty = BindableProperty<DrawingCarouselNavigation, double>.Create(nameof(DotGap), 0d, validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v) && !double.IsNaN(v), options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingCarouselNavigation, double> DotOffsetProperty = BindableProperty<DrawingCarouselNavigation, double>.Create(nameof(DotOffset), 0d, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingCarouselNavigation, double> ArrowOffsetProperty = BindableProperty<DrawingCarouselNavigation, double>.Create(nameof(ArrowOffset), 0d, options: BindablePropertyOptions.AffectsArrange);
    public double DotGap { get => GetValue(DotGapProperty); set => SetValue(DotGapProperty, value); }
    public double DotOffset { get => GetValue(DotOffsetProperty); set => SetValue(DotOffsetProperty, value); }
    public double ArrowOffset { get => GetValue(ArrowOffsetProperty); set => SetValue(ArrowOffsetProperty, value); }
    private DrawingCarousel? _owner;
    private readonly List<DrawingCarouselDot> _dots = new();
    private DrawingCarouselArrow? _previous, _next;
    public IReadOnlyList<DrawingCarouselDot> Dots => _dots.AsReadOnly();
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = !IsDisposed && VisualRoot is not null ? DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingCarousel : null;
        if (ReferenceEquals(owner, _owner)) return;
        Disconnect(); _owner = owner;
        if (owner is not null) { owner.PropertyChanged += Changed; Synchronize(); }
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DrawingCarousel.AutoPlayProgress))
        { foreach (var dot in _dots) dot.Progress = dot.IsCurrent ? _owner!.AutoPlayProgress : 0; return; }
        if (e.PropertyName is nameof(DrawingCarousel.SlideCount) or nameof(DrawingCarousel.ItemsSource) or nameof(DrawingCarousel.SelectedIndex) or nameof(DrawingCarousel.ShowDots) or nameof(DrawingCarousel.ShowArrows) or nameof(DrawingCarousel.DotPlacement) or nameof(DrawingCarousel.Orientation)) Synchronize();
    }
    private void Synchronize()
    {
        if (_owner is not { } owner) return;
        using var update = DrawingUpdates.Begin(this);
        if (_previous is null)
        {
            _previous = new DrawingCarouselArrow { Direction = -1, Command = owner.PreviousCommand, AutomationName = "Previous slide" };
            _next = new DrawingCarouselArrow { Direction = 1, Command = owner.NextCommand, AutomationName = "Next slide" };
            Children.Add(_previous); Children.Add(_next);
        }
        if (_dots.Count != owner.SlideCount)
        {
            foreach (var dot in _dots) { Children.Remove(dot); dot.Dispose(); } _dots.Clear();
            for (var i = 0; i < owner.SlideCount; i++)
            {
                var dot = new DrawingCarouselDot { ItemIndex = i, CommandParameter = i, Command = owner.GoToCommand, AutomationName = "Slide " + (i + 1) };
                _dots.Add(dot); Children.Add(dot);
            }
        }
        foreach (var dot in _dots)
        { dot.IsVisible = owner.ShowDots && owner.SlideCount > 1; dot.IsCurrent = dot.ItemIndex == owner.SelectedIndex; dot.IsVertical = owner.DotPlacement is CarouselDotPlacement.Start or CarouselDotPlacement.End; dot.Progress = dot.IsCurrent ? owner.AutoPlayProgress : 0; }
        _previous.IsVisible = _next!.IsVisible = owner.ShowArrows && owner.SlideCount > 1;
        _previous.IsVertical = _next.IsVertical = owner.Orientation == Orientation.Vertical;
        InvalidateMeasure();
    }
    protected override Size MeasureOverride(Size constraint)
    { Connect(); SynchronizeCount(); foreach (var child in Children) if (child.IsVisible) child.Measure(constraint.Width, constraint.Height); return new Size(0, 0); }
    private void SynchronizeCount() { if (_owner is { } owner && owner.SlideCount != _dots.Count) Synchronize(); }
    protected override void ArrangeOverride(Size size)
    {
        if (_owner is not { } owner) return;
        var vertical = owner.DotPlacement is CarouselDotPlacement.Start or CarouselDotPlacement.End;
        var total = _dots.Where(d => d.IsVisible).Sum(d => vertical ? d.DesiredSize.Height : d.DesiredSize.Width) + Math.Max(0, _dots.Count - 1) * DotGap;
        var offset = ((vertical ? size.Height : size.Width) - total) / 2;
        foreach (var dot in _dots.Where(d => d.IsVisible))
        {
            var w = dot.DesiredSize.Width; var h = dot.DesiredSize.Height;
            dot.Arrange(vertical ? new Rect(owner.DotPlacement == CarouselDotPlacement.Start ? DotOffset : size.Width - DotOffset - w, offset, w, h) : new Rect(offset, owner.DotPlacement == CarouselDotPlacement.Top ? DotOffset : size.Height - DotOffset - h, w, h));
            offset += (vertical ? h : w) + DotGap;
        }
        if (_previous?.IsVisible == true && _next is not null)
        {
            var w = _previous.DesiredSize.Width; var h = _previous.DesiredSize.Height;
            _previous.Arrange(owner.Orientation == Orientation.Vertical ? new Rect((size.Width - w) / 2, ArrowOffset, w, h) : new Rect(ArrowOffset, (size.Height - h) / 2, w, h));
            _next.Arrange(owner.Orientation == Orientation.Vertical ? new Rect((size.Width - w) / 2, size.Height - ArrowOffset - h, w, h) : new Rect(size.Width - ArrowOffset - w, (size.Height - h) / 2, w, h));
        }
    }
    private void Disconnect()
    {
        if (_owner is not null) _owner.PropertyChanged -= Changed;
        _owner = null; var children = Children.ToArray(); Children.Clear(); foreach (var child in children) child.Dispose(); _dots.Clear(); _previous = _next = null;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
public class DrawingCarouselDot : DrawingButton
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingCarouselDot);
    public int ItemIndex { get; internal set; }
    public static readonly BindableProperty<DrawingCarouselDot, bool> IsCurrentProperty = BindableProperty<DrawingCarouselDot, bool>.Create(nameof(IsCurrent), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingCarouselDot, bool> IsVerticalProperty = BindableProperty<DrawingCarouselDot, bool>.Create(nameof(IsVertical), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingCarouselDot, double> ProgressProperty = BindableProperty<DrawingCarouselDot, double>.Create(nameof(Progress), 0d, options: BindablePropertyOptions.AffectsRender);
    public bool IsCurrent { get => GetValue(IsCurrentProperty); internal set => SetValue(IsCurrentProperty, value); }
    public bool IsVertical { get => GetValue(IsVerticalProperty); internal set => SetValue(IsVerticalProperty, value); }
    public double Progress { get => GetValue(ProgressProperty); internal set => SetValue(ProgressProperty, value); }
}
public class DrawingCarouselArrow : DrawingButton
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingCarouselArrow);
    public static readonly BindableProperty<DrawingCarouselArrow, int> DirectionProperty = BindableProperty<DrawingCarouselArrow, int>.Create(nameof(Direction), 1, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingCarouselArrow, bool> IsVerticalProperty = BindableProperty<DrawingCarouselArrow, bool>.Create(nameof(IsVertical), false, options: BindablePropertyOptions.AffectsRender);
    public int Direction { get => GetValue(DirectionProperty); internal set => SetValue(DirectionProperty, value); }
    public bool IsVertical { get => GetValue(IsVerticalProperty); internal set => SetValue(IsVerticalProperty, value); }
}
