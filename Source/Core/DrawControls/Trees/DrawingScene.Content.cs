using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene : MicroSugar.Mxui.Rendering.IDrawingContentLayout, MicroSugar.Mxui.Rendering.IDrawingDeferredContentLayout
{
    bool MicroSugar.Mxui.Rendering.IDrawingContentLayout.IsMeasureValid => IsMeasureValid;
    bool MicroSugar.Mxui.Rendering.IDrawingDeferredContentLayout.HasDeferredMeasure => HasDeferredMeasure;
    /// <summary>Root layout content, automatically measured and arranged to the surface.
    /// Removing content unmounts it without destroying an instance retained by the application.
    /// Children remains available for explicitly positioned drawing and overlay layers.</summary>
    public static readonly BindableProperty<DrawingScene, IDrawingElement?> ContentProperty =
        BindableProperty<DrawingScene, IDrawingElement?>.Create(nameof(Content), null,
            validateValue: static (scene, value) => value is null || ReferenceEquals(value, scene.Content) ||
                !value.IsDisposed && value is not IDrawingRoot && value.VisualParent is null && value.LogicalParent is null,
            propertyChanged: static (scene, oldValue, value) => scene.ChangeRootContent(oldValue, value),
            options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingElement? Content { get => GetValue(ContentProperty); set => SetValue(ContentProperty, value); }
    /// <summary>Optional overlay layout root, measured and arranged by the scene without reparenting Content.</summary>
    public static readonly BindableProperty<DrawingScene, IDrawingElement?> OverlayContentProperty =
        BindableProperty<DrawingScene, IDrawingElement?>.Create(nameof(OverlayContent), null,
            validateValue: static (scene, value) => value is null || ReferenceEquals(value, scene.OverlayContent) ||
                !value.IsDisposed && value is not IDrawingRoot && value.VisualParent is null && value.LogicalParent is null,
            propertyChanged: static (scene, old, value) => scene.ChangeOverlayContent(old, value), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingElement? OverlayContent { get => GetValue(OverlayContentProperty); set => SetValue(OverlayContentProperty, value); }
    private void ChangeOverlayContent(IDrawingElement? oldValue, IDrawingElement? value)
    {
        using var update = DrawingUpdates.Begin(this);
        if (oldValue is not null) { oldValue.Disposed -= OverlayDisposed; Children.Remove(oldValue); }
        if (value is not null && !IsDisposed && ReferenceEquals(OverlayContent, value)) { Children.Add(value); value.Disposed += OverlayDisposed; }
    }
    private void OverlayDisposed(object? sender, EventArgs args) { if (ReferenceEquals(sender, OverlayContent)) OverlayContent = null; }

    private void ChangeRootContent(IDrawingElement? oldValue, IDrawingElement? value)
    {
        using var update = DrawingUpdates.Begin(this);
        using var styles = DrawingStyles.BeginUpdate();
        if (oldValue is not null)
        {
            PublishContentRegionWidth(oldValue, null);
            oldValue.Disposed -= RootContentDisposed; Children.Remove(oldValue);
        }
        _layoutRegion = null; _layoutRegionWidth = null;
        if (IsDisposed || !ReferenceEquals(Content, value)) { ObserveSystemBars(); return; }
        if (value is not null) { Children.Insert(0, value); value.Disposed += RootContentDisposed; }
        ObserveSystemBars();
    }
    private void RootContentDisposed(object? sender, EventArgs args)
    { if (ReferenceEquals(sender, Content)) Content = null; }
    protected override Size MeasureOverride(Size constraint)
    {
        var available = SelectContentLayoutRegion(constraint);
        PublishContentRegionWidth(Content, available is { } region ? region.Width : null);
        Content?.Measure(available?.Width ?? constraint.Width, available?.Height ?? constraint.Height);
        OverlayContent?.Measure(constraint.Width, constraint.Height);
        return new Size(double.IsPositiveInfinity(constraint.Width) ? Content?.DesiredSize.Width ?? 0 : constraint.Width,
            double.IsPositiveInfinity(constraint.Height) ? Content?.DesiredSize.Height ?? 0 : constraint.Height);
    }
    protected override void ArrangeOverride(Size size)
    {
        using var styles = DrawingStyleUpdateBatch.IsActive ? null : DrawingStyles.BeginUpdate();
        _layoutRegion = SelectContentLayoutRegion(size);
        PublishContentRegionWidth(Content, _layoutRegion?.Width);
        if (Content is { } content) DrawingFlowLayout.ArrangePhysical(content, _layoutRegion ?? new Rect(size));
        OverlayContent?.Arrange(new Rect(size));
        ExistingAdornerLayer?.Arrange(new Rect(0, 0, size.Width, size.Height));
    }
}
