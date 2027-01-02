using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

/// <summary>
/// Independent HarmonyOS <c>OH_Drawing</c> software bitmap capture for backdrop/liquid-glass snapshots.
/// Never acquires an XComponent surface or touches the active EGL context.
/// </summary>
public sealed unsafe partial class OhosDrawingSnapshotBackend(long maximumPixelBytes = 256L * 1024 * 1024)
    : DrawingSnapshotBackend(maximumPixelBytes)
{
    public override bool TryGetTextLayoutProvider(double pixelScale, out ITextLayoutProvider? provider)
    {
        base.TryGetTextLayoutProvider(pixelScale, out _);
        var owner = new OhosTextCache(detached: true);
        provider = new SnapshotLayoutProvider(request => OhosSoftwareTextLayout.Create(owner, request), OhosFonts.Coverage);
        return true;
    }

    protected override DrawingImage CaptureCore(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        int width = info.PixelWidth;
        int height = info.PixelHeight;
        nint bitmap = Abi.OH_Drawing_BitmapCreate();
        if (bitmap == 0)
            throw new InvalidOperationException("OH_Drawing_BitmapCreate failed for glass snapshot.");
        try
        {
            var format = new OhosDrawingBitmapFormat
            {
                ColorFormat = OhosColorFormat.Bgra8888,
                AlphaFormat = OhosAlphaFormat.Premul,
            };
            Abi.OH_Drawing_BitmapBuild(bitmap, (uint)width, (uint)height, (nint)(&format));

            nint canvas = Abi.OH_Drawing_CanvasCreate();
            if (canvas == 0)
                throw new InvalidOperationException("OH_Drawing_CanvasCreate failed for glass snapshot.");
            try
            {
                Abi.OH_Drawing_CanvasBind(canvas, bitmap);
                Abi.OH_Drawing_CanvasClear(canvas, 0);

                using (var context = new OhosDrawingContext(canvas, new OhosTextCache(), ownsText: true))
                {
                    context.SetScale(info);
                    painter(context);
                }

                nint pixelsPtr = Abi.OH_Drawing_BitmapGetPixels(bitmap);
                if (pixelsPtr == 0)
                    throw new InvalidOperationException("OH_Drawing_BitmapGetPixels returned null.");

                int byteCount = checked(width * height * 4);
                var pixels = new byte[byteCount];
                new ReadOnlySpan<byte>((void*)pixelsPtr, byteCount).CopyTo(pixels);
                return FromPremultipliedPixels(info, pixels, bgra: true);
            }
            finally
            {
                Abi.OH_Drawing_CanvasDestroy(canvas);
            }
        }
        finally
        {
            Abi.OH_Drawing_BitmapDestroy(bitmap);
        }
    }

    internal sealed partial class OhosDrawingContext(nint initialCanvas, OhosTextCache text, bool ownsText = false, OhosShadowPool? shadows = null) :
        IBoundedOpacityLayerDrawingContext,
        IBoundedRasterEffectLayerDrawingContext,
        IColorFilterLayerDrawingContext,
        IPixelEffectLayerDrawingContext,
        IBlendLayerDrawingContext,
        IDrawingRasterScaleContext,
        IEdgeModeDrawingContext,
        ITextOptionsDrawingContext,
        IImageSamplingDrawingContext,
        IImageBrushDrawingContext,
        IStyledStrokeDrawingContext,
        IRoundedRectangleClipDrawingContext,
        ITextDrawingContext,
        ITextStrokeDrawingContext,
        ITextMaskDrawingContext,
        IMultilineTextGeometryContext,
        IDrawingContext,
        IBrushDrawingContext,
        IRoundedRectangleDrawingContext,
        IPathClipDrawingContext,
        IProjectiveDrawingContext,
        IFontCoverage,
        IDisposable
    {
        private nint canvas = initialCanvas;
        private Point? _scale;
        private nint _matrix;
        public Point RasterScale
        {
            get
            {
                Check();
                if (_scale is { } value) return value;
                if (_matrix == 0) _matrix = Require(Abi.OH_Drawing_MatrixCreate());
                Abi.OH_Drawing_CanvasGetTotalMatrix(canvas, _matrix);
                float* m = stackalloc float[9];
                if (Abi.OH_Drawing_MatrixGetAll(_matrix, (nint)m) != 0) throw new InvalidOperationException("Cannot read canvas transform.");
                var scale = new Point(Math.Max(0.001, Math.Sqrt(m[0] * m[0] + m[3] * m[3])),
                    Math.Max(0.001, Math.Sqrt(m[1] * m[1] + m[4] * m[4])));
                _scale = scale;
                return scale;
            }
        }
        private nint _sampling, _nearest, _solid, _pen;
        private bool _scaled;
        internal void Prepare(RenderSurfaceInfo info, Rect? repair)
        {
            if (_scaled) return;
            SetScale(info);
            if (repair.HasValue)
            {
                nint clip = Require(CreateRect(repair.Value));
                try { Abi.OH_Drawing_CanvasClipRect(canvas, clip, ClipOpIntersect, 0); }
                finally { Abi.OH_Drawing_RectDestroy(clip); }
            }
            Abi.OH_Drawing_CanvasClear(canvas, 0);
        }

        internal void SetScale(RenderSurfaceInfo info)
        {
            if (_scaled) return;
            Abi.OH_Drawing_CanvasScale(canvas, (float)info.ScaleX, (float)info.ScaleY);
            _scale = new Point(info.ScaleX, info.ScaleY);
            _scaled = true;
        }

        public void DrawImage(DrawingImage image, Rect source, Rect destination)
            => DrawImage(image, source, destination, ImageSampling.Linear);

        public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling)
        {
            if (sampling is not (ImageSampling.Linear or ImageSampling.Nearest or ImageSampling.HighQuality))
                throw new ArgumentOutOfRangeException(nameof(sampling));
            Check();
            ArgumentNullException.ThrowIfNull(image);
            image.ValidateSourceRectangle(source);
            if (destination.IsEmpty || source.IsEmpty) return;
            fixed (byte* pixels = image.PixelsForReadOnlyUse)
                DrawPixels((nint)pixels, image.PixelWidth, image.PixelHeight, image.PixelWidth * 4,
                    IsOpaque(image) ? OhosAlphaFormat.Opaque : OhosAlphaFormat.Unpremul, source, destination, sampling == ImageSampling.Nearest);
        }

        // DrawingImage owns immutable pixels. Cache only the classification, never the pixel array.
        private sealed record AlphaInfo(bool Opaque);
        private static readonly AlphaInfo Solid = new(true), Transparent = new(false);
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DrawingImage, AlphaInfo> Alpha = new();
        internal static bool IsOpaque(DrawingImage image)
        {
            if (image.IsTransient || image.PixelsForReadOnlyUse.Length > 4 * 1024 * 1024)
                return false;
            return Alpha.GetValue(image, static item =>
            {
                var pixels = item.PixelsForReadOnlyUse;
                for (int i = 3; i < pixels.Length; i += 4)
                    if (pixels[i] != 255) return Transparent;
                return Solid;
            }).Opaque;
        }

        internal void DrawRaster(nint pixels, int width, int height, int stride)
        {
            var rect = new Rect(0, 0, width, height);
            Abi.OH_Drawing_CanvasClear(canvas, 0);
            DrawPixels(pixels, width, height, stride, OhosAlphaFormat.Premul, rect, rect);
        }

        private void DrawPixels(nint pixels, int width, int height, int stride, OhosAlphaFormat alpha,
            Rect source, Rect destination, bool nearest = false)
        {
            ref nint sampling = ref (nearest ? ref _nearest : ref _sampling);
            if (sampling == 0) sampling = Abi.OH_Drawing_SamplingOptionsCreate(nearest ? 0 : 1, 0);
            nint bitmap = OhosWindowBuffer.BindPixels(width, height, pixels, stride, alpha);
            nint src = 0, dst = 0;
            try
            {
                src = CreateRect(source);
                dst = CreateRect(destination);
                if (src == 0 || dst == 0 || sampling == 0) throw new InvalidOperationException("Cannot sample image.");
                Abi.OH_Drawing_CanvasDrawBitmapRect(canvas, bitmap, src, dst, sampling);
            }
            finally
            {
                if (src != 0) Abi.OH_Drawing_RectDestroy(src);
                if (dst != 0) Abi.OH_Drawing_RectDestroy(dst);
                Abi.OH_Drawing_BitmapDestroy(bitmap);
            }
        }

        public void DrawText(string value, Point origin, Color color, FontDescriptor? style = null)
        {
            Check();
            if (!string.IsNullOrEmpty(value) && color.A != 0)
                text.Paint(canvas, value, style ?? FontDescriptor.Default, AlignTextOrigin(origin), ToArgb(color), _textOptions);
        }

        public TextLayout CreateTextLayout(TextLayoutRequest request)
        {
            Check();
            return text.Create(request, text.Generation);
        }

        private OhosSoftwareTextLayout Native(TextLayout layout)
        {
            Check();
            return text.Validate(layout);
        }

        public void DrawTextLayout(TextLayout layout, Point origin, Color color)
        {
            Check();
            if (layout is AdvancedTextLayout advanced) advanced.Draw(this, origin, color);
            else Native(layout).Paint(canvas, AlignTextOrigin(origin), ToArgb(color), _textOptions);
        }

        public void StrokeTextLayout(TextLayout layout, Point origin, Color color, DrawingStrokeStyle style)
        {
            Check();
            ArgumentNullException.ThrowIfNull(layout);
            ArgumentNullException.ThrowIfNull(style);
            _ = DrawingTextStroke.Padding(style);
            if (!NativeFinite(origin.X) || !NativeFinite(origin.Y))
                throw new ArgumentOutOfRangeException(nameof(origin));
            if (layout is AdvancedTextLayout advanced)
            {
                advanced.Stroke(this, origin, color, style);
                return;
            }
            var native = Native(layout);
            if (color.A == 0 || style.Width <= 0) return;
            native.PaintStroke(canvas, AlignTextOrigin(origin), ToArgb(color), style, _textOptions);
        }

        public Rect GetCaretBounds(TextLayout layout, int position) => GetCaretBounds(layout, new TextCaretPosition(position));
        public int HitTestTextPosition(TextLayout layout, Point point) => HitTestText(layout, point).Position.TextPosition;
        public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position)
            => layout is AdvancedTextLayout a ? a.GetCaretBounds(this, position) : Native(layout).GetCaretBounds(text, text.Generation, position);
        public TextHitTestResult HitTestText(TextLayout layout, Point point)
            => layout is AdvancedTextLayout a ? a.HitTestText(this, point) : Native(layout).HitTestText(text, text.Generation, point);
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length)
            => layout is AdvancedTextLayout a ? a.GetTextRangeBounds(this, start, length) : Native(layout).GetTextRangeBounds(text, text.Generation, start, length);

        private const int ClipOpIntersect = 1;
        public FontLookupStatus GetGlyph(FontDescriptor face, int codePoint, out ushort glyphIndex)
        {
            Check();
            return OhosFonts.Coverage.GetGlyph(face, codePoint, out glyphIndex);
        }

        public FontLookupStatus MatchCharacter(FontDescriptor request, int codePoint, out FontMatch? match,
            System.Globalization.CultureInfo? culture = null)
        {
            Check();
            return OhosFonts.Coverage.MatchCharacter(request, codePoint, out match, culture);
        }

        private int _saveDepth;
        private bool _disposed;
        private EdgeMode _edgeMode;
        private DrawingTextOptions _textOptions;
        private readonly Stack<(EdgeMode EdgeMode, DrawingTextOptions TextOptions)> _savedStyles = new();

        internal EdgeMode CurrentEdgeMode => _edgeMode;
        internal DrawingTextOptions CurrentTextOptions => _textOptions;
        private byte ShapeAntiAlias => _edgeMode == EdgeMode.Aliased ? (byte)0 : (byte)1;

        public void SetEdgeMode(EdgeMode mode)
        {
            Check();
            if (mode is < EdgeMode.Unspecified or > EdgeMode.Aliased)
                throw new ArgumentOutOfRangeException(nameof(mode));
            _edgeMode = mode;
        }

        public void SetTextOptions(DrawingTextOptions options)
        {
            Check();
            options.Validate();
            _textOptions = options;
        }

        private Point AlignTextOrigin(Point origin)
        {
            if (_textOptions.Baseline != BaselinePixelAlignment.Aligned) return origin;
            var scaleY = RasterScale.Y;
            return new Point(origin.X, Math.Round(origin.Y * scaleY, MidpointRounding.AwayFromZero) / scaleY);
        }

        private void PushStyle() => _savedStyles.Push((_edgeMode, _textOptions));

        private void PopStyle()
        {
            if (_savedStyles.Count > 0)
                (_edgeMode, _textOptions) = _savedStyles.Pop();
        }

        private void Check() => ObjectDisposedException.ThrowIf(_disposed, this);

        public IDrawingState Save()
        {
            Check();
            Abi.OH_Drawing_CanvasSave(canvas);
            PushStyle();
            _saveDepth++;
            return new StateScope(this);
        }

        private void PopState()
        {
            if (_saveDepth <= 0) return;
            _scale = null;
            PopStyle();
            if (_shadow is { } shadow && shadow.Depth == _saveDepth)
            {
                _saveDepth--;
                FinishShadow(shadow);
                return;
            }
            if (_cpuLayer is { } cpuLayer && cpuLayer.Depth == _saveDepth)
            {
                _saveDepth--;
                FinishCpuLayer(cpuLayer);
                return;
            }
            _saveDepth--;
            Abi.OH_Drawing_CanvasRestore(canvas);
        }

        public void ConcatTransform(DrawingTransform transform)
        {
            Check();
            if (transform.IsIdentity) return;
            Concat([(float)transform.M11, (float)transform.M21, (float)transform.OffsetX,
                (float)transform.M12, (float)transform.M22, (float)transform.OffsetY, 0f, 0f, 1f]);
        }

        private void Concat(ReadOnlySpan<float> m)
        {
            if (_matrix == 0) _matrix = Require(Abi.OH_Drawing_MatrixCreate());
            _scale = null;
            Abi.OH_Drawing_MatrixSetMatrix(_matrix, m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8]);
            Abi.OH_Drawing_CanvasConcatMatrix(canvas, _matrix);
        }

        // The canvas draws under a perspective matrix itself. Text and shapes stay vectors and no layer is needed.
        public IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key)
        {
            Check();
            if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
            if (!transform.TryInvert(out _)) throw new ArgumentOutOfRangeException(nameof(transform), "An edge-on projection has no visible output.");
            var state = Save();
            // Effects inside are sized for the flat content, as if it were captured first.
            var scale = RasterScale;
            Concat(transform.ToNativeMatrixValues());
            _scale = scale;
            return state;
        }

        public bool TryClipRoundedRectangle(Rect bounds, CornerRadius corners)
        {
            Check();
            if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out double radius)) return false;
            nint rect = Require(CreateRect(bounds)), rounded = 0;
            try
            {
                rounded = Require(Abi.OH_Drawing_RoundRectCreate(rect, (float)radius, (float)radius));
                Abi.OH_Drawing_CanvasClipRoundRect(canvas, rounded, ClipOpIntersect, ShapeAntiAlias);
                return true;
            }
            finally
            {
                if (rounded != 0) Abi.OH_Drawing_RoundRectDestroy(rounded);
                Abi.OH_Drawing_RectDestroy(rect);
            }
        }

        public void ClipRectangle(Rect bounds)
        {
            Check();
            nint r = CreateRect(bounds);
            if (r == 0) return;
            try { Abi.OH_Drawing_CanvasClipRect(canvas, r, ClipOpIntersect, ShapeAntiAlias); }
            finally { Abi.OH_Drawing_RectDestroy(r); }
        }

        public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero)
        {
            Check();
            ArgumentNullException.ThrowIfNull(path);
            nint p = CreatePath(path, fillRule);
            if (p == 0) return;
            try { Abi.OH_Drawing_CanvasClipPath(canvas, p, ClipOpIntersect, ShapeAntiAlias); }
            finally { Abi.OH_Drawing_PathDestroy(p); }
        }

        public void FillRectangle(Rect bounds, Color color)
        {
            Check();
            if (bounds.IsEmpty || color.A == 0) return;
            DrawShape(bounds, color, false);
        }

        private void AttachSolid(Color color) => AttachSolid(ToArgb(color));

        private void AttachSolid(uint argb)
        {
            if (_solid == 0)
            {
                _solid = Abi.OH_Drawing_BrushCreate();
                if (_solid == 0) throw new InvalidOperationException("Cannot create brush.");
            }
            Abi.OH_Drawing_BrushSetAntiAlias(_solid, ShapeAntiAlias);
            Abi.OH_Drawing_BrushSetColor(_solid, argb);
            Abi.OH_Drawing_CanvasAttachBrush(canvas, _solid);
        }

        private void DrawShape(Rect bounds, Color color, bool oval)
        {
            nint rect = CreateRect(bounds);
            if (rect == 0) throw new InvalidOperationException("Cannot create rectangle.");
            try
            {
                AttachSolid(color);
                try
                {
                    if (oval) Abi.OH_Drawing_CanvasDrawOval(canvas, rect);
                    else Abi.OH_Drawing_CanvasDrawRect(canvas, rect);
                }
                finally { Abi.OH_Drawing_CanvasDetachBrush(canvas); }
            }
            finally { Abi.OH_Drawing_RectDestroy(rect); }
        }

        public void FillRectangle(Rect bounds, DrawingImageBrush brush)
        {
            Check();
            ArgumentNullException.ThrowIfNull(brush);
            ValidateFiniteRect(bounds, nameof(bounds));
            if (bounds.IsEmpty) return;
            var tiles = ValidateImageBrushTiles(brush, bounds, nameof(bounds));
            if (brush.Opacity <= 0) return;

            using var state = Save();
            ClipRectRaw(bounds, antiAlias: _edgeMode != EdgeMode.Aliased);
            using var opacity = brush.Opacity < 1
                ? Layer(brush.Opacity, DrawingBlendMode.SourceOver, bounds, 0, long.MaxValue)
                : null;
            DrawImageBrushTiles(brush, tiles);
        }

        public void FillPath(DrawingPath path, Rect brushBounds, DrawingImageBrush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
        {
            Check();
            DrawingPathValidation.Fill(path, fillRule);
            ArgumentNullException.ThrowIfNull(brush);
            ValidateFiniteRect(brushBounds, nameof(brushBounds));
            if (path.Commands.Count == 0 || brushBounds.IsEmpty) return;
            var tiles = ValidateImageBrushTiles(brush, brushBounds, nameof(brushBounds));
            if (brush.Opacity <= 0) return;

            nint nativePath = Require(CreatePath(path, fillRule));
            try
            {
                using var state = Save();
                Abi.OH_Drawing_CanvasClipPath(canvas, nativePath, ClipOpIntersect, ShapeAntiAlias);
                ClipRectRaw(brushBounds, antiAlias: _edgeMode != EdgeMode.Aliased);
                using var opacity = brush.Opacity < 1
                    ? Layer(brush.Opacity, DrawingBlendMode.SourceOver, brushBounds, 0, long.MaxValue)
                    : null;
                DrawImageBrushTiles(brush, tiles);
            }
            finally
            {
                Abi.OH_Drawing_PathDestroy(nativePath);
            }
        }

        private void ClipRectRaw(Rect bounds, bool antiAlias)
        {
            nint r = Require(CreateRect(bounds));
            try { Abi.OH_Drawing_CanvasClipRect(canvas, r, ClipOpIntersect, antiAlias ? (byte)1 : (byte)0); }
            finally { Abi.OH_Drawing_RectDestroy(r); }
        }

        private static void ValidateFiniteRect(Rect rect, string parameterName)
        {
            if (!NativeFinite(rect.X) || !NativeFinite(rect.Y) ||
                !NativeFinite(rect.Width) || !NativeFinite(rect.Height) ||
                !NativeFinite(rect.Right) || !NativeFinite(rect.Bottom) ||
                rect.Width < 0 || rect.Height < 0)
                throw new ArgumentOutOfRangeException(parameterName);
        }

        private static IEnumerable<DrawingImageBrushTile> ValidateImageBrushTiles(
            DrawingImageBrush brush, Rect bounds, string boundsParameterName)
        {
            ValidateFiniteRect(brush.Source, nameof(brush));
            if ((float)brush.Source.Width <= 0 || (float)brush.Source.Height <= 0)
                throw new ArgumentOutOfRangeException(nameof(brush),
                    "The non-empty image rectangle cannot be represented by OH_Drawing.");
            var tiles = DrawingImageBrushProjection.EnumerateTiles(brush, bounds);
            foreach (var tile in tiles)
            {
                ValidateFiniteRect(tile.Destination, boundsParameterName);
                if ((float)tile.Destination.Width <= 0 || (float)tile.Destination.Height <= 0)
                    throw new ArgumentOutOfRangeException(boundsParameterName,
                        "The non-empty image rectangle cannot be represented by OH_Drawing.");
                double scaleX = tile.Destination.Width / tile.Source.Width;
                double scaleY = tile.Destination.Height / tile.Source.Height;
                if (!NativeFinite(scaleX) || (float)scaleX <= 0 ||
                    !NativeFinite(scaleY) || (float)scaleY <= 0 ||
                    !NativeFinite(tile.Destination.X - tile.Source.X * (float)scaleX) ||
                    !NativeFinite(tile.Destination.Y - tile.Source.Y * (float)scaleY))
                    throw new ArgumentOutOfRangeException(boundsParameterName,
                        "The source-to-destination image transform is outside the supported numeric range.");
            }
            return tiles;
        }

        private void DrawImageBrushTiles(DrawingImageBrush brush, IEnumerable<DrawingImageBrushTile> tiles)
        {
            bool nearest = brush.Sampling == ImageSampling.Nearest;
            ref nint sampling = ref (nearest ? ref _nearest : ref _sampling);
            if (sampling == 0) sampling = Require(Abi.OH_Drawing_SamplingOptionsCreate(nearest ? 0 : 1, 0));

            var image = brush.Image;
            var alpha = IsOpaque(image) ? OhosAlphaFormat.Opaque : OhosAlphaFormat.Unpremul;
            nint src = Require(CreateRect(brush.Source));
            try
            {
                fixed (byte* pixels = image.PixelsForReadOnlyUse)
                {
                    nint bitmap = OhosWindowBuffer.BindPixels(
                        image.PixelWidth, image.PixelHeight, (nint)pixels, image.PixelWidth * 4, alpha);
                    try
                    {
                        bool singleUnflipped = brush.TileModeX == DrawingImageTileMode.None &&
                                               brush.TileModeY == DrawingImageTileMode.None;
                        foreach (var tile in tiles)
                        {
                            if (singleUnflipped && !tile.FlipX && !tile.FlipY)
                            {
                                nint dst = Require(CreateRect(tile.Destination));
                                try { Abi.OH_Drawing_CanvasDrawBitmapRect(canvas, bitmap, src, dst, sampling); }
                                finally { Abi.OH_Drawing_RectDestroy(dst); }
                                continue;
                            }

                            Abi.OH_Drawing_CanvasSave(canvas);
                            try
                            {
                                // Internal tile boundaries are sampling partitions; keep them non-antialiased to avoid seams.
                                ClipRectRaw(tile.Destination, antiAlias: false);
                                if (tile.FlipX || tile.FlipY)
                                {
                                    Abi.OH_Drawing_CanvasTranslate(
                                        canvas,
                                        (float)(tile.Destination.X + (tile.FlipX ? tile.Destination.Width : 0)),
                                        (float)(tile.Destination.Y + (tile.FlipY ? tile.Destination.Height : 0)));
                                    Abi.OH_Drawing_CanvasScale(canvas, tile.FlipX ? -1f : 1f, tile.FlipY ? -1f : 1f);
                                    nint localDst = Require(CreateRect(new Rect(0, 0, tile.Destination.Width, tile.Destination.Height)));
                                    try { Abi.OH_Drawing_CanvasDrawBitmapRect(canvas, bitmap, src, localDst, sampling); }
                                    finally { Abi.OH_Drawing_RectDestroy(localDst); }
                                }
                                else
                                {
                                    nint dst = Require(CreateRect(tile.Destination));
                                    try { Abi.OH_Drawing_CanvasDrawBitmapRect(canvas, bitmap, src, dst, sampling); }
                                    finally { Abi.OH_Drawing_RectDestroy(dst); }
                                }
                            }
                            finally
                            {
                                Abi.OH_Drawing_CanvasRestore(canvas);
                            }
                        }
                    }
                    finally
                    {
                        Abi.OH_Drawing_BitmapDestroy(bitmap);
                    }
                }
            }
            finally
            {
                Abi.OH_Drawing_RectDestroy(src);
            }
        }

        public void FillRectangle(Rect bounds, Brush brush)
        {
            Check();
            ArgumentNullException.ThrowIfNull(brush);
            if (bounds.IsEmpty) return;
            if (brush is SolidColorBrush solid)
            {
                FillRectangle(bounds, solid.Color);
                return;
            }
            nint shader = CreateShader(bounds, brush);
            if (shader == 0) return;
            try
            {
                nint rect = Require(CreateRect(bounds));
                try
                {
                    AttachGradient(shader);
                    try { Abi.OH_Drawing_CanvasDrawRect(canvas, rect); }
                    finally { Abi.OH_Drawing_CanvasDetachBrush(canvas); }
                }
                finally { Abi.OH_Drawing_RectDestroy(rect); }
            }
            finally { Abi.OH_Drawing_ShaderEffectDestroy(shader); }
        }

        public void FillEllipse(Rect bounds, Color color)
        {
            Check();
            if (bounds.IsEmpty || color.A == 0) return;
            DrawShape(bounds, color, true);
        }

        private void AttachPen(Color color, double width)
        {
            if (_pen == 0)
            {
                _pen = Abi.OH_Drawing_PenCreate();
                if (_pen == 0) throw new InvalidOperationException("Cannot create pen.");
            }
            Abi.OH_Drawing_PenSetAntiAlias(_pen, ShapeAntiAlias);
            Abi.OH_Drawing_PenSetColor(_pen, ToArgb(color));
            Abi.OH_Drawing_PenSetWidth(_pen, (float)width);
            Abi.OH_Drawing_CanvasAttachPen(canvas, _pen);
        }

        public void DrawLine(Point start, Point end, Color color, double width = 1)
        {
            Check();
            if (width <= 0 || color.A == 0) return;
            AttachPen(color, width);
            try { Abi.OH_Drawing_CanvasDrawLine(canvas, (float)start.X, (float)start.Y, (float)end.X, (float)end.Y); }
            finally { Abi.OH_Drawing_CanvasDetachPen(canvas); }
        }

        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero)
        {
            Check();
            ArgumentNullException.ThrowIfNull(path);
            if (color.A == 0) return;
            nint p = CreatePath(path, fillRule);
            if (p == 0) return;
            try
            {
                AttachSolid(color);
                try { Abi.OH_Drawing_CanvasDrawPath(canvas, p); }
                finally { Abi.OH_Drawing_CanvasDetachBrush(canvas); }
            }
            finally { Abi.OH_Drawing_PathDestroy(p); }
        }

        public void FillPath(DrawingPath path, Rect brushBounds, Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
        {
            Check();
            ArgumentNullException.ThrowIfNull(path);
            ArgumentNullException.ThrowIfNull(brush);
            if (brush is SolidColorBrush solid)
            {
                FillPath(path, solid.Color, fillRule);
                return;
            }
            nint shader = CreateShader(brushBounds, brush);
            if (shader == 0) return;
            try
            {
                nint p = CreatePath(path, fillRule);
                if (p == 0) return;
                try
                {
                    AttachGradient(shader);
                    try { Abi.OH_Drawing_CanvasDrawPath(canvas, p); }
                    finally { Abi.OH_Drawing_CanvasDetachBrush(canvas); }
                }
                finally { Abi.OH_Drawing_PathDestroy(p); }
            }
            finally { Abi.OH_Drawing_ShaderEffectDestroy(shader); }
        }

        public void StrokePath(DrawingPath path, Color color, DrawingStrokeStyle style)
        {
            Check();
            ArgumentNullException.ThrowIfNull(path);
            ArgumentNullException.ThrowIfNull(style);
            if (color.A == 0 || style.Width <= 0) return;
            nint p = Require(CreatePath(path, DrawingFillRule.NonZero)), pen = 0, effect = 0;
            try
            {
                pen = Require(Abi.OH_Drawing_PenCreate());
                Abi.OH_Drawing_PenSetAntiAlias(pen, ShapeAntiAlias);
                Abi.OH_Drawing_PenSetWidth(pen, (float)style.Width);
                Abi.OH_Drawing_PenSetColor(pen, ToArgb(color));
                Abi.OH_Drawing_PenSetCap(pen, style.Cap switch { DrawingLineCap.Square => 1, DrawingLineCap.Round => 2, _ => 0 });
                Abi.OH_Drawing_PenSetJoin(pen, style.Join switch { DrawingLineJoin.Round => 1, DrawingLineJoin.Bevel => 2, _ => 0 });
                Abi.OH_Drawing_PenSetMiterLimit(pen, (float)style.MiterLimit);
                int count = style.DashPattern.Count;
                if (count > 0)
                {
                    Span<float> pattern = count <= 64 ? stackalloc float[count] : new float[count];
                    for (int i = 0; i < count; i++) pattern[i] = (float)style.DashPattern[i];
                    fixed (float* values = pattern)
                        effect = Require(Abi.OH_Drawing_CreateDashPathEffect((nint)values, count, (float)style.DashOffset));
                    Abi.OH_Drawing_PenSetPathEffect(pen, effect);
                }
                Abi.OH_Drawing_CanvasAttachPen(canvas, pen);
                try { Abi.OH_Drawing_CanvasDrawPath(canvas, p); }
                finally { Abi.OH_Drawing_CanvasDetachPen(canvas); }
            }
            finally
            {
                if (effect != 0) Abi.OH_Drawing_PathEffectDestroy(effect);
                if (pen != 0) Abi.OH_Drawing_PenDestroy(pen);
                Abi.OH_Drawing_PathDestroy(p);
            }
        }

        public void StrokePath(IDrawingPath path, Color color, double width = 1)
        {
            Check();
            ArgumentNullException.ThrowIfNull(path);
            if (width <= 0 || color.A == 0) return;
            nint p = CreatePath(path, DrawingFillRule.NonZero);
            if (p == 0) return;
            try
            {
                AttachPen(color, width);
                try { Abi.OH_Drawing_CanvasDrawPath(canvas, p); }
                finally { Abi.OH_Drawing_CanvasDetachPen(canvas); }
            }
            finally { Abi.OH_Drawing_PathDestroy(p); }
        }

        public bool TryFillRoundedRectangle(Rect bounds, CornerRadius corners, Brush brush)
        {
            Check();
            if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out double radius))
                return false;
            if (bounds.IsEmpty) return true;
            nint shader = 0;
            uint argb = 0xFFFFFFFFu;
            if (brush is SolidColorBrush solid)
            {
                if (solid.Color.A == 0) return true;
                argb = ToArgb(solid.Color);
            }
            else
            {
                shader = CreateShader(bounds, brush);
                if (shader == 0) return false;
            }
            try
            {
                nint r = CreateRect(bounds);
                if (r == 0) return false;
                try
                {
                    nint rr = Abi.OH_Drawing_RoundRectCreate(r, (float)radius, (float)radius);
                    if (rr == 0) return false;
                    try
                    {
                        if (shader == 0) AttachSolid(argb);
                        else AttachGradient(shader);
                        try { Abi.OH_Drawing_CanvasDrawRoundRect(canvas, rr); }
                        finally { Abi.OH_Drawing_CanvasDetachBrush(canvas); }
                        return true;
                    }
                    finally { Abi.OH_Drawing_RoundRectDestroy(rr); }
                }
                finally { Abi.OH_Drawing_RectDestroy(r); }
            }
            finally
            {
                if (shader != 0) Abi.OH_Drawing_ShaderEffectDestroy(shader);
            }
        }

        public bool TryStrokeRoundedRectangle(Rect bounds, CornerRadius corners, Color color, double width)
        {
            Check();
            if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out double radius))
                return false;
            if (bounds.IsEmpty || width <= 0 || color.A == 0) return true;
            nint r = CreateRect(bounds);
            if (r == 0) return false;
            try
            {
                nint rr = Abi.OH_Drawing_RoundRectCreate(r, (float)radius, (float)radius);
                if (rr == 0) return false;
                try
                {
                    AttachPen(color, width);
                    try { Abi.OH_Drawing_CanvasDrawRoundRect(canvas, rr); }
                    finally { Abi.OH_Drawing_CanvasDetachPen(canvas); }
                    return true;
                }
                finally { Abi.OH_Drawing_RoundRectDestroy(rr); }
            }
            finally { Abi.OH_Drawing_RectDestroy(r); }
        }

        private static nint CreateRect(Rect r)
            => Abi.OH_Drawing_RectCreate((float)r.X, (float)r.Y, (float)(r.X + r.Width), (float)(r.Y + r.Height));

        private static nint CreatePath(IDrawingPath path, DrawingFillRule fillRule)
        {
            nint native = Abi.OH_Drawing_PathCreate();
            if (native == 0) return 0;
            Abi.OH_Drawing_PathSetFillType(native, fillRule == DrawingFillRule.EvenOdd ? 1 : 0);
            foreach (var cmd in path.Commands)
            {
                switch (cmd.Kind)
                {
                    case DrawingPathCommandKind.MoveTo:
                        Abi.OH_Drawing_PathMoveTo(native, (float)cmd.P1.X, (float)cmd.P1.Y);
                        break;
                    case DrawingPathCommandKind.LineTo:
                        Abi.OH_Drawing_PathLineTo(native, (float)cmd.P1.X, (float)cmd.P1.Y);
                        break;
                    case DrawingPathCommandKind.CubicTo:
                        Abi.OH_Drawing_PathCubicTo(
                            native,
                            (float)cmd.P1.X, (float)cmd.P1.Y,
                            (float)cmd.P2.X, (float)cmd.P2.Y,
                            (float)cmd.P3.X, (float)cmd.P3.Y);
                        break;
                    case DrawingPathCommandKind.Close:
                        Abi.OH_Drawing_PathClose(native);
                        break;
                }
            }
            return native;
        }

        private static nint CreateShader(Rect bounds, Brush brush)
        {
            if (brush is LinearGradientBrush linear && linear.GradientStops.Count >= 2)
            {
                var proj = LinearGradientAxis.Resolve(bounds, linear);
                int count = linear.GradientStops.Count;
                Span<uint> colors = count <= 64 ? stackalloc uint[count] : new uint[count];
                Span<float> offsets = count <= 64 ? stackalloc float[count] : new float[count];
                for (int i = 0; i < count; i++)
                {
                    colors[i] = ToArgb(linear.GradientStops[i].Color);
                    offsets[i] = (float)linear.GradientStops[i].Offset;
                }
                nint start = Abi.OH_Drawing_PointCreate((float)proj.Start.X, (float)proj.Start.Y);
                nint end = Abi.OH_Drawing_PointCreate((float)proj.End.X, (float)proj.End.Y);
                try
                {
                    if (start == 0 || end == 0) return 0;
                    fixed (uint* cPtr = colors)
                    fixed (float* oPtr = offsets)
                    {
                        return Abi.OH_Drawing_ShaderEffectCreateLinearGradient(
                            start, end, (nint)cPtr, (nint)oPtr, (uint)count, ToTileMode(linear.SpreadMethod));
                    }
                }
                finally
                {
                    if (start != 0) Abi.OH_Drawing_PointDestroy(start);
                    if (end != 0) Abi.OH_Drawing_PointDestroy(end);
                }
            }
            if (brush is RadialGradientBrush radial && radial.GradientStops.Count >= 2)
            {
                var proj = RadialGradientProjection.Project(radial, new Size(bounds.Width, bounds.Height));
                int count = proj.GradientStops.Count;
                Span<uint> colors = count <= 64 ? stackalloc uint[count] : new uint[count];
                Span<float> offsets = count <= 64 ? stackalloc float[count] : new float[count];
                for (int i = 0; i < count; i++)
                {
                    colors[i] = ToArgb(proj.GradientStops[i].Color);
                    offsets[i] = (float)proj.GradientStops[i].Offset;
                }
                float radius = (float)Math.Max(0.001, Math.Max(proj.RadiusXPx, proj.RadiusYPx));
                nint center = Abi.OH_Drawing_PointCreate((float)(bounds.X + proj.CenterPx.X), (float)(bounds.Y + proj.CenterPx.Y));
                try
                {
                    if (center == 0) return 0;
                    fixed (uint* cPtr = colors)
                    fixed (float* oPtr = offsets)
                    {
                        return Abi.OH_Drawing_ShaderEffectCreateRadialGradient(
                            center, radius, (nint)cPtr, (nint)oPtr, (uint)count, ToTileMode(radial.SpreadMethod));
                    }
                }
                finally
                {
                    if (center != 0) Abi.OH_Drawing_PointDestroy(center);
                }
            }
            return 0;
        }

        private static int ToTileMode(GradientSpreadMethod spread) => spread switch
        {
            GradientSpreadMethod.Repeat => 1,
            GradientSpreadMethod.Reflect => 2,
            _ => 0,
        };

        private nint _gradient;

        private void AttachGradient(nint shader)
        {
            if (_gradient == 0)
            {
                _gradient = Require(Abi.OH_Drawing_BrushCreate());
                Abi.OH_Drawing_BrushSetColor(_gradient, 0xffffffff);
            }
            Abi.OH_Drawing_BrushSetAntiAlias(_gradient, ShapeAntiAlias);
            Abi.OH_Drawing_BrushSetShaderEffect(_gradient, shader);
            Abi.OH_Drawing_CanvasAttachBrush(canvas, _gradient);
        }

        private static uint ToArgb(Color c)
            => ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            while (_saveDepth > 0) PopState();
            if (ownsText) text.Clear();
            if (_matrix != 0) Abi.OH_Drawing_MatrixDestroy(_matrix);
            if (_nearest != 0) Abi.OH_Drawing_SamplingOptionsDestroy(_nearest);
            if (_sampling != 0) Abi.OH_Drawing_SamplingOptionsDestroy(_sampling);
            if (_gradient != 0) Abi.OH_Drawing_BrushDestroy(_gradient);
            if (_solid != 0) Abi.OH_Drawing_BrushDestroy(_solid);
            if (_pen != 0) Abi.OH_Drawing_PenDestroy(_pen);
        }

        private sealed class StateScope(OhosDrawingContext owner) : IDrawingState
        {
            private OhosDrawingContext? _owner = owner;
            public void Dispose() => Interlocked.Exchange(ref _owner, null)?.PopState();
        }
    }
}
