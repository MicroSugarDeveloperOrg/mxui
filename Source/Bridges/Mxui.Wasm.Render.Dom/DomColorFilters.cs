using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession : IColorFilterLayerDrawingContext
{
    public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        ValidateColorFilter(interpolation, sourceBounds, budgetBytes);
        if (matrix.IsIdentity) return Save();
        var values = DrawingColorFilterKernels.FormatSvgColorMatrix(matrix);
        var area = ResolveFilterRegion(sourceBounds);
        return _states.Save(() =>
        {
            DomColorFilterInterop.PushSvgColorMatrix(ImmediateSession, values,
                interpolation == DrawingColorInterpolation.LinearRgb,
                true, area.X, area.Y, area.Width, area.Height);
            return () => WasmDrawingInterop.PopRasterEffect(ImmediateSession);
        });
    }

    public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        CheckAccess();
        ArgumentNullException.ThrowIfNull(transfer);
        ValidateColorFilter(interpolation, sourceBounds, budgetBytes);
        if (transfer.IsIdentity) return Save();
        var channels = DrawingColorFilterKernels.FormatSvgComponentTransfer(transfer);
        var area = ResolveFilterRegion(sourceBounds);
        return _states.Save(() =>
        {
            DomColorFilterInterop.PushSvgComponentTransfer(ImmediateSession, channels,
                interpolation == DrawingColorInterpolation.LinearRgb,
                true, area.X, area.Y, area.Width, area.Height);
            return () => WasmDrawingInterop.PopRasterEffect(ImmediateSession);
        });
    }

    private Rect ResolveFilterRegion(Rect? sourceBounds)
        => sourceBounds ?? (TryInvertSurfaceBounds(_states.CurrentTransform, _logicalWidth, _logicalHeight, out var local)
            ? local
            : Rect.Zero);

    internal static bool TryInvertSurfaceBounds(DrawingTransform transform, double surfaceWidth, double surfaceHeight, out Rect localBounds)
    {
        localBounds = Rect.Zero;
        if (!(surfaceWidth > 0 && surfaceHeight > 0) || double.IsInfinity(surfaceWidth) || double.IsInfinity(surfaceHeight))
            return false;
        double det = transform.M11 * transform.M22 - transform.M12 * transform.M21;
        if (!double.IsFinite(det) || Math.Abs(det) <= 1e-12) return false;
        double invDet = 1.0 / det;
        if (!double.IsFinite(invDet)) return false;

        double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        for (int i = 0; i < 4; i++)
        {
            double sx = (i & 1) == 0 ? 0 : surfaceWidth;
            double sy = (i & 2) == 0 ? 0 : surfaceHeight;
            double dx = sx - transform.OffsetX;
            double dy = sy - transform.OffsetY;
            double lx = (transform.M22 * dx - transform.M21 * dy) * invDet;
            double ly = (-transform.M12 * dx + transform.M11 * dy) * invDet;
            if (!double.IsFinite(lx) || !double.IsFinite(ly)) return false;
            if (lx < minX) minX = lx;
            if (ly < minY) minY = ly;
            if (lx > maxX) maxX = lx;
            if (ly > maxY) maxY = ly;
        }
        double width = maxX - minX, height = maxY - minY;
        if (!double.IsFinite(width) || !double.IsFinite(height) || !(width > 0 && height > 0)) return false;
        localBounds = new Rect(minX, minY, width, height);
        return true;
    }

    private void ValidateColorFilter(DrawingColorInterpolation interpolation, Rect? sourceBounds, long budgetBytes)
    {
        CheckAccess();
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (sourceBounds is Rect supplied) Validate(supplied);
        else if (checked((long)_pixelWidth * _pixelHeight * 8) > budgetBytes)
            throw new InvalidOperationException("Drawing effect layer budget exceeded.");
    }
}

internal static partial class DomColorFilterInterop
{
    [JSImport("pushSvgColorMatrix", WasmDrawingInterop.Module)]
    internal static partial void PushSvgColorMatrix(JSObject session, string values, bool linear, bool bounded,
        double x, double y, double width, double height);

    [JSImport("pushSvgComponentTransfer", WasmDrawingInterop.Module)]
    internal static partial void PushSvgComponentTransfer(JSObject session, string channels, bool linear, bool bounded,
        double x, double y, double width, double height);
}
