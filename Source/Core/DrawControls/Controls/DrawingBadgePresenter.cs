using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public enum BadgePresenterPart { None, Content, Indicator, StatusText }

/// <summary>Optional, skin-independent badge layout. Templates select direct-child roles with Part;
/// custom layouts may instead consume IDrawingBadge/IDrawingBadgeRibbon directly.</summary>
public class DrawingBadgePresenter : DrawingPanel
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingBadgePresenter);
    public override Type? ChildClipStateOwner => typeof(DrawingBadgePresenter);
    public static readonly BindableProperty<DrawingElement, BadgePresenterPart> PartProperty =
        // Attached slots share the DrawingElement registry with other layout helpers.
        BindableProperty<DrawingElement, BadgePresenterPart>.CreateAttached("BadgePart", BadgePresenterPart.None,
            validateValue: static (_, value) => value >= BadgePresenterPart.None && value <= BadgePresenterPart.StatusText,
            propertyChanged: static (element, _, _) => element.VisualParent?.InvalidateMeasure());
    public static BadgePresenterPart GetPart(DrawingElement element) => element.GetValue(PartProperty);
    public static void SetPart(DrawingElement element, BadgePresenterPart value) => element.SetValue(PartProperty, value);
    public static readonly BindableProperty<DrawingBadgePresenter, double> GapProperty =
        BindableProperty<DrawingBadgePresenter, double>.Create(nameof(Gap), 0d,
            validateValue: static (_, value) => FiniteNonNegative(value), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingBadgePresenter, double> RibbonInsetProperty =
        BindableProperty<DrawingBadgePresenter, double>.Create(nameof(RibbonInset), 0d,
            validateValue: static (_, value) => FiniteNonNegative(value), options: BindablePropertyOptions.AffectsArrange);
    public double Gap { get => GetValue(GapProperty); set => SetValue(GapProperty, value); }
    public double RibbonInset { get => GetValue(RibbonInsetProperty); set => SetValue(RibbonInsetProperty, value); }
    private static bool FiniteNonNegative(double value) => value >= 0 && !double.IsInfinity(value) && !double.IsNaN(value);
    private IDrawingContentControl? _owner;
    private INotifyPropertyChanged? _notifications;
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e)
    {
        base.OnTemplatedParentChanged(e);
        Disconnect();
        _owner = DrawingTree.GetTemplateOwner(this) as IDrawingContentControl;
        _notifications = _owner as INotifyPropertyChanged;
        if (_notifications is not null) _notifications.PropertyChanged += OwnerChanged;
        InvalidateMeasure();
    }
    private void OwnerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IDrawingContentControl.Content) or nameof(IDrawingBadge.Text) or
            nameof(IDrawingBadge.Status) or nameof(IDrawingBadge.Count) or nameof(IDrawingBadge.IsIndicatorVisible)) InvalidateMeasure();
        else if (e.PropertyName is nameof(IDrawingBadge.Offset) or nameof(IDrawingBadgeRibbon.Placement)) InvalidateArrange();
    }
    private void Disconnect()
    { if (_notifications is not null) _notifications.PropertyChanged -= OwnerChanged; _notifications = null; _owner = null; }
    private IDrawingElement? FindPart(BadgePresenterPart part)
    {
        foreach (var child in Children)
            if (child is DrawingElement element && GetPart(element) == part && !element.IsDisposed) return element;
        return null;
    }
    private bool HasContent => _owner?.Content is not null;
    private bool HasLabel => !HasContent && _owner is IDrawingBadge { Status: not BadgeStatus.None, Count: null, Text: { Length: > 0 } };
    protected override Size MeasureOverride(Size constraint)
    {
        var content = FindPart(BadgePresenterPart.Content);
        var marker = FindPart(BadgePresenterPart.Indicator);
        var label = FindPart(BadgePresenterPart.StatusText);
        content?.Measure(constraint.Width, constraint.Height);
        if (marker is { IsVisible: true }) marker.Measure(double.PositiveInfinity, double.PositiveInfinity);
        if (HasContent || _owner is IDrawingBadgeRibbon) return content?.DesiredSize ?? Size.Zero;
        var indicator = marker is { IsVisible: true } ? marker.DesiredSize : Size.Zero;
        if (label is null || !HasLabel) return indicator;
        label.Measure(Math.Max(0, constraint.Width - indicator.Width - Gap), constraint.Height);
        return new Size(indicator.Width + Gap + label.DesiredSize.Width, Math.Max(indicator.Height, label.DesiredSize.Height));
    }
    protected override void ArrangeOverride(Size size)
    {
        FindPart(BadgePresenterPart.Content)?.Arrange(new Rect(0, 0, size.Width, size.Height));
        var marker = FindPart(BadgePresenterPart.Indicator);
        var indicator = marker is { IsVisible: true } ? marker.DesiredSize : Size.Zero;
        var x = 0d; var y = (size.Height - indicator.Height) / 2;
        if (_owner is IDrawingBadgeRibbon ribbon)
        { x = ribbon.Placement == BadgeRibbonPlacement.End ? size.Width - indicator.Width + RibbonInset : -RibbonInset; y = RibbonInset; }
        else if (HasContent && _owner is IDrawingBadge badge)
        { x = size.Width - indicator.Width / 2 + badge.Offset.X; y = -indicator.Height / 2 + badge.Offset.Y; }
        marker?.Arrange(new Rect(x, y, indicator.Width, indicator.Height));
        FindPart(BadgePresenterPart.StatusText)?.Arrange(HasLabel
            ? new Rect(indicator.Width + Gap, 0, Math.Max(0, size.Width - indicator.Width - Gap), size.Height)
            : new Rect(0, 0, 0, 0));
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
