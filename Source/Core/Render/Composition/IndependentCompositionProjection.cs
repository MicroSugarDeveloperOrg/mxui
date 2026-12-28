namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>
/// The 3D projection of an independent layer, shared by backends that compose it themselves and by presentation
/// readback. Layer-local point l maps to T(c) · P(depth) · Ry(angleY) · Rx(angleX) · T(−c) · l, where c is CenterPoint and
/// the rotation / perspective follow <see cref="Rotate3DTransform"/> (X then Y, w = 1 − z / depth, viewer on +z).
/// Equivalent CSS: transform-origin c; transform: perspective(depth) rotateY(angleY) rotateX(angleX).
/// </summary>
public static class IndependentCompositionProjection
{
    public static bool IsProjectionProperty(CompositionProperty<double> property)
        => ReferenceEquals(property, CompositionVisual.RotationAngleXProperty) || ReferenceEquals(property, CompositionVisual.RotationAngleYProperty) ||
           ReferenceEquals(property, CompositionVisual.PerspectiveDepthProperty) || ReferenceEquals(property, CompositionVisual.CenterPointXProperty) ||
           ReferenceEquals(property, CompositionVisual.CenterPointYProperty);

    /// <summary>Layer-local homography for the sampled angles (degrees), depth (DIPs, 0 = none) and center.</summary>
    public static DrawingProjectiveTransform Compute(double angleX, double angleY, double depth, Point center)
        => DrawingProjectiveTransform.FromAffine(DrawingTransform.Translation(center.X, center.Y))
            .Concat(Rotate3DTransform.Compute(angleX, angleY, 0, 0, 0, 0, depth))
            .Concat(DrawingTransform.Translation(-center.X, -center.Y));
}
