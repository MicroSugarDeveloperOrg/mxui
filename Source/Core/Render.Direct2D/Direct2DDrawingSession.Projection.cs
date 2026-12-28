using System.Numerics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Direct2D;

// 3D projection (Rotate3DTransform): the captured subtree goes through Direct2D's built-in 3D Transform effect with the
// homography embedded in a 4×4 matrix (GPU, perspective-correct, linear interpolation). Works on WARP as well.
internal sealed unsafe partial class Direct2DDrawingSession : IProjectiveDrawingContext
{
    private static readonly Guid Transform3DEffect = new("e8467b04-ec61-4b8a-b5de-d4d73debea5a");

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
        var layerDevice = new DrawingTransform(m.M11, m.M12, m.M21, m.M22, m.M31 - originX, m.M32 - originY);
        var h = transform.ToDeviceComposite(layerDevice);
        var matrix = new Matrix4x4((float)h.M11, (float)h.M12, 0, (float)h.M13, (float)h.M21, (float)h.M22, 0, (float)h.M23,
            0, 0, 1, 0, (float)h.M31, (float)h.M32, 0, (float)h.M33);
        return PushEffect(budgetBytes, source => Project(source, matrix), sourceBounds: sourceBounds);
    }

    private D2DImage Project(D2DImage source, Matrix4x4 matrix)
    {
        var effect = _device.Effect(Transform3DEffect, source);
        // D2D1_3DTRANSFORM_PROP_INTERPOLATION_MODE = 0 (LINEAR = 1); D2D1_3DTRANSFORM_PROP_TRANSFORM_MATRIX = 2.
        try { effect.Set(0, 1u); effect.Set(2, matrix); return effect; }
        catch { effect.Dispose(); throw; }
    }
}
