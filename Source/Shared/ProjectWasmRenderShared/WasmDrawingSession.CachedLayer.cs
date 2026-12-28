using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

#if MXUI_WEBGL2
namespace MicroSugar.Mxui.Wasm.Rendering.WebGL2;
#elif MXUI_WASM_SKIA
namespace MicroSugar.Mxui.Wasm.Rendering.Skia;
#elif MXUI_WASM_DOM
namespace MicroSugar.Mxui.Wasm.Rendering.Dom;
#else
namespace MicroSugar.Mxui.Wasm.Rendering;
#endif

// Retained subtree layers (CacheMode / BitmapCache) for every browser renderer: the JS side keeps one layer per element
// id (Canvas2D: an offscreen canvas and WebGL2: a layer texture, both in local space at device scale; CanvasKit: an
// SkPicture recorded at device scale; DOM: the recorded vnode group). The shared store retires it on resource-generation
// changes, unload or disposal; GPU layers are also released with their device.
internal sealed partial class WasmDrawingSession : ICachedLayerDrawingContext
{
    private sealed class LayerId(int value)
    {
        internal readonly int Value = value;
        internal object? Owner;
        internal long Generation;
        internal double ScaleX, ScaleY;
        internal bool Confirmed;
        internal void Confirm(object owner, long generation, double sx, double sy)
        {
            Owner = owner;
            Generation = generation;
            ScaleX = sx;
            ScaleY = sy;
            Confirmed = true;
        }
    }
    private static readonly DrawingCachedLayerStore<LayerId> Layers = new(static layer => WasmDrawingInterop.ReleaseCachedLayer(layer.Value));
    private static int _nextLayerId;
    private int _cachedLayerDepth;

    private void GetCurrentRasterScale(out double sx, out double sy)
    {
        var t = _states.CurrentTransform;
        sx = Math.Sqrt(_scaleX * t.M11 * (_scaleX * t.M11) + _scaleY * t.M12 * (_scaleY * t.M12));
        sy = Math.Sqrt(_scaleX * t.M21 * (_scaleX * t.M21) + _scaleY * t.M22 * (_scaleY * t.M22));
    }

    public bool TryDrawCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale)
    {
        CheckAccess();
        if (!Layers.TryGetForReplay(key, renderAtScale, out var layer, this)) return false;
#if !MXUI_WASM_DOM
        if (!RenderPerformanceDiagnostics.IsEnabled && _cachedLayerDepth == 0 &&
            layer.Confirmed && ReferenceEquals(layer.Owner, _layoutOwner) && layer.Generation == _generation)
        {
            GetCurrentRasterScale(out var sx, out var sy);
            if (sx > 1e-6 && sy > 1e-6 &&
                Math.Abs(sx - layer.ScaleX) <= layer.ScaleX * 0.005 &&
                Math.Abs(sy - layer.ScaleY) <= layer.ScaleY * 0.005)
            {
                _commands.Add(22, stackalloc double[] { layer.Value });
                return true;
            }
        }
#endif
        if (!RenderPerformanceDiagnostics.IsEnabled)
            return WasmDrawingInterop.TryDrawCachedLayer(ImmediateSession, layer.Value, unchecked((int)key.Epoch), key.Slot);
        var reason = WasmDrawingInterop.TryDrawCachedLayerWithReason(ImmediateSession, layer.Value, unchecked((int)key.Epoch), key.Slot);
        if (reason == 0) return true;
        var stage = reason switch
        {
            1 => "Scene.Cache.Miss.BackendResource", 2 => "Scene.Cache.Miss.ContentEpoch",
            3 => "Scene.Cache.Miss.Slot", 4 => "Scene.Cache.Miss.RasterScale",
            5 => "Scene.Cache.Miss.Host", _ => "Scene.Cache.Miss.BackendUnknown"
        };
        var subject = GetType().FullName + " | " + key.Element?.GetType().FullName;
        if (key.Element is IStyleable { StyleId: { } id }) subject += " #" + id;
        RenderPerformanceDiagnostics.Count(stage, subject);
        return false;
    }

    public IDrawingState PushCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale, long budgetBytes)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        CheckAccess();
        Validate(bounds);
        var layer = new LayerId(Interlocked.Increment(ref _nextLayerId));
        Layers.Set(key, renderAtScale, layer);
        try
        {
            return _states.Save(() =>
            {
                GetCurrentRasterScale(out var sx, out var sy);
                WasmDrawingInterop.PushCachedLayer(ImmediateSession, layer.Value, unchecked((int)key.Epoch), key.Slot, bounds.X, bounds.Y, bounds.Width, bounds.Height, budgetBytes);
                _cachedLayerDepth++;
                return () =>
                {
                    _cachedLayerDepth--;
                    var retain = Layers.TryGet(key, renderAtScale, out var current) && ReferenceEquals(current, layer);
                    WasmDrawingInterop.PopCachedLayer(ImmediateSession, retain);
                    if (retain) layer.Confirm(_layoutOwner, _generation, sx, sy);
                };
            });
        }
        catch
        {
            if (key.Element is { } element && Layers.TryGet(key, renderAtScale, out var current) && ReferenceEquals(current, layer)) Layers.Remove(element);
            throw;
        }
    }
}
