using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// 3D transforms: a projective RenderTransformSource (Rotate3DTransform, or a group containing one) is applied as a
// planar projection between the affine RenderTransform and the element's own coordinates. Elements without one pay
// a single flag check; the projection is computed only for projected elements.
public abstract partial class DrawingElement : IDrawingProjectionState
{
    private bool _hasProjection;
    /// <summary>While a projected layer plays on a platform compositor, the element-local projection it presents (input and
    /// geometry follow the presented plane; the model angle is not animated meanwhile).</summary>
    internal Func<DrawingProjectiveTransform?>? IndependentDisplayProjection { get; set; }
    bool IDrawingProjectionState.HasProjection => _hasProjection || IndependentDisplayProjection is not null;
    DrawingProjectiveTransform? IDrawingProjectionState.Projection
    {
        get
        {
            if (IndependentDisplayProjection is { } read && DrawingPresentationScope.SampleValue(read, read) is { } displayed) return displayed;
            if (!_hasProjection || RenderTransformSource is not { IsProjective: true } source) return null;
            var projection = source.ProjectiveValue;
            var origin = RenderTransformOrigin.ToPixels(new Size(LayoutRect.Width, LayoutRect.Height));
            if (origin.X != 0 || origin.Y != 0)
                projection = DrawingProjectiveTransform.FromAffine(DrawingTransform.Translation(origin.X, origin.Y))
                    .Concat(projection).Concat(DrawingTransform.Translation(-origin.X, -origin.Y));
            if (this is IDrawingPresentationState { PresentationTransform: { IsIdentity: false } presentation })
                projection = projection.Concat(presentation);
            return projection;
        }
    }
    private void UpdateProjection() => _hasProjection = RenderTransformSource is { IsProjective: true };
}
