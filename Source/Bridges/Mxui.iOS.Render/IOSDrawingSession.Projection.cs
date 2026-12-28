using CoreGraphics;
using CoreImage;
using Foundation;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.iOS.Rendering;

// 3D projection (Rotate3DTransform). CoreGraphics is affine-only: the captured layer goes through Core Image's
// CIPerspectiveTransform (a four-corner homography evaluated on the GPU) and is drawn back at its device extent.
// One process-wide CIContext; no managed pixel work.
internal sealed partial class IOSDrawingSession : IProjectiveDrawingContext
{
    private static CIContext? s_projectionContext;
    private static CIContext ProjectionContext => s_projectionContext ??= CIContext.FromOptions(null);

    public IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (!transform.TryInvert(out _)) throw new ArgumentOutOfRangeException(nameof(transform), "An edge-on projection has no visible output.");
        var parentCtm = _context.GetCTM();
        var layerBounds = sourceBounds is Rect rect
            ? DrawingEffectLayerBounds.Map(rect, parentCtm.A, parentCtm.B, parentCtm.C, parentCtm.D, parentCtm.Tx, parentCtm.Ty, _pixelWidth, _pixelHeight)
            : new DrawingEffectLayerBounds(0, 0, _pixelWidth, _pixelHeight);
        if (checked((long)layerBounds.Width * layerBounds.Height * 4) * 2 > budgetBytes)
            throw new InvalidOperationException("Drawing projection layer budget exceeded.");
        // Device space is y-up here (the root context is flipped); the CTM maps logical coordinates into it.
        var device = new DrawingTransform(parentCtm.A, parentCtm.B, parentCtm.C, parentCtm.D, parentCtm.Tx, parentCtm.Ty);
        var composite = transform.ToDeviceComposite(device, layerBounds.X, layerBounds.Y);
        return _states.Save(() =>
        {
            var parent = _context;
            using var colorSpace = CGColorSpace.CreateSrgb();
            var layer = new CGBitmapContext(IntPtr.Zero, layerBounds.Width, layerBounds.Height, 8,
                checked(layerBounds.Width * 4), colorSpace, CGImageAlphaInfo.PremultipliedLast);
            try
            {
                if (layer.Data == IntPtr.Zero) throw new InvalidOperationException("CoreGraphics projection layer has no pixel storage.");
                layer.TranslateCTM((nfloat)(-layerBounds.X), (nfloat)(-layerBounds.Y));
                layer.ConcatCTM(parent.GetCTM());
                _context = layer;
            }
            catch { _context = parent; layer.Dispose(); throw; }
            return () =>
            {
                _context = parent;
                try { CompositeProjection(parent, layer, composite, layerBounds); }
                finally { layer.Dispose(); }
            };
        });
    }

    private static void CompositeProjection(CGBitmapContext parent, CGBitmapContext layer, DrawingProjectiveTransform composite, DrawingEffectLayerBounds bounds)
    {
        double w = bounds.Width, h = bounds.Height;
        // Layer pixel space is y-up with the origin at the layer's bottom-left; corners go to absolute device points.
        if (!composite.TryTransformPoint(new Point(0, h), out var topLeft) || !composite.TryTransformPoint(new Point(w, h), out var topRight) ||
            !composite.TryTransformPoint(new Point(w, 0), out var bottomRight) || !composite.TryTransformPoint(new Point(0, 0), out var bottomLeft)) return;
        using var captured = layer.ToImage();
        if (captured is null) return;
        using var source = new CIImage(captured);
        using var filter = CIFilter.FromName("CIPerspectiveTransform") ?? throw new InvalidOperationException("Core Image perspective transform is unavailable.");
        filter.SetValueForKey(source, CIFilterInputKey.Image);
        filter.SetValueForKey(new CIVector((nfloat)topLeft.X, (nfloat)topLeft.Y), new NSString("inputTopLeft"));
        filter.SetValueForKey(new CIVector((nfloat)topRight.X, (nfloat)topRight.Y), new NSString("inputTopRight"));
        filter.SetValueForKey(new CIVector((nfloat)bottomRight.X, (nfloat)bottomRight.Y), new NSString("inputBottomRight"));
        filter.SetValueForKey(new CIVector((nfloat)bottomLeft.X, (nfloat)bottomLeft.Y), new NSString("inputBottomLeft"));
        using var output = filter.OutputImage;
        if (output is null) return;
        var extent = output.Extent;
        double left = Math.Floor((double)extent.X), bottom = Math.Floor((double)extent.Y);
        double right = Math.Ceiling((double)(extent.X + extent.Width)), top = Math.Ceiling((double)(extent.Y + extent.Height));
        if (right <= left || top <= bottom || double.IsInfinity(left) || double.IsInfinity(right)) return;
        var area = new CGRect(left, bottom, right - left, top - bottom);
        using var rendered = ProjectionContext.CreateCGImage(output, area);
        if (rendered is null) return;
        parent.SaveState();
        try
        {
            parent.ConcatCTM(parent.GetCTM().Invert());
            parent.DrawImage(area, rendered);
        }
        finally { parent.RestoreState(); }
    }
}
