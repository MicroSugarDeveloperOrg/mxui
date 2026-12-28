using ImageSampling = MicroSugar.Mxui.Media.ImageSampling;
using MicroSugar.Mxui.Typography;
using global::Android.Graphics;
using global::Android.OS;
using global::Android.Views;
using MicroSugar.Mxui.Rendering;
using DrawingBrush = MicroSugar.Mxui.Media.Brush;
using DrawingColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.Android.Rendering;

/// <summary>One software target or explicit hardware canvas lock. Does not own the holder/surface.</summary>
internal sealed partial class AndroidDrawingSession : IDrawingSession, IDrawingSessionDamage, IPathClipDrawingContext, IStyledStrokeDrawingContext, IImageSamplingDrawingContext, IEdgeModeDrawingContext, ITextOptionsDrawingContext, IImageBrushDrawingContext, ITextDrawingContext, ITextStrokeDrawingContext, IMultilineTextGeometryContext, IBrushDrawingContext, IPixelEffectLayerDrawingContext, IColorFilterLayerDrawingContext, IOpacityLayerDrawingContext, IBoundedRasterEffectLayerDrawingContext, IElementKeyedRasterEffectLayerDrawingContext, IRoundedRectangleDrawingContext, ITextMaskDrawingContext
{
    public Rect? RepaintBounds { get; }
    private readonly ISurfaceHolder? _holder;
    private readonly Surface? _hardwareSurface;
    private RenderNode? _recordingNode;
    private bool _abortRecording;
    internal bool IsAborted => _abortRecording;
    private readonly Action _onDisposed;
    private readonly Paint _paint;
    private readonly object _layoutOwner;
    private readonly long _generation;
    private readonly int _pixelWidth, _pixelHeight;
    private readonly double _scaleX, _scaleY;
    private static readonly DrawingStrokeStyle UnitStroke = new();
    private readonly DrawingRasterEffectCache _effectCache;
    private readonly AndroidEffectBitmapCache _effectBitmaps;
    private readonly DrawingKeyedEffectCache? _keyedEffects;
    private readonly bool _ownsEffectBitmaps;
    private global::Android.Graphics.Canvas? _canvas;
    private global::Android.Graphics.Canvas? _lockedCanvas;
    private int _saveCount;
    private bool _saved, _disposed;
    private readonly DrawingStateStack _states;
    // Surface Canvas starts in pixel coordinates; keep its affine transform alongside Save/Restore.
    private DrawingTransform _currentTransform = DrawingTransform.Identity;
    private readonly Dictionary<DrawingImage, Bitmap> _images = new();
    // 宿主级图片上传缓存（与 _effectBitmaps 同型）：session 每帧新建，session 级缓存
    // 等于每帧把每张 DrawingImage 重新 ARGB 转换 + SetPixels 重传一遍。为 null 时
    // （兼容构造）退回 session 级 _images 字典，帧末随 session 释放。
    private readonly AndroidEffectBitmapCache? _imageBitmaps;
    public IDrawingContext Context { get { CheckAccess(); return this; } }

    public AndroidDrawingSession(ISurfaceHolder holder, RenderSurfaceInfo info, Action onDisposed)
        : this(holder, info, new object(), onDisposed, new DrawingRasterEffectCache(), new AndroidEffectBitmapCache(), true) { }

    internal AndroidDrawingSession(ISurfaceHolder holder, RenderSurfaceInfo info, object layoutOwner, Action onDisposed)
        : this(holder, info, layoutOwner, onDisposed, new DrawingRasterEffectCache(), new AndroidEffectBitmapCache(), true) { }

    internal AndroidDrawingSession(ISurfaceHolder? holder, RenderSurfaceInfo info, object layoutOwner,
        Action onDisposed, DrawingRasterEffectCache effectCache, AndroidEffectBitmapCache effectBitmaps,
        bool ownsEffectBitmaps = false, Rect? damage = null, bool transparentOverlay = false,
        AndroidEffectBitmapCache? imageBitmaps = null, DrawingKeyedEffectCache? keyedEffects = null, Bitmap? bitmapTarget = null,
        bool hardwareDrawing = false)
    {
        _holder = holder;
        _layoutOwner = layoutOwner;
        _generation = info.Generation;
        _onDisposed = onDisposed;
        _effectCache = effectCache;
        _effectBitmaps = effectBitmaps;
        _ownsEffectBitmaps = ownsEffectBitmaps;
        _keyedEffects = keyedEffects;
        _imageBitmaps = imageBitmaps;
        _states = new DrawingStateStack(CheckAccess);
        _paint = new Paint(PaintFlags.AntiAlias);
        try
        {
            if (hardwareDrawing && bitmapTarget is not null)
                throw new ArgumentException("Hardware drawing cannot target a software bitmap.", nameof(bitmapTarget));
            if (hardwareDrawing && !OperatingSystem.IsAndroidVersionAtLeast(23))
                throw new PlatformNotSupportedException("Hardware Canvas requires Android API 23.");
            // Hardware buffers are NOT retained between locks. GpuDrawingRenderer disables
            // scene damage culling too, so every frame covers the entire surface.
            if (hardwareDrawing) damage = null;
            // 脏区锁不再局限于透明 overlay（阶段三）：不透明模式同样使用 —— SurfaceView
            // 双缓冲在脏区外保留上一帧内容，与 overlay 模式依赖的是同一份保证；场景侧
            // 由 RenderFrame.Damage 剔除（SceneCuller）+ 本裁剪保证只写脏区。
            using var dirty = ToPhysicalDamage(damage, info);
            _hardwareSurface = hardwareDrawing ? holder!.Surface : null;
            using (RenderPerformanceDiagnostics.Begin(bitmapTarget is null ? "Android.Canvas.Lock" : "Android.Canvas.Target", hardwareDrawing ? "hardware" :
                bitmapTarget is not null ? "bitmap" : dirty is null ? "software.full" : "software.partial"))
            _canvas = _lockedCanvas = (hardwareDrawing && OperatingSystem.IsAndroidVersionAtLeast(29)
                ? BeginGpuRecording(info.PixelWidth, info.PixelHeight) : hardwareDrawing ? _hardwareSurface!.LockHardwareCanvas() :
                bitmapTarget is not null ? new global::Android.Graphics.Canvas(bitmapTarget) :
                dirty is null ? holder!.LockCanvas() : holder!.LockCanvas(dirty))
                ?? throw new InvalidOperationException("Android surface cannot be locked for drawing.");
            if (hardwareDrawing && !_canvas.IsHardwareAccelerated)
                throw new NotSupportedException("The surface did not provide a hardware accelerated Canvas.");
            if (info.LogicalSize.Width <= 0 || info.LogicalSize.Height <= 0 || _canvas.Width <= 0 || _canvas.Height <= 0)
                throw new InvalidOperationException("Cannot draw a zero-sized Android surface.");
            if (dirty is not null)
            {
                // 物理坐标裁剪：后续场景重放（即使含全画布背景填充）只落进脏区。
                _canvas.ClipRect(dirty.Left, dirty.Top, dirty.Right, dirty.Bottom);
            }
            // Clip before clearing retained bitmaps, as well as native dirty locks:
            // transparent overlays must preserve pixels outside the repaired region.
            if (transparentOverlay || hardwareDrawing)
                _canvas.DrawColor(global::Android.Graphics.Color.Transparent, PorterDuff.Mode.Clear!);
            _saveCount = _canvas.Save();
            _saved = true;
            // The actual locked buffer can differ from the View's layout/density estimate.
            var scaleX = Finite(_canvas.Width / info.LogicalSize.Width);
            var scaleY = Finite(_canvas.Height / info.LogicalSize.Height);
            if (scaleX <= 0 || scaleY <= 0) throw new InvalidOperationException("Invalid Android canvas scale.");
            _pixelWidth = _canvas.Width; _pixelHeight = _canvas.Height;
            _scaleX = scaleX; _scaleY = scaleY;
            // LockCanvas may expand its in/out dirty rectangle to repair a recycled buffer.
            // The scene must replay that expanded region as well as clipping the native Canvas.
            if (!hardwareDrawing && dirty is not null)
                RepaintBounds = new Rect(dirty.Left / (double)scaleX, dirty.Top / (double)scaleY,
                    dirty.Width() / (double)scaleX, dirty.Height() / (double)scaleY);
            else if (bitmapTarget is not null && damage is null)
                RepaintBounds = new Rect(0, 0, info.LogicalSize.Width, info.LogicalSize.Height);
            _canvas.Scale(scaleX, scaleY);
            _currentTransform = DrawingTransform.Scaling(scaleX, scaleY);
            _canvas.ClipRect(0, 0, Finite(info.LogicalSize.Width), Finite(info.LogicalSize.Height));
        }
        catch (Exception error)
        {
            _abortRecording = true;
            DrawingSessionCleanup.Rollback(error, ReleaseCanvas,
                () => { if (_ownsEffectBitmaps) _effectBitmaps.Dispose(); }, _paint.Dispose);
            throw;
        }
    }

    internal static global::Android.Graphics.Rect? ToPhysicalDamage(Rect? damage, RenderSurfaceInfo info)
    {
        if (damage is not Rect region || info.PixelWidth <= 0 || info.PixelHeight <= 0 ||
            !double.IsFinite(info.ScaleX) || !double.IsFinite(info.ScaleY) ||
            info.ScaleX <= 0 || info.ScaleY <= 0 ||
            !double.IsFinite(region.Left) || !double.IsFinite(region.Top) ||
            !double.IsFinite(region.Right) || !double.IsFinite(region.Bottom)) return null;
        // Expand one pixel for scale/rounding disagreement between layout and the native buffer.
        var left = (int)Math.Clamp(Math.Floor(region.Left * info.ScaleX) - 1, 0, info.PixelWidth);
        var top = (int)Math.Clamp(Math.Floor(region.Top * info.ScaleY) - 1, 0, info.PixelHeight);
        var right = (int)Math.Clamp(Math.Ceiling(region.Right * info.ScaleX) + 1, 0, info.PixelWidth);
        var bottom = (int)Math.Clamp(Math.Ceiling(region.Bottom * info.ScaleY) + 1, 0, info.PixelHeight);
        return right > left && bottom > top
            ? new global::Android.Graphics.Rect(left, top, right, bottom) : null;
    }

    private bool _antialias = true;
    private MicroSugar.Mxui.Media.DrawingTextOptions _textOptions;
    /// <summary>Standard TextOptions for later text draws (paint antialias, subpixel positioning, hinting); saved with the state.</summary>
    public void SetTextOptions(MicroSugar.Mxui.Media.DrawingTextOptions options) { options.Validate(); _textOptions = options; }
    /// <summary>Standard EdgeMode for later shape paints; saved with the drawing state.</summary>
    public void SetEdgeMode(MicroSugar.Mxui.Media.EdgeMode mode)
    {
        if (mode is < MicroSugar.Mxui.Media.EdgeMode.Unspecified or > MicroSugar.Mxui.Media.EdgeMode.Aliased) throw new ArgumentOutOfRangeException(nameof(mode));
        _antialias = mode != MicroSugar.Mxui.Media.EdgeMode.Aliased;
    }
    public IDrawingState Save() => _states.Save(this, static session =>
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Android.Canvas.Save", nameof(AndroidDrawingSession));
        var transform = session._currentTransform;
        return (Count: session._canvas!.Save(), Transform: transform, Antialias: session._antialias, Text: session._textOptions);
    }, static (session, state) =>
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Android.Canvas.Restore", nameof(AndroidDrawingSession));
        session._canvas!.RestoreToCount(state.Count); session._currentTransform = state.Transform; session._antialias = state.Antialias; session._textOptions = state.Text;
    });
    public IDrawingState PushOpacity(double opacity)
    {
        DrawingOpacity.Validate(opacity);
        return _states.Save(() =>
        {
            var transform = _currentTransform;
            var count = _canvas!.SaveLayerAlpha(null, (int)Math.Round(opacity * 255));
            return () => { _canvas!.RestoreToCount(count); _currentTransform = transform; };
        });
    }
    public DrawingPaintMask PushTextMask(TextLayout layout,Point origin,Rect bounds)
    {
        CheckAccess();Validate(bounds);_=GetCaretBounds(layout,0);
        var scope=_states.Save(()=>
        {
            var transform=_currentTransform;
            using var area=new RectF(Finite(bounds.Left),Finite(bounds.Top),Finite(bounds.Right),Finite(bounds.Bottom));
            var count=_canvas!.SaveLayer(area,null);
            return ()=>
            {
                try
                {
                    using var mode=new PorterDuffXfermode(PorterDuff.Mode.DstIn!);using var paint=new Paint();paint.SetXfermode(mode);
                    using var box=new RectF(Finite(bounds.Left),Finite(bounds.Top),Finite(bounds.Right),Finite(bounds.Bottom));
                    var mask=_canvas!.SaveLayer(box,paint);
                    try{DrawingTextCoverage.Draw(this,layout,origin);}
                    finally{_canvas.RestoreToCount(mask);}
                }
                finally{_canvas!.RestoreToCount(count);_currentTransform=transform;}
            };
        });
        return new(this,scope);
    }
    public IDrawingState PushBlur(double sigma, long budgetBytes)
        => PushBlurCore(sigma, budgetBytes, null, default);
    public IDrawingState PushBlur(double sigma, long budgetBytes, Rect sourceBounds)
        => PushBlurCore(sigma, budgetBytes, sourceBounds, default);
    public IDrawingState PushBlur(double sigma, long budgetBytes, Rect sourceBounds, EffectLayerKey key)
        => PushBlurCore(sigma, budgetBytes, sourceBounds, key);
    private IDrawingState PushBlurCore(double sigma, long budgetBytes, Rect? sourceBounds, EffectLayerKey key)
    {
        _ = new DrawingBlurEffect(sigma);
        if (_canvas!.IsHardwareAccelerated && OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            if (sigma == 0) return Save();
            return PushHardwareBlur(sigma, budgetBytes, sourceBounds);
        }
        var scaledSigma = sigma * Math.Max(_scaleX, _scaleY);
        return PushRasterEffect(image => _effectCache.Blur(image, scaledSigma, budgetBytes),
            budgetBytes, sourceBounds, key, kind: 0, scaledSigma, 0, 0, default);
    }
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        DrawingColor color, long budgetBytes)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, null, default);
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        DrawingColor color, long budgetBytes, Rect sourceBounds)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, sourceBounds, default);
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        DrawingColor color, long budgetBytes, Rect sourceBounds, EffectLayerKey key)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, sourceBounds, key);
    private IDrawingState PushDropShadowCore(double sigma, double offsetX, double offsetY,
        DrawingColor color, long budgetBytes, Rect? sourceBounds, EffectLayerKey key)
    {
        _ = new DrawingDropShadowEffect(sigma, offsetX, offsetY, color);
        if (_canvas!.IsHardwareAccelerated && OperatingSystem.IsAndroidVersionAtLeast(31))
            return PushHardwareShadow(sigma, offsetX, offsetY, color, budgetBytes, sourceBounds);
        var scaledSigma = sigma * Math.Max(_scaleX, _scaleY);
        var scaledOffsetX = checked((int)Math.Round(offsetX * _scaleX));
        var scaledOffsetY = checked((int)Math.Round(offsetY * _scaleY));
        return PushRasterEffect(image => _effectCache.DropShadow(image, scaledSigma,
            scaledOffsetX, scaledOffsetY, color, budgetBytes), budgetBytes, sourceBounds,
            key, kind: 1, scaledSigma, scaledOffsetX, scaledOffsetY, color);
    }

    public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? sourceBounds, long budgetBytes)
    {
        if (effect is null) throw new ArgumentNullException(nameof(effect));
        var m = _currentTransform;
        var scale = DrawingPixelEffects.ScaleOf(m.M11, m.M12, m.M21, m.M22);
        return PushRasterEffect(image => new DrawingRasterEffectResult(DrawingPixelEffects.Apply(image, effect, scale), 0, 0),
            budgetBytes, sourceBounds, default, 0, 0, 0, 0, default, fullLayer: true);
    }

    /// <summary>
    /// 键控快路径（EffectLayerKey）： DamageTracker 的失效提升保证"纪元未变 ⇒ 子树像素未变"，
    /// 命中时<b>整段跳过</b> GetPixels 回读、alpha 修剪扫描、内容哈希与 CPU 滤波 —— 这是
    /// 按像素内容哈希的 <see cref="DrawingRasterEffectCache"/> 结构性做不到的事（它的命中
    /// 也要先回读 + 全像素哈希）。未命中照常回读 + 滤波，并把结果按 (key, 参数, 层尺寸)
    /// 存入键控缓存，供后续未变帧复用。
    /// </summary>
    public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        return PushRasterEffect(image => new DrawingRasterEffectResult(DrawingColorFilterKernels.Apply(image, matrix, interpolation), 0, 0),
            budgetBytes, sourceBounds, default, 0, 0, 0, 0, default, fullLayer: DrawingColorFilterKernels.AffectsTransparent(matrix));
    }

    public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        if (transfer is null) throw new ArgumentNullException(nameof(transfer));
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        return PushRasterEffect(image => new DrawingRasterEffectResult(DrawingColorFilterKernels.Apply(image, transfer, interpolation), 0, 0),
            budgetBytes, sourceBounds, default, 0, 0, 0, 0, default, fullLayer: DrawingColorFilterKernels.AffectsTransparent(transfer));
    }

    private IDrawingState PushRasterEffect(Func<DrawingImage, DrawingRasterEffectResult> filter,
        long budgetBytes, Rect? sourceBounds, EffectLayerKey key,
        int kind, double sigma, int offsetX, int offsetY, DrawingColor color, bool fullLayer = false)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        var parentCanvas = _canvas!;
        var parentTransform = _currentTransform;
        var values = MatrixValues(parentTransform);
        var layerBounds = sourceBounds is Rect rect
            ? DrawingEffectLayerBounds.Map(rect, values[0], values[3], values[1], values[4],
                values[2], values[5], parentCanvas.Width, parentCanvas.Height)
            : new DrawingEffectLayerBounds(0, 0, parentCanvas.Width, parentCanvas.Height);
        var bytes = checked((long)layerBounds.Width * layerBounds.Height * 4);
        if (bytes * 2 > budgetBytes) throw new InvalidOperationException("Drawing effect layer budget exceeded.");
        return _states.Save(() =>
        {
            var parent = _canvas!;
            var bitmap = Bitmap.CreateBitmap(layerBounds.Width, layerBounds.Height, Bitmap.Config.Argb8888!)
                ?? throw new InvalidOperationException("Android could not allocate an effect bitmap.");
            global::Android.Graphics.Canvas? layer = null;
            try
            {
                layer = new global::Android.Graphics.Canvas(bitmap);
                var layerTransform = new DrawingTransform(parentTransform.M11, parentTransform.M12,
                    parentTransform.M21, parentTransform.M22,
                    parentTransform.OffsetX - layerBounds.X, parentTransform.OffsetY - layerBounds.Y);
                using var matrix = new Matrix();
                matrix.SetValues(MatrixValues(layerTransform));
                layer.Matrix = matrix;
                _canvas = layer; _currentTransform = layerTransform;
            }
            catch { _canvas = parent; _currentTransform = parentTransform; layer?.Dispose(); bitmap.Dispose(); throw; }
            return () =>
            {
                _canvas = parent; _currentTransform = parentTransform;
                layer.Dispose();
                try
                {
                    var compositeStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    // 键控快路径：纪元未变 → 复用上次滤波结果的原生位图，不做任何回读/滤波。
                    // 条目里存的合成偏移已并入当时的快照裁剪偏移（内容相同 ⇒ 偏移相同）。
                    if (_keyedEffects is not null && key.HasElement &&
                        _keyedEffects.TryGet(key, kind, sigma, offsetX, offsetY, color,
                            layerBounds.Width, layerBounds.Height, out var cached) &&
                        cached.Native is global::Android.Graphics.Bitmap cachedBitmap)
                    {
                        CompositeEffect(parent, cachedBitmap,
                            cached.Result.OffsetX, cached.Result.OffsetY, cached.Result, layerBounds);
                        _effectCache.RecordComposite(System.Diagnostics.Stopwatch.GetTimestamp() - compositeStart);
                        return;
                    }

                    var captureStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    var snapshot = SnapshotEffectLayer(bitmap, fullLayer);
                    _effectCache.RecordCapture(checked(layerBounds.Width * layerBounds.Height),
                        checked(snapshot.Image.PixelWidth * snapshot.Image.PixelHeight),
                        System.Diagnostics.Stopwatch.GetTimestamp() - captureStart);
                    var result = filter(snapshot.Image);
                    if (_keyedEffects is not null && key.HasElement)
                    {
                        // 键控条目持有自己的位图（所有权移交）—— 不能复用 _effectBitmaps
                        // 缓存里的实例（LRU 逐出会 Dispose，键控条目会悬空）。
                        var stored = new DrawingRasterEffectResult(result.Image,
                            result.OffsetX + snapshot.OffsetX, result.OffsetY + snapshot.OffsetY);
                        var owned = CreateImage(result.Image);
                        _keyedEffects.Store(key, kind, sigma, offsetX, offsetY, color,
                            layerBounds.Width, layerBounds.Height, stored, owned);
                        CompositeEffect(parent, owned,
                            stored.OffsetX, stored.OffsetY, stored, layerBounds);
                        _effectCache.RecordComposite(System.Diagnostics.Stopwatch.GetTimestamp() - compositeStart);
                        return;
                    }
                    var filtered = _effectBitmaps.GetOrAdd(result.Image, CreateImage) ?? GetImage(result.Image);
                    CompositeEffect(parent, filtered,
                        result.OffsetX + snapshot.OffsetX, result.OffsetY + snapshot.OffsetY, result, layerBounds, fullLayer ? sourceBounds : null);
                    _effectCache.RecordComposite(System.Diagnostics.Stopwatch.GetTimestamp() - compositeStart);
                }
                finally { bitmap.Dispose(); }
            };
        });
    }
    private void CompositeEffect(global::Android.Graphics.Canvas parent, global::Android.Graphics.Bitmap bitmap,
        int offsetX, int offsetY, DrawingRasterEffectResult result, DrawingEffectLayerBounds layerBounds, Rect? clip = null)
    {
        var saved = parent.Save();
        try
        {
            if (clip is Rect limit)
                parent.ClipRect((float)limit.Left, (float)limit.Top, (float)limit.Right, (float)limit.Bottom);
            using var identity = new Matrix();
            parent.Matrix = identity;
            _paint.Reset();
            _paint.FilterBitmap = false;
            _paint.AntiAlias = true;
            parent.DrawBitmap(bitmap,
                new global::Android.Graphics.Rect(0, 0, result.Image.PixelWidth, result.Image.PixelHeight),
                new RectF(offsetX + layerBounds.X, offsetY + layerBounds.Y,
                    offsetX + layerBounds.X + result.Image.PixelWidth,
                    offsetY + layerBounds.Y + result.Image.PixelHeight), _paint);
        }
        finally { parent.RestoreToCount(saved); }
    }
    private static (DrawingImage Image, int OffsetX, int OffsetY) SnapshotEffectLayer(Bitmap bitmap, bool fullLayer)
    {
        var width = bitmap.Width;
        var height = bitmap.Height;
        var colors = new int[checked(width * height)];
        bitmap.GetPixels(colors, 0, width, 0, 0, width, height);
        var left = width; var top = height; var right = 0; var bottom = 0;
        for (var y = 0; !fullLayer && y < height; y++)
        for (var x = 0; x < width; x++)
        {
            if ((colors[y * width + x] & unchecked((int)0xff000000)) == 0) continue;
            left = Math.Min(left, x); top = Math.Min(top, y);
            right = Math.Max(right, x + 1); bottom = Math.Max(bottom, y + 1);
        }
        if (fullLayer) { left = top = 0; right = width; bottom = height; }
        if (right == 0) return (DrawingImage.FromOwnedRgba32(1, 1, new byte[4]), 0, 0);
        var cropWidth = right - left; var cropHeight = bottom - top;
        var rgba = new byte[checked(cropWidth * cropHeight * 4)];
        for (var y = top; y < bottom; y++)
        for (var x = left; x < right; x++)
        {
            var color = colors[y * width + x];
            var offset = ((y - top) * cropWidth + x - left) * 4;
            rgba[offset] = (byte)(color >> 16);
            rgba[offset + 1] = (byte)(color >> 8);
            rgba[offset + 2] = (byte)color;
            rgba[offset + 3] = (byte)(color >> 24);
        }
        // rgba is an exact-sized private capture buffer and is never touched again.
        // Transfer it to the immutable image instead of copying the full effect layer twice.
        return (DrawingImage.FromOwnedRgba32(cropWidth, cropHeight, rgba), left, top);
    }
    public void ConcatTransform(DrawingTransform t) => _states.Concat(t, this, static (session, t) =>
    {
        var next = session._currentTransform.Concat(t);
        using var matrix = new Matrix();
        matrix.SetValues(MatrixValues(t));
        using var inverse = new Matrix();
        if (!matrix.Invert(inverse)) throw new ArgumentOutOfRangeException(nameof(t));
        session._canvas!.Concat(matrix);
        session._currentTransform = next;
    });
    private static float[] MatrixValues(DrawingTransform transform) =>
        [Finite(transform.M11), Finite(transform.M21), Finite(transform.OffsetX),
            Finite(transform.M12), Finite(transform.M22), Finite(transform.OffsetY), 0f, 0f, 1f];
    public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
        using var native = CreatePath(path);
        native.SetFillType(fillRule == DrawingFillRule.EvenOdd ? global::Android.Graphics.Path.FillType.EvenOdd! : global::Android.Graphics.Path.FillType.Winding!);
        _canvas!.ClipPath(native);
    }
    public void ClipRectangle(Rect bounds)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Android.Canvas.ClipRectangle", nameof(AndroidDrawingSession));
        CheckAccess(); Validate(bounds);
        _canvas!.ClipRect(Finite(bounds.Left), Finite(bounds.Top), Finite(bounds.Right), Finite(bounds.Bottom));
    }

    void IDrawingContext.FillPath(IDrawingPath path, DrawingColor color, DrawingFillRule fillRule)
    {
        CheckAccess();
        FillPath(DrawingPath.FromPath(path), color, fillRule);
    }
    void IDrawingContext.StrokePath(IDrawingPath path, DrawingColor color, double width)
    {
        CheckAccess();
        StrokePath(DrawingPath.FromPath(path), color, width);
    }

    public void FillPath(DrawingPath path, DrawingColor color, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Android.Path.Fill", nameof(AndroidDrawingSession));
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
        using var native = CreatePath(path);
        native.SetFillType(fillRule == DrawingFillRule.EvenOdd ? global::Android.Graphics.Path.FillType.EvenOdd! : global::Android.Graphics.Path.FillType.Winding!);
        SetPaint(color, Paint.Style.Fill!);
        _canvas!.DrawPath(native, _paint);
    }
    public void FillPath(DrawingPath path, Rect brushBounds, DrawingBrush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        DrawingPathValidation.Fill(path, fillRule);
        Validate(brushBounds, nameof(brushBounds));
        if (brushBounds.IsEmpty) return;
        using var native = CreatePath(path);
        native.SetFillType(fillRule == DrawingFillRule.EvenOdd ? global::Android.Graphics.Path.FillType.EvenOdd! : global::Android.Graphics.Path.FillType.Winding!);
        if (path.Commands.Count == 0 || path.Bounds is not Rect ink || ink.IsEmpty) return;
        Fill(brushBounds, brush, () => _canvas!.DrawPath(native, _paint), ink);
    }
    public void StrokePath(DrawingPath path, DrawingColor color, double width = 1)
    {
        CheckAccess();
        StrokePath(path, color, width == 1 ? UnitStroke : new DrawingStrokeStyle(width));
    }
    public void StrokePath(DrawingPath path, DrawingColor color, DrawingStrokeStyle style)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Android.Path.Stroke", nameof(AndroidDrawingSession));
        CheckAccess(); DrawingPathValidation.Stroke(path, style);
        // Use the common run/connection geometry for extended strokes. Fill once
        // with NonZero so overlapping caps do not multiply translucent opacity.
        if (style.Join == DrawingLineJoin.Miter || (style.DashPattern.Count > 0 && style.Cap != DrawingLineCap.Flat))
        {
            FillPath(path.StrokeToFillPath(style), color);
            return;
        }
        var stroke = Finite(style.Width);
        if (stroke <= 0) throw new ArgumentOutOfRangeException(nameof(style));
        using var native = CreatePath(path);
        SetPaint(color, Paint.Style.Stroke!);
        _paint.StrokeWidth = stroke;
        _paint.StrokeCap = style.Cap == DrawingLineCap.Round ? Paint.Cap.Round : style.Cap == DrawingLineCap.Square ? Paint.Cap.Square : Paint.Cap.Butt;
        _paint.StrokeJoin = style.Join == DrawingLineJoin.Bevel ? Paint.Join.Bevel : Paint.Join.Round;
        using var effect = CreateDashEffect(style);
        _paint.SetPathEffect(effect);
        _canvas!.DrawPath(native, _paint);
    }
    private static DashPathEffect? CreateDashEffect(DrawingStrokeStyle style)
    {
        if (style.DashPattern.Count == 0) return null;
        var dashes = new float[style.DashPattern.Count];
        double period = 0;
        for (var i = 0; i < dashes.Length; i++)
        {
            dashes[i] = Finite(style.DashPattern[i]);
            if (dashes[i] <= 0) throw new ArgumentOutOfRangeException(nameof(style));
            period += dashes[i];
        }
        Finite(period);
        return new DashPathEffect(dashes, Finite(style.DashOffset));
    }
    private static global::Android.Graphics.Path CreatePath(DrawingPath path)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Android.Path.Create", nameof(AndroidDrawingSession));
        var native = new global::Android.Graphics.Path();
        try
        {
            var commands = path.Commands;
            for (var index = 0; index < commands.Count; index++)
            {
                var c = commands[index];
                switch (c.Kind)
                {
                    case DrawingPathCommandKind.MoveTo: native.MoveTo(Finite(c.P1.X), Finite(c.P1.Y)); break;
                    case DrawingPathCommandKind.LineTo: native.LineTo(Finite(c.P1.X), Finite(c.P1.Y)); break;
                    case DrawingPathCommandKind.CubicTo: native.CubicTo(Finite(c.P1.X), Finite(c.P1.Y), Finite(c.P2.X), Finite(c.P2.Y), Finite(c.P3.X), Finite(c.P3.Y)); break;
                    case DrawingPathCommandKind.Close: native.Close(); break;
                }
            }
            return native;
        }
        catch { native.Dispose(); throw; }
    }

    public void FillRectangle(Rect bounds, DrawingColor color)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Android.Canvas.Primitive", nameof(AndroidDrawingSession));
        CheckAccess(); Validate(bounds);
        if (bounds.IsEmpty) return;
        SetPaint(color, Paint.Style.Fill!);
        _canvas!.DrawRect(Finite(bounds.Left), Finite(bounds.Top), Finite(bounds.Right), Finite(bounds.Bottom), _paint);
    }
    public bool TryFillRoundedRectangle(Rect bounds, CornerRadius corners, DrawingBrush brush)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Android.Canvas.Primitive", nameof(AndroidDrawingSession));
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out var radius)) return false;
        if (brush is not (MicroSugar.Mxui.Media.SolidColorBrush or MicroSugar.Mxui.Media.LinearGradientBrush or MicroSugar.Mxui.Media.RadialGradientBrush)) return false;
        if (bounds.IsEmpty) return true;
        Fill(bounds, brush, () => _canvas!.DrawRoundRect(Finite(bounds.Left), Finite(bounds.Top), Finite(bounds.Right), Finite(bounds.Bottom), Finite(radius), Finite(radius), _paint));
        return true;
    }
    public bool TryStrokeRoundedRectangle(Rect bounds, CornerRadius corners, DrawingColor color, double width)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Android.Canvas.Primitive", nameof(AndroidDrawingSession));
        CheckAccess(); var stroke = Finite(width);
        if (stroke <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out var radius)) return false;
        if (bounds.IsEmpty) return true;
        SetPaint(color, Paint.Style.Stroke!); _paint.StrokeWidth = stroke; _paint.StrokeJoin = Paint.Join.Round;
        _canvas!.DrawRoundRect(Finite(bounds.Left), Finite(bounds.Top), Finite(bounds.Right), Finite(bounds.Bottom), Finite(radius), Finite(radius), _paint);
        return true;
    }
    public void FillRectangle(Rect bounds, DrawingBrush brush)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Android.Canvas.Primitive", nameof(AndroidDrawingSession));
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(bounds);
        if (bounds.IsEmpty) return;
        Fill(bounds, brush, () => _canvas!.DrawRect(Finite(bounds.Left), Finite(bounds.Top), Finite(bounds.Right), Finite(bounds.Bottom), _paint));
    }
    public void FillEllipse(Rect bounds, DrawingColor color)
    {
        CheckAccess(); Validate(bounds);
        if (bounds.IsEmpty) return;
        SetPaint(color, Paint.Style.Fill!);
        _canvas!.DrawOval(Finite(bounds.Left), Finite(bounds.Top), Finite(bounds.Right), Finite(bounds.Bottom), _paint);
    }
    public void DrawLine(Point start, Point end, DrawingColor color, double width = 1)
    {
        CheckAccess();
        var x1 = Finite(start.X); var y1 = Finite(start.Y);
        var x2 = Finite(end.X); var y2 = Finite(end.Y);
        var stroke = Finite(width);
        if (stroke <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        SetPaint(color, Paint.Style.Stroke!);
        _paint.StrokeWidth = stroke;
        _paint.StrokeCap = Paint.Cap.Butt;
        _canvas!.DrawLine(x1, y1, x2, y2, _paint);
    }

    public void DrawImage(DrawingImage image, Rect source, Rect destination)
        => DrawImage(image, source, destination, ImageSampling.Linear);
    public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling)
    {
        CheckAccess();
        if (image is null) throw new ArgumentNullException(nameof(image));
        var filterBitmap = FilterBitmap(sampling);
        image.ValidateSourceRectangle(source);
        Validate(destination, nameof(destination));
        if (source.IsEmpty || destination.IsEmpty) return;
        ValidateNativeImageSize(source, nameof(source));
        ValidateNativeImageSize(destination, nameof(destination));
        var scaleX = ImageScale(destination.Width, source.Width);
        var scaleY = ImageScale(destination.Height, source.Height);
        ValidateImageOffset(destination.X, source.X, scaleX);
        ValidateImageOffset(destination.Y, source.Y, scaleY);

        DrawNativeImage(GetImage(image), source, destination, scaleX, scaleY, filterBitmap);
    }

    internal void DrawRasterFrame(Bitmap bitmap, RenderSurfaceInfo info)
    {
        CheckAccess();
        var source = new Rect(0, 0, info.PixelWidth, info.PixelHeight);
        var destination = new Rect(0, 0, info.PixelWidth / info.ScaleX, info.PixelHeight / info.ScaleY);
        DrawNativeImage(bitmap, source, destination, ImageScale(destination.Width, source.Width),
            ImageScale(destination.Height, source.Height), FilterBitmap(ImageSampling.Linear));
    }

    private void DrawNativeImage(Bitmap bitmap, Rect source, Rect destination,
        float scaleX, float scaleY, bool filterBitmap)
    {
        var canvas = _canvas!;
        var save = canvas.Save();
        try
        {
            canvas.ClipRect(Finite(destination.Left), Finite(destination.Top), Finite(destination.Right), Finite(destination.Bottom));
            canvas.Translate(Finite(destination.X), Finite(destination.Y));
            canvas.Scale(scaleX, scaleY);
            canvas.Translate(Finite(-source.X), Finite(-source.Y));
            _paint.Reset();
            _paint.FilterBitmap = filterBitmap;
            _paint.AntiAlias = true;
            canvas.DrawBitmap(bitmap, 0, 0, _paint);
        }
        finally { canvas.RestoreToCount(save); }
    }

    public void FillRectangle(Rect bounds, DrawingImageBrush brush)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(bounds);
        if (bounds.IsEmpty) return;
        var tiles = ValidateImageBrushTiles(brush, bounds, nameof(bounds));

        var canvas = _canvas!;
        var save = canvas.Save();
        try
        {
            ClipImageBrushBounds(canvas, bounds);
            DrawImageBrushTiles(canvas, brush, tiles);
        }
        finally { canvas.RestoreToCount(save); }
    }

    public void FillPath(DrawingPath path, Rect brushBounds, DrawingImageBrush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess();
        DrawingPathValidation.Fill(path, fillRule);
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(brushBounds, nameof(brushBounds));
        if (path.Commands.Count == 0 || brushBounds.IsEmpty) return;
        var tiles = ValidateImageBrushTiles(brush, brushBounds, nameof(brushBounds));

        using var native = CreatePath(path);
        native.SetFillType(fillRule == DrawingFillRule.EvenOdd
            ? global::Android.Graphics.Path.FillType.EvenOdd!
            : global::Android.Graphics.Path.FillType.Winding!);
        var canvas = _canvas!;
        var save = canvas.Save();
        try
        {
            canvas.ClipPath(native);
            ClipImageBrushBounds(canvas, brushBounds);
            DrawImageBrushTiles(canvas, brush, tiles);
        }
        finally { canvas.RestoreToCount(save); }
    }

    private static void ClipImageBrushBounds(global::Android.Graphics.Canvas canvas, Rect bounds)
        => canvas.ClipRect(Finite(bounds.Left), Finite(bounds.Top), Finite(bounds.Right), Finite(bounds.Bottom));

    private static IEnumerable<DrawingImageBrushTile> ValidateImageBrushTiles(
        DrawingImageBrush brush, Rect bounds, string boundsParameterName)
    {
        Validate(brush.Source, nameof(brush));
        ValidateNativeImageSize(brush.Source, nameof(brush));
        var tiles = DrawingImageBrushProjection.EnumerateTiles(brush, bounds);
        foreach (var tile in tiles)
        {
            Validate(tile.Destination, boundsParameterName);
            ValidateNativeImageSize(tile.Destination, boundsParameterName);
            var scaleX = ImageScale(
                tile.Destination.Width, tile.Source.Width, boundsParameterName);
            var scaleY = ImageScale(
                tile.Destination.Height, tile.Source.Height, boundsParameterName);
            ValidateImageOffset(
                tile.Destination.X, tile.Source.X, scaleX, boundsParameterName);
            ValidateImageOffset(
                tile.Destination.Y, tile.Source.Y, scaleY, boundsParameterName);
        }
        return tiles;
    }

    private void DrawImageBrushTiles(
        global::Android.Graphics.Canvas canvas,
        DrawingImageBrush brush,
        IEnumerable<DrawingImageBrushTile> tiles)
    {
        var bitmap = GetImage(brush.Image);
        _paint.Reset();
        _paint.FilterBitmap = FilterBitmap(brush.Sampling);
        _paint.AntiAlias = _antialias;
        foreach (var tile in tiles)
        {
            var save = canvas.Save();
            try
            {
                canvas.ClipRect(Finite(tile.Destination.Left), Finite(tile.Destination.Top),
                    Finite(tile.Destination.Right), Finite(tile.Destination.Bottom));
                canvas.Translate(
                    Finite(tile.Destination.X + (tile.FlipX ? tile.Destination.Width : 0)),
                    Finite(tile.Destination.Y + (tile.FlipY ? tile.Destination.Height : 0)));
                canvas.Scale(
                    Finite((tile.FlipX ? -1d : 1d) * tile.Destination.Width / tile.Source.Width),
                    Finite((tile.FlipY ? -1d : 1d) * tile.Destination.Height / tile.Source.Height));
                canvas.Translate(Finite(-tile.Source.X), Finite(-tile.Source.Y));
                canvas.DrawBitmap(bitmap, 0, 0, _paint);
            }
            finally { canvas.RestoreToCount(save); }
        }
    }

    private static bool FilterBitmap(ImageSampling sampling)
        => sampling switch
        {
            ImageSampling.Linear => true,
            ImageSampling.Nearest => false,
            ImageSampling.HighQuality => true, // the platform's best is its bilinear filter
            _ => throw new ArgumentOutOfRangeException(nameof(sampling))
        };
    private static void ValidateNativeImageSize(Rect bounds, string parameterName)
    {
        if ((float)bounds.Width <= 0 || (float)bounds.Height <= 0)
            throw new ArgumentOutOfRangeException(parameterName,
                "The non-empty image rectangle cannot be represented by Android Canvas.");
    }
    private static float ImageScale(
        double destinationLength,
        double sourceLength,
        string parameterName = "destination")
    {
        var scale = destinationLength / sourceLength;
        if (!NativeFinite(scale) || (float)scale <= 0)
            throw new ArgumentOutOfRangeException(parameterName,
                "The source-to-destination image transform is outside the supported numeric range.");
        return (float)scale;
    }
    private static void ValidateImageOffset(
        double destinationStart,
        double sourceStart,
        float scale,
        string parameterName = "destination")
    {
        if (!NativeFinite(destinationStart - sourceStart * scale))
            throw new ArgumentOutOfRangeException(parameterName,
                "The source-to-destination image transform is outside the supported numeric range.");
    }

    public void DrawText(string text, Point origin, DrawingColor color, FontDescriptor? style = null)
    {
        CheckAccess();
        if (text is null) throw new ArgumentNullException(nameof(text));
        var x = Finite(origin.X);
        var y = Finite(origin.Y);
        if (text.Length == 0) return;
        style ??= new FontDescriptor();
        SetPaint(color, Paint.Style.Fill!);
        _paint.TextSize = Finite(style.FontSize);
        // Native and drawing share the application's bounded typeface cache.
        _paint.SetTypeface(AndroidFonts.Create(style));
        using var metrics = _paint.GetFontMetrics()
            ?? throw new InvalidOperationException("Android could not retrieve font metrics.");
        // Canvas.DrawText uses its Y argument as baseline; the contract uses the layout top edge.
        _canvas!.DrawText(text, x, y - metrics.Ascent, _paint);
    }

    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        if (AdvancedTextLayout.RequiresComposition(request)) return AdvancedTextLayout.Create(this, request);
        CheckAccess();
        if (request is null) throw new ArgumentNullException(nameof(request));
        return AndroidTextLayout.Create(request, _layoutOwner, _generation);
    }

    public Rect GetCaretBounds(TextLayout layout, int textPosition)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, new TextCaretPosition(textPosition));
        CheckAccess();
        if (layout is not AndroidTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_layoutOwner, _generation, textPosition);
    }

    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition textPosition)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, textPosition);
        CheckAccess();
        if (layout is not AndroidTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_layoutOwner, _generation, textPosition);
    }

    public int HitTestTextPosition(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point).Position.TextPosition;
        CheckAccess();
        if (layout is not AndroidTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestTextPosition(_layoutOwner, _generation, point);
    }

    public TextHitTestResult HitTestText(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point);
        CheckAccess();
        if (layout is not AndroidTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestText(_layoutOwner, _generation, point);
    }

    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetTextRangeBounds(this, start, length);
        CheckAccess();
        if (layout is not AndroidTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetTextRangeBounds(_layoutOwner, _generation, start, length);
    }

    public void StrokeTextLayout(TextLayout layout, Point origin, DrawingColor color, DrawingStrokeStyle style)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Stroke(this, origin, color, style); return; }
        CheckAccess(); Finite(origin.X); Finite(origin.Y); DrawingTextStroke.Padding(style);
        if (layout is not AndroidTextLayout native) throw new ArgumentException("The layout belongs to another text backend.", nameof(layout));
        native.Draw(_canvas!, _layoutOwner, _generation, origin, color, style, _textOptions);
    }
    public void DrawTextLayout(TextLayout layout, Point origin, DrawingColor color)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Android.Text.Draw", nameof(AndroidDrawingSession));
        if (layout is AdvancedTextLayout advanced) { advanced.Draw(this, origin, color); return; }
        CheckAccess();
        if (layout is null) throw new ArgumentNullException(nameof(layout));
        Finite(origin.X); Finite(origin.Y);
        if (layout is not AndroidTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        native.Draw(_canvas!, _layoutOwner, _generation, origin, color, null, _textOptions);
    }

    private Bitmap GetImage(DrawingImage image)
    {
        // 宿主级缓存命中即免重传；超限（16MB 单图）时退回临时位图，帧末随 session 释放。
        if (!image.IsTransient && _imageBitmaps is { } cache)
        {
            var bitmap = cache.GetOrAdd(image, CreateImage);
            if (bitmap is not null) return bitmap;
        }
        if (_images.TryGetValue(image, out var existing)) return existing;
        var created = CreateImage(image);
        try { _images.Add(image, created); return created; }
        catch { created.Dispose(); throw; }
    }

    private static Bitmap CreateImage(DrawingImage image)
    {
        // The native upload only reads pixels; avoid a full RGBA clone for every cache miss.
        var pixels = image.PixelsForReadOnlyUse;
        var argb = new int[image.PixelWidth * image.PixelHeight];
        for (int pixel = 0, offset = 0; pixel < argb.Length; pixel++, offset += 4)
            argb[pixel] = (pixels[offset + 3] << 24) | (pixels[offset] << 16) | (pixels[offset + 1] << 8) | pixels[offset + 2];

        var bitmap = Bitmap.CreateBitmap(
            image.PixelWidth, image.PixelHeight, Bitmap.Config.Argb8888!)
            ?? throw new InvalidOperationException("Android failed to create an image bitmap.");
        try
        {
            bitmap.SetPixels(argb, 0, image.PixelWidth, 0, 0, image.PixelWidth, image.PixelHeight);
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }
    private void SetPaint(DrawingColor color, Paint.Style style)
    {
        _paint.Reset(); // Fresh source-over solid paint, without filters or path effects.
        _paint.AntiAlias = _antialias;
        _paint.Color = new global::Android.Graphics.Color(color.R, color.G, color.B, color.A);
        _paint.SetStyle(style);
    }
    private void Fill(Rect bounds, DrawingBrush brush, Action draw, Rect? inkBounds = null)
    {
        brush = MicroSugar.Mxui.Media.GradientSpread.Normalize(brush, bounds.Size); // standard SpreadMethod
        if (brush is global::MicroSugar.Mxui.Media.RadialGradientBrush focal && !focal.Center.Equals(focal.Origin))
        {
            var target = inkBounds ?? bounds;
            var sx = Math.Sqrt(_currentTransform.M11 * _currentTransform.M11 + _currentTransform.M12 * _currentTransform.M12);
            var sy = Math.Sqrt(_currentTransform.M21 * _currentTransform.M21 + _currentTransform.M22 * _currentTransform.M22);
            var image = RadialGradientSampler.Rasterize(focal, new Size(bounds.Width, bounds.Height),
                new Rect(target.X - bounds.X, target.Y - bounds.Y, target.Width, target.Height), sx, sy);
            using var bitmap = CreateImage(image);
            using var focalShader = new BitmapShader(bitmap, Shader.TileMode.Clamp!, Shader.TileMode.Clamp!);
            using var matrix = new Matrix();
            matrix.SetScale(Finite(target.Width / image.PixelWidth), Finite(target.Height / image.PixelHeight));
            matrix.PostTranslate(Finite(target.X), Finite(target.Y));
            focalShader.SetLocalMatrix(matrix);
            SetPaint(global::MicroSugar.Mxui.Media.Colors.White, Paint.Style.Fill!);
            _paint.FilterBitmap = true;
            _paint.SetShader(focalShader);
            try { draw(); }
            finally { _paint.SetShader(null); }
            return;
        }
        if (brush is global::MicroSugar.Mxui.Media.SolidColorBrush solid)
        {
            SetPaint(solid.Color, Paint.Style.Fill!);
            draw();
            return;
        }

        Shader shader;
        if (brush is global::MicroSugar.Mxui.Media.LinearGradientBrush linear)
        {
            shader = CreateLinearGradient(bounds, linear);
        }
        else if (brush is global::MicroSugar.Mxui.Media.RadialGradientBrush radial)
        {
            shader = CreateCenteredRadialGradient(bounds, radial);
        }
        else
        {
            throw new NotSupportedException($"Android immediate drawing does not support {brush.GetType().Name}.");
        }
        using (shader)
        {
            // Paint alpha multiplies the shader output; the stops already carry their own alpha.
            SetPaint(global::MicroSugar.Mxui.Media.Colors.White, Paint.Style.Fill!);
            _paint.SetShader(shader);
            try { draw(); }
            finally { _paint.SetShader(null); }
        }
    }
    private static LinearGradient CreateLinearGradient(Rect bounds, global::MicroSugar.Mxui.Media.LinearGradientBrush gradient)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, bounds.Size);
        var axis = LinearGradientAxis.Resolve(bounds, gradient);
        var startX = Finite(axis.Start.X);
        var startY = Finite(axis.Start.Y);
        var endX = Finite(axis.End.X);
        var endY = Finite(axis.End.Y);
        var colors = new int[gradient.GradientStops.Count];
        var positions = new float[gradient.GradientStops.Count];
        for (var index = 0; index < gradient.GradientStops.Count; index++)
        {
            var stop = gradient.GradientStops[index];
            colors[index] = (stop.Color.A << 24) | (stop.Color.R << 16) | (stop.Color.G << 8) | stop.Color.B;
            positions[index] = Finite(stop.Offset);
        }
        return new LinearGradient(startX, startY, endX, endY, colors, positions, Shader.TileMode.Clamp!);
    }
    private static RadialGradient CreateCenteredRadialGradient(Rect bounds, global::MicroSugar.Mxui.Media.RadialGradientBrush gradient)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, bounds.Size);
        if (!gradient.Center.Equals(gradient.Origin))
            throw new NotSupportedException("Android immediate drawing currently supports only R1 radial gradients with Origin equal to Center.");

        var projection = global::MicroSugar.Mxui.Media.RadialGradientProjection.Project(
            gradient, new Size(bounds.Width, bounds.Height));
        if (projection.RadiusXPx <= 0 || projection.RadiusYPx <= 0)
            throw new ArgumentOutOfRangeException(nameof(bounds));

        var colors = new int[gradient.GradientStops.Count];
        var positions = new float[gradient.GradientStops.Count];
        for (var index = 0; index < gradient.GradientStops.Count; index++)
        {
            var stop = gradient.GradientStops[index];
            colors[index] = (stop.Color.A << 24) | (stop.Color.R << 16) | (stop.Color.G << 8) | stop.Color.B;
            positions[index] = Finite(stop.Offset);
        }

        var baseRadius = Math.Max(projection.RadiusXPx, projection.RadiusYPx);
        var shader = new RadialGradient(0, 0, Finite(baseRadius), colors, positions, Shader.TileMode.Clamp!);
        try
        {
            using var matrix = new Matrix();
            matrix.PostTranslate(Finite(bounds.X + projection.CenterPx.X), Finite(bounds.Y + projection.CenterPx.Y));
            matrix.PreScale(Finite(projection.RadiusXPx / baseRadius), Finite(projection.RadiusYPx / baseRadius));
            shader.SetLocalMatrix(matrix);
            return shader;
        }
        catch { shader.Dispose(); throw; }
    }
    private static void Validate(Rect bounds, string parameterName = "bounds")
    {
        if (!NativeFinite(bounds.X) || !NativeFinite(bounds.Y) ||
            !NativeFinite(bounds.Width) || !NativeFinite(bounds.Height) ||
            !NativeFinite(bounds.Right) || !NativeFinite(bounds.Bottom) ||
            bounds.Width < 0 || bounds.Height < 0)
            throw new ArgumentOutOfRangeException(parameterName);
    }
    private static bool NativeFinite(double value) => !double.IsNaN(value) &&
        !double.IsInfinity(value) && value <= float.MaxValue && value >= -float.MaxValue;
    private static float Finite(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value > float.MaxValue || value < -float.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value));
        return (float)value;
    }
    private static void CheckThread()
    {
        if (Looper.MyLooper() != Looper.MainLooper) throw new InvalidOperationException("Drawing must run on the Android main thread.");
    }
    private void CheckAccess()
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(AndroidDrawingSession));
    }
    private void ReleaseCanvas()
    {
        var canvas = _lockedCanvas;
        _lockedCanvas = null;
        _canvas = null;
        if (canvas is null) return;
        if (_recordingNode is not null && OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            ReleaseGpuRecording(canvas);
            return;
        }
        DrawingSessionCleanup.Run(
            () => { if (_saved) canvas.RestoreToCount(_saveCount); },
            () => { using var timing = RenderPerformanceDiagnostics.Begin(_holder is null ? "Android.Canvas.Target.Dispose" : "Android.Canvas.Post", _hardwareSurface is null ? "software" : "hardware");
                if (_hardwareSurface is not null) _hardwareSurface.UnlockCanvasAndPost(canvas);
                else if (_holder is not null) _holder.UnlockCanvasAndPost(canvas); else canvas.Dispose(); });
    }
    /// <summary>API 29+ records before acquiring the native surface, so a failed frame can
    /// be dropped without publishing partial controls. Direct legacy Surface locks cannot abort.</summary>
    internal IDrawingSession WithGpuAbortSupport()
        => _recordingNode is not null ? new RecordingFrame(this) : this;
    internal IDrawingSession WithSoftwareAbortSupport() => new RecordingFrame(this);
    private sealed class RecordingFrame(AndroidDrawingSession session) : IAbortableDrawingSession, IDrawingSessionDamage
    {
        public IDrawingContext Context => session.Context;
        public Rect? RepaintBounds => session.RepaintBounds;
        public void Abort()
        { CheckThread(); if (session._disposed) return; session._abortRecording = true; session.Dispose(); }
        public void Dispose() => session.Dispose();
    }
    public void Dispose()
    {
        CheckThread();
        if (_disposed) return;
        _disposed = true;
        DrawingSessionCleanup.Run(
            () => { try { _states.Close(); } catch { _abortRecording = true; throw; } },
            () => DrawingSessionCleanup.DisposeAll(_images.Values),
            () => _images.Clear(),
            ReleaseCanvas,
            () => DrawingSessionCleanup.DisposeAll(_hardwareEffects),
            _hardwareEffects.Clear,
            () => { if (_ownsEffectBitmaps) _effectBitmaps.Dispose(); },
            () => _paint.Dispose(),
            _onDisposed);
    }
}
