using global::Android.Graphics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Android.Rendering;

// Retained subtree layers (CacheMode / BitmapCache): the subtree is recorded into an android.graphics.Picture (a display
// list replayed natively on hardware and software canvases) and replayed while its content epoch is unchanged, also
// under a changing transform, opacity or projection. Recording applies the device scale so raster decisions inside see
// it; replay undoes it (net: local coordinates). Pictures are device-independent, so the store is shared.
internal sealed partial class AndroidDrawingSession : ICachedLayerDrawingContext
{
    private static readonly DrawingCachedLayerStore<ScaledPicture> Pictures = new();

    private sealed class ScaledPicture(Picture picture, float left, float top, float scaleX, float scaleY) : IDisposable
    {
        internal void Draw(global::Android.Graphics.Canvas canvas)
        {
            var saved = canvas.Save();
            try { canvas.Translate(left, top); canvas.Scale(1 / scaleX, 1 / scaleY); canvas.DrawPicture(picture); }
            finally { canvas.RestoreToCount(saved); }
        }
        public void Dispose() => picture.Dispose();
    }

    public bool TryDrawCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale)
    {
        if (!Pictures.TryGetForReplay(key, 1, out var picture, this)) return false;
        picture.Draw(_canvas!);
        return true;
    }

    public IDrawingState PushCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale, long budgetBytes)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        var parent = _canvas!; var current = _currentTransform;
        var sx = Math.Sqrt(current.M11 * current.M11 + current.M12 * current.M12);
        var sy = Math.Sqrt(current.M21 * current.M21 + current.M22 * current.M22);
        if (!(sx > 1e-6) || !(sy > 1e-6) || double.IsInfinity(sx) || double.IsInfinity(sy)) sx = sy = 1;
        var width = Math.Max(1, (int)Math.Ceiling(bounds.Width * sx)); var height = Math.Max(1, (int)Math.Ceiling(bounds.Height * sy));
        return _states.Save(() =>
        {
            var picture = new Picture();
            var recording = picture.BeginRecording(width, height);
            // Local (bounds.X, bounds.Y) records at the picture origin, under the device scale.
            recording.Scale((float)sx, (float)sy); recording.Translate((float)-bounds.X, (float)-bounds.Y);
            _canvas = recording;
            _currentTransform = DrawingTransform.Scaling(sx, sy).Concat(DrawingTransform.Translation(-bounds.X, -bounds.Y));
            return () =>
            {
                _canvas = parent; _currentTransform = current;
                picture.EndRecording();
                var stored = new ScaledPicture(picture, (float)bounds.X, (float)bounds.Y, (float)sx, (float)sy);
                stored.Draw(parent);
                Pictures.Set(key, 1, stored);
            };
        });
    }
}
