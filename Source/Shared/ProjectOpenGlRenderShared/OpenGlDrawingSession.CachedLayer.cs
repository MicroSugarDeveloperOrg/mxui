using System.Runtime.CompilerServices;

#if MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif

// Retained subtree layers (CacheMode / BitmapCache): the subtree renders once into a layer target in the element's local
// space at the current device scale; while its content epoch is unchanged the texture is drawn as a quad under the
// current transform (also a changed translation, opacity or projection). A device-scale change of more than 1% records
// again. Targets are device resources: one store per backend device, released on replacement or element disposal.
internal sealed unsafe partial class OpenGlDrawingSession : ICachedLayerDrawingContext
{
    private sealed class CachedTarget(OpenGlDrawingBackend device, OpenGlDrawingBackend.Target target) : IDisposable
    {
        internal readonly OpenGlDrawingBackend.Target Target = target;
        public void Dispose() => device.ReleaseTarget(Target);
    }
    private static readonly ConditionalWeakTable<OpenGlDrawingBackend, DrawingCachedLayerStore<CachedTarget>> Stores = new();
    private DrawingCachedLayerStore<CachedTarget> CachedLayers => Stores.GetValue(_device, static _ => new());

    private (double X, double Y) DeviceScale()
    {
        var m = _state.Matrix;
        return (Math.Sqrt(m.M11 * m.M11 + m.M12 * m.M12), Math.Sqrt(m.M21 * m.M21 + m.M22 * m.M22));
    }
    private static double ScaleKey(double sx, double sy) => Math.Round(sx * 100) * 100000 + Math.Round(sy * 100);

    public bool TryDrawCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale)
    {
        Check();
        var (sx, sy) = DeviceScale();
        if (!CachedLayers.TryGetForReplay(key, ScaleKey(sx * renderAtScale, sy * renderAtScale), out var layer, this)) return false;
        Quad(bounds, White, 6, texture: layer.Target.Texture, flipY: true);
        return true;
    }

    public IDrawingState PushCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale, long budgetBytes)
    {
        Check(); Bounds(bounds);
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (_layers.Count >= 16) throw new InvalidOperationException("OpenGL effect nesting budget exceeded.");
        var (dx, dy) = DeviceScale();
        double sx = dx * renderAtScale, sy = dy * renderAtScale;
        if (!(sx > 1e-6) || !(sy > 1e-6)) sx = sy = 1;
        var width = Math.Max(1, Math.Ceiling(bounds.Width * sx)); var height = Math.Max(1, Math.Ceiling(bounds.Height * sy));
        if (checked((long)(width * height) * 4 * (_device.Hdr ? 2 : 1)) > budgetBytes) throw new InvalidOperationException("OpenGL cached layer budget exceeded.");
        return _states.Save(() =>
        {
            var pending = _pendingShaderLayers;
            Flush(); var parent = _target; var state = _state;
            var target = _device.CreateTarget(new Rect(0, 0, width, height)); _layers.Add(target); _target = target;
            // Local (bounds.X, bounds.Y) maps to the target origin under the device scale.
            _state = new State(DrawingTransform.Scaling(sx, sy).Concat(DrawingTransform.Translation(-bounds.X, -bounds.Y)), new Rect(0, 0, width, height), null);
            ClearTarget(); _device.BatchMask = null;
            return () =>
            {
                Flush();
                _target = parent; _state = state; _device.BatchMask = null; Bind();
                _layers.Remove(target);
                if (_aborted) { _device.ReleaseTarget(target); return; }
                bool retain = pending == _pendingShaderLayers;
                if (retain) CachedLayers.Set(key, ScaleKey(sx, sy), new CachedTarget(_device, target));
                try { Quad(bounds, White, 6, texture: target.Texture, flipY: true); Flush(); }
                finally
                {
                    _device.BatchTexture = null;
                    if (!retain) _device.ReleaseTarget(target);
                }
            };
        });
    }
}
