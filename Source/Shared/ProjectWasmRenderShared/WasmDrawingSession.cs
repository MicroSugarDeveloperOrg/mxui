using MicroSugar.Mxui.Typography;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Media;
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

internal sealed partial class WasmDrawingSession : IDrawingSession, IPathClipDrawingContext, IStyledStrokeDrawingContext, IImageSamplingDrawingContext, IImageBrushDrawingContext, ITextDrawingContext, ITextStrokeDrawingContext, IMultilineTextGeometryContext, IFontCoverage, IBrushDrawingContext, IOpacityLayerDrawingContext
    , IBoundedRasterEffectLayerDrawingContext, IExternalImageDrawingContext, ITextMaskDrawingContext, IProjectiveDrawingContext
    , IRoundedRectangleDrawingContext
#if MXUI_WEBGL2
    , IShaderEffectLayerDrawingContext
#endif
#if MXUI_WEBGL2 || MXUI_WASM_SKIA
    , MicroSugar.Mxui.Rendering.Composition.IAdvancedColorDrawingContext
#endif
#if !MXUI_WASM_DOM
    , IRoundedRectangleClipDrawingContext, IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext
#endif
{
    // Browser system fonts do not expose the resolved face or its glyph indices.
    internal static readonly IFontCoverage BrowserCoverage = new BrowserFontCoverage();
    private sealed class BrowserFontCoverage : IFontCoverage
    {
        public FontLookupStatus GetGlyph(FontDescriptor face, int scalar, out ushort glyph)
        {
            if (face is null) throw new ArgumentNullException(nameof(face));
            if (!System.Text.Rune.IsValid(scalar)) throw new ArgumentOutOfRangeException(nameof(scalar));
            glyph = 0;
            return FontLookupStatus.Unavailable;
        }

        public FontLookupStatus MatchCharacter(FontDescriptor face, int scalar, out FontMatch? match, CultureInfo? culture)
        {
            match = null;
            return GetGlyph(face, scalar, out _);
        }
    }

    FontLookupStatus IFontCoverage.GetGlyph(FontDescriptor face, int scalar, out ushort glyph)
    {
        CheckAccess();
        return BrowserCoverage.GetGlyph(face, scalar, out glyph);
    }

    FontLookupStatus IFontCoverage.MatchCharacter(FontDescriptor face, int scalar, out FontMatch? match, CultureInfo? culture)
    {
        CheckAccess();
        return BrowserCoverage.MatchCharacter(face, scalar, out match, culture);
    }

    private readonly JSObject _session;
#if MXUI_WEBGL2 || MXUI_WASM_SKIA
    public MicroSugar.Mxui.Rendering.Composition.GpuColorSpace WorkingColorSpace { get; }
#endif
    private readonly Guid? _gpuDeviceId;
    private readonly WasmDrawingCommands _commands;
    // Images, immediate strings, complex brushes and effect layers are barriers.
    // Retained text layouts share numeric packets through packet-local resource leases.
    private JSObject ImmediateSession { get { _commands.Flush(); return _session; } }
    private readonly Action _onDisposed;
    private readonly object _layoutOwner;
    private readonly WasmTextLayoutCache _textLayoutCache;
    private readonly long _generation;
    private readonly int _pixelWidth, _pixelHeight;
#if MXUI_WASM_DOM
    private readonly double _logicalWidth, _logicalHeight;
#endif
    private readonly double _scaleX, _scaleY;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private bool _disposed;
    private readonly DrawingStateStack _states;
    public IDrawingContext Context { get { CheckAccess(); return this; } }
    public bool DrawExternalImage(IExternalDrawingImage image, Rect source, Rect destination)
    {
        CheckAccess();
        var native = image.GetFeature<JSObject>() ?? throw new NotSupportedException("This Wasm context requires a browser image source.");
        return WasmDrawingInterop.DrawExternalImage(ImmediateSession, native, source.X, source.Y, source.Width, source.Height, destination.X, destination.Y, destination.Width, destination.Height);
    }
    public WasmDrawingSession(JSObject canvas, RenderSurfaceInfo info, object layoutOwner,
        WasmTextLayoutCache textLayoutCache, Rect? damage, Action onDisposed, Guid? gpuDeviceId = null,
        MicroSugar.Mxui.Rendering.Composition.GpuColorSpace workingColorSpace = MicroSugar.Mxui.Rendering.Composition.GpuColorSpace.Srgb,
        double[]? alignedDamage = null)
    {
#if MXUI_WEBGL2 || MXUI_WASM_SKIA
        WorkingColorSpace = workingColorSpace;
#endif
        _gpuDeviceId = gpuDeviceId; _onDisposed = onDisposed;
        _layoutOwner = layoutOwner;
        _textLayoutCache = textLayoutCache;
        _generation = info.Generation;
        _pixelWidth = info.PixelWidth; _pixelHeight = info.PixelHeight;
#if MXUI_WASM_DOM
        _logicalWidth = info.LogicalSize.Width; _logicalHeight = info.LogicalSize.Height;
        _scaleX = _scaleY = 1; // CSS pixels; the browser applies device density.
#else
        _scaleX = info.ScaleX; _scaleY = info.ScaleY;
#endif
        _states = new DrawingStateStack(CheckAccess);
        // damage 非空 = 脏区帧：JS 侧只清脏区带并裁剪到它，脏区外像素由画布帧间保留，
        // 场景剔除（SceneCuller）保证不会画到脏区之外缺失的内容。
        // 空数组 = 全帧（可空数组不被 JSImport 源生成器支持，见 Interop 注释）。
        var damageArgument = alignedDamage ?? (damage is { } bounds
            ? new[] { bounds.X, bounds.Y, bounds.Width, bounds.Height }
            : Array.Empty<double>());
        _session = WasmDrawingInterop.Begin(canvas, info.ScaleX, info.ScaleY,
            info.LogicalSize.Width, info.LogicalSize.Height, damageArgument);
        _commands = new WasmDrawingCommands(_session);
    }
    public IDrawingState Save() => _states.SaveDeferred(_commands,
        static commands => commands.Add(0, ReadOnlySpan<double>.Empty),
        static commands => commands.Add(1, ReadOnlySpan<double>.Empty));
    public IDrawingState PushOpacity(double opacity)
    {
        DrawingOpacity.Validate(opacity);
#if MXUI_WASM_DOM
        return _states.Save(() =>
        {
            WasmDrawingInterop.PushOpacity(ImmediateSession);
            return () => WasmDrawingInterop.PopOpacity(ImmediateSession, opacity);
        });
#else
        return _states.Save((Session: this, Opacity: opacity), static state =>
        {
            state.Session._states.Materialize();
            state.Session._commands.Add(15, stackalloc double[] { state.Opacity });
            return state;
        }, static (_, state) =>
        {
            state.Session.CheckAccess();
            state.Session._commands.Add(16, stackalloc double[] { state.Opacity });
        });
#endif
    }
    public IDrawingState PushBlur(double sigma, long budgetBytes)
        => PushBlurCore(sigma, budgetBytes, null);
    public DrawingPaintMask PushTextMask(TextLayout layout,Point origin,Rect bounds)
    {
        CheckAccess();Validate(bounds);Finite(origin.X);Finite(origin.Y);_=GetCaretBounds(layout,0);
        var scope=_states.Save(()=>
        {
            WasmDrawingInterop.PushTextMask(ImmediateSession,bounds.X,bounds.Y,bounds.Width,bounds.Height);
            return ()=>
            {
                WasmDrawingInterop.BeginTextMask(ImmediateSession);
                try{DrawingTextCoverage.Draw(this,layout,origin);}
                finally{WasmDrawingInterop.PopTextMask(ImmediateSession);}
            };
        });
        return new(this,scope);
    }
    public IDrawingState PushBlur(double sigma, long budgetBytes, Rect sourceBounds)
        => PushBlurCore(sigma, budgetBytes, sourceBounds);
    private IDrawingState PushBlurCore(double sigma, long budgetBytes, Rect? sourceBounds)
    {
        _ = new DrawingBlurEffect(sigma);
#if MXUI_WASM_SKIA
        return PushSkiaRasterEffect(0, sigma, 0, 0, default, budgetBytes, sourceBounds);
#else
        var physicalSigma = sigma * Math.Max(_scaleX, _scaleY);
        return PushRasterEffect($"blur({CssNumber(physicalSigma)}px)", budgetBytes, sourceBounds);
#endif
    }
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        Color color, long budgetBytes)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, null);
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        Color color, long budgetBytes, Rect sourceBounds)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, sourceBounds);
    private IDrawingState PushDropShadowCore(double sigma, double offsetX, double offsetY,
        Color color, long budgetBytes, Rect? sourceBounds)
    {
        _ = new DrawingDropShadowEffect(sigma, offsetX, offsetY, color);
#if MXUI_WASM_SKIA
        return PushSkiaRasterEffect(1, sigma, offsetX, offsetY, color, budgetBytes, sourceBounds);
#else
        var physicalSigma = sigma * Math.Max(_scaleX, _scaleY);
        return PushRasterEffect($"drop-shadow({CssNumber(offsetX * _scaleX)}px " +
            $"{CssNumber(offsetY * _scaleY)}px {CssNumber(physicalSigma)}px {Css(color)})",
            budgetBytes, sourceBounds);
#endif
    }
#if MXUI_WASM_SKIA
    private IDrawingState PushSkiaRasterEffect(int kind, double sigma, double dx, double dy, Color color, long budgetBytes, Rect? source)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (source is Rect supplied) Validate(supplied);
        return _states.Save(() =>
        {
            var area = source ?? default;
            WasmDrawingInterop.PushGpuRasterEffect(ImmediateSession, kind, sigma, dx, dy, Css(color), source is not null,
                area.X, area.Y, area.Width, area.Height, budgetBytes);
            return () => WasmDrawingInterop.PopRasterEffect(ImmediateSession);
        });
    }
#endif
    /// <summary>3D projection: each renderer composites the captured layer natively (DOM: CSS matrix3d; Skia: perspective
    /// matrix filter; WebGL2: perspective-correct quad; Canvas2D: an affine triangle mesh of native drawImage calls).</summary>
    public IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key)
    {
        CheckAccess();
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (sourceBounds is Rect supplied) Validate(supplied);
        if (!transform.TryInvert(out _)) throw new ArgumentOutOfRangeException(nameof(transform), "An edge-on projection has no visible output.");
        var matrix = new[] { transform.M11, transform.M12, transform.M13, transform.M21, transform.M22, transform.M23, transform.M31, transform.M32, transform.M33 };
        return _states.Save(() =>
        {
            var area = sourceBounds ?? default;
            WasmDrawingInterop.PushProjection(ImmediateSession, matrix, sourceBounds is not null, area.X, area.Y, area.Width, area.Height, budgetBytes);
            return () => WasmDrawingInterop.PopProjection(ImmediateSession);
        });
    }
#if MXUI_WEBGL2
    public bool SupportsShaderEffects => true;

    private static class ShaderFallback
    {
        internal static readonly DrawingImage Transparent = DrawingImage.FromRgba32(1, 1, new byte[4]);
    }

    public IDrawingState PushShaderEffect(DrawingShaderEffect effect, Rect elementBounds, Rect? layerBounds, long budgetBytes)
    {
        CheckAccess();
        ArgumentNullException.ThrowIfNull(effect);
        if (elementBounds.IsEmpty) return Save();
        effect.Shader.Sources.TryGetValue("GLSLES300", out var source);
        int status = WasmDrawingInterop.PrepareShader(ImmediateSession, effect.Shader.Name, source ?? string.Empty);
        if (status < 0) return Save();
        if (status == 0) return new PendingShaderState(Save());
        return _states.Save(() =>
        {
            var r = layerBounds.GetValueOrDefault();
            var m = WasmDrawingInterop.PushShader(ImmediateSession, layerBounds.HasValue, r.X, r.Y, r.Width, r.Height, budgetBytes);
            var matrix = new DrawingTransform(m[0], m[1], m[2], m[3], m[4], m[5]);
            var data = new float[DrawingShaderLayout.ValueOffset + ((effect.Values.Length + 3) & ~3)];
            DrawingShaderLayout.Write(data, effect, elementBounds, matrix, m[6], m[7], (int)m[8]);
            WasmDrawingInterop.SetShaderData(ImmediateSession, Array.ConvertAll(data, static v => (double)v));
            foreach (var image in effect.Images)
            {
                var input = image ?? ShaderFallback.Transparent;
                var state = GetImageUploadState(input);
                WasmDrawingInterop.SetShaderImage(ImmediateSession, state.Token,
                    state.Uploaded ? Span<byte>.Empty : input.CopyRgba32Pixels().AsSpan(), input.PixelWidth, input.PixelHeight);
                state.Uploaded = true;
            }
            return () => WasmDrawingInterop.PopRasterEffect(ImmediateSession);
        });
    }

    public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
        => ColorLayer(DrawingColorFilterKernels.MatrixUniforms(matrix), interpolation, sourceBounds, budgetBytes);

    public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
        => ColorLayer(DrawingColorFilterKernels.TransferUniforms(transfer, interpolation), interpolation, sourceBounds, budgetBytes);

    private IDrawingState ColorLayer(float[] values, DrawingColorInterpolation interpolation, Rect? bounds, long budget)
    {
        CheckAccess();
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        if (budget <= 0) throw new ArgumentOutOfRangeException(nameof(budget));
        if (bounds is Rect supplied) Validate(supplied);
        return _states.Save(() =>
        {
            var rect = bounds.GetValueOrDefault();
            WasmDrawingInterop.PushColorFilter(ImmediateSession, Array.ConvertAll(values, static v => (double)v),
                interpolation == DrawingColorInterpolation.LinearRgb, bounds.HasValue, rect.X, rect.Y, rect.Width, rect.Height, budget);
            return () => WasmDrawingInterop.PopRasterEffect(ImmediateSession);
        });
    }
#elif !MXUI_WASM_DOM
    public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        CheckAccess();
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (sourceBounds is Rect supplied) Validate(supplied);
        if (matrix.IsIdentity) return Save();
        return PushCpuColorFilter(sourceBounds, budgetBytes,
            image => DrawingColorFilterKernels.Apply(image, matrix, interpolation));
    }

    public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        CheckAccess();
        ArgumentNullException.ThrowIfNull(transfer);
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (sourceBounds is Rect supplied) Validate(supplied);
        if (transfer.IsIdentity) return Save();
        return PushCpuColorFilter(sourceBounds, budgetBytes,
            image => DrawingColorFilterKernels.Apply(image, transfer, interpolation));
    }

    private IDrawingState PushCpuColorFilter(Rect? bounds, long budget, Func<DrawingImage, DrawingImage> apply)
        => ClippedLayer.Push(this, bounds, () => _states.Save(() =>
        {
            var r = bounds.GetValueOrDefault();
            var info = WasmDrawingInterop.PushPixelLayer(ImmediateSession, bounds.HasValue, r.X, r.Y, r.Width, r.Height, budget);
            return () =>
            {
                byte[] result = Array.Empty<byte>();
                try
                {
                    var width = checked((int)info[0]);
                    var height = checked((int)info[1]);
                    var pixels = new byte[checked(width * height * 4)];
                    WasmDrawingInterop.ReadPixelLayer(ImmediateSession, pixels);
                    result = ApplyColorFilterPremul(pixels, width, height, apply);
                }
                finally { WasmDrawingInterop.PopPixelLayer(_session, result); }
            };
        }));

    private static byte[] ApplyColorFilterPremul(byte[] premul, int width, int height, Func<DrawingImage, DrawingImage> apply)
    {
        for (int i = 0; i < premul.Length; i += 4)
        {
            int a = premul[i + 3];
            if (a == 0) { premul[i] = premul[i + 1] = premul[i + 2] = 0; continue; }
            if (a == 255) continue;
            premul[i] = (byte)Math.Min(255, (premul[i] * 255 + (a >> 1)) / a);
            premul[i + 1] = (byte)Math.Min(255, (premul[i + 1] * 255 + (a >> 1)) / a);
            premul[i + 2] = (byte)Math.Min(255, (premul[i + 2] * 255 + (a >> 1)) / a);
        }
        var filtered = apply(DrawingImage.FromOwnedRgba32(width, height, premul));
        var straight = filtered.PixelsForReadOnlyUse;
        var output = new byte[straight.Length];
        for (int i = 0; i < straight.Length; i += 4)
        {
            int a = straight[i + 3];
            output[i + 3] = (byte)a;
            if (a == 0) continue;
            if (a == 255)
            {
                output[i] = straight[i];
                output[i + 1] = straight[i + 1];
                output[i + 2] = straight[i + 2];
                continue;
            }
            output[i] = (byte)((straight[i] * a + 127) / 255);
            output[i + 1] = (byte)((straight[i + 1] * a + 127) / 255);
            output[i + 2] = (byte)((straight[i + 2] * a + 127) / 255);
        }
        return output;
    }
#endif

#if !MXUI_WASM_DOM
    public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? bounds, long budget)
    {
        if (effect is null) throw new ArgumentNullException(nameof(effect));
        if (budget <= 0) throw new ArgumentOutOfRangeException(nameof(budget));
        return ClippedLayer.Push(this, bounds, () => _states.Save(() =>
        {
            var r = bounds.GetValueOrDefault();
            var info = WasmDrawingInterop.PushPixelLayer(ImmediateSession, bounds.HasValue, r.X, r.Y, r.Width, r.Height, budget);
            return () =>
            {
                byte[] result = Array.Empty<byte>();
                try
                {
                    var width = checked((int)info[0]);
                    var height = checked((int)info[1]);
                    var pixels = new byte[checked(width * height * 4)];
                    WasmDrawingInterop.ReadPixelLayer(ImmediateSession, pixels);
                    result = DrawingPixelEffects.Run(effect, pixels, width, height, info[2]);
                }
                finally { WasmDrawingInterop.PopPixelLayer(_session, result); }
            };
        }));
    }
#endif

    private IDrawingState PushRasterEffect(string filter, long budgetBytes, Rect? sourceBounds)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (sourceBounds is null && checked((long)_pixelWidth * _pixelHeight * 8) > budgetBytes)
            throw new InvalidOperationException("Drawing effect layer budget exceeded.");
        return _states.Save(() =>
        {
            var bounds = sourceBounds ?? new Rect(0, 0, 0, 0);
            WasmDrawingInterop.PushRasterEffect(ImmediateSession, filter, sourceBounds is not null,
                bounds.X, bounds.Y, bounds.Width, bounds.Height, budgetBytes);
            return () => WasmDrawingInterop.PopRasterEffect(ImmediateSession);
        });
    }
    private static string CssNumber(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            throw new ArgumentOutOfRangeException(nameof(value));
        return value.ToString("R", CultureInfo.InvariantCulture);
    }
    public void ConcatTransform(DrawingTransform t) => _states.Concat(t, this, static (session, value) =>
        session._commands.Add(2, stackalloc double[] { value.M11, value.M12, value.M21, value.M22, value.OffsetX, value.OffsetY }));
    public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
#if MXUI_WASM_DOM
        var data = Encode(path);
        _states.Materialize();
        if (data.Length > WasmDrawingCommands.MaximumPacketLength - 3)
            WasmDrawingInterop.ClipPath(ImmediateSession, data, fillRule == DrawingFillRule.EvenOdd);
        else
            _commands.Path(7, data, stackalloc double[] { fillRule == DrawingFillRule.EvenOdd ? 1 : 0 });
#else
        var encoded = EncodePathEntry(path);
        _states.Materialize();
        if (encoded.Data.Length > WasmDrawingCommands.MaximumPacketLength - 4)
            WasmDrawingInterop.ClipPath(ImmediateSession, encoded.Data, fillRule == DrawingFillRule.EvenOdd);
        else
            _commands.Path(13, encoded.Data, stackalloc double[] { encoded.Id, fillRule == DrawingFillRule.EvenOdd ? 1 : 0 });
#endif
    }
    public void ClipRectangle(Rect bounds)
    {
        CheckAccess(); Validate(bounds);
        _states.Materialize();
        _commands.Add(3, stackalloc double[] { bounds.X, bounds.Y, bounds.Width, bounds.Height });
    }
    void IDrawingContext.FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule)
    {
        CheckAccess();
        FillPath(DrawingPath.FromPath(path), color, fillRule);
    }
    void IDrawingContext.StrokePath(IDrawingPath path, Color color, double width)
    {
        CheckAccess();
        StrokePath(DrawingPath.FromPath(path), color, width);
    }

    public void FillPath(DrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
#if MXUI_WASM_DOM
        var data = Encode(path);
        if (data.Length > WasmDrawingCommands.MaximumPacketLength - 7)
            WasmDrawingInterop.DrawPath(ImmediateSession, data, Css(color), fillRule == DrawingFillRule.EvenOdd, 0);
        else
            _commands.Path(8, data, stackalloc double[] { WasmDrawingCommands.Color(color), fillRule == DrawingFillRule.EvenOdd ? 1 : 0, 0, 0, 0 });
#else
        var encoded = EncodePathEntry(path);
        if (encoded.Data.Length > WasmDrawingCommands.MaximumPacketLength - 8)
            WasmDrawingInterop.DrawPath(ImmediateSession, encoded.Data, Css(color), fillRule == DrawingFillRule.EvenOdd, 0);
        else
            _commands.Path(14, encoded.Data, stackalloc double[] { encoded.Id, WasmDrawingCommands.Color(color), fillRule == DrawingFillRule.EvenOdd ? 1 : 0, 0, 0, 0 });
#endif
    }
    public void StrokePath(DrawingPath path, Color color, double width = 1)
    {
        CheckAccess();
        StrokePath(path, color, new DrawingStrokeStyle(width));
    }
    public void StrokePath(DrawingPath path, Color color, DrawingStrokeStyle style)
    {
        CheckAccess(); DrawingPathValidation.Stroke(path, style);
        // Use the common run/connection geometry for extended strokes. Fill once
        // with NonZero so overlapping caps do not multiply translucent opacity.
        if (style.Join == DrawingLineJoin.Miter || (style.DashPattern.Count > 0 && style.Cap != DrawingLineCap.Flat))
        {
            FillPath(path.StrokeToFillPath(style), color);
            return;
        }
#if MXUI_WEBGL2
        // The common outline builder preserves dash phase, caps and joins. The GPU
        // fills its whole union once, avoiding extra opacity where segments overlap.
        FillPath(path.StrokeToFillPath(style, 0.25 / Math.Max(_scaleX, _scaleY)), color);
#else
        if (style.DashPattern.Count > 0)
            WasmDrawingInterop.StrokeDashedPath(ImmediateSession, Encode(path), Css(color), style.Width, (int)style.Join, style.CopyDashPattern(), style.DashOffset);
        else
        {
#if MXUI_WASM_DOM
            var data = Encode(path);
            if (data.Length > WasmDrawingCommands.MaximumPacketLength - 7)
                WasmDrawingInterop.DrawPath(ImmediateSession, data, Css(color), false, style.Width, (int)style.Cap, (int)style.Join);
            else
                _commands.Path(8, data, stackalloc double[] { WasmDrawingCommands.Color(color), 0, style.Width, (int)style.Cap, (int)style.Join });
#else
            var encoded = EncodePathEntry(path);
            if (encoded.Data.Length > WasmDrawingCommands.MaximumPacketLength - 8)
                WasmDrawingInterop.DrawPath(ImmediateSession, encoded.Data, Css(color), false, style.Width, (int)style.Cap, (int)style.Join);
            else
                _commands.Path(14, encoded.Data, stackalloc double[] { encoded.Id, WasmDrawingCommands.Color(color), 0, style.Width, (int)style.Cap, (int)style.Join });
#endif
        }
#endif
    }
    // DrawingPath 是校验后的不可变对象（drawing.js 侧同口径注释），编码结果按实例缓存：
    // 同一条路径每帧、每个消费者只编码一次。ConditionalWeakTable 跟随实例生命周期，
    // 不延长任何对象；GetValue 线程安全（绘制虽在 UI 线程，静态表不做多余假设）。
    private sealed class EncodedPath
    {
        public EncodedPath(int id, double[] data) { Id = id; Data = data; }
        public int Id { get; }
        public double[] Data { get; }
    }

    private static int _nextPathId;
    private static readonly ConditionalWeakTable<DrawingPath, EncodedPath> PathEncodingCache = new();

    private static EncodedPath EncodePathEntry(DrawingPath path)
        => PathEncodingCache.GetValue(path, static path =>
        {
            var data = new double[checked(path.Commands.Count * 7)];
            var i = 0;
            foreach (var c in path.Commands)
            {
                data[i++] = (int)c.Kind;
                data[i++] = c.P1.X; data[i++] = c.P1.Y;
                data[i++] = c.P2.X; data[i++] = c.P2.Y;
                data[i++] = c.P3.X; data[i++] = c.P3.Y;
            }
            return new EncodedPath(System.Threading.Interlocked.Increment(ref _nextPathId), data);
        });

    private static double[] Encode(DrawingPath path) => EncodePathEntry(path).Data;
#if !MXUI_WASM_DOM
    public bool TryClipRoundedRectangle(Rect bounds, CornerRadius corners)
    {
        CheckAccess();
        if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out var radius)) return false;
        _states.Materialize();
        if (bounds.IsEmpty || radius == 0)
            _commands.Add(3, stackalloc double[] { bounds.X, bounds.Y, bounds.Width, bounds.Height });
        else
            _commands.Add(21, stackalloc double[] { bounds.X, bounds.Y, bounds.Width, bounds.Height, radius });
        return true;
    }
#endif
    public bool TryFillRoundedRectangle(Rect bounds, CornerRadius corners, Brush brush)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out var radius)) return false;
        if (brush is not SolidColorBrush solid) return false;
        if (!bounds.IsEmpty)
            _commands.Add(10, stackalloc double[] { bounds.X, bounds.Y, bounds.Width, bounds.Height, radius, WasmDrawingCommands.Color(solid.Color) });
        return true;
    }
    public bool TryStrokeRoundedRectangle(Rect bounds, CornerRadius corners, Color color, double width)
    {
        CheckAccess(); _ = new DrawingStrokeStyle(width);
        if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out var radius)) return false;
        if (!bounds.IsEmpty)
            _commands.Add(11, stackalloc double[] { bounds.X, bounds.Y, bounds.Width, bounds.Height, radius, width, WasmDrawingCommands.Color(color) });
        return true;
    }
    public void FillRectangle(Rect bounds, Color color)
    {
        CheckAccess(); Validate(bounds);
        if (!bounds.IsEmpty) _commands.Add(4, stackalloc double[] { bounds.X, bounds.Y, bounds.Width, bounds.Height, WasmDrawingCommands.Color(color) });
    }
    public void FillEllipse(Rect bounds, Color color)
    {
        CheckAccess(); Validate(bounds);
        if (!bounds.IsEmpty) _commands.Add(5, stackalloc double[] { bounds.X, bounds.Y, bounds.Width, bounds.Height, WasmDrawingCommands.Color(color) });
    }
    public void DrawLine(Point start, Point end, Color color, double width = 1)
    {
        CheckAccess();
        Finite(start.X); Finite(start.Y); Finite(end.X); Finite(end.Y); Finite(width);
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        _commands.Add(6, stackalloc double[] { start.X, start.Y, end.X, end.Y, WasmDrawingCommands.Color(color), width });
    }
    public void DrawImage(DrawingImage image, Rect source, Rect destination)
        => DrawImage(image, source, destination, ImageSampling.Linear);
    public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling)
    {
        CheckAccess();
        if (image is null) throw new ArgumentNullException(nameof(image));
        var smoothing = Smoothing(sampling);
        image.ValidateSourceRectangle(source);
        Validate(destination, nameof(destination));
        if (source.IsEmpty || destination.IsEmpty) return;
        var state = GetImageUploadState(image);
        // 首帧才拷贝像素并上传；命中 JS 缓存后传空 Memory —— CopyRgba32Pixels 的全量拷贝
        // 与 wasm→JS 编组按图片实例只发生一次（JS 侧先查缓存，不会读空 Memory）。
        var rgba = state.Uploaded ? Span<byte>.Empty : image.CopyRgba32Pixels().AsSpan();
        WasmDrawingInterop.DrawImage(ImmediateSession, state.Token, rgba, image.PixelWidth, image.PixelHeight,
            source.X, source.Y, source.Width, source.Height,
            destination.X, destination.Y, destination.Width, destination.Height,
            smoothing);
        state.Uploaded = true;   // 仅成功后置位：失败时 JS 未缓存，下一帧重新上传
    }
    public void FillRectangle(Rect bounds, DrawingImageBrush brush)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(bounds);
        if (bounds.IsEmpty) return;
        FillImageBrush(Array.Empty<double>(), false, false, bounds, brush);
    }
    public void FillPath(DrawingPath path, Rect brushBounds, DrawingImageBrush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(brushBounds, nameof(brushBounds));
        if (path.Commands.Count == 0 || brushBounds.IsEmpty) return;
        FillImageBrush(Encode(path), true, fillRule == DrawingFillRule.EvenOdd, brushBounds, brush);
    }
    private void FillImageBrush(double[] path, bool hasPath, bool evenOdd, Rect bounds, DrawingImageBrush brush)
    {
        var tiles = DrawingImageBrushProjection.EnumerateTiles(brush, bounds).ToArray();
        var encoded = new double[checked(tiles.Length * 10)];
        var offset = 0;
        foreach (var tile in tiles)
        {
            encoded[offset++] = tile.Source.X;
            encoded[offset++] = tile.Source.Y;
            encoded[offset++] = tile.Source.Width;
            encoded[offset++] = tile.Source.Height;
            encoded[offset++] = tile.Destination.X;
            encoded[offset++] = tile.Destination.Y;
            encoded[offset++] = tile.Destination.Width;
            encoded[offset++] = tile.Destination.Height;
            encoded[offset++] = tile.FlipX ? 1 : 0;
            encoded[offset++] = tile.FlipY ? 1 : 0;
        }
        var state = GetImageUploadState(brush.Image);
        var rgba = state.Uploaded ? Span<byte>.Empty : brush.Image.CopyRgba32Pixels().AsSpan();
        WasmDrawingInterop.FillImageBrush(ImmediateSession, state.Token, rgba,
            brush.Image.PixelWidth, brush.Image.PixelHeight, path, hasPath, evenOdd,
            bounds.X, bounds.Y, bounds.Width, bounds.Height, encoded,
            Smoothing(brush.Sampling));
        state.Uploaded = true;
    }

    // —— 解码图片的跨帧上传缓存（配合 drawing.js 的 WeakMap，2026-10-01）——
    // DrawingImage 实例是稳定的解码产物：按实例铸造一次性 JS token，首帧上传像素、
    // 之后传 null 复用 JS 侧缓存的 staging 画布。ConditionalWeakTable 条目随图片实例
    // 回收，token 随之失活，JS WeakMap 条目跟着可回收 —— 不需要清扫器。
    // UI 线程约定与绘制会话一致（R-7 同款），无并发访问。
    private sealed class ImageUploadState
    {
        public JSObject Token = null!;
        public bool Uploaded;
    }

    private static readonly ConditionalWeakTable<DrawingImage, ImageUploadState> ImageUploads = new();

    private static ImageUploadState GetImageUploadState(DrawingImage image)
        => ImageUploads.GetValue(image, static _ => new ImageUploadState { Token = WasmDrawingInterop.CreateImageToken() });
    private static bool Smoothing(ImageSampling sampling)
        => sampling switch
        {
            ImageSampling.Linear => true,
            ImageSampling.Nearest => false,
            ImageSampling.HighQuality => true, // the platform's best is its bilinear filter
            _ => throw new ArgumentOutOfRangeException(nameof(sampling))
        };
    public void DrawText(string text, Point origin, Color color, FontDescriptor? style = null)
    {
        CheckAccess();
        if (text is null) throw new ArgumentNullException(nameof(text));
        Finite(origin.X); Finite(origin.Y);
        if (text.Length == 0) return;
        style ??= new FontDescriptor();
        WasmDrawingInterop.DrawText(ImmediateSession, text, origin.X, origin.Y, Css(color), WasmFonts.FamilyList(style),
            style.FontSize, style.Weight.ToOpenTypeWeight(), style.Style == FontStyle.Italic);
    }
    // "stretch|letterSpacing" for the browser text state; OpenType features have no canvas API.
    internal static string? WasmTypography(FontDescriptor style) =>
        style.Stretch == FontStretch.Normal && style.LetterSpacing == 0 ? null :
        StretchKeyword(style.Stretch) + "|" + style.LetterSpacing.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    internal static string StretchKeyword(FontStretch stretch) => stretch switch
    {
        FontStretch.UltraCondensed => "ultra-condensed", FontStretch.ExtraCondensed => "extra-condensed", FontStretch.Condensed => "condensed",
        FontStretch.SemiCondensed => "semi-condensed", FontStretch.SemiExpanded => "semi-expanded", FontStretch.Expanded => "expanded",
        FontStretch.ExtraExpanded => "extra-expanded", FontStretch.UltraExpanded => "ultra-expanded", _ => "normal"
    };

    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        if (AdvancedTextLayout.RequiresComposition(request)) return AdvancedTextLayout.Create(this, request);
        CheckAccess();
        return CreateTextLayoutCore(request, _session, _textLayoutCache, _layoutOwner, _generation);
    }

    internal static TextLayout MeasureTextLayout(JSObject target, TextLayoutRequest request,
        WasmTextLayoutCache cache, object owner, long generation)
    {
        using var measurement = WasmDrawingInterop.CreateTextMeasurementContext(target);
        TextLayout Shape(TextLayoutRequest value) => CreateTextLayoutCore(value, measurement, cache, owner, generation);
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
    }

    private static TextLayout CreateTextLayoutCore(TextLayoutRequest request, JSObject context,
        WasmTextLayoutCache cache, object owner, long generation)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        var style = request.Style;
        var family = WasmFonts.FamilyList(style);
        // 跨帧布局缓存：键完全决定内容（文本/字体/约束任一变化即新键），没有失效问题；
        // 命中即零 interop、零 measureText、零 JSON 解析。DrawControls 每帧重建布局的
        // 模式（using 后即弃）由此从"每帧全量排版"降为"每帧查表"。
        var key = new WasmTextLayoutKey(request.Text, family, style.FontSize, style.Weight.ToOpenTypeWeight(),
            style.Style == FontStyle.Italic, request.Constraint.Width, request.Constraint.Height,
            (int)request.Wrapping, (int)request.Alignment, (int)request.Trimming, (int)request.Direction,
            request.MaxLines ?? 0, request.LineHeight ?? 0, request.Language, WasmTypography(style));
        if (cache.TryGet(key, out var cached))
        {
            using var hit = RenderPerformanceDiagnostics.Begin("Wasm.Text.CacheHitLease", WasmDrawingInterop.Module);
            return WasmTextLayout.Borrow(request, cached, owner, generation);
        }
        using var timing = RenderPerformanceDiagnostics.Begin("Wasm.Text.CacheMiss", "drawing");
        string bidi;
        using (RenderPerformanceDiagnostics.Begin("Wasm.Text.Bidi", WasmDrawingInterop.Module))
            bidi = WasmTextLayout.ParagraphBidiJson(request);
        // Measurement saves/restores its own font state and does not consume the
        // queued paint transform/clip. It need not split the geometry/text packet.
        JSObject native;
        Span<double> packet = stackalloc double[WasmTextLayoutMetrics.InlineLength];
        packet.Clear(); // An older/stale JS module must fail the version check.
        // Includes the JS call and synchronous browser/CanvasKit layout work;
        // it is not a pure JS engine or GPU execution timer.
        using (RenderPerformanceDiagnostics.Begin("Wasm.Text.InteropCreate", WasmDrawingInterop.Module))
            native = WasmDrawingInterop.CreateTextLayout(context, request.Text, family, style.FontSize,
                style.Weight.ToOpenTypeWeight(), style.Style == FontStyle.Italic,
                request.Constraint.Width, request.Constraint.Height, (int)request.Wrapping, (int)request.Alignment,
                (int)request.Trimming, (int)request.Direction, request.MaxLines ?? 0, request.LineHeight ?? 0,
                request.Language, bidi, MemoryMarshal.AsBytes(packet), WasmTypography(style));
        try
        {
            var required = WasmTextLayoutMetrics.RequiredLength(packet);
            ReadOnlySpan<double> data = packet;
            if (required > packet.Length)
            {
                var complete = new double[required];
                using (RenderPerformanceDiagnostics.Begin("Wasm.Text.MetricsRead", WasmDrawingInterop.Module))
                    WasmDrawingInterop.WriteTextLayoutMetrics(native, MemoryMarshal.AsBytes(complete.AsSpan()));
                data = complete;
            }
            TextLayoutMetrics metrics;
            using (RenderPerformanceDiagnostics.Begin("Wasm.Text.MetricsParse", WasmDrawingInterop.Module))
                metrics = WasmTextLayoutMetrics.Parse(data, request.Text);
            using (RenderPerformanceDiagnostics.Begin("Wasm.Text.CachePublish", WasmDrawingInterop.Module))
            {
                var entry = cache.Add(key, native, metrics);
                return WasmTextLayout.Borrow(request, entry, owner, generation);
            }
        }
        catch
        {
            try { WasmDrawingInterop.DisposeTextLayout(native); }
            finally { native.Dispose(); }
            throw;
        }
    }
    private WasmTextLayout GeometryLayout(TextLayout layout)
    {
        CheckAccess();
        return layout as WasmTextLayout ?? throw new ArgumentException("The layout belongs to a different backend.", nameof(layout));
    }
    public Rect GetCaretBounds(TextLayout layout, int position) { if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, new TextCaretPosition(position)); return GetCaretBounds(layout, new TextCaretPosition(position)); }
    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position)
        { if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, position); return GeometryLayout(layout).GetCaretBounds(_layoutOwner, _generation, position); }
    public int HitTestTextPosition(TextLayout layout, Point point) { if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point).Position.TextPosition; return HitTestText(layout, point).Position.TextPosition; }
    public TextHitTestResult HitTestText(TextLayout layout, Point point)
        { if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point); return GeometryLayout(layout).HitTestText(_layoutOwner, _generation, point); }
    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length)
        { if (layout is AdvancedTextLayout advanced) return advanced.GetTextRangeBounds(this, start, length); return GeometryLayout(layout).GetTextRangeBounds(_layoutOwner, _generation, start, length); }

    public void StrokeTextLayout(TextLayout layout, Point origin, Color color, DrawingStrokeStyle style)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Stroke(this, origin, color, style); return; }
        CheckAccess();Finite(origin.X);Finite(origin.Y);DrawingTextStroke.Padding(style);
        if(layout is not WasmTextLayout wasm)throw new ArgumentException("The layout belongs to another text backend.",nameof(layout));
        WasmDrawingInterop.StrokeTextLayout(ImmediateSession,wasm.GetEntry(_layoutOwner,_generation).Native,origin.X,origin.Y,Css(color),style.Width,(int)style.Cap,(int)style.Join,style.MiterLimit,style.DashOffset,style.CopyDashPattern());
    }
    public void DrawTextLayout(TextLayout layout, Point origin, Color color)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Draw(this, origin, color); return; }
        CheckAccess();
        if (layout is null) throw new ArgumentNullException(nameof(layout));
        Finite(origin.X); Finite(origin.Y);
        if (layout is not WasmTextLayout wasm)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        _commands.Text(wasm.GetEntry(_layoutOwner, _generation), origin.X, origin.Y, color);
    }
    public void FillRectangle(Rect bounds, Brush brush)
    {
        brush = MicroSugar.Mxui.Media.GradientSpread.Normalize(brush, bounds.Size); // standard SpreadMethod
        CheckAccess(); Validate(bounds);
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (bounds.IsEmpty) return;
        if (brush is SolidColorBrush solid) { FillRectangle(bounds, solid.Color); return; }
        if (brush is RadialGradientBrush radial)
        {
            var projection = RequireRadial(bounds, radial);
#if !MXUI_WASM_DOM
            if (TryAddRadialGradientRectangle(bounds, bounds.X + projection.CenterPx.X, bounds.Y + projection.CenterPx.Y,
                bounds.X + projection.OriginPx.X, bounds.Y + projection.OriginPx.Y,
                projection.RadiusXPx, projection.RadiusYPx, radial.GradientStops))
                return;
#endif
            WasmDrawingInterop.FillRadialGradientRectangle(ImmediateSession, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                bounds.X + projection.CenterPx.X, bounds.Y + projection.CenterPx.Y,
                bounds.X + projection.OriginPx.X, bounds.Y + projection.OriginPx.Y,
                projection.RadiusXPx, projection.RadiusYPx, EncodeStops(radial));
            return;
        }
        var gradient = RequireLinear(brush);
        var axis = LinearGradientAxis.Resolve(bounds, gradient);
#if !MXUI_WASM_DOM
        if (TryAddLinearGradientRectangle(bounds, axis.Start.X, axis.Start.Y, axis.End.X, axis.End.Y, gradient.GradientStops))
            return;
#endif
        WasmDrawingInterop.FillLinearGradientRectangle(ImmediateSession, bounds.X, bounds.Y, bounds.Width, bounds.Height,
            axis.Start.X, axis.Start.Y, axis.End.X, axis.End.Y, EncodeStops(gradient));
    }
    public void FillPath(DrawingPath path, Rect brushBounds, Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        brush = MicroSugar.Mxui.Media.GradientSpread.Normalize(brush, brushBounds.Size); // standard SpreadMethod
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule); Validate(brushBounds, nameof(brushBounds));
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (path.Commands.Count == 0 || brushBounds.IsEmpty) return;
        if (brush is SolidColorBrush solid) { FillPath(path, solid.Color, fillRule); return; }
        if (brush is RadialGradientBrush radial)
        {
            var projection = RequireRadial(brushBounds, radial);
#if !MXUI_WASM_DOM
            var radialEncoded = EncodePathEntry(path);
            if (TryAddRadialGradientPath(radialEncoded, fillRule == DrawingFillRule.EvenOdd, brushBounds,
                brushBounds.X + projection.CenterPx.X, brushBounds.Y + projection.CenterPx.Y,
                brushBounds.X + projection.OriginPx.X, brushBounds.Y + projection.OriginPx.Y,
                projection.RadiusXPx, projection.RadiusYPx, radial.GradientStops))
                return;
            var radialData = radialEncoded.Data;
#else
            var radialData = Encode(path);
#endif
            WasmDrawingInterop.FillRadialGradientPath(ImmediateSession, radialData, fillRule == DrawingFillRule.EvenOdd,
                brushBounds.X, brushBounds.Y, brushBounds.Width, brushBounds.Height,
                brushBounds.X + projection.CenterPx.X, brushBounds.Y + projection.CenterPx.Y,
                brushBounds.X + projection.OriginPx.X, brushBounds.Y + projection.OriginPx.Y,
                projection.RadiusXPx, projection.RadiusYPx, EncodeStops(radial));
            return;
        }
        var gradient = RequireLinear(brush);
        var axis = LinearGradientAxis.Resolve(brushBounds, gradient);
#if !MXUI_WASM_DOM
        var linearEncoded = EncodePathEntry(path);
        if (TryAddLinearGradientPath(linearEncoded, fillRule == DrawingFillRule.EvenOdd, brushBounds,
            axis.Start.X, axis.Start.Y, axis.End.X, axis.End.Y, gradient.GradientStops))
            return;
        var linearData = linearEncoded.Data;
#else
        var linearData = Encode(path);
#endif
        WasmDrawingInterop.FillLinearGradientPath(ImmediateSession, linearData, fillRule == DrawingFillRule.EvenOdd,
            brushBounds.X, brushBounds.Y, brushBounds.Width, brushBounds.Height,
            axis.Start.X, axis.Start.Y, axis.End.X, axis.End.Y, EncodeStops(gradient));
    }
#if !MXUI_WASM_DOM
    private bool TryAddLinearGradientRectangle(Rect bounds, double sx, double sy, double ex, double ey, IReadOnlyList<GradientStop> stops)
    {
        var count = stops.Count;
        if (count < 2 || count > 64) return false;
        Span<double> args = stackalloc double[8 + count * 2];
        args[0] = bounds.X; args[1] = bounds.Y; args[2] = bounds.Width; args[3] = bounds.Height;
        args[4] = sx; args[5] = sy; args[6] = ex; args[7] = ey;
        WriteStops(stops, args.Slice(8));
        _commands.Add(17, args);
        return true;
    }
    private bool TryAddRadialGradientRectangle(Rect bounds, double cx, double cy, double ox, double oy, double rx, double ry, IReadOnlyList<GradientStop> stops)
    {
        var count = stops.Count;
        if (count < 2 || count > 64) return false;
        Span<double> args = stackalloc double[10 + count * 2];
        args[0] = bounds.X; args[1] = bounds.Y; args[2] = bounds.Width; args[3] = bounds.Height;
        args[4] = cx; args[5] = cy; args[6] = ox; args[7] = oy; args[8] = rx; args[9] = ry;
        WriteStops(stops, args.Slice(10));
        _commands.Add(18, args);
        return true;
    }
    private bool TryAddLinearGradientPath(EncodedPath encoded, bool evenOdd, Rect bounds, double sx, double sy, double ex, double ey, IReadOnlyList<GradientStop> stops)
    {
        var count = stops.Count;
        var prefixLength = 11 + count * 2;
        if (count < 2 || count > 64 || prefixLength + encoded.Data.Length > WasmDrawingCommands.MaximumPacketLength - 2) return false;
        Span<double> prefix = stackalloc double[prefixLength];
        prefix[0] = encoded.Id; prefix[1] = evenOdd ? 1 : 0;
        prefix[2] = bounds.X; prefix[3] = bounds.Y; prefix[4] = bounds.Width; prefix[5] = bounds.Height;
        prefix[6] = sx; prefix[7] = sy; prefix[8] = ex; prefix[9] = ey; prefix[10] = count;
        WriteStops(stops, prefix.Slice(11));
        _commands.Path(19, encoded.Data, prefix);
        return true;
    }
    private bool TryAddRadialGradientPath(EncodedPath encoded, bool evenOdd, Rect bounds, double cx, double cy, double ox, double oy, double rx, double ry, IReadOnlyList<GradientStop> stops)
    {
        var count = stops.Count;
        var prefixLength = 13 + count * 2;
        if (count < 2 || count > 64 || prefixLength + encoded.Data.Length > WasmDrawingCommands.MaximumPacketLength - 2) return false;
        Span<double> prefix = stackalloc double[prefixLength];
        prefix[0] = encoded.Id; prefix[1] = evenOdd ? 1 : 0;
        prefix[2] = bounds.X; prefix[3] = bounds.Y; prefix[4] = bounds.Width; prefix[5] = bounds.Height;
        prefix[6] = cx; prefix[7] = cy; prefix[8] = ox; prefix[9] = oy; prefix[10] = rx; prefix[11] = ry; prefix[12] = count;
        WriteStops(stops, prefix.Slice(13));
        _commands.Path(20, encoded.Data, prefix);
        return true;
    }
    private static void WriteStops(IReadOnlyList<GradientStop> stops, Span<double> destination)
    {
        var offset = 0;
        for (var i = 0; i < stops.Count; i++)
        {
            var stop = stops[i];
            destination[offset++] = stop.Offset;
            destination[offset++] = WasmDrawingCommands.Color(stop.Color);
        }
    }
#endif
    private static LinearGradientBrush RequireLinear(Brush brush)
        => brush as LinearGradientBrush ?? throw new NotSupportedException($"Drawing brush '{brush.GetType().Name}' is not supported by Canvas2D.");
    private static RadialGradientProjection RequireRadial(Rect bounds, RadialGradientBrush brush)
    {
        var projection = RadialGradientProjection.Project(brush, new Size(bounds.Width, bounds.Height));
        if (projection.RadiusXPx <= 0 || projection.RadiusYPx <= 0)
            throw new ArgumentOutOfRangeException(nameof(bounds));
        var normalizedX = (projection.OriginPx.X - projection.CenterPx.X) / projection.RadiusXPx;
        var normalizedY = (projection.OriginPx.Y - projection.CenterPx.Y) / projection.RadiusYPx;
        if (normalizedX * normalizedX + normalizedY * normalizedY >= 1d)
            throw new NotSupportedException("Canvas2D immediate drawing requires a radial gradient Origin strictly inside its ellipse.");
        return projection;
    }
    private static string EncodeStops(LinearGradientBrush brush)
        => EncodeStops(brush.GradientStops);
    private static string EncodeStops(RadialGradientBrush brush)
        => EncodeStops(brush.GradientStops);
    private static string EncodeStops(IReadOnlyList<GradientStop> stops)
        => string.Join(";", stops.Select(stop => stop.Offset.ToString("R", CultureInfo.InvariantCulture) + "," + Css(stop.Color)));
    // CSS hex uses RGBA, whereas Core Color.ToHtml uses ARGB.
    private static string Css(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}";
    private static void Validate(Rect bounds, string parameterName = "bounds")
    {
        if (!IsFinite(bounds.X) || !IsFinite(bounds.Y) ||
            !IsFinite(bounds.Width) || !IsFinite(bounds.Height) ||
            !IsFinite(bounds.Right) || !IsFinite(bounds.Bottom) ||
            bounds.Width < 0 || bounds.Height < 0)
            throw new ArgumentOutOfRangeException(parameterName);
    }
    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static void Finite(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
    }
    private void CheckAccess()
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(WasmDrawingSession));
    }
    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != _threadId) throw new InvalidOperationException("Drawing must run on the browser UI thread.");
    }
    public void Dispose()
    {
        CheckThread();
        if (_disposed) return;
        _disposed = true;
        DrawingSessionCleanup.Run(
            () => _states.Close(),
            _commands.Flush,
#if MXUI_WASM_DOM
            SubmitDomFrame,
#else
            () => WasmDrawingInterop.End(_session),
#endif
            _commands.Dispose,
            () => _session.Dispose(),
            _onDisposed);
    }
}
