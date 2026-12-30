using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Rendering.Metal;

// Retained subtree layers (CacheMode / BitmapCache): the subtree renders once into a layer target in the element's local
// space at the current device scale; while its content epoch is unchanged the texture is drawn as a quad under the
// current transform (also a changed translation, opacity or projection). A device-scale change of more than 1% records
// again. Targets are device resources: one store per backend device; a replaced target returns to the device pool.
internal sealed unsafe partial class MetalDrawingSession : ICachedLayerDrawingContext
{
    private sealed class CachedTarget(MetalDrawingBackend device, MetalDrawingBackend.Target target) : IDisposable
    {
        internal readonly MetalDrawingBackend.Target Target = target;
        public void Dispose() => device.ReleaseTarget(Target);
    }
    private static readonly ConditionalWeakTable<MetalDrawingBackend, DrawingCachedLayerStore<CachedTarget>> Stores = new();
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
        Quad(bounds, White, 6, texture: layer.Target.Texture);
        return true;
    }

    public IDrawingState PushCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale, long budgetBytes)
    {
        Check(); Bounds(bounds);
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (_layers.Count >= 16) throw new InvalidOperationException("Metal effect nesting budget exceeded.");
        var (dx, dy) = DeviceScale();
        double sx = dx * renderAtScale, sy = dy * renderAtScale;
        if (!(sx > 1e-6) || !(sy > 1e-6)) sx = sy = 1;
        var width = Math.Max(1, Math.Ceiling(bounds.Width * sx)); var height = Math.Max(1, Math.Ceiling(bounds.Height * sy));
        if (checked((long)(width * height) * (_device.ExtendedColor ? 9 : 5)) > budgetBytes) throw new InvalidOperationException("Metal cached layer budget exceeded.");
        return _states.Save(() =>
        {
            var fallbackCount = _shaderFallbacks;
            Flush(); var parent = _target; var state = _state;
            var target = _device.CreateTarget(new Rect(0, 0, width, height)); _layers.Add(target); _target = target;
            _state = new State(DrawingTransform.Scaling(sx, sy).Concat(DrawingTransform.Translation(-bounds.X, -bounds.Y)), new Rect(0, 0, width, height), null);
            ClearTarget(); _device.BatchMask = null;
            return () =>
            {
                Flush();
                _target = parent; _state = state; _device.BatchMask = null; Bind();
                _layers.Remove(target);
                if (_aborted) { _device.ReleaseTarget(target); return; }
                bool retain = fallbackCount == _shaderFallbacks;
                if (retain) CachedLayers.Set(key, ScaleKey(sx, sy), new CachedTarget(_device, target));
                try { Quad(bounds, White, 6, texture: target.Texture); Flush(); }
                finally
                {
                    _device.BatchTexture = null;
                    if (!retain) _device.ReleaseTarget(target);
                }
            };
        });
    }
}
