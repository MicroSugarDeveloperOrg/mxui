using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Template-configurable track parts (standard Track.Thumb / DecreaseButton / IncreaseButton). An element placed in a slot
// replaces the drawn part: DecreaseTrack covers the filled segment (start to value, or the selected range), IncreaseTrack
// the rest of the track (the whole track for a range slider), Thumb / UpperThumb sit at the value positions (a thumb
// with no desired size takes ThumbDiameter). Parts are visual only: the owning control keeps all input. A presenter
// without parts stays a plain drawn presenter.
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Thumb))]
public partial class DrawingRangePresenter : IDrawingContainer
{
    public static readonly BindableProperty<DrawingRangePresenter, IDrawingElement?> ThumbProperty = Slot(nameof(Thumb));
    public static readonly BindableProperty<DrawingRangePresenter, IDrawingElement?> UpperThumbProperty = Slot(nameof(UpperThumb));
    public static readonly BindableProperty<DrawingRangePresenter, IDrawingElement?> DecreaseTrackProperty = Slot(nameof(DecreaseTrack));
    public static readonly BindableProperty<DrawingRangePresenter, IDrawingElement?> IncreaseTrackProperty = Slot(nameof(IncreaseTrack));
    private static BindableProperty<DrawingRangePresenter, IDrawingElement?> Slot(string name)
        => BindableProperty<DrawingRangePresenter, IDrawingElement?>.Create(name, null,
            propertyChanged: static (presenter, _, _) => presenter.SynchronizeParts(), options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Element drawn as the thumb (the lower thumb of a range slider).</summary>
    public IDrawingElement? Thumb { get => GetValue(ThumbProperty); set => SetValue(ThumbProperty, value); }
    /// <summary>Element drawn as the upper thumb of a range slider.</summary>
    public IDrawingElement? UpperThumb { get => GetValue(UpperThumbProperty); set => SetValue(UpperThumbProperty, value); }
    /// <summary>Element covering the filled segment (start to value; the selected range of a range slider; the progress indicator).</summary>
    public IDrawingElement? DecreaseTrack { get => GetValue(DecreaseTrackProperty); set => SetValue(DecreaseTrackProperty, value); }
    /// <summary>Element covering the rest of the track (the whole track for a range slider or an indeterminate bar).</summary>
    public IDrawingElement? IncreaseTrack { get => GetValue(IncreaseTrackProperty); set => SetValue(IncreaseTrackProperty, value); }

    private DrawingElementCollection? _parts;
    private DrawingRangeBase? _observedOwner;
    IDrawingElementCollection IDrawingContainer.Children => _parts ??= new DrawingElementCollection(this, DrawingChildRelationship.VisualAndLogical);
    protected bool HasThumbPart => Thumb is not null;
    protected bool HasUpperThumbPart => UpperThumb is not null;
    protected bool HasDecreasePart => DecreaseTrack is not null;
    protected bool HasIncreasePart => IncreaseTrack is not null;
    private bool HasParts => Thumb is not null || UpperThumb is not null || DecreaseTrack is not null || IncreaseTrack is not null;

    private void SynchronizeParts()
    {
        if (IsDisposed) return;
        var parts = (DrawingElementCollection)((IDrawingContainer)this).Children;
        // Paint order: remaining track, filled track, thumbs.
        IDrawingElement?[] desired = [IncreaseTrack, DecreaseTrack, Thumb, UpperThumb];
        var ordered = desired.Where(part => part is not null).Cast<IDrawingElement>().ToArray();
        if (!parts.SequenceEqual(ordered, DrawingElementIdentityComparer.Instance))
        {
            foreach (var part in parts.ToArray()) if (!ordered.Contains(part, DrawingElementIdentityComparer.Instance)) parts.Remove(part);
            for (var index = 0; index < ordered.Length; index++)
            {
                var existing = parts.IndexOf(ordered[index]);
                if (existing == index) continue;
                if (existing >= 0) parts.RemoveAt(existing);
                parts.Insert(index, ordered[index]);
            }
        }
        ObserveOwner();
        InvalidateMeasure(); InvalidateVisual();
    }

    // Part positions follow the owner's value: re-arrange on its changes (only while parts exist).
    private void ObserveOwner()
    {
        var owner = HasParts && !IsDisposed ? Owner : null;
        if (ReferenceEquals(owner, _observedOwner)) return;
        if (_observedOwner is INotifyPropertyChanged previous) previous.PropertyChanged -= OwnerChanged;
        _observedOwner = owner;
        if (owner is INotifyPropertyChanged next) next.PropertyChanged += OwnerChanged;
    }
    private void OwnerChanged(object? sender, PropertyChangedEventArgs e) { if (!IsDisposed) InvalidateArrange(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); if (HasParts) ObserveOwner(); }

    protected override Size MeasureOverride(Size constraint)
    {
        var size = base.MeasureOverride(constraint);
        if (_parts is { Count: > 0 } parts) foreach (var part in parts) part.Measure(constraint.Width, constraint.Height);
        return size;
    }

    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size);
        if (_parts is not { Count: > 0 }) return;
        ObserveOwner();
        if (Owner is not { } owner) { foreach (var part in _parts) part.Arrange(new Rect(0, 0, size.Width, size.Height)); return; }
        var slider = owner as DrawingSlider; var progress = owner as DrawingProgressBar;
        var vertical = (slider?.Orientation ?? progress?.Orientation) == Orientation.Vertical;
        var reversed = slider is not null ? slider.VisualReversed : vertical || DrawingFlowLayout.IsRightToLeft(owner);
        double length = vertical ? size.Height : size.Width, cross = vertical ? size.Width : size.Height;
        var scroll = slider is DrawingScrollBar;
        var inset = slider is null || scroll ? 0 : Math.Min(ThumbDiameter / 2, length / 2);
        var extent = Math.Max(0, length - inset * 2);
        double Position(double fraction) => inset + (reversed ? 1 - fraction : fraction) * extent;
        Rect Along(double a, double b, double crossStart, double crossSize)
        {
            var start = Math.Min(a, b); var span = Math.Abs(b - a);
            return vertical ? new Rect(crossStart, start, crossSize, span) : new Rect(start, crossStart, span, crossSize);
        }
        void Place(IDrawingElement? part, Rect rect) { if (part is not null && !part.IsDisposed) part.Arrange(rect); }
        Rect ThumbAt(IDrawingElement part, double center, double thumbLength, double thumbCross)
        {
            var desired = part.DesiredSize;
            var along = vertical ? desired.Height : desired.Width; if (!(along > 0)) along = thumbLength;
            var across = vertical ? desired.Width : desired.Height; across = across > 0 ? Math.Min(cross, across) : thumbCross;
            return Along(center - along / 2, center + along / 2, (cross - across) / 2, across);
        }
        var fraction = Math.Max(0, Math.Min(1, owner.RangeFraction));
        if (progress is { IsIndeterminate: true })
        {
            var start = progress.IndeterminatePhase * 1.3 - .3;
            Place(IncreaseTrack, Along(Position(0), Position(1), 0, cross));
            Place(DecreaseTrack, Along(Position(Math.Max(0, start)), Position(Math.Min(1, start + .3)), 0, cross));
            return;
        }
        if (scroll)
        {
            var thumbLength = Math.Min(length, ThumbDiameter); var travel = Math.Max(0, length - thumbLength);
            var center = thumbLength / 2 + (reversed ? 1 - fraction : fraction) * travel;
            var thumbCross = ThumbThickness > 0 ? Math.Min(cross, ThumbThickness) : cross;
            Place(DecreaseTrack, reversed ? Along(center + thumbLength / 2, length, 0, cross) : Along(0, center - thumbLength / 2, 0, cross));
            Place(IncreaseTrack, reversed ? Along(0, center - thumbLength / 2, 0, cross) : Along(center + thumbLength / 2, length, 0, cross));
            if (Thumb is { } bar) Place(bar, Along(center - thumbLength / 2, center + thumbLength / 2, (cross - thumbCross) / 2, thumbCross));
            return;
        }
        var diameter = Math.Min(ThumbDiameter, Math.Min(length, cross));
        if (slider is { IsRangeEnabled: true })
        {
            Place(IncreaseTrack, Along(Position(0), Position(1), 0, cross));
            Place(DecreaseTrack, Along(Position(fraction), Position(slider.UpperRangeFraction), 0, cross));
            if (Thumb is { } lower) Place(lower, ThumbAt(lower, Position(fraction), diameter, diameter));
            if (UpperThumb is { } upper) Place(upper, ThumbAt(upper, Position(slider.UpperRangeFraction), diameter, diameter));
            return;
        }
        Place(DecreaseTrack, Along(Position(0), Position(fraction), 0, cross));
        Place(IncreaseTrack, Along(Position(fraction), Position(1), 0, cross));
        if (Thumb is { } thumb && slider is not null) Place(thumb, ThumbAt(thumb, Position(fraction), diameter, diameter));
    }

    protected override void OnDispose()
    {
        if (_observedOwner is INotifyPropertyChanged owner) owner.PropertyChanged -= OwnerChanged;
        _observedOwner = null;
        base.OnDispose();
    }
}
