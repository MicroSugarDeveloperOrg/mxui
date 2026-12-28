using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement : IDrawingTransformOrigin, IDrawingResolvedTransform
{
    private bool _resolvedTransformValid;
    private Size _resolvedSize;
    private DrawingTransform _resolvedTransform;
    internal Func<DrawingTransform?>? IndependentDisplayTransform { get; set; }
    internal Func<IDrawingElement, Rect?>? IndependentCaretGeometry { get; set; }
    DrawingTransform IDrawingResolvedTransform.EffectiveRenderTransform
    {
        get
        {
            if (IndependentDisplayTransform is { } read && DrawingPresentationScope.Sample(this, read) is { } displayed) return displayed;
            var size = new Size(LayoutRect.Width, LayoutRect.Height);
            if (_resolvedTransformValid && _resolvedSize.Width == size.Width && _resolvedSize.Height == size.Height) return _resolvedTransform;
            var model = RenderTransform;
            if (RenderTransformSource is { IsProjective: false } source) model = model.Concat(source.Value);
            if (!model.IsIdentity)
            {
                var point = RenderTransformOrigin.ToPixels(size);
                if (point.X != 0 || point.Y != 0) model = DrawingTransform.Translation(point.X, point.Y).Concat(model).Concat(DrawingTransform.Translation(-point.X, -point.Y));
            }
            if (!_hostTransform.IsIdentity) model = _hostTransform.Concat(model);
            _resolvedTransform = model; _resolvedSize = size; _resolvedTransformValid = true;
            return model;
        }
    }
    // Top-left retains existing matrix API behavior. Set "50%,50%" to rotate around the center.
    public static readonly BindableProperty<DrawingElement, RelativePoint> RenderTransformOriginProperty =
        BindableProperty<DrawingElement, RelativePoint>.Create(nameof(RenderTransformOrigin), RelativePoint.TopLeft,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingElement, Transform?> RenderTransformSourceProperty =
        BindableProperty<DrawingElement, Transform?>.Create(nameof(RenderTransformSource), null,
            options: BindablePropertyOptions.AffectsRender);
    public RelativePoint RenderTransformOrigin { get => GetValue(RenderTransformOriginProperty); set => SetValue(RenderTransformOriginProperty, value); }
    /// <summary>Live object transform composed after the compatible RenderTransform matrix.</summary>
    public Transform? RenderTransformSource { get => GetValue(RenderTransformSourceProperty); set => SetValue(RenderTransformSourceProperty, value); }
    private void TransformSourceChanged(object? sender, EventArgs e) { _resolvedTransformValid = false; UpdateProjection(); if (!IsDisposed) InvalidatePresentation(); }

    // Framework-owned transform applied outside the user's RenderTransform (e.g. a popup inheriting its placement
    // target's scale). It never touches RenderTransform, so application values and animations keep their own slot.
    private DrawingTransform _hostTransform = DrawingTransform.Identity;
    internal DrawingTransform HostTransform => _hostTransform;
    internal void SetHostTransform(DrawingTransform transform)
    {
        if (_hostTransform.Equals(transform)) return;
        _hostTransform = transform; _resolvedTransformValid = false; UpdateProjection();
        if (!IsDisposed) InvalidatePresentation();
    }
}
