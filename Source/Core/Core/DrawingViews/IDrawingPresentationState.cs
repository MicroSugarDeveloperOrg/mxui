using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Read-only displayed state. Presentation never changes layout or binding providers.</summary>
public interface IDrawingPresentationState
{
    DrawingTransform PresentationTransform { get; }
    double PresentationOpacity { get; }
}

/// <summary>Optional local presentation clip. Separate from the existing state interface so
/// third-party drawing participants remain source and binary compatible.</summary>
public interface IDrawingPresentationClip
{
    Rect? PresentationClip { get; }
}

/// <summary>Optional planar projection between an element's affine render transform and its own coordinates (3D
/// transforms). HasProjection is a cheap check; Projection maps element-local points into the space the affine
/// transform then maps to the parent.</summary>
public interface IDrawingProjectionState
{
    bool HasProjection { get; }
    DrawingProjectiveTransform? Projection { get; }
}

/// <summary>One coordinate convention for drawing, input, damage, overlays and accessibility.</summary>
public static class DrawingPresentation
{
    public static DrawingTransform GetTransform(IDrawingElement element)
    {
        var model = element is IDrawingResolvedTransform resolved ? resolved.EffectiveRenderTransform :
            element is IDrawingVisualState visual ? visual.RenderTransform : DrawingTransform.Identity;
        if (element is not IDrawingResolvedTransform && element is IDrawingTransformOrigin origin)
        {
            if (origin.RenderTransformSource is { IsProjective: false } source) model = model.Concat(source.Value);
            if (!model.IsIdentity)
            {
                var point = origin.RenderTransformOrigin.ToPixels(new Size(element.LayoutRect.Width, element.LayoutRect.Height));
                if (point.X != 0 || point.Y != 0)
                    model = DrawingTransform.Translation(point.X, point.Y).Concat(model).Concat(DrawingTransform.Translation(-point.X, -point.Y));
            }
        }
        // A projected element folds its presentation transform into the projection (see IDrawingProjectionState).
        if (element is IDrawingPresentationState state && !state.PresentationTransform.IsIdentity && !HasProjection(element))
            return model.Concat(state.PresentationTransform);
        return model;
    }

    public static bool HasProjection(IDrawingElement element) => element is IDrawingProjectionState { HasProjection: true };
    public static DrawingProjectiveTransform? GetProjection(IDrawingElement element)
        => element is IDrawingProjectionState { HasProjection: true } state ? state.Projection : null;

    /// <summary>Element-local point → the element's parent coordinates (projection, render transform, layout offset).</summary>
    public static bool TryToParent(IDrawingElement element, Point local, out Point parent)
    {
        parent = default;
        if (GetProjection(element) is { } projection && !projection.TryTransformPoint(local, out local)) return false;
        var point = GetTransform(element).TransformPoint(local);
        parent = new Point(point.X + element.LayoutRect.X, point.Y + element.LayoutRect.Y);
        return true;
    }

    /// <summary>Inverse of <see cref="TryToParent"/>, starting after the layout offset was removed: undoes the render
    /// transform, then the projection. False when the point maps behind the viewer or the projection is edge-on.</summary>
    public static bool TryFromTransformed(IDrawingElement element, Point transformed, out Point local)
    {
        var transform = GetTransform(element);
        local = transform.IsIdentity ? transformed : transform.Inverse().TransformPoint(transformed);
        return GetProjection(element) is not { } projection || projection.TryUnproject(local, out local);
    }

    public static double GetOpacity(IDrawingElement element)
        => (element is IDrawingOpacityState model ? model.Opacity : 1) *
           (element is IDrawingPresentationState state ? state.PresentationOpacity : 1);
}
