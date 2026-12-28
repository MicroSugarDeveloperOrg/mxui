using global::Android.Graphics;
using System.Runtime.Versioning;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Android.Rendering;

// 3D projection (Rotate3DTransform). Android's canvas applies perspective matrices natively: a hardware canvas records
// the subtree into a RenderNode (vector content, sharp text) and draws it under the perspective matrix; a software
// canvas captures a bitmap and draws it with the same matrix and bitmap filtering. No managed pixel work.
internal sealed partial class AndroidDrawingSession : IProjectiveDrawingContext
{
    public IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (!transform.TryInvert(out _)) throw new ArgumentOutOfRangeException(nameof(transform), "An edge-on projection has no visible output.");
        var parent = _canvas!; var current = _currentTransform;
        var area = sourceBounds is Rect local ? DrawingEffectLayerBounds.Map(local,
            current.M11, current.M12, current.M21, current.M22, current.OffsetX, current.OffsetY, parent.Width, parent.Height)
            : new DrawingEffectLayerBounds(0, 0, parent.Width, parent.Height);
        if (checked((long)area.Width * area.Height * 4) > budgetBytes)
            throw new InvalidOperationException("Drawing projection layer budget exceeded.");
        var composite = transform.ToDeviceComposite(current, area.X, area.Y).ToNativeMatrixValues();
        var layerTransform = new DrawingTransform(current.M11, current.M12, current.M21, current.M22,
            current.OffsetX - area.X, current.OffsetY - area.Y);
        return parent.IsHardwareAccelerated && OperatingSystem.IsAndroidVersionAtLeast(29)
            ? PushHardwareProjection(parent, current, layerTransform, area, composite)
            : PushSoftwareProjection(parent, current, layerTransform, area, composite);
    }

    [SupportedOSPlatform("android29.0")]
    private IDrawingState PushHardwareProjection(global::Android.Graphics.Canvas parent, DrawingTransform current,
        DrawingTransform layerTransform, DrawingEffectLayerBounds area, float[] composite)
    {
        var node = new RenderNode("Mxui projection");
        try
        {
            node.SetPosition(0, 0, area.Width, area.Height);
            node.SetClipToBounds(false);
            var ownedNode = node;
            var state = _states.Save(() =>
            {
                var layer = ownedNode.BeginRecording(area.Width, area.Height);
                try
                {
                    using var matrix = new Matrix(); matrix.SetValues(MatrixValues(layerTransform));
                    layer.Matrix = matrix; _canvas = layer; _currentTransform = layerTransform;
                }
                catch { ownedNode.EndRecording(); layer.Dispose(); throw; }
                return () =>
                {
                    _canvas = parent; _currentTransform = current;
                    try
                    {
                        ownedNode.EndRecording();
                        var saved = parent.Save();
                        try
                        {
                            using var matrix = new Matrix(); matrix.SetValues(composite);
                            parent.Matrix = matrix;
                            parent.DrawRenderNode(ownedNode);
                        }
                        finally { parent.RestoreToCount(saved); }
                    }
                    finally { layer.Dispose(); }
                };
            });
            _hardwareEffects.Add(node); node = null;
            return state;
        }
        finally { node?.Dispose(); }
    }

    private IDrawingState PushSoftwareProjection(global::Android.Graphics.Canvas parent, DrawingTransform current,
        DrawingTransform layerTransform, DrawingEffectLayerBounds area, float[] composite)
        => _states.Save(() =>
        {
            var bitmap = Bitmap.CreateBitmap(area.Width, area.Height, Bitmap.Config.Argb8888!)
                ?? throw new InvalidOperationException("Android could not allocate a projection bitmap.");
            global::Android.Graphics.Canvas? layer = null;
            try
            {
                layer = new global::Android.Graphics.Canvas(bitmap);
                using var matrix = new Matrix(); matrix.SetValues(MatrixValues(layerTransform));
                layer.Matrix = matrix; _canvas = layer; _currentTransform = layerTransform;
            }
            catch { _canvas = parent; _currentTransform = current; layer?.Dispose(); bitmap.Dispose(); throw; }
            return () =>
            {
                _canvas = parent; _currentTransform = current;
                layer.Dispose();
                try
                {
                    var saved = parent.Save();
                    try
                    {
                        using var identity = new Matrix(); parent.Matrix = identity;
                        using var matrix = new Matrix(); matrix.SetValues(composite);
                        using var paint = new Paint { FilterBitmap = true, AntiAlias = true };
                        parent.DrawBitmap(bitmap, matrix, paint);
                    }
                    finally { parent.RestoreToCount(saved); }
                }
                finally { bitmap.Recycle(); bitmap.Dispose(); }
            };
        });
}
