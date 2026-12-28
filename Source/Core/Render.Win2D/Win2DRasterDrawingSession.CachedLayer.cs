using System.Numerics;
using System.Runtime.CompilerServices;
using Microsoft.Graphics.Canvas;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Win2D;

// Retained subtree layers (CacheMode / BitmapCache): the subtree records into a CanvasCommandList (vector display list,
// replayed sharp under any transform) and replays while its content epoch is unchanged, also under a changing transform,
// opacity or projection. Command lists are device resources: one store per CanvasDevice.
internal sealed partial class Win2DRasterDrawingSession : ICachedLayerDrawingContext
{
    private sealed class CachedCommands(CanvasCommandList commands, float left, float top, float scaleX, float scaleY) : IDisposable
    {
        internal void Draw(CanvasDrawingSession drawing)
        {
            var old = drawing.Transform;
            try
            {
                drawing.Transform = Matrix3x2.CreateScale(1 / scaleX, 1 / scaleY) * Matrix3x2.CreateTranslation(left, top) * old;
                drawing.DrawImage(commands);
            }
            finally { drawing.Transform = old; }
        }
        public void Dispose() => commands.Dispose();
    }

    private static readonly ConditionalWeakTable<CanvasDevice, DrawingCachedLayerStore<CachedCommands>> Stores = new();
    private DrawingCachedLayerStore<CachedCommands> CachedLayers => Stores.GetValue(_device, static _ => new());

    public bool TryDrawCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale)
    {
        CheckAccess();
        if (!CachedLayers.TryGetForReplay(key, 1, out var layer, this)) return false;
        layer.Draw(_current.Drawing);
        return true;
    }

    public IDrawingState PushCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale, long budgetBytes)
    {
        CheckAccess();
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        var parent = _current; var m = parent.Drawing.Transform;
        var sx = MathF.Sqrt(m.M11 * m.M11 + m.M12 * m.M12); var sy = MathF.Sqrt(m.M21 * m.M21 + m.M22 * m.M22);
        if (!(sx > 1e-6f) || !(sy > 1e-6f) || float.IsInfinity(sx) || float.IsInfinity(sy)) sx = sy = 1;
        var width = Math.Max(1, (int)Math.Ceiling(bounds.Width * sx)); var height = Math.Max(1, (int)Math.Ceiling(bounds.Height * sy));
        float left = (float)bounds.X, top = (float)bounds.Y;
        return PushState(() =>
        {
            var commands = new CanvasCommandList(_device);
            CanvasDrawingSession? drawing = null;
            try
            {
                drawing = commands.CreateDrawingSession();
                drawing.Transform = Matrix3x2.CreateTranslation(-left, -top) * Matrix3x2.CreateScale(sx, sy);
                _current = new Frame(drawing, width, height);
                _frames.Add(_current);
            }
            catch { drawing?.Dispose(); commands.Dispose(); _current = parent; throw; }
            return () =>
            {
                var child = _current;
                _current = parent;
                var cached = new CachedCommands(commands, left, top, sx, sy);
                try { CloseFrame(child); cached.Draw(parent.Drawing); }
                catch { cached.Dispose(); throw; }
                CachedLayers.Set(key, 1, cached);
            };
        });
    }
}
