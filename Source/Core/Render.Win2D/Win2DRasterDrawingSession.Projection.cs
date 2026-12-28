using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Win2D;

// 3D projection (Rotate3DTransform): the captured subtree goes through Win2D's Transform3DEffect (Direct2D 3D Transform)
// with the homography embedded in a 4×4 matrix - GPU, perspective-correct, linear interpolation.
internal sealed partial class Win2DRasterDrawingSession : IProjectiveDrawingContext
{
    public IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key)
    {
        CheckAccess();
        if (!transform.TryInvert(out _)) throw new ArgumentOutOfRangeException(nameof(transform), "An edge-on projection has no visible output.");
        var parent = _current; var m = parent.Drawing.Transform;
        // PushEffect captures into a layer whose origin is this device point (same mapping) and draws the effect output there.
        double originX = 0, originY = 0;
        if (sourceBounds is { } ink)
        {
            var capture = DrawingEffectLayerBounds.Map(ink, m.M11, m.M12, m.M21, m.M22, m.M31, m.M32, parent.Width, parent.Height);
            originX = capture.X; originY = capture.Y;
        }
        var h = transform.ToDeviceComposite(new DrawingTransform(m.M11, m.M12, m.M21, m.M22, m.M31 - originX, m.M32 - originY));
        var matrix = new Matrix4x4((float)h.M11, (float)h.M12, 0, (float)h.M13, (float)h.M21, (float)h.M22, 0, (float)h.M23,
            0, 0, 1, 0, (float)h.M31, (float)h.M32, 0, (float)h.M33);
        return PushEffect(budgetBytes, source => new Transform3DEffect
        {
            Source = source, TransformMatrix = matrix, InterpolationMode = CanvasImageInterpolation.Linear
        }, sourceBounds: sourceBounds);
    }
}
