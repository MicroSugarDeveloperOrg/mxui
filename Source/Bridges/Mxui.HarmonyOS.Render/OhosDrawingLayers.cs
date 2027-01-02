using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

public sealed unsafe partial class OhosDrawingSnapshotBackend
{
    internal sealed partial class OhosDrawingContext
    {
        private sealed record Shadow(Shadow? Parent, int Depth, nint Canvas, nint Bitmap, int Width, int Height,
            Rect Bounds, Point Scale, double Sigma, double X, double Y, Color Color);
        private sealed record CpuLayer(CpuLayer? Parent, int Depth, nint Canvas, nint Bitmap, int Width, int Height,
            Rect Bounds, Point Scale, Func<byte[], int, int, double, byte[]> Process);
        private Shadow? _shadow;
        private CpuLayer? _cpuLayer;

        public bool SupportsBlendMode(DrawingBlendMode mode) => mode is >= DrawingBlendMode.SourceOver and <= DrawingBlendMode.Luminosity;

        internal static int Blend(DrawingBlendMode mode) => mode switch
        {
            DrawingBlendMode.Source => 1,
            DrawingBlendMode.Destination => 2,
            >= DrawingBlendMode.DestinationOver and <= DrawingBlendMode.Plus => (int)mode + 1,
            >= DrawingBlendMode.Screen and <= DrawingBlendMode.Luminosity => (int)mode + 2,
            _ => 3
        };

        public IDrawingState PushOpacity(double opacity) => Layer(opacity, DrawingBlendMode.SourceOver, null, 0, long.MaxValue);
        public IDrawingState PushOpacity(double opacity, Rect sourceBounds) => Layer(opacity, DrawingBlendMode.SourceOver, sourceBounds, 0, long.MaxValue);
        public IDrawingState PushBlendLayer(double opacity, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes)
            => Layer(opacity, blendMode, sourceBounds, 0, budgetBytes);
        public IDrawingState PushBlur(double sigma, long budgetBytes) => Layer(1, DrawingBlendMode.SourceOver, null, sigma, budgetBytes);
        public IDrawingState PushBlur(double sigma, long budgetBytes, Rect sourceBounds)
            => Layer(1, DrawingBlendMode.SourceOver, sourceBounds, sigma, budgetBytes);

        public DrawingPaintMask PushTextMask(TextLayout layout, Point origin, Rect bounds)
        {
            Check();
            ArgumentNullException.ThrowIfNull(layout);
            if (!NativeFinite(origin.X) || !NativeFinite(origin.Y))
                throw new ArgumentOutOfRangeException(nameof(origin));
            if (!NativeFinite(bounds.X) || !NativeFinite(bounds.Y) ||
                !NativeFinite(bounds.Width) || !NativeFinite(bounds.Height) ||
                !NativeFinite(bounds.Right) || !NativeFinite(bounds.Bottom) ||
                bounds.Width < 0 || bounds.Height < 0)
                throw new ArgumentOutOfRangeException(nameof(bounds));
            if (layout is AdvancedTextLayout) _ = GetCaretBounds(layout, 0);
            else _ = Native(layout);
            var paintLayer = Layer(1, DrawingBlendMode.SourceOver, bounds, 0, long.MaxValue);
            return new DrawingPaintMask(this, new TextMaskScope(this, paintLayer, layout, origin, bounds));
        }

        private static bool NativeFinite(double value)
            => double.IsFinite(value) && value <= float.MaxValue && value >= -float.MaxValue;

        private sealed class TextMaskScope(OhosDrawingContext owner, IDrawingState paintLayer, TextLayout layout, Point origin, Rect bounds) : IDrawingState
        {
            private OhosDrawingContext? _owner = owner;
            public void Dispose()
            {
                if (Interlocked.Exchange(ref _owner, null) is not { } owner) return;
                try
                {
                    if (!owner._disposed)
                    {
                        using (owner.Layer(1, DrawingBlendMode.DestinationIn, bounds, 0, long.MaxValue))
                            DrawingTextCoverage.Draw(owner, layout, origin);
                    }
                }
                finally { paintLayer.Dispose(); }
            }
        }

        private Rect ClipBounds()
        {
            nint rect = Require(CreateRect(default));
            try
            {
                Abi.OH_Drawing_CanvasGetLocalClipBounds(canvas, rect);
                double x = Abi.OH_Drawing_RectGetLeft(rect), y = Abi.OH_Drawing_RectGetTop(rect);
                return new Rect(x, y, Abi.OH_Drawing_RectGetRight(rect) - x, Abi.OH_Drawing_RectGetBottom(rect) - y);
            }
            finally { Abi.OH_Drawing_RectDestroy(rect); }
        }

        private IDrawingState Layer(double opacity, DrawingBlendMode mode, Rect? bounds, double sigma, long budget)
        {
            Check();
            if (!double.IsFinite(opacity) || opacity < 0 || opacity > 1) throw new ArgumentOutOfRangeException(nameof(opacity));
            if (sigma != 0) _ = new DrawingBlurEffect(sigma);
            if (budget != long.MaxValue) Measure(bounds ?? ClipBounds(), sigma, RasterScale, budget);
            nint brush = Require(Abi.OH_Drawing_BrushCreate()), rect = 0;
            try
            {
                if (bounds.HasValue) rect = Require(CreateRect(bounds.Value));
                Abi.OH_Drawing_BrushSetAlpha(brush, (byte)Math.Round(opacity * 255));
                Abi.OH_Drawing_BrushSetBlendMode(brush, Blend(mode));
                if (sigma > 0) Filter(brush, sigma, sigma, null);
                Abi.OH_Drawing_CanvasSaveLayer(canvas, rect, brush);
                PushStyle();
                _saveDepth++;
                return new StateScope(this);
            }
            finally
            {
                if (rect != 0) Abi.OH_Drawing_RectDestroy(rect);
                Abi.OH_Drawing_BrushDestroy(brush);
            }
        }

        private static nint Require(nint handle) => handle != 0 ? handle : throw new InvalidOperationException("OH_Drawing layer allocation failed.");

        internal static (int Width, int Height) Measure(Rect bounds, double sigma, Point scale, long budget)
        {
            int width = Math.Max(1, checked((int)Math.Ceiling(bounds.Width * scale.X)));
            int height = Math.Max(1, checked((int)Math.Ceiling(bounds.Height * scale.Y)));
            double bytes = 4 * (width + 2 * Math.Ceiling(3 * sigma * scale.X)) * (height + 2 * Math.Ceiling(3 * sigma * scale.Y));
            if (bytes > budget) throw new InvalidOperationException("HarmonyOS effect exceeds the layer budget.");
            return (width, height);
        }

        private static void Filter(nint brush, double sx, double sy, Color? color)
        {
            nint filter = Require(Abi.OH_Drawing_FilterCreate()), blur = 0, tint = 0;
            try
            {
                if (sx > 0 || sy > 0)
                {
                    blur = Require(Abi.OH_Drawing_ImageFilterCreateBlur((float)sx, (float)sy, 3, 0)); // DECAL
                    Abi.OH_Drawing_FilterSetImageFilter(filter, blur);
                }
                if (color.HasValue)
                {
                    tint = Require(Abi.OH_Drawing_ColorFilterCreateBlendMode(ToArgb(color.Value), 5)); // SRC_IN
                    Abi.OH_Drawing_FilterSetColorFilter(filter, tint);
                }
                Abi.OH_Drawing_BrushSetFilter(brush, filter);
            }
            finally
            {
                if (blur != 0) Abi.OH_Drawing_ImageFilterDestroy(blur);
                if (tint != 0) Abi.OH_Drawing_ColorFilterDestroy(tint);
                Abi.OH_Drawing_FilterDestroy(filter);
            }
        }

        public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY, Color color, long budgetBytes)
        {
            Check();
            return PushDropShadow(sigma, offsetX, offsetY, color, budgetBytes, ClipBounds());
        }

        public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY, Color color, long budgetBytes, Rect sourceBounds)
        {
            Check();
            _ = new DrawingDropShadowEffect(sigma, offsetX, offsetY, color);
            if (color.A == 0 || sourceBounds.IsEmpty) return Save();
            var (width, height) = Measure(sourceBounds, sigma, RasterScale, budgetBytes);
            nint bitmap = shadows?.Take(width, height) ?? 0, child = 0;
            try
            {
                if (bitmap == 0)
                {
                    bitmap = Require(Abi.OH_Drawing_BitmapCreate());
                    var format = new OhosDrawingBitmapFormat { ColorFormat = OhosColorFormat.Rgba8888, AlphaFormat = OhosAlphaFormat.Premul };
                    Abi.OH_Drawing_BitmapBuild(bitmap, (uint)width, (uint)height, (nint)(&format));
                    Require(Abi.OH_Drawing_BitmapGetPixels(bitmap));
                }
                child = Require(Abi.OH_Drawing_CanvasCreate());
                Abi.OH_Drawing_CanvasBind(child, bitmap);
                Abi.OH_Drawing_CanvasClear(child, 0);
                Abi.OH_Drawing_CanvasScale(child, (float)RasterScale.X, (float)RasterScale.Y);
                Abi.OH_Drawing_CanvasTranslate(child, (float)-sourceBounds.X, (float)-sourceBounds.Y);
                PushStyle();
                _shadow = new Shadow(_shadow, ++_saveDepth, canvas, bitmap, width, height, sourceBounds, RasterScale, sigma, offsetX, offsetY, color);
                canvas = child;
                return new StateScope(this);
            }
            catch
            {
                if (child != 0) Abi.OH_Drawing_CanvasDestroy(child);
                if (bitmap != 0) Abi.OH_Drawing_BitmapDestroy(bitmap);
                throw;
            }
        }

        public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
            Rect? sourceBounds, long budgetBytes)
        {
            Check();
            if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
                throw new ArgumentOutOfRangeException(nameof(interpolation));
            if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
            if (sourceBounds is Rect bounds) ValidateFiniteRect(bounds, nameof(sourceBounds));
            if (matrix.IsIdentity) return Save();
            return PushCpuLayer(sourceBounds, budgetBytes,
                (raw, width, height, _) => ApplyColorFilterPremul(raw, width, height,
                    img => DrawingColorFilterKernels.Apply(img, matrix, interpolation)));
        }

        public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
            Rect? sourceBounds, long budgetBytes)
        {
            Check();
            ArgumentNullException.ThrowIfNull(transfer);
            if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
                throw new ArgumentOutOfRangeException(nameof(interpolation));
            if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
            if (sourceBounds is Rect bounds) ValidateFiniteRect(bounds, nameof(sourceBounds));
            if (transfer.IsIdentity) return Save();
            return PushCpuLayer(sourceBounds, budgetBytes,
                (raw, width, height, _) => ApplyColorFilterPremul(raw, width, height,
                    img => DrawingColorFilterKernels.Apply(img, transfer, interpolation)));
        }

        public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? layerBounds, long budgetBytes)
        {
            Check();
            ArgumentNullException.ThrowIfNull(effect);
            if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
            if (layerBounds is Rect bounds) ValidateFiniteRect(bounds, nameof(layerBounds));
            return PushCpuLayer(layerBounds, budgetBytes,
                (raw, width, height, scale) => DrawingPixelEffects.Run(effect, raw, width, height, scale, bgra: false));
        }

        private IDrawingState PushCpuLayer(Rect? boundsArg, long budgetBytes, Func<byte[], int, int, double, byte[]> process)
        {
            Rect bounds = boundsArg ?? ClipBounds();
            if (bounds.IsEmpty) return Save();
            var (width, height) = Measure(bounds, 0, RasterScale, budgetBytes);
            nint bitmap = shadows?.Take(width, height) ?? 0, child = 0;
            try
            {
                if (bitmap == 0)
                {
                    bitmap = Require(Abi.OH_Drawing_BitmapCreate());
                    var format = new OhosDrawingBitmapFormat { ColorFormat = OhosColorFormat.Rgba8888, AlphaFormat = OhosAlphaFormat.Premul };
                    Abi.OH_Drawing_BitmapBuild(bitmap, (uint)width, (uint)height, (nint)(&format));
                    Require(Abi.OH_Drawing_BitmapGetPixels(bitmap));
                }
                child = Require(Abi.OH_Drawing_CanvasCreate());
                Abi.OH_Drawing_CanvasBind(child, bitmap);
                Abi.OH_Drawing_CanvasClear(child, 0);
                Abi.OH_Drawing_CanvasScale(child, (float)RasterScale.X, (float)RasterScale.Y);
                Abi.OH_Drawing_CanvasTranslate(child, (float)-bounds.X, (float)-bounds.Y);
                PushStyle();
                _cpuLayer = new CpuLayer(_cpuLayer, ++_saveDepth, canvas, bitmap, width, height, bounds, RasterScale, process);
                canvas = child;
                return new StateScope(this);
            }
            catch
            {
                if (child != 0) Abi.OH_Drawing_CanvasDestroy(child);
                if (bitmap != 0) Abi.OH_Drawing_BitmapDestroy(bitmap);
                throw;
            }
        }

        private void FinishCpuLayer(CpuLayer layer)
        {
            _cpuLayer = layer.Parent;
            Abi.OH_Drawing_CanvasDestroy(canvas);
            canvas = layer.Canvas;
            try
            {
                if (_disposed) return;
                nint pixelsPtr = Require(Abi.OH_Drawing_BitmapGetPixels(layer.Bitmap));
                int byteCount = checked(layer.Width * layer.Height * 4);
                var raw = new byte[byteCount];
                var nativeSpan = new Span<byte>((void*)pixelsPtr, byteCount);
                nativeSpan.CopyTo(raw);
                double scale = Math.Sqrt(layer.Scale.X * layer.Scale.Y);
                byte[] filtered = layer.Process(raw, layer.Width, layer.Height, scale);
                filtered.AsSpan(0, byteCount).CopyTo(nativeSpan);

                Abi.OH_Drawing_CanvasSave(canvas);
                try
                {
                    Abi.OH_Drawing_CanvasTranslate(canvas, (float)layer.Bounds.X, (float)layer.Bounds.Y);
                    Abi.OH_Drawing_CanvasScale(canvas, (float)(1 / layer.Scale.X), (float)(1 / layer.Scale.Y));
                    Abi.OH_Drawing_CanvasDrawBitmap(canvas, layer.Bitmap, 0, 0);
                }
                finally { Abi.OH_Drawing_CanvasRestore(canvas); }
            }
            finally
            {
                if (shadows == null || _disposed) Abi.OH_Drawing_BitmapDestroy(layer.Bitmap);
                else shadows.Return(layer.Bitmap, layer.Width, layer.Height);
            }
        }

        internal static byte[] ApplyColorMatrixPremul(byte[] premulRgba, int width, int height,
            DrawingColorMatrix matrix, DrawingColorInterpolation interpolation)
            => ApplyColorFilterPremul(premulRgba, width, height,
                img => DrawingColorFilterKernels.Apply(img, matrix, interpolation));

        internal static byte[] ApplyColorFilterPremul(byte[] premulRgba, int width, int height, Func<DrawingImage, DrawingImage> filter)
        {
            var straight = new byte[premulRgba.Length];
            for (int i = 0; i < premulRgba.Length; i += 4)
            {
                int a = premulRgba[i + 3];
                straight[i + 3] = (byte)a;
                if (a == 0) continue;
                if (a == 255)
                {
                    straight[i] = premulRgba[i];
                    straight[i + 1] = premulRgba[i + 1];
                    straight[i + 2] = premulRgba[i + 2];
                }
                else
                {
                    straight[i] = (byte)Math.Min(255, (premulRgba[i] * 255 + a / 2) / a);
                    straight[i + 1] = (byte)Math.Min(255, (premulRgba[i + 1] * 255 + a / 2) / a);
                    straight[i + 2] = (byte)Math.Min(255, (premulRgba[i + 2] * 255 + a / 2) / a);
                }
            }
            var filtered = filter(DrawingImage.FromOwnedRgba32(width, height, straight));
            var outStraight = filtered.PixelsForReadOnlyUse;
            var outPremul = new byte[outStraight.Length];
            for (int i = 0; i < outStraight.Length; i += 4)
            {
                int a = outStraight[i + 3];
                outPremul[i + 3] = (byte)a;
                if (a == 0) continue;
                if (a == 255)
                {
                    outPremul[i] = outStraight[i];
                    outPremul[i + 1] = outStraight[i + 1];
                    outPremul[i + 2] = outStraight[i + 2];
                }
                else
                {
                    outPremul[i] = (byte)((outStraight[i] * a + 127) / 255);
                    outPremul[i + 1] = (byte)((outStraight[i + 1] * a + 127) / 255);
                    outPremul[i + 2] = (byte)((outStraight[i + 2] * a + 127) / 255);
                }
            }
            return outPremul;
        }

        private void FinishShadow(Shadow shadow)
        {
            _shadow = shadow.Parent;
            Abi.OH_Drawing_CanvasDestroy(canvas);
            canvas = shadow.Canvas;
            nint brush = 0;
            try
            {
                if (_disposed) return;
                brush = Require(Abi.OH_Drawing_BrushCreate());
                Filter(brush, shadow.Sigma * shadow.Scale.X, shadow.Sigma * shadow.Scale.Y, shadow.Color);
                Abi.OH_Drawing_CanvasSave(canvas);
                try
                {
                    Abi.OH_Drawing_CanvasTranslate(canvas, (float)shadow.Bounds.X, (float)shadow.Bounds.Y);
                    Abi.OH_Drawing_CanvasScale(canvas, (float)(1 / shadow.Scale.X), (float)(1 / shadow.Scale.Y));
                    Abi.OH_Drawing_CanvasAttachBrush(canvas, brush);
                    try { Abi.OH_Drawing_CanvasDrawBitmap(canvas, shadow.Bitmap, (float)(shadow.X * shadow.Scale.X), (float)(shadow.Y * shadow.Scale.Y)); }
                    finally { Abi.OH_Drawing_CanvasDetachBrush(canvas); }
                    Abi.OH_Drawing_CanvasDrawBitmap(canvas, shadow.Bitmap, 0, 0);
                }
                finally { Abi.OH_Drawing_CanvasRestore(canvas); }
            }
            finally
            {
                if (brush != 0) Abi.OH_Drawing_BrushDestroy(brush);
                if (shadows == null || _disposed) Abi.OH_Drawing_BitmapDestroy(shadow.Bitmap);
                else shadows.Return(shadow.Bitmap, shadow.Width, shadow.Height);
            }
        }
    }
}
