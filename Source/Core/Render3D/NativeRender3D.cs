using System.Numerics;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Rendering.ThreeD;

/// <summary>Shared authoring contract for texture sessions and native GPU viewports.</summary>
public interface IRender3DView : IDisposable
{
    Render3DCapabilities Capabilities { get; }
    Render3DFrameDiagnostics Diagnostics { get; }
    Camera3D Camera { get; set; }
    IRender3DContent? Content { get; set; }
    event EventHandler? FrameRequested;
}

/// <summary>Immutable submission to an explicitly selected native GPU viewport. No pixels,
/// borrowed toolkit objects or cross-device texture handles cross this boundary.</summary>
public sealed class NativeRender3DFrame(RenderSurfaceInfo info, Matrix4x4 transform, bool hasContent, bool transparent)
{
    public IReadOnlyList<GpuTriangleBatch> Batches { get; } = Array.Empty<GpuTriangleBatch>();
    public GpuScene3DSubmission? SceneSubmission { get; }
    public Matrix4x4 ViewProjection { get; } = transform;
    public NativeRender3DFrame(RenderSurfaceInfo info, Matrix4x4 viewProjection, IReadOnlyList<GpuTriangleBatch> batches, bool transparent)
        : this(info, batches.Count == 1 ? batches[0].World * viewProjection : viewProjection, batches.Count != 0, transparent) { Batches = Array.AsReadOnly(batches.ToArray()); ViewProjection = viewProjection; }
    public NativeRender3DFrame(RenderSurfaceInfo info, GpuScene3DSubmission sceneSubmission, IReadOnlyList<GpuTriangleBatch> fallbackBatches, bool transparent)
        : this(info, sceneSubmission.ViewProjection, sceneSubmission.Meshes.Count > 0 || sceneSubmission.InstancedMeshes.Count > 0 || sceneSubmission.Lines.Count > 0 || sceneSubmission.Points.Count > 0, transparent)
    {
        SceneSubmission = sceneSubmission ?? throw new ArgumentNullException(nameof(sceneSubmission));
        Batches = Array.AsReadOnly(fallbackBatches.ToArray());
        ViewProjection = sceneSubmission.ViewProjection;
    }
    public RenderSurfaceInfo Info { get; } = info;
    public Matrix4x4 Transform { get; } = transform;
    public bool HasContent { get; } = hasContent;
    public bool Transparent { get; } = transparent;
}

/// <summary>Optional native GPU target, not a DrawingScene texture import/allocation capability.
/// Submit replaces the latest state; implementations must not queue an unbounded frame history.</summary>
public interface INativeRender3DFeature : IRenderSurfaceFeature
{
    string Backend { get; }
    Exception? RenderError { get; }
    void Submit(NativeRender3DFrame frame);
    void Reset();
}

/// <summary>Native viewport renderer. Platform owns context, depth target and presentation;
/// shared camera/content semantics remain independent of toolkit and optional engine.
/// Options validate the submitted size, not toolkit-owned backbuffer allocations. Metal can
/// resize its drawable; GLArea/WGL render at the native widget resolution.</summary>
public sealed class NativeRender3DRenderer : IRenderSurfaceRenderer, IRender3DView, IRenderSurfaceContentChangeSource
{
    private readonly Render3DViewportOptions _options;
    private INativeRender3DFeature? _feature;
    private RenderSurfaceInfo? _info;
    private Camera3D _camera = Camera3D.Default;
    private IRender3DContent? _content = new Cube3DContent();
    private bool _dirty = true, _disposed;
    private long _version;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    public Render3DCapabilities Capabilities { get; private set; } = new("Native GPU viewport / not texture import", false, true, true);
    public Render3DFrameDiagnostics Diagnostics { get; } = new();
    public event EventHandler? FrameRequested;
    private event EventHandler? ContentChanged;
    event EventHandler? IRenderSurfaceContentChangeSource.ContentChanged
    {
        add => ContentChanged += value;
        remove => ContentChanged -= value;
    }
    public NativeRender3DRenderer(Render3DViewportOptions? options = null) => _options = options ?? new();
    private void Check()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(NativeRender3DRenderer));
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("3D authoring belongs to its UI thread.");
    }
    public Camera3D Camera
    { get => _camera; set { Check(); _camera = value ?? throw new ArgumentNullException(nameof(value)); Invalidate(); } }
    public IRender3DContent? Content
    {
        get => _content;
        set
        {
            Check();
            if (value is not Scene3DGraph) _ = Render3DContent.GetBatches(value);
            if (_content is Scene3DGraph oldGraph) oldGraph.Changed -= OnSceneGraphChanged;
            _content = value;
            if (_content is Scene3DGraph newGraph) newGraph.Changed += OnSceneGraphChanged;
            Invalidate();
        }
    }
    private void OnSceneGraphChanged(object? sender, EventArgs e) { if (!_disposed) Invalidate(); }
    private void Invalidate() { _version++; _dirty = true; ContentChanged?.Invoke(this, EventArgs.Empty); FrameRequested?.Invoke(this, EventArgs.Empty); }
    public void Attach(IRenderSurface surface)
    {
        Check(); if (_feature is not null) throw new InvalidOperationException("Already attached.");
        _feature = surface.GetFeature<INativeRender3DFeature>() ?? throw new NotSupportedException("Select an optional native GPU 3D host explicitly.");
        Capabilities = new(_feature.Backend, false, true, true);
        Diagnostics.DeviceDescription = _feature.Backend + "; native backbuffer bytes unknown";
        _dirty = true;
    }
    public void Resize(RenderSurfaceInfo info)
    {
        Check(); if (_feature is null) throw new InvalidOperationException("Attach before Resize.");
        if (_feature.RenderError is { } error) throw new InvalidOperationException("Native 3D device failed.", error);
        _info = _options.Resolve(info, Diagnostics, out _, geometryOnly: true); _version++; _dirty = true;
    }
    public void Render(RenderFrame frame)
    {
        Check(); if (_feature is null || _info is null) throw new InvalidOperationException("Attach and Resize before Render.");
        if (_feature.RenderError is { } error) throw new InvalidOperationException("Native 3D submission failed.", error);
        if (!_dirty || _info.PixelWidth == 0 || _info.PixelHeight == 0) return;
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var version = _version;
        if (_content is Scene3DGraph)
        {
            Render3DContent.ResolveSceneSubmission(_content, _camera, (float)(_info.LogicalSize.Width / _info.LogicalSize.Height), supportsSceneSubmission: true, out var sceneSubmission, out _, out var vp, out var compiled);
            Diagnostics.SceneCompile = compiled?.Diagnostics;
            var fallbackBatches = compiled!.ToLegacyTriangleBatches();
            _feature.Submit(new NativeRender3DFrame(_info, sceneSubmission!, fallbackBatches, _options.TransparentBackground));
        }
        else
        {
            Render3DContent.ResolveSubmission(_content, _camera, (float)(_info.LogicalSize.Width / _info.LogicalSize.Height), out var batches, out var vp, out var compiled);
            Diagnostics.SceneCompile = compiled?.Diagnostics;
            _feature.Submit(new(_info, vp, batches, _options.TransparentBackground));
        }
        Diagnostics.MeshUploads = (_feature as IGpuMeshDiagnosticsFeature)?.MeshDiagnostics;
        _dirty = version != _version; Diagnostics.SubmittedFrames++;
        Diagnostics.LastSubmitDuration = TimeSpan.FromSeconds((double)(System.Diagnostics.Stopwatch.GetTimestamp() - start) / System.Diagnostics.Stopwatch.Frequency);
    }
    public void Detach() { if (_disposed) return; Check(); try { _feature?.Reset(); } finally { _feature = null; _info = null; _dirty = true; } }
    public void Dispose() { if (_disposed) return; Check(); try { Detach(); } finally { if (_content is Scene3DGraph graph) graph.Changed -= OnSceneGraphChanged; _disposed = true; ContentChanged = null; FrameRequested = null; } }
}

/// <summary>UI-thread lifecycle shared by native adapters. Platform callbacks own actual GPU drawing;
/// the latest immutable description is safe to consume on an Android GL thread.</summary>
public abstract class NativeRender3DSurfaceHost : IRenderSurfaceHost, IRenderSurface, INativeRender3DFeature, IRenderSurfaceExposeHost, IRenderSurfaceInputFeature, IRenderSurfaceRecoveryFeature, IRenderSurfaceFailureFeature
{
    private Render3DRecovery? _recovery;
    private Action<Action>? _recoveryDispatch;
    private Func<Task>? _recoveryRetire;
    private long _preparedRecoveryEpoch = -1;
    public Render3DRecoveryStatus RecoveryStatus => _recovery?.Status ?? Render3DRecoveryStatus.Ready;
    public bool IsRecovering => _recovery?.Status == Render3DRecoveryStatus.Retiring;
    public bool IsRecoveryReady => (_recovery is null || _recovery.Status is Render3DRecoveryStatus.Ready or Render3DRecoveryStatus.Recreating) && RenderError is null;
    public bool RequestRecovery() => RetryRendering();
    /// <summary>Optional native GPU recovery. Retirement runs on the owner; its task
    /// covers worker/external reads. Dispatch must post, never execute on a worker.</summary>
    protected void ConfigureRecovery(Action<Action> dispatch, Func<Task> retire)
    { _recovery = new(); _recoveryDispatch = dispatch; _recoveryRetire = retire; }
    protected bool TryPrepareRendering()
    {
        if (_recovery is null) return RenderError is null;
        if (!_recovery.TryResume()) { RenderError = _recovery.Error; return false; }
        if (_recovery.Status == Render3DRecoveryStatus.Recreating && _preparedRecoveryEpoch != _recovery.Epoch)
        {
            _preparedRecoveryEpoch = _recovery.Epoch;
            RenderError = null; _generation++;
            Info = new(Info.LogicalSize, Info.PixelWidth, Info.PixelHeight, Info.ScaleX, _generation);
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        return RenderError is null;
    }
    protected void RecoveryFramePresented() => _recovery?.Presented();
    /// <summary>Renew the retry budget only when old GPU work was safely retired.</summary>
    public bool RetryRendering()
    {
        Check();
        if (_recovery is null) { Reset(); return true; }
        if (!_recovery.RequestRetry()) return false;
        RenderError = null; RequestFrame(); return true;
    }
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private NativeRender3DFrame? _frame;
    private volatile bool _disposing, _disposed;
    private long _generation;
    private IPointerTarget? _pointer;
    private bool _inputEnabled;
    private (int Id, MouseButton Button)? _pressed;
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; protected set; } = null!;
    public bool IsAvailable { get; private set; }
    public bool IsVisible { get; private set; }
    public RenderSurfaceInfo Info { get; private set; } = new(Size.Zero, 0, 0, 1, 0);
    public abstract string Backend { get; }
    public Exception? RenderError { get; private set; }
    // Errors raised in native paint callbacks (device or swapchain creation) occur outside the
    // renderer's Render call. Expose them so the viewport reports RenderFailed instead of staying blank.
    Exception? IRenderSurfaceFailureFeature.LastError => RenderError;
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    public event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
    protected bool IsDisposed => _disposed || _disposing;
    protected NativeRender3DFrame? LatestFrame => Volatile.Read(ref _frame);
    protected bool InputEnabled => !IsDisposed && _inputEnabled && _pointer is not null;
    public IDisposable BindInput(IView view, IPointerTarget target)
    { Check(); if (_pointer is not null) throw new InvalidOperationException("Only one input owner per viewport."); _pointer = target; return new InputLease(this, target); }
    private sealed class InputLease(NativeRender3DSurfaceHost owner, IPointerTarget target) : IDisposable
    {
        public void Dispose()
        {
            if (!ReferenceEquals(owner._pointer, target)) return;
            try { if (!owner.IsDisposed) owner.CancelInteraction(); }
            finally { try { if (!owner.IsDisposed) owner.ReleasePointer(); } finally { owner._pointer = null; owner._pressed = null; } }
        }
    }
    public void SetInputEnabled(bool enabled, bool focusable)
    { Check(); if (!enabled) CancelInteraction(); _inputEnabled = enabled; if (!enabled) ReleasePointer(); }
    private void CancelInteraction()
    { if (_pressed.HasValue) Pointer(new(PointerPhase.Cancelled, PointerDeviceType.Unknown)); }
    public virtual bool RequestFocus() => false;
    public virtual void ReleasePointer() { }
    protected void Pointer(PointerEventArgs args)
    {
        if (!InputEnabled) return;
        // Keep cancellation armed until the initiating pointer and button finish.
        if (args.Phase == PointerPhase.Pressed)
            _pressed ??= (args.PointerId ?? 0, args.Button);
        else if (_pressed is { } owner && (args.PointerId is null || args.PointerId == owner.Id) &&
            (args.Phase == PointerPhase.Cancelled ||
             args.Phase == PointerPhase.Released && (args.Button == MouseButton.None || args.Button == owner.Button)))
            _pressed = null;
        switch (args.Phase)
        {
            case PointerPhase.Pressed: _pointer!.OnPointerPressed(args); break;
            case PointerPhase.Moved: _pointer!.OnPointerMoved(args); break;
            case PointerPhase.Released: _pointer!.OnPointerReleased(args); break;
            case PointerPhase.Cancelled: _pointer!.OnPointerCancelled(args); break;
            case PointerPhase.Entered: _pointer!.OnPointerEntered(args); break;
            case PointerPhase.Exited: _pointer!.OnPointerExited(args); break;
            case PointerPhase.WheelChanged: _pointer!.OnPointerWheelChanged(args); break;
        }
    }
    protected void Check() => Check(allowDisposing: false);

    private void Check(bool allowDisposing)
    {
        if (_disposed || (_disposing && !allowDisposing)) throw new ObjectDisposedException(GetType().Name);
        if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Native host belongs to its UI thread.");
    }

    public T? GetFeature<T>() where T : class, IRenderSurfaceFeature
    {
        // The final StateChanged allows the controller to detach before native resources are released.
        Check(allowDisposing: true);
        return _disposing ? null : this as T;
    }
    protected void UpdateSurface(Size logical, int width, int height, double scale, bool available, bool visible, bool newDevice = false)
    {
        if (IsDisposed) return; Check();
        visible = available && visible;
        if (IsVisible && (!available || !visible)) { CancelInteraction(); ReleasePointer(); }
        if (newDevice || available && !IsAvailable) { _generation++; RenderError = null; }
        var changed = available != IsAvailable || visible != IsVisible || logical != Info.LogicalSize || width != Info.PixelWidth || height != Info.PixelHeight || scale != Info.ScaleX || _generation != Info.Generation;
        IsAvailable = available; IsVisible = visible;
        if (!available) Volatile.Write(ref _frame, null);
        if (!changed) return;
        Info = new(logical, Math.Max(0, width), Math.Max(0, height), scale, _generation);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
    protected void SurfaceFrame()
    {
        if (IsDisposed || !IsAvailable || !IsVisible) return;
        Exposed?.Invoke(this, new RenderSurfaceExposeEventArgs()); Frame?.Invoke(this, EventArgs.Empty);
    }
    protected void ReportError(Exception error)
    {
        if (IsDisposed) return;
        RenderError = error;
        if (_recovery is not null)
        {
            Task retirement;
            try { retirement = _recoveryRetire!(); } catch (Exception cleanup) { retirement = Task.FromException(cleanup); }
            _recovery.Fail(error, retirement, Render3DRecovery.CanRecover(error));
            if (_recovery.Status == Render3DRecoveryStatus.Retiring)
            {
                var epoch = _recovery.Epoch;
                _ = _recovery.ReadyToRetry.ContinueWith(_ =>
                {
                    try { _recoveryDispatch!(() =>
                    { if (!IsDisposed && epoch == _recovery.Epoch) { TryPrepareRendering(); StateChanged?.Invoke(this, EventArgs.Empty); if (RenderError is null) RequestFrame(); } }); }
                    catch { }
                }, TaskScheduler.Default);
            }
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
    public void Submit(NativeRender3DFrame frame) { Check(); Volatile.Write(ref _frame, frame); Submitted(); }
    protected virtual void Submitted() { }
    public void Reset()
    {
        if (IsDisposed) return; Check(); Volatile.Write(ref _frame, null);
        if (_recovery is null || _recovery.Status is Render3DRecoveryStatus.Ready or Render3DRecoveryStatus.Recreating) RenderError = null;
        if (IsAvailable && IsVisible) { Submitted(); RequestFrame(); }
    }
    public abstract void SetFrame(Rect rect);
    public abstract void RequestFrame();
    public virtual void CancelFrame() { }
    protected abstract void DisposeNative();
    public void Dispose()
    {
        if (IsDisposed) return; Check(); _recovery?.Dispose(); _disposing = true; IsAvailable = IsVisible = false;
        try { StateChanged?.Invoke(this, EventArgs.Empty); }
        finally { try { DisposeNative(); } finally { _pointer = null; Volatile.Write(ref _frame, null); _disposed = true; StateChanged = null; Frame = null; Exposed = null; } }
    }
}
