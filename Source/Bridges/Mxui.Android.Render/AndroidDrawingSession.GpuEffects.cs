using global::Android.Graphics;
using System.Runtime.Versioning;
using MicroSugar.Mxui.Rendering;
using DrawingColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.Android.Rendering;

internal sealed partial class AndroidDrawingSession
{
    // Native render nodes stay alive through UnlockCanvasAndPost, not just DrawRenderNode.
    private readonly List<IDisposable> _hardwareEffects = new();

    [SupportedOSPlatform("android29.0")]
    private global::Android.Graphics.Canvas BeginGpuRecording(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new InvalidOperationException("Cannot record a zero-sized GPU frame.");
        var node = new RenderNode("Mxui GPU frame");
        try
        {
            node.SetPosition(0, 0, width, height); node.SetClipToBounds(true);
            var canvas = node.BeginRecording(width, height); _recordingNode = node; return canvas;
        }
        catch { node.Dispose(); throw; }
    }

    [SupportedOSPlatform("android29.0")]
    private void ReleaseGpuRecording(global::Android.Graphics.Canvas recording)
    {
        var node = _recordingNode!; _recordingNode = null;
        try
        {
            DrawingSessionCleanup.Run(
                () => { if (_saved) recording.RestoreToCount(_saveCount); }, node.EndRecording);
            if (_abortRecording) return; // Never lock/post the surface for a failed recording.
            var surface = _hardwareSurface!;
            var canvas = surface.LockHardwareCanvas()
                ?? throw new InvalidOperationException("Android GPU surface is unavailable.");
            try
            {
                if (!canvas.IsHardwareAccelerated) throw new NotSupportedException("Hardware presentation requires a GPU canvas.");
                canvas.DrawColor(global::Android.Graphics.Color.Transparent, PorterDuff.Mode.Clear!);
                var saved = canvas.Save();
                try
                {
                    // Buffer resizing may precede its UI callback. Scale the already complete
                    // recording to this actual buffer; the next frame uses updated surface info.
                    canvas.Scale(canvas.Width / (float)_pixelWidth, canvas.Height / (float)_pixelHeight);
                    canvas.DrawRenderNode(node);
                }
                finally { canvas.RestoreToCount(saved); }
            }
            finally { surface.UnlockCanvasAndPost(canvas); }
        }
        finally { DrawingSessionCleanup.Run(recording.Dispose, node.Dispose); }
    }

    [SupportedOSPlatform("android31.0")]
    private IDrawingState PushHardwareBlur(double sigma, long budgetBytes, Rect? bounds)
    {
        var radius = Finite(sigma * Math.Max(_scaleX, _scaleY));
        var effect = RenderEffect.CreateBlurEffect(radius, radius, Shader.TileMode.Decal!)
            ?? throw new NotSupportedException("Android GPU blur is unavailable.");
        return PushHardwareEffect(effect, budgetBytes, bounds);
    }

    [SupportedOSPlatform("android31.0")]
    private IDrawingState PushHardwareShadow(double sigma, double x, double y, DrawingColor color,
        long budgetBytes, Rect? bounds)
    {
        using var filter = new PorterDuffColorFilter(new global::Android.Graphics.Color(color.R, color.G, color.B, color.A), PorterDuff.Mode.SrcIn!);
        using var colored = RenderEffect.CreateColorFilterEffect(filter)!;
        var radius = Finite(sigma * Math.Max(_scaleX, _scaleY));
        using var blurred = sigma > 0 ? RenderEffect.CreateBlurEffect(radius, radius, colored, Shader.TileMode.Decal!) : null;
        using var shifted = RenderEffect.CreateOffsetEffect(Finite(x * _scaleX), Finite(y * _scaleY), blurred ?? colored)!;
        using var original = RenderEffect.CreateOffsetEffect(0, 0)!;
        var effect = RenderEffect.CreateBlendModeEffect(shifted, original, BlendMode.SrcOver!)
            ?? throw new NotSupportedException("Android GPU shadow is unavailable.");
        return PushHardwareEffect(effect, budgetBytes, bounds);
    }

    [SupportedOSPlatform("android31.0")]
    private IDrawingState PushHardwareEffect(RenderEffect effect, long budgetBytes, Rect? bounds)
    {
        RenderNode? node = null;
        try
        {
            if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
            var parent = _canvas!; var transform = _currentTransform;
            var area = bounds is Rect local ? DrawingEffectLayerBounds.Map(local,
                transform.M11, transform.M12, transform.M21, transform.M22, transform.OffsetX, transform.OffsetY,
                parent.Width, parent.Height) : new DrawingEffectLayerBounds(0, 0, parent.Width, parent.Height);
            if (checked((long)area.Width * area.Height * 8) > budgetBytes)
                throw new InvalidOperationException("GPU effect layer budget exceeded.");
            node = new RenderNode("Mxui GPU effect");
            node.SetPosition(area.X, area.Y, area.X + area.Width, area.Y + area.Height);
            node.SetClipToBounds(false); // Shadow/blur can extend outside the source rectangle.
            node.SetRenderEffect(effect);
            var ownedNode = node;
            var state = _states.Save(() =>
            {
                var layer = ownedNode.BeginRecording(area.Width, area.Height);
                var layerTransform = new DrawingTransform(transform.M11, transform.M12, transform.M21, transform.M22,
                    transform.OffsetX - area.X, transform.OffsetY - area.Y);
                try
                {
                    using var matrix = new Matrix(); matrix.SetValues(MatrixValues(layerTransform));
                    layer.Matrix = matrix; _canvas = layer; _currentTransform = layerTransform;
                }
                catch { ownedNode.EndRecording(); layer.Dispose(); throw; }
                return () =>
                {
                    _canvas = parent; _currentTransform = transform;
                    try
                    {
                        ownedNode.EndRecording();
                        var saved = parent.Save();
                        try
                        {
                            using var identity = new Matrix(); parent.Matrix = identity;
                            parent.DrawRenderNode(ownedNode);
                        }
                        finally { parent.RestoreToCount(saved); }
                    }
                    finally { layer.Dispose(); }
                };
            });
            _hardwareEffects.Add(node); _hardwareEffects.Add(effect); node = null;
            return state;
        }
        catch { node?.Dispose(); effect.Dispose(); throw; }
    }
}
