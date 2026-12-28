namespace MicroSugar.Mxui.Rendering.Composition;

internal static class IndependentCompositionRasterization
{
    internal static RenderSurfaceInfo CaptureInfo(Rect bounds, RenderSurfaceInfo host, Point scale)
    {
        if (!FiniteScale(scale.X) || !FiniteScale(scale.Y)) throw new ArgumentOutOfRangeException(nameof(scale), "Raster density must be within 0.5..4 of the host DPI.");
        var initial = IndependentDoubleAnimation.ValidateBounds(bounds, host);
        var sx = host.ScaleX * scale.X; var sy = host.ScaleY * scale.Y;
        return new(initial.LogicalSize, checked((int)Math.Ceiling(bounds.Width * sx)), checked((int)Math.Ceiling(bounds.Height * sy)), sx, sy, initial.Generation);
    }
    private static bool FiniteScale(double value) => !double.IsNaN(value) && !double.IsInfinity(value) && value >= .5 && value <= 4;
}
