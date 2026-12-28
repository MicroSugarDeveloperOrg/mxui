using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

internal interface IOhosWindowBuffer
{
    uint Sequence { get; }
    void Configure(nint window, int width, int height);
    nint Acquire(nint window, int width, int height);
    void Release(bool submit, Rect? pixelRepair = null);
}

// Created only by the software registration. GLES and Vulkan own their own queues.
internal sealed class OhosSoftwareSurface(OhosRenderSurfaceHost host, IOhosWindowBuffer target) :
    IDrawingSurfaceFeature, IRenderSurfaceRasterFrameFeature, IRenderSurfacePreShowTextLayoutFeature, ITextLayoutProvider, IFontCoverageSource,
    IRenderSurfaceDamageFeature, IRenderSurfaceContinuationFeature
{
    internal static readonly GlassSnapshotFeature Snapshot = new(new OhosDrawingSnapshotBackend());
    private int _width, _height;
    private readonly OhosBufferDamage _history = new();
    private Rect? _damage;

    public void SetDamage(Rect? logicalBounds) => _damage = logicalBounds;

    internal void Invalidate(long generation)
    {
        _history.Clear();
        _damage = null;
        _text.SetGeneration(generation);
        _shadows.Clear();
    }
    private RenderSurfaceInfo? _info;
    private Session? _session;
    private readonly OhosTextCache _text = new();
    private readonly OhosShadowPool _shadows = new();

    internal void Trim()
    {
        _history.Clear();
        _damage = null;
        _text.ClearLines();
        _shadows.Clear();
    }

    public TextLayout? CreateTextLayout(TextLayoutRequest request)
        => host.IsAvailable ? _text.Create(request, host.Info.Generation) : null;

    TextLayout ITextLayoutProvider.CreateTextLayout(TextLayoutRequest request)
        => CreateTextLayout(request) ?? throw new NotSupportedException("Text measurement is unavailable.");

    ITextFormatter ITextLayoutProvider.CreateTextFormatter(TextLayoutRequest paragraph)
        => new RetainedParagraph(this, paragraph ?? throw new ArgumentNullException(nameof(paragraph)));

    IFontCoverage? IFontCoverageSource.FontCoverage => OhosFonts.Coverage;

    public IDrawingSession BeginDraw()
    {
        if (!host.CanDraw || _info != null)
            throw new InvalidOperationException("Software drawing requires an active frame without another submission.");
        var info = host.Info;
        if (info.PixelWidth != _width || info.PixelHeight != _height)
        {
            _width = _height = 0;
            target.Configure(host.NativeWindowHandle, info.PixelWidth, info.PixelHeight);
            _width = info.PixelWidth;
            _height = info.PixelHeight;
        }
        try
        {
            var canvas = target.Acquire(host.NativeWindowHandle, _width, _height);
            if (canvas == 0) throw new InvalidOperationException("No OH_Drawing canvas.");
            _text.SetGeneration(info.Generation);
            _info = info;
            Rect? repair = _history.Acquire(target.Sequence, _damage, info);
            _damage = null;
            return _session = new Session(new OhosDrawingSnapshotBackend.OhosDrawingContext(canvas, _text, shadows: _shadows), info, repair);
        }
        catch
        {
            _info = null;
            _history.Clear();
            target.Release(false);
            throw;
        }
    }

    /// <summary>Draws outside the frame into tightly packed premultiplied BGRA pixels.</summary>
    internal unsafe byte[] Paint(RenderSurfaceInfo info, Action<IDrawingContext> painter)
    {
        nint bitmap = Abi.OH_Drawing_BitmapCreate(), canvas = 0;
        if (bitmap == 0) throw new InvalidOperationException("OH_Drawing_BitmapCreate failed.");
        try
        {
            var format = new OhosDrawingBitmapFormat { ColorFormat = OhosColorFormat.Bgra8888, AlphaFormat = OhosAlphaFormat.Premul };
            Abi.OH_Drawing_BitmapBuild(bitmap, (uint)info.PixelWidth, (uint)info.PixelHeight, (nint)(&format));
            canvas = Abi.OH_Drawing_CanvasCreate();
            if (canvas == 0) throw new InvalidOperationException("Canvas creation failed.");
            Abi.OH_Drawing_CanvasBind(canvas, bitmap);
            Abi.OH_Drawing_CanvasClear(canvas, 0);
            using (var context = new OhosDrawingSnapshotBackend.OhosDrawingContext(canvas, _text, shadows: _shadows))
            {
                context.SetScale(info);
                painter(context);
            }
            nint pixels = Abi.OH_Drawing_BitmapGetPixels(bitmap);
            if (pixels == 0) throw new InvalidOperationException("OH_Drawing_BitmapGetPixels returned null.");
            return new ReadOnlySpan<byte>((void*)pixels, checked(info.PixelWidth * info.PixelHeight * 4)).ToArray();
        }
        finally
        {
            if (canvas != 0) Abi.OH_Drawing_CanvasDestroy(canvas);
            Abi.OH_Drawing_BitmapDestroy(bitmap);
        }
    }

    public RasterFrameChannelOrder ChannelOrder => RasterFrameChannelOrder.Rgba32;

    public bool TryPresentRasterFrame(RenderSurfaceInfo info, nint pixels, int rowBytes)
    {
        if (!host.CanDraw || _info != null || pixels == 0 || info.PixelWidth != host.Info.PixelWidth ||
            info.PixelHeight != host.Info.PixelHeight || info.Generation != host.Info.Generation ||
            rowBytes < info.PixelWidth * 4L) return false;
        _damage = null;
        var session = (Session)BeginDraw();
        try { session.DrawRaster(pixels, rowBytes); }
        catch { session.Abort(); throw; }
        session.Dispose();
        return true;
    }

    internal void Complete(bool success)
    {
        if (_session is not { } session) return;
        bool submit = success && session.Ready && host.CanDraw && ReferenceEquals(host.Info, _info);
        _session = null;
        _info = null;
        try
        {
            try { session.Abort(); }
            finally { target.Release(submit, submit ? _history.PixelRepair : null); }
        }
        catch
        {
            _history.Clear();
            throw;
        }
        if (!submit) _history.Clear();
    }

    internal void Reset()
    {
        _width = _height = 0;
        _history.Clear();
        _damage = null;
        try { Complete(false); }
        finally { _shadows.Clear(); _text.Clear(); }
    }

    private sealed class Session(OhosDrawingSnapshotBackend.OhosDrawingContext context, RenderSurfaceInfo info, Rect? repair)
        : IAbortableDrawingSession, IDrawingSessionDamage
    {
        public Rect? RepaintBounds { get; } = repair;
        private bool _closed;
        internal bool Ready { get; private set; }
        public IDrawingContext Context
        {
            get
            {
                ObjectDisposedException.ThrowIf(_closed, this);
                context.Prepare(info, RepaintBounds);
                return context;
            }
        }
        internal void DrawRaster(nint pixels, int rowBytes) =>
            context.DrawRaster(pixels, info.PixelWidth, info.PixelHeight, rowBytes);

        public void Abort()
        {
            if (_closed) return;
            _closed = true;
            context.Dispose();
        }

        public void Dispose()
        {
            if (_closed) return;
            Abort();
            Ready = true;
        }
    }
}
