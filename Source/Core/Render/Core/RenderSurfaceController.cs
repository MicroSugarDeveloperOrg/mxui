using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Rendering;

internal interface IAnimationContinuation
{
    bool AnimationOnly { get; }
}

internal interface IRenderSurfaceContentChangeSource
{
    event EventHandler? ContentChanged;
}

/// <summary>UI-thread-only surface lifecycle and frame coalescing. Hosts supply the actual frame clock.</summary>
public sealed class RenderSurfaceController : IDisposable
{
    private static readonly ConditionalWeakTable<IRenderSurfaceRenderer, RenderSurfaceController> Owners = new();
    [ThreadStatic]
    private static int _drawingDepth;
    internal static bool IsDrawingOnCurrentThread => _drawingDepth > 0;
    /// <summary>Runs <paramref name="action"/> on the UI thread after the current native drawing
    /// callback has returned. Returns false when no application dispatcher exists.</summary>
    internal static bool TryRunAfterNativeFrame(Action action)
    {
        if (MxuiApplication.SharedApplication?.Dispatcher is not { } dispatcher) return false;
        // InvokeAsync may run inline on the UI thread. Dispatch from a separate
        // turn so the native host can leave its drawing callback first.
        _ = Task.Run(() => dispatcher.InvokeAsync(action));
        return true;
    }
    /// <summary>True while this surface's native frame callback runs. Hosts reject geometry changes then.</summary>
    internal bool IsInNativeFrame { get; private set; }
    private readonly IRenderSurfaceHost _host;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private IRenderSurfaceRenderer? _renderer;
    private RenderSurfaceInfo? _info;
    private bool _attached, _pending, _dirty = true, _disposed, _faulted, _rendering, _updating;
    private long _number;
    internal bool HasStartedRendering => _number != 0;
    private long _failedGeneration;
    private bool _retryOnChange;
    // Unlike the retry permit, the fault remains current until a frame succeeds.
    internal bool ContentFault { get; private set; }
    private string? _reportedFailure;

    // Tag only exceptions leaving the scene callback, not acquisition, submission
    // or native renderer failures. Keep the original exception for RenderFailed.
    private static readonly ConditionalWeakTable<Exception, WeakReference<RenderSurfaceController>> ContentErrors = new();

    // A renderer may adapt the host surface. Track the synchronous owner across
    // those adapters and restore the outer owner after a nested frame.
    [ThreadStatic]
    private static RenderSurfaceController? _currentController;

    private readonly ref struct RendererScope
    {
        private readonly RenderSurfaceController? _previous;

        internal RendererScope(RenderSurfaceController controller)
        {
            _previous = _currentController;
            _currentController = controller;
        }

        public void Dispose() => _currentController = _previous;
    }

    internal static void MarkContentError(Exception error)
    {
        if (_currentController is { } owner)
            ContentErrors.GetValue(error, _ => new WeakReference<RenderSurfaceController>(owner)).SetTarget(owner);
    }

    private void OnRendererContentChanged(object? sender, EventArgs args)
    {
        if (_disposed || !_retryOnChange) return;
        InvalidateVisual();
    }

    private void ContentChanged()
    {
        if (!_retryOnChange || _rendering || _updating || _recoveryHeld) return;
        _retryOnChange = false;
        _faulted = false;
        _dirty = true;
        _hasDamage = true;
        _damage = null;
        _regions = null;
    }

    private TimeSpan? _lastFrame;
    private RenderSurfaceFrameEventArgs? _lastDisplayTiming;
    private bool _hasDamage = true;
    private Rect? _damage;
    private RenderDamageRegion? _regions;
    private IReadOnlyList<Rect>? _exposeRegions;
    private Rect? _exposeBounds;
    private Rect? _exposeVisibleBounds;
    private Rect? _lastVisibleBounds;
    private RenderMode _mode;
    public Exception? LastError { get; private set; }
    public event EventHandler? Failed;
    public RenderRecoveryStatus RecoveryStatus { get; private set; } = new(RenderRecoveryPhase.Ready);
    public event EventHandler? RecoveryChanged;
    private bool _recoveryHeld;
    internal bool IsWindowRecoveryManaged { get; set; }
    /// <summary>Lets the window rebuild a lost graphics device. True keeps the loss out of
    /// <see cref="LastError"/> and <see cref="Failed"/>; the owner then retries or reports a failure.</summary>
    internal Func<Exception, bool>? RecoverDeviceLoss { get; set; }
    internal bool IsRecoveryVisible => !_disposed && _host.IsVisible;
    private Exception? _injectedFailure;
    private void Recovery(RenderRecoveryPhase phase, RenderRecoveryStage stage = RenderRecoveryStage.None, Exception? error = null)
    {
        ContentFault = phase == RenderRecoveryPhase.Faulted && _retryOnChange;
        RecoveryStatus = new(phase, stage, _host.Surface.Info.Generation, RecoveryStatus.Attempt, error);
        RecoveryChanged?.Invoke(this, EventArgs.Empty);
    }
    internal void HoldRecovery()
    {
        ThrowIfDisposed();
        if (_rendering) throw new InvalidOperationException("Recover outside native drawing callbacks.");
        _recoveryHeld = true; Detach();
        RecoveryStatus = new(RenderRecoveryPhase.Recovering, RenderRecoveryStage.Resources, _host.Surface.Info.Generation, RecoveryStatus.Attempt + 1);
        RecoveryChanged?.Invoke(this, EventArgs.Empty);
    }
    internal bool ResetRecovery()
    {
        ThrowIfDisposed();
        var recovery = _host.Surface.GetFeature<IRenderSurfaceRecoveryFeature>() ?? _renderer as IRenderSurfaceRecoveryFeature;
        if (recovery is not null && !recovery.RequestRecovery()) return false;
        if (recovery is IRenderSurfaceResourceRecoveryFeature && _renderer is IRenderSurfaceRecoveryFeature producer &&
            !ReferenceEquals(producer, recovery) && !producer.RequestRecovery()) return false;
        if (recovery is null && _host.Surface.GetFeature<IRenderSurfaceGpuDrawingFeature>() is not null)
            throw new NotSupportedException("The selected GPU owner has no recovery feature. Replace the borrowed device through its owner; no software fallback is performed.");
        _host.Surface.GetFeature<IGpuTriangleTransferControlFeature>()?.RetryTriangleTransfer();
        _retryOnChange = false; _faulted = false; LastError = null; _injectedFailure = null; _dirty = true; _hasDamage = true; _damage = null; _regions = null;
        return true;
    }
    internal void ResumeRecovery()
    { ThrowIfDisposed(); _recoveryHeld = false; Recovery(RenderRecoveryPhase.WaitingForFrame, RenderRecoveryStage.FirstFrame); Update(); }
    internal void RecoveryFailed(Exception error, RenderRecoveryStage stage)
    { if (!_disposed && !_host.PlatformView.IsDisposed) Fail(error, stage); }
    internal void InjectFailure(Exception error)
    { ThrowIfDisposed(); _injectedFailure = error; InvalidateVisual(); }

    public RenderSurfaceController(IRenderSurfaceHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        host.StateChanged += OnStateChanged;
        host.Frame += OnFrame;
        if (host is IRenderSurfaceExposeHost exposeHost) exposeHost.Exposed += OnExposed;
    }

    public IRenderSurfaceRenderer? Renderer
    {
        get => _renderer;
        set
        {
            ThrowIfDisposed();
            if (ReferenceEquals(value, _renderer)) return;
            if (_rendering) throw new InvalidOperationException("Cannot replace a renderer during Render.");
            if (value is not null)
            {
                lock (Owners)
                {
                    if (Owners.TryGetValue(value, out _)) throw new InvalidOperationException("Renderer already belongs to a surface.");
                    Owners.Add(value, this);
                }
            }
            var old = _renderer;
            try { Detach(); }
            catch
            {
                if (value is not null) lock (Owners) Owners.Remove(value);
                throw;
            }
            if (old is not null)
            {
                if (old is IRenderSurfaceContentChangeSource oldSource) oldSource.ContentChanged -= OnRendererContentChanged;
                lock (Owners) Owners.Remove(old);
            }
            _renderer = value;
            if (value is IRenderSurfaceContentChangeSource newSource) newSource.ContentChanged += OnRendererContentChanged;
            _retryOnChange = false; _faulted = false; LastError = null; _dirty = true; _hasDamage = true; _damage = null; _regions = null;
            Update();
        }
    }

    public RenderMode RenderMode
    {
        get => _mode;
        set
        {
            ThrowIfDisposed();
            if (value != RenderMode.OnDemand && value != RenderMode.Continuous) throw new ArgumentOutOfRangeException(nameof(value));
            _mode = value;
            Update();
        }
    }

    public void InvalidateVisual() { ThrowIfDisposed(); ContentChanged(); _dirty = true; _hasDamage = true; _damage = null; _regions = null; Update(); }
    /// <summary>Schedule the next frame without widening pending damage to a full-surface repaint.</summary>
    public void InvalidateContinuation()
    {
        ThrowIfDisposed();
        if (!_dirty) { _damage = default; _regions = null; _hasDamage = false; }
        _dirty = true;
        Update();
    }
    /// <summary>Schedule the union of old and new scene-space pixels. Invalid bounds repaint all.</summary>
    public void InvalidateVisual(Rect damage)
    {
        ThrowIfDisposed();
        if (!Finite(damage.Left) || !Finite(damage.Top) || !Finite(damage.Right) ||
            !Finite(damage.Bottom) || damage.IsEmpty)
        { InvalidateVisual(); return; }
        ContentChanged();
        AccumulateDamage(damage, null);
        Update();
    }

    internal void InvalidateRegions(Rect bounds, IReadOnlyList<Rect> rectangles)
    {
        ThrowIfDisposed();
        if (rectangles.Count < 2 || GetRegionDamageHost() is null) { InvalidateVisual(bounds); return; }
        var regions = new RenderDamageRegion(rectangles[0]);
        for (var i = 1; i < rectangles.Count; i++) regions = regions.Add(rectangles[i]);
        ContentChanged();
        AccumulateDamage(bounds, regions);
        Update();
    }

    private void AccumulateDamage(Rect bounds, RenderDamageRegion? regions)
    {
        if (!_dirty || !_hasDamage)
        {
            _damage = bounds;
            _regions = regions;
        }
        else if (_damage is Rect old)
        {
            if (_regions is { } previous)
            {
                if (regions is null) regions = previous.Add(bounds);
                else foreach (var rectangle in previous.Rectangles) regions = regions.Add(rectangle);
            }
            else if (regions is not null) regions = regions.Add(old);
            _damage = RenderDamageRegion.Union(old, bounds);
            _regions = regions;
        }
        _hasDamage = true;
        _dirty = true;
    }

    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    /// <summary>Explicitly retry after a rendering failure.</summary>
    public void Retry()
    {
        ThrowIfDisposed();
        try
        {
            HoldRecovery();
            if (!ResetRecovery()) { _recoveryHeld = false; Fail(LastError ?? new InvalidOperationException("The device owner has not made recovery ready."), RenderRecoveryStage.Resources); return; }
            ResumeRecovery();
        }
        catch (Exception error) { _recoveryHeld = false; Fail(error, RenderRecoveryStage.Resources); }
    }

    private void OnExposed(object? sender, RenderSurfaceExposeEventArgs args)
    {
        if (_disposed || _faulted || _rendering) return;
        _exposeBounds = args.Bounds is Rect clip && Finite(clip.Left) && Finite(clip.Top) &&
            Finite(clip.Right) && Finite(clip.Bottom) && !clip.IsEmpty ? clip : null;
        _exposeRegions = _exposeBounds is not null && GetRegionDamageHost() is not null ? args.Regions : null;
        if (_exposeRegions is null)
        {
            if (_exposeBounds is Rect damage) AccumulateDamage(damage, null);
            else { _damage = null; _regions = null; _hasDamage = true; }
        }
        _exposeVisibleBounds = args.VisibleBounds is Rect visible && Finite(visible.Left) &&
            Finite(visible.Top) && Finite(visible.Right) && Finite(visible.Bottom) &&
            visible.Width >= 0 && visible.Height >= 0 ? visible : null;
        _lastVisibleBounds = _exposeVisibleBounds;
        _dirty = true;
        // The host already owns a native paint callback. Consume it without RequestFrame.
        _pending = true;
        TraceFrameState("Surface.NativeExpose", _exposeBounds);
    }

    private void OnStateChanged(object? sender, EventArgs args)
    {
        if (_disposed) return;
        _lastDisplayTiming = null;
        if (_host.Surface.GetFeature<IRenderSurfaceFailureFeature>()?.LastError is { } nativeError)
        { if (!_faulted || !ReferenceEquals(LastError, nativeError)) Fail(nativeError, RenderRecoveryStage.NativeSurface); return; }
        if (!_recoveryHeld && !IsWindowRecoveryManaged && _faulted && _host.Surface.Info.Generation != _failedGeneration &&
            _host.Surface.GetFeature<IRenderSurfaceRecoveryFeature>() is { IsRecoveryReady: true })
        { _retryOnChange = false; _faulted = false; LastError = null; }
        _dirty = true;
        _hasDamage = true;
        _damage = null; _regions = null;
        _exposeBounds = null;
        _lastVisibleBounds = _exposeVisibleBounds = null;
        _exposeRegions = null;
        Update();
    }

    private bool CanRender => _renderer is not null && _host.Surface.IsAvailable && _host.IsVisible &&
        _host.Surface.Info.PixelWidth > 0 && _host.Surface.Info.PixelHeight > 0;

    /// <summary>
    /// 本方法**不可重入**，<c>_updating</c> 就是那道闸门。
    ///
    /// <para>
    /// <b>为什么需要它（实测复现过的一处挂载失败）</b>：首次 Attach 时本方法先
    /// <c>_attached = true; _info = null;</c>，随后才 <c>_renderer.Resize(info)</c> ——
    /// 从"置空"到"赋上"之间是一个裸窗口。而渲染器的 <c>Resize</c> 可能**同步**触发重入：
    /// WinForms 那条链是 <c>DrawingScene.SceneRenderer.Resize</c> → <c>scene.Arrange(...)</c> →
    /// <c>DrawingElement.InvalidateVisual()</c> → 宿主 <c>Invalidated</c> 回调 →
    /// <c>controller.InvalidateVisual()</c> → 又进本方法。重入时 <c>_attached</c> 已为 true、
    /// <c>_info</c> 仍为 null ⇒ 第 90 行的 <c>_info!.Generation</c> 抛 NRE，
    /// 被下面的 catch 吞成 <c>LastError</c>，调用方（<c>WinFormsDrawingSceneMount</c>）看到
    /// <c>LastError != null</c> 就抛 <c>InvalidOperationException</c> ⇒ <b>挂载直接失败</b>。
    /// </para>
    ///
    /// <para>
    /// <b>为什么早退不丢脏标记</b>：<see cref="InvalidateVisual()"/> 的写法是
    /// <c>_dirty = true;</c> <b>然后</b>才 <c>Update()</c> —— 脏标记在进来之前就置好了；
    /// 而本场景的重入发生在 <c>RequestFrame</c> 判断之前，外层那一次会照常请求一帧。
    /// </para>
    ///
    /// <para>
    /// <b>为什么用一道重入闸门，而不是"把 <c>_info = info</c> 提到 <c>Resize</c> 之前"</b>：
    /// 后者也能堵住 <c>Resize</c> 那一段的 NRE（而且更短），但 <c>_info</c> 为 null 的窗口
    /// <b>是从 <c>_attached = true</c> 那一刻就打开的</b>——重入若发生在
    /// <c>_renderer.Attach(surface)</c> 期间（第三方渲染器完全可以在自己的 <c>Attach</c> 里
    /// 触碰 surface / 触发 StateChanged），那时 <c>_info</c> 尚无值可赋，任何"提前赋值"都救不了它。
    /// 闸门管的是整段 <see cref="Update"/>，覆盖 <c>Attach</c> 与 <c>Resize</c> 两处。
    /// </para>
    ///
    /// <para>
    /// （顺带记一条**不成立**的理由，免得后人重新推一遍：曾以为"提前赋值会让 <see cref="Retry"/>
    /// 永远跳过 <c>Resize</c>"—— 不成立。失败一定走 <see cref="Fail"/>，而 <see cref="Fail"/>
    /// 会调 <see cref="Detach"/>，<c>Detach</c> 里 <c>_info = null</c> 在 <c>_renderer.Detach()</c>
    /// <b>之前</b>执行，所以无论哪种写法，失败后 <c>_info</c> 都会被清干净、<c>Retry</c> 都会重新 Resize。）
    /// </para>
    /// </summary>
    private void Update()
    {
        if (_disposed || _rendering || _updating) return;
        _updating = true;
        try
        {
            if (_attached && (!_host.Surface.IsAvailable || _info!.Generation != _host.Surface.Info.Generation))
                Detach();
            if (_faulted || _recoveryHeld || !CanRender)
            {
                _host.CancelFrame(); _pending = false; _lastFrame = null;
                return;
            }
            if (!_attached)
            {
                using (new RendererScope(this))
                    _renderer!.Attach(_host.Surface);
                _attached = true;
                _info = null;
            }
            var info = _host.Surface.Info;
            if (!ReferenceEquals(info, _info))
            {
                using (new RendererScope(this))
                    _renderer!.Resize(info);
                _info = info;
                _dirty = true;
                _hasDamage = true;
                _damage = null; _regions = null;
            }
            if (_pending)
                SetHostDamage();
            if (!_pending && (_dirty || _mode == RenderMode.Continuous))
            {
                SetHostDamage();
                _pending = true;
                TraceFrameState("Surface.FrameRequested");
                _host.RequestFrame();
            }
        }
        catch (Exception error) { Fail(error); }
        finally { _updating = false; }
    }

    private void OnFrame(object? sender, EventArgs args)
    {
        var outer = IsInNativeFrame;
        IsInNativeFrame = true;
        try { OnFrameCore(args); }
        finally { IsInNativeFrame = outer; }
    }

    private void OnFrameCore(EventArgs args)
    {
        if (_disposed || _faulted || _rendering || !_pending) return;
        _pending = false;
        var exposeBounds = _exposeBounds;
        var visibleBounds = _exposeVisibleBounds;
        var exposeRegions = _exposeRegions;
        _exposeBounds = null;
        _exposeVisibleBounds = null;
        _exposeRegions = null;
        if (!CanRender) { Update(); return; }
        _rendering = true;
        var requestedDamage = _damage;
        var requestedRegions = _regions;
        var requestedHasDamage = _hasDamage;
        var incomplete = exposeRegions is { } clips
            ? _dirty && requestedHasDamage && !CoversVisibleRegions(clips, requestedDamage, requestedRegions, visibleBounds)
            : exposeBounds is Rect clip && (requestedRegions is { Count: > 1 } ||
                !CoversVisibleDamage(clip, requestedDamage, visibleBounds));
        _dirty = false;
        // Pass damage to the painter only when the active surface preserves
        // pixels outside it. Resize and recovery requests carry full damage.
        var preservesDamage = GetDamageHost() is not null &&
            _host.Surface.GetFeature<IRenderSurfaceGpuDrawingFeature>() is not { PreservesContents: false };
        var fullPaint = requestedHasDamage && requestedDamage is null && !incomplete ||
            exposeRegions is { } native && CoversVisibleRegions(native, null, null, visibleBounds);
        var damage = preservesDamage && !fullPaint
            ? exposeRegions is not null ? exposeBounds : _damage
            : null;
        _damage = null; _regions = null;
        _hasDamage = false;
        if (++_drawingDepth == 1) DispatcherProcessing.AfterDrawing = TryRunAfterNativeFrame;
        try
        {
            if (_injectedFailure is { } injected) { _injectedFailure = null; throw injected; }
            var now = _clock.Elapsed;
            var display = args as RenderSurfaceFrameEventArgs;
            var delta = FrameDelta(now, display);
            var frame = new RenderFrame(++_number, now, delta, damage, display)
            {
                DamageRegions = damage is null ? null : exposeRegions,
                AllowsSkippingPaint = !requestedHasDamage && exposeBounds is null && _mode == RenderMode.OnDemand &&
                    preservesDamage && CanDeferPaint()
            };
            _lastDisplayTiming = display;
            _lastFrame = now;
            using var timing = RenderPerformanceDiagnostics.Begin(_number == 1 ? "Surface.FirstFrame" : "Surface.Frame", _host.GetType().Name);
            using (new RendererScope(this))
                _renderer!.Render(frame);
            if (!_faulted)
            {
                _reportedFailure = null;
                if (LastError is not null || RecoveryStatus.Phase == RenderRecoveryPhase.WaitingForFrame)
                {
                    LastError = null;
                    Recovery(RenderRecoveryPhase.Ready);
                }
            }
        }
        catch (Exception error) { Fail(error); }
        finally
        {
            if (--_drawingDepth == 0) DispatcherProcessing.AfterDrawing = null;
            _rendering = false;
            // A theme/expose callback can have a smaller native clip than the
            // pending scene invalidation. Only pixels inside that clip were
            // painted; keep the remaining request, including invalidations
            // raised during Render. Scheduling happens after the native frame.
            if (incomplete && !_faulted)
            {
                if (requestedHasDamage)
                {
                    if (requestedDamage is Rect older)
                        AccumulateDamage(older, exposeRegions is not null ? requestedRegions : null);
                    else { _damage = null; _regions = null; _hasDamage = true; }
                }
                else if (!_dirty)
                {
                    _damage = default; _regions = null;
                    _hasDamage = false;
                }
                _dirty = true;
            }
        }
        Update();
        // Idle on-demand time must not finish a newly started transition before
        // its first paint. Continuous and self-invalidating sequences keep time.
        if (!_pending) _lastFrame = null;
    }

    private IRenderSurfaceDamageHost? GetDamageHost() =>
        _host as IRenderSurfaceDamageHost ?? _host.Surface.GetFeature<IRenderSurfaceDamageFeature>();

    private IRenderSurfaceRegionDamageFeature? GetRegionDamageHost() =>
        _host.Surface.GetFeature<IRenderSurfaceRegionDamageFeature>();

    private bool CanDeferPaint()
    {
        // A host with a conditional retained buffer (Android) has the final
        // say. Other deferred targets acquire their clip inside BeginDraw.
        if (_host.Surface.GetFeature<IRenderSurfaceContinuationFeature>() is not null) return true;
        if (_host.Surface.GetFeature<IRenderSurfaceDamageFeature>() is not null) return true;
        return _host is IRenderSurfaceDamageHost and not IRenderSurfaceExposeHost
            and not IRenderSurfaceContinuationFeature && _host.Surface is IRenderSurfaceFrameClockFeature;
    }

    private void SetHostDamage()
    {
        if (GetRegionDamageHost() is { } regions && _regions is { Count: > 1 } pending)
            regions.SetDamageRegions(pending.Rectangles);
        else if (GetDamageHost() is { } target)
        {
            var bounds = _damage;
            // In a native paint message we must service the actual expose.
            // Wake the clock with one pixel only for clipped timeline work.
            if (!_hasDamage && _mode == RenderMode.OnDemand && _renderer is IAnimationContinuation { AnimationOnly: true }
                && _host is IRenderSurfaceExposeHost && _host.Surface.GetFeature<IRenderSurfaceDamageFeature>() is null
                && _host.Surface.GetFeature<IRenderSurfaceGpuDrawingFeature>() is null)
            {
                var info = _host.Surface.Info;
                var surface = new Rect(info.LogicalSize);
                var visible = _lastVisibleBounds is Rect last ? RenderDamageRegion.Intersect(last, surface) : surface;
                if (!visible.IsEmpty)
                    bounds = new Rect(visible.Left, visible.Top, Math.Min(visible.Width, 1 / info.ScaleX),
                        Math.Min(visible.Height, 1 / info.ScaleY));
            }
            target.SetDamage(bounds);
        }
    }

    private bool CoversVisibleRegions(IReadOnlyList<Rect> clips, Rect? damage, RenderDamageRegion? regions, Rect? visibleBounds)
    {
        var surface = new Rect(_host.Surface.Info.LogicalSize);
        var visible = visibleBounds is Rect bounds ? RenderDamageRegion.Intersect(surface, bounds) : surface;
        if (regions is null) return RenderDamageRegion.Covers(clips, RenderDamageRegion.Intersect(damage ?? surface, visible));
        return regions.Rectangles.All(region => RenderDamageRegion.Covers(clips, RenderDamageRegion.Intersect(region, visible)));
    }

    private TimeSpan FrameDelta(TimeSpan now, RenderSurfaceFrameEventArgs? display)
    {
        if (_lastFrame is not { } lastFrame) return TimeSpan.Zero;
        if (display is null) return now - lastFrame;
        if (_lastDisplayTiming is not { } previous || previous.Source != display.Source ||
            previous.UseCallbackTimeForAnimation != display.UseCallbackTimeForAnimation)
            return TimeSpan.Zero;
        if (display.UseCallbackTimeForAnimation) return now - lastFrame;
        return display.Timestamp >= previous.Timestamp ? display.Timestamp - previous.Timestamp : TimeSpan.Zero;
    }

    private bool CoversVisibleDamage(Rect clip, Rect? damage, Rect? visibleBounds)
    {
        var size = _host.Surface.Info.LogicalSize;
        var requested = damage ?? new Rect(0, 0, size.Width, size.Height);
        var left = Math.Max(0, requested.Left); var top = Math.Max(0, requested.Top);
        var right = Math.Min(size.Width, requested.Right); var bottom = Math.Min(size.Height, requested.Bottom);
        if (visibleBounds is Rect visible)
        {
            left = Math.Max(left, visible.Left); top = Math.Max(top, visible.Top);
            right = Math.Min(right, visible.Right); bottom = Math.Min(bottom, visible.Bottom);
        }
        // Offscreen ink (e.g. a focus halo) must not request endless repaints.
        const double tolerance = 1e-6; // Native scale division can round the viewport edge.
        return right <= left || bottom <= top ||
            clip.Left <= left + tolerance && clip.Top <= top + tolerance &&
            clip.Right >= right - tolerance && clip.Bottom >= bottom - tolerance;
    }

    private void TraceFrameState(string stage, Rect? clip = null)
    {
        if (RenderPerformanceDiagnostics.Sink is null) return;
        var info = _host.Surface.Info;
        var details = $"{_host.GetType().Name}; frame={_number}; generation={info.Generation}; " +
            $"pending={_pending}; dirty={_dirty}; rendering={_rendering}; visible={_host.IsVisible}; " +
            $"DIP={info.LogicalSize.Width:F1}x{info.LogicalSize.Height:F1}; " +
            $"damage={(_damage is Rect bounds ? bounds.ToString() : "full")}; " +
            $"nativeClip={(clip is Rect native ? native.ToString() : "full")}; " +
            $"visibleBounds={(_exposeVisibleBounds is Rect visible ? visible.ToString() : "full")}";
        using var timing = RenderPerformanceDiagnostics.Begin(stage, details);
    }

    private void Detach()
    {
        _host.CancelFrame(); _pending = false; _lastFrame = null;
        _exposeBounds = null;
        _exposeVisibleBounds = null;
        if (!_attached) return;
        _attached = false; _info = null;
        _renderer!.Detach();
    }

    private void Fail(Exception error, RenderRecoveryStage stage = RenderRecoveryStage.Frame)
    {
        var content = ContentErrors.TryGetValue(error, out var source) &&
            source.TryGetTarget(out var owner) && ReferenceEquals(owner, this);
        if (content) ContentErrors.Remove(error);
        _retryOnChange = false;
        _failedGeneration = _host.Surface.Info.Generation;
        _faulted = true; LastError = error; _pending = false;
        try { Detach(); }
        catch (Exception detachError) { LastError = new AggregateException(error, detachError); }
        if (RenderPerformanceDiagnostics.Sink is not null)
        {
            using var failure = RenderPerformanceDiagnostics.Begin("Surface.Failed",
                $"{_host.GetType().Name}; generation={_failedGeneration}; {LastError}");
        }
        var lossDetected = GraphicsDeviceLoss.Matches(LastError);
        string message;
        try { message = LastError.ToString(); }
        catch (Exception) { message = LastError.GetType().FullName ?? "Render failure"; }
        if (_reportedFailure != message)
        {
            _reportedFailure = message;
            try { Trace.TraceError(message); } catch (Exception) { }
            try { Console.Error.WriteLine(message); } catch (Exception) { }
        }
        _retryOnChange = content && ReferenceEquals(error, LastError) && stage == RenderRecoveryStage.Frame &&
            !lossDetected && !_recoveryHeld && RecoveryStatus.Phase is RenderRecoveryPhase.Ready or RenderRecoveryPhase.Faulted &&
            _host.Surface.GetFeature<IRenderSurfaceFailureFeature>()?.LastError is null;
        if (_retryOnChange)
        {
            if (_renderer is GpuSurfaceRenderer gpuRenderer) gpuRenderer.EnsureFallbackChangeSubscribed();
            else if (_renderer is GpuDrawingRenderer gpuDrawing) gpuDrawing.EnsureFallbackChangeSubscribed();
        }
        if (lossDetected && RecoverDeviceLoss?.Invoke(LastError!) == true)
        {
            var loss = LastError; LastError = null;
            Recovery(RenderRecoveryPhase.Faulted, stage, loss);
            return;
        }
        Failed?.Invoke(this, EventArgs.Empty);
        Recovery(RenderRecoveryPhase.Faulted, stage, LastError);
    }

    private void ThrowIfDisposed()
    { if (_disposed) throw new ObjectDisposedException(nameof(RenderSurfaceController)); }

    public void Dispose()
    {
        if (_disposed) return;
        if (_rendering) throw new InvalidOperationException("Cannot dispose a surface during Render.");
        _disposed = true;
        _injectedFailure = null;
        _host.StateChanged -= OnStateChanged;
        _host.Frame -= OnFrame;
        if (_host is IRenderSurfaceExposeHost exposeHost) exposeHost.Exposed -= OnExposed;
        try { Detach(); }
        finally
        {
            if (_renderer is IRenderSurfaceContentChangeSource source) source.ContentChanged -= OnRendererContentChanged;
            if (_renderer is not null) lock (Owners) Owners.Remove(_renderer);
            _renderer = null;
            Recovery(RenderRecoveryPhase.Closed);
        }
    }
}
