using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering;

/// <summary>Main-browser-thread canvas host. Register with UseWasmDrawing/UseWasmRenderSurface before RunAsync.
/// Does not choose a context by default. Optional drawing support selects Canvas2D on BeginDraw.</summary>
/// <remarks>
/// 实现 <see cref="IRenderSurfaceDamageHost"/>：Canvas2D 位图在帧间保留像素，宿主只承诺
/// "脏区之外的像素不被破坏"（drawing.js 的 damage 帧只 clearRect 脏区带），换取
/// RenderSurfaceController 按脏区下发 + SceneCuller 场景剔除 —— 悬停/输入等小幅失效
/// 不再触发全幅重绘。
/// </remarks>
public sealed partial class WasmRenderSurfaceHost : IRenderSurfaceHost, IDeferredCompositionSurface, IRenderSurfaceFailureFeature, IRenderSurfaceResourceRecoveryFeature, IWasmCanvasFeature, IDrawingSurfaceFeature, global::MicroSugar.Mxui.Typography.IFontCoverageSource, IDetachedLayoutSource, IRenderSurfaceTransientPreShowTextLayoutFeature, IRenderSurfaceSemanticFeature, IRenderSurfaceDamageFeature, IRenderSurfaceRegionDamageFeature, IRenderSurfaceExposeHost, IRenderSurfaceCursorFeature, IRenderSurfaceFrameClockFeature, IRenderSurfaceRasterFrameFeature
{
    global::MicroSugar.Mxui.Typography.IFontCoverage global::MicroSugar.Mxui.Typography.IFontCoverageSource.FontCoverage => WasmDrawingSession.BrowserCoverage;

    public string FrameClock => "Browser requestAnimationFrame";
    public bool IsDisplaySynchronized => true;
    public Exception? SynchronizationError => null;
    public void SetCursor(MicroSugar.Mxui.Input.CursorShape shape)
    {
        CheckThread();
        if (_disposed) return;
        DomApiInterop.SetCursor(_canvas, PanelHandler.CursorShapeToCss(shape));
    }
    private readonly DrawingSemanticBridge _semantics;
    private readonly WasmSemanticSerializer _semanticSerializer = new();
    private readonly HashSet<int> _queriedSemanticIds = new();
    private Func<int, DrawingSemanticTextState?>? _readSemanticText;
    public void SetSemanticRoot(IDrawingContent? content)
    {
        CheckThread();
        if (!ReferenceEquals(content, _semantics.Root)) { RenderInterop.ClearAnnouncement(_canvas); _semanticSerializer.Clear(); _queriedSemanticIds.Clear(); }
        _semantics.SetRoot(content);
    }
    private void UpdateSemantics()
    {
        if (_disposed) return;
        IReadOnlyList<DrawingSemanticNode> nodes;
        using (RenderPerformanceDiagnostics.Begin("Wasm.Semantics.Snapshot", nameof(WasmRenderSurfaceHost))) nodes = _semantics.Snapshot();
        var published = new List<DrawingSemanticNode>(nodes);
        foreach (var id in _queriedSemanticIds.ToArray())
            if (_semantics.TryGetNode(id, out var logical)) { if (published.All(node => node.Id != id)) published.Add(logical); }
            else _queriedSemanticIds.Remove(id);
        // Virtual occurrence parents bypass transient template wrappers, exactly as native adapters do.
        for (var i = 0; i < published.Count; i++) published[i] = WasmSemanticSerializer.WithParent(published[i], _semantics.GetParent(published[i].Id));
        var rows = _semanticSerializer.SerializeDelta(published, _readSemanticText ??= id =>
            _semantics.TryGetTextState(id, out var state) ? state : null);
        if (_domPresentation is not null || rows != "\u0001D" || _semanticSerializer.HasTextBoxes)
            using (RenderPerformanceDiagnostics.Begin("Wasm.Semantics.Publish", nameof(WasmRenderSurfaceHost))) RenderInterop.SyncSemantics(_state, rows);
        _domPresentation?.SyncEditors(_state, _semantics, published);
    }
    private readonly JSObject _state, _canvas;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private bool _disposed;
    private readonly bool _enableDrawing;
    private readonly IWasmDomPresentation? _domPresentation;
    private readonly SurfaceLayoutLifetime _layoutOwner;
    private readonly WasmTextLayoutCache _textLayoutCache;
    private bool _inFrame;
    private IDrawingSession? _drawingSession;
    private WasmSurfaceInput? _input;
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; }
    private bool _available;
    public bool IsAvailable => _available && LastError is null;
    public Exception? LastError { get; private set; }
    public bool IsRecovering => false;
    public bool IsRecoveryReady => !_disposed && !_disposing && LastError is null;
    public bool RequestRecovery()
    {
        CheckThread();
        if (_disposed || _disposing) return false;
        _state.SetProperty("frameError", (string?)null);
        LastError = null;
        return true;
    }
    public bool IsVisible { get; private set; }
    public RenderSurfaceInfo Info { get; private set; } = new(Size.Zero, 0, 0, 1, 0);
    bool IDeferredCompositionSurface.IsCompositionPending => !_disposed && !_disposing && _enableDrawing && _domPresentation is null && (!IsAvailable || !IsVisible);
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    private event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
    event EventHandler<RenderSurfaceExposeEventArgs>? IRenderSurfaceExposeHost.Exposed
    { add => Exposed += value; remove => Exposed -= value; }
    JSObject IWasmCanvasFeature.Canvas => _disposed ? throw new ObjectDisposedException(nameof(WasmRenderSurfaceHost)) :
        _domPresentation is not null ? throw new NotSupportedException("A DOM surface is not a canvas.") : _canvas;

    /// <summary>Import the optional render module. Override the URL for applications under a path base.</summary>
    public static Task InitializeAsync(string moduleUrl = "/Mxui.Wasm.Render/render.js")
        => InitializeAsync(moduleUrl, CancellationToken.None);
    public static async Task InitializeAsync(string moduleUrl, CancellationToken cancellation)
        => _ = await JSHost.ImportAsync(RenderInterop.Module, moduleUrl, cancellation);

    /// <summary>Import the optional Canvas2D backend before creating drawing-enabled hosts.</summary>
    public static Task InitializeDrawingAsync(string moduleUrl = "/Mxui.Wasm.Render/drawing.js")
        => InitializeDrawingAsync(moduleUrl, CancellationToken.None);
    public static async Task InitializeDrawingAsync(string moduleUrl, CancellationToken cancellation)
        => _ = await JSHost.ImportAsync(WasmDrawingInterop.Module, moduleUrl, cancellation);

    public WasmRenderSurfaceHost() : this(false) { }

    /// <summary>Opt in to Canvas2D. The context is selected lazily on the first BeginDraw.</summary>
    public WasmRenderSurfaceHost(bool enableDrawing) : this(enableDrawing, null) { }
    internal WasmRenderSurfaceHost(IWasmDomPresentation presentation) : this(true, presentation) { }
    private WasmRenderSurfaceHost(bool enableDrawing, IWasmDomPresentation? presentation)
    {
        _domPresentation = presentation;
        // Announcements run only after construction, when _canvas is assigned.
        _semantics = new DrawingSemanticBridge(UpdateSemantics, true, text => { if (!_disposed) RenderInterop.Announce(_canvas!, text); });
        _enableDrawing = enableDrawing;
        _layoutOwner = new(this);
        _textLayoutCache = new WasmTextLayoutCache(_layoutOwner);
        presentation?.AttachTextOwner(_layoutOwner);
        var callbacks = new SurfaceCallbacks(this);
        _state = presentation?.Create(callbacks.Changed, callbacks.FrameReady) ??
            RenderInterop.Create(callbacks.Changed, callbacks.FrameReady);
        try
        {
            _canvas = _state.GetPropertyAsJSObject("canvas")
                ?? throw new InvalidOperationException("Render host has no canvas.");
            AttachSemanticCallbacks(
                () => _semantics.Invoke(RenderInterop.GetLastSemanticId(_state)),
                () =>
                {
                    var id = RenderInterop.GetLastSemanticId(_state);
                    var text = RenderInterop.GetLastSemanticText(_state);
                    var caret = RenderInterop.GetLastSemanticSelectionEnd(_state);
                    var accepted = _domPresentation?.ApplyNativeEditorText(id, text, caret) ?? _semantics.SetText(id, text, caret);
                    if (!accepted) UpdateSemantics();
                },
                () =>
                {
                    if (!_semantics.SetSelection(RenderInterop.GetLastSemanticId(_state),
                        RenderInterop.GetLastSemanticSelectionStart(_state),
                        RenderInterop.GetLastSemanticSelectionEnd(_state))) UpdateSemantics();
                },
                () => _semantics.Focus(RenderInterop.GetLastSemanticId(_state)),
                () => {
                    var id = RenderInterop.GetLastSemanticId(_state);
                    var value = RenderInterop.GetLastSemanticPatternValue(_state);
                    var pattern = RenderInterop.GetLastSemanticPattern(_state);
                    var richEdit = pattern.StartsWith("rich-", StringComparison.Ordinal);
                    var accepted = pattern switch {
                        "range" => _semantics.SetRangeValue(id, value), "expand" => _semantics.SetExpanded(id, value == 1),
                        "scroll-percent-y" => _semantics.SetScrollPercent(id, -1, value),
                        "scroll" => _semantics.TryGetScrollState(id,out var scroll) && _semantics.Scroll(id,
                            scroll.VerticallyScrollable ? DrawingSemanticScrollAmount.None : value > 0 ? DrawingSemanticScrollAmount.LargeIncrement : DrawingSemanticScrollAmount.LargeDecrement,
                            !scroll.VerticallyScrollable ? DrawingSemanticScrollAmount.None : value > 0 ? DrawingSemanticScrollAmount.LargeIncrement : DrawingSemanticScrollAmount.LargeDecrement),
                        "select" => _semantics.SelectItem(id, true, value == 2),
                        _ => richEdit && _domPresentation?.ApplyRichEditorCommand(_state, id, pattern, RenderInterop.GetLastSemanticText(_state),
                            RenderInterop.GetLastSemanticSelectionStart(_state), RenderInterop.GetLastSemanticSelectionEnd(_state)) == true };
                    // DOM beforeinput is cancelled for a managed range edit. Publish
                    // the new text and caret before accepting the next browser input.
                    if (!accepted || richEdit) UpdateSemantics();
                    return accepted;
                });
            RenderInterop.AttachSemanticQueries(_state, callbacks.Query);
            PlatformView = new PlatformView<JSObject>(_canvas, 0, Dispose);
            OnChanged();
            _surfaceId = RenderInterop.TrackSurface(_state);
        }
        catch (Exception error)
        {
            // JS creation completed, but the managed host was never exposed to a caller.
            _disposed = true;
            DrawingSessionCleanup.Rollback(error,
                () => presentation?.Dispose(),
                () => RenderInterop.Dispose(_state),
                () => _canvas?.Dispose(),
                _state.Dispose);
            throw;
        }
    }

    private sealed class SurfaceCallbacks(WasmRenderSurfaceHost owner)
    {
        private readonly WeakReference<WasmRenderSurfaceHost> _owner = new(owner);
        internal void Changed() { if (_owner.TryGetTarget(out var host)) host.OnChanged(); }
        internal void FrameReady(double time) { if (_owner.TryGetTarget(out var host)) host.OnFrame(time); }
        internal string Query(int id, int start, int count) =>
            _owner.TryGetTarget(out var host) ? host.QuerySemanticChildren(id, start, count) : "[]";
    }

    // JSObject proxies may be finalized before the host. Only the integer
    // token is safe to carry into a later browser event-loop turn.
    private readonly int _surfaceId;

    ~WasmRenderSurfaceHost()
    {
        if (_surfaceId != 0)
            ThreadPool.UnsafeQueueUserWorkItem(static id => RenderInterop.RetireSurface(id), _surfaceId, false);
    }

    private Delegate[]? _semanticCallbacks;

    private void AttachSemanticCallbacks(Action invoke, Action text, Action selection, Action focus, Func<bool> pattern)
    {
        _semanticCallbacks = [invoke, text, selection, focus, pattern];
        RenderInterop.AttachSemantics(_state, ViewCallbacks.Weak(invoke), ViewCallbacks.Weak(text),
            ViewCallbacks.Weak(selection), ViewCallbacks.Weak(focus), ViewCallbacks.Weak(pattern));
    }

    private SharedSurfaceCompositionFeature? _compositionFeature;
    private string QuerySemanticChildren(int parentId, int startIndex, int count)
    {
        CheckThread();
        if (_disposed || startIndex < 0 || count <= 0 || count > 256) return "";
        var total = _semantics.GetNativeChildCount(parentId);
        for (var index = startIndex; index < Math.Min((long)total, (long)startIndex + count); index++)
        {
            var id = _semantics.GetNativeChild(parentId, index);
            if (id > 0) _queriedSemanticIds.Add(id);
        }
        UpdateSemantics();
        return total.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
    TextLayout? IRenderSurfaceTextLayoutFeature.CreateTextLayout(TextLayoutRequest request)
    {
        CheckThread();
        if (_disposed || _disposing || !_enableDrawing) return null;
        if (_domPresentation is not null)
            return _domPresentation.GetFeature<IRenderSurfaceTextLayoutFeature>()?.CreateTextLayout(request);
        return WasmDrawingSession.MeasureTextLayout(_canvas, request, _textLayoutCache, _layoutOwner, Info.Generation);
    }

    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if (typeof(TFeature) == typeof(IRenderSurfacePresentedTextInputFeature)) return PresentedTextInputFeature.ForHost(this) as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionTreeFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionContentFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfacePresentationObserverFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentScrollFeature) || typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionActivationFeature))))))
        {
            CheckThread();
            return !_disposed && !_disposing && _enableDrawing && _domPresentation is null && IsAvailable && IsVisible && IndependentInterop.CanAnimateLayers(_state) ? this as TFeature : null;
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceCompositionFeature))
        {
            CheckThread();
            if (_disposed || !_enableDrawing || _domPresentation is not null) return null;
            return (TFeature)(object)(_compositionFeature ??= new(this, "Wasm Canvas2D / retained replay"));
        }
        if (_disposed) return null;
        if (typeof(TFeature) == typeof(IRenderSurfacePreShowTextLayoutFeature) ||
             typeof(TFeature) == typeof(IRenderSurfaceTransientPreShowTextLayoutFeature))
            return !_disposing && _enableDrawing && _domPresentation is null ? this as TFeature : null;
        if (_enableDrawing && typeof(TFeature) == typeof(IRenderSurfaceTextLayoutFeature)) return this as TFeature;
        if (_domPresentation?.GetFeature<TFeature>() is { } domFeature) { CheckThread(); return domFeature; }
        // Keep the single-rectangle path until multiple damage rectangles meet the Gallery budgets.
        if (typeof(TFeature) == typeof(IRenderSurfaceRegionDamageFeature)) return null;
        // Both Canvas2D presentation paths acquire their clip after the scene has advanced.
        if (typeof(TFeature) == typeof(IRenderSurfaceDamageFeature) || typeof(TFeature) == typeof(IRenderSurfaceRasterFrameFeature))
            return !_disposing && _enableDrawing && _domPresentation is null ? this as TFeature : null;
        if (_domPresentation is not null && (typeof(TFeature) == typeof(IWasmCanvasFeature) || typeof(TFeature) == typeof(IRenderSurfaceDamageHost))) return null;
        if (typeof(TFeature) == typeof(IRenderSurfaceInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceDirectInputFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTextInputKeyboardFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputContentFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputMethodFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputFeature) || typeof(TFeature) == typeof(IRenderSurfaceTextInputOptionsFeature))
            return (TFeature)(object)(_input ??= new WasmSurfaceInput(_canvas));
        if (typeof(TFeature) == typeof(IRenderSurfaceNativeOverlayFeature))
        {
            CheckThread();
            return _disposing ? null : (TFeature)(object)(_nativeOverlay ??= new WasmNativeOverlay(_state));
        }
        return typeof(TFeature) == typeof(IDrawingSurfaceFeature) && !_enableDrawing ? null : this as TFeature;
    }
    private WasmNativeOverlay? _nativeOverlay;
    RasterFrameChannelOrder IRenderSurfaceRasterFrameFeature.ChannelOrder => RasterFrameChannelOrder.Rgba32;

    unsafe bool IRenderSurfaceRasterFrameFeature.TryPresentRasterFrame(RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        CheckThread();
        if (!ReferenceEquals(Info, info) || !_enableDrawing || _domPresentation is not null) return false;
        int packedRowBytes = checked(info.PixelWidth * 4);
        if (pixels == IntPtr.Zero || rowBytes < packedRowBytes)
            throw new ArgumentException("The raster frame has invalid pixel storage.", nameof(pixels));
        int byteLength = checked((info.PixelHeight - 1) * rowBytes + packedRowBytes);
        using var session = (WasmDrawingSession)BeginDraw();
        session.DrawRasterFrame(new Span<byte>((void*)pixels, byteLength), info.PixelWidth, info.PixelHeight, rowBytes);
        return true;
    }

    public IDrawingSession BeginDraw()
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(WasmRenderSurfaceHost));
        if (!_enableDrawing) throw new NotSupportedException("Canvas2D was not enabled for this host.");
        if (!_inFrame) throw new InvalidOperationException("BeginDraw is only valid inside Render.");
        if (_drawingSession != null) throw new InvalidOperationException("Nested drawing sessions are not supported.");
        if (_domPresentation is not null)
        {
            _damage = null;
            _damageRegions = null;
            return _drawingSession = _domPresentation.Begin(_canvas, Info, () => _drawingSession = null, _semantics);
        }
        // Consume damage once. The scene can update the scheduled bounds until
        // the drawing session acquires its clip.
        var damage = _damage;
        var regions = _frameDamageRegions;
        _damage = null;
        _damageRegions = null;
        return _drawingSession = new WasmDrawingSession(_canvas, Info, _layoutOwner, _textLayoutCache,
            damage, () => _drawingSession = null, alignedDamage: regions?.Coordinates);
    }
    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Render host must be accessed on its browser UI thread.");
    }
    public void SetFrame(Rect rect)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(WasmRenderSurfaceHost));
        RenderInterop.SetFrame(_state, rect.X, rect.Y, rect.Width, rect.Height);
    }
    /// <summary>Refresh after external stylesheet/media-query changes not observed by DOM mutations.</summary>
    public void RefreshState()
    {
        CheckThread();
        if (!_disposed) RenderInterop.Refresh(_state);
    }
    public void RequestFrame() { CheckThread(); if (!_disposed) RenderInterop.RequestFrame(_state); }
    public void CancelFrame() { CheckThread(); if (!_disposed) RenderInterop.CancelFrame(_state); }
    private Rect? _damage;
    private IReadOnlyList<Rect>? _damageRegions;
    private CanvasDamageRegions? _frameDamageRegions;
    private sealed record CanvasDamageRegions(Rect Bounds, Rect[] Rectangles, double[] Coordinates);
    /// <inheritdoc cref="IRenderSurfaceDamageHost.SetDamage" />
    public void SetDamage(Rect? logicalBounds)
    {
        CheckThread();
        if (_disposed) return;
        _damage = logicalBounds;
        _damageRegions = null;
    }
    void IRenderSurfaceRegionDamageFeature.SetDamageRegions(IReadOnlyList<Rect>? regions)
    {
        CheckThread();
        if (_disposed) return;
        if (regions is null || regions.Count < 2) { SetDamage(regions is { Count: 1 } ? regions[0] : null); return; }
        _damage = null;
        _damageRegions = regions;
    }
    private CanvasDamageRegions AlignDamageRegions(IReadOnlyList<Rect> regions)
    {
        var bounds = Rect.Zero;
        var rectangles = new Rect[regions.Count];
        var coordinates = new double[checked(regions.Count * 4)];
        for (var i = 0; i < rectangles.Length; i++)
        {
            var clip = RenderDamageRegion.AlignToDevicePixels(regions[i], Info);
            rectangles[i] = clip;
            coordinates[4 * i] = clip.X;
            coordinates[4 * i + 1] = clip.Y;
            coordinates[4 * i + 2] = clip.Width;
            coordinates[4 * i + 3] = clip.Height;
            if (!clip.IsEmpty) bounds = bounds.IsEmpty ? clip : RenderDamageRegion.Union(bounds, clip);
        }
        return new(bounds, rectangles, coordinates);
    }
    private void OnFrame(double timestamp)
    {
        if (_disposed || !IsAvailable || !IsVisible || _inFrame) return;
        // Ends after session disposal/command submission, not browser presentation.
        using var callbackTiming = RenderPerformanceDiagnostics.Begin("Wasm.Surface.FrameCallback", nameof(WasmRenderSurfaceHost));
        _inFrame = true;
        DrawingSessionCleanup.Run(
            // After synchronous input/layout, this queued RAF can carry a timestamp
            // from before that work. Use callback delivery to time animations.
            () =>
            {
                // An input/layout batch can replace the requested damage many
                // times before RAF. Allocate interop coordinates only for the final clip.
                if (_damageRegions is { } damage) _frameDamageRegions = AlignDamageRegions(damage);
                if (_frameDamageRegions is { } regions && !regions.Bounds.IsEmpty)
                    Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs(regions.Bounds, null, regions.Rectangles));
                Frame?.Invoke(this, new RenderSurfaceFrameEventArgs(TimeSpan.FromMilliseconds(timestamp), "browser-raf", null,
                    useCallbackTimeForAnimation: true));
            },
            _semantics.FlushUpdates,
            () => _drawingSession?.Dispose(),
            () => { _drawingSession = null; _frameDamageRegions = null; _inFrame = false; });
    }
    private void OnChanged()
    {
        if (_disposed) return;
        if (_state.GetPropertyAsString("frameError") is { } error)
            LastError ??= new InvalidOperationException(error);
        _available = _state.GetPropertyAsBoolean("available");
        IsVisible = _state.GetPropertyAsBoolean("visible");
        var width = _state.GetPropertyAsDouble("width");
        var height = _state.GetPropertyAsDouble("height");
        var px = _state.GetPropertyAsInt32("pixelWidth");
        var py = _state.GetPropertyAsInt32("pixelHeight");
        var scale = _state.GetPropertyAsDouble("scale");
        var generation = (long)_state.GetPropertyAsDouble("generation");
        if (Info.LogicalSize.Width != width || Info.LogicalSize.Height != height || Info.PixelWidth != px ||
            Info.PixelHeight != py || Info.ScaleX != scale || Info.Generation != generation)
        {
            // Text layouts are keyed by their own constraints. A viewport resize
            // does not retire the surface; only density/generation changes do.
            var generationChanged = Info.Generation != generation;
            var resourcesChanged = Info.ScaleX != scale || Info.ScaleY != scale || Info.Generation != generation;
            Info = new RenderSurfaceInfo(new Size(width, height), px, py, scale, generation);
            if (resourcesChanged)
            {
                _textLayoutCache.Clear();
                _domPresentation?.Reset(preservePrototypeStyles: !generationChanged);
            }
        }
        RefreshIndependentLayers();
        StateChanged?.Invoke(this, EventArgs.Empty);
        if (_semantics != null) RenderInterop.PositionSemantics(_state);
        // 画布"未连接 → 已连接"的翻转在这里浮现（MutationObserver → refresh → changed），
        // 是补取启动焦点的可靠时机：装配时取焦会撞 requestSurfaceFocus 的 isConnected 门槛。
        if (IsAvailable) _input?.RetryInitialFocus();
    }
    private bool _disposing;

    public void Dispose()
    {
        CheckThread();
        if (_disposed || _disposing) return;
        if (_inFrame) throw new InvalidOperationException("Cannot dispose the host during rendering.");
        GC.SuppressFinalize(this);
        _semanticCallbacks = null;
        _disposing = true;
        DrawingSessionCleanup.Run(
            () => _nativeOverlay?.Dispose(),
            ClearIndependentLayers,
            _semantics.Dispose,
            _semanticSerializer.Clear,
            _queriedSemanticIds.Clear,
            () => _input?.Dispose(),
            _textLayoutCache.Clear,
            () => _domPresentation?.Dispose(),
            () => RenderInterop.Dispose(_state),
            () => { _layoutOwner.IsDisposed = true; _disposed = true; _available = IsVisible = false; },
            _canvas.Dispose,
            _state.Dispose,
            () => { StateChanged = null; Frame = null; Exposed = null; _damageRegions = null; });
    }
}
