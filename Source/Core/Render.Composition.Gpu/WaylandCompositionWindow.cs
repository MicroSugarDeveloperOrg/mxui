using System.Threading;

namespace MicroSugar.Mxui.Rendering.IndependentGpu;

/// <summary>A non-interactive Wayland subsurface. GTK owns the parent and display; the worker owns
/// the EGL window. Only construction and geometry changes are posted to GTK, never animation frames.</summary>
public sealed class WaylandCompositionWindow : IEglCompositionWindow, IEglPlatformCompositionWindow, IEglClippedCompositionWindow
{
    public readonly struct Geometry
    {
        public readonly int X, Y, Width, Height, ClipX, ClipY, ClipWidth, ClipHeight;
        public Geometry(int x, int y, int width, int height, int clipX, int clipY, int clipWidth, int clipHeight)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            X = x; Y = y; Width = width; Height = height;
            ClipX = Math.Max(0, Math.Min(width, clipX)); ClipY = Math.Max(0, Math.Min(height, clipY));
            ClipWidth = Math.Max(0, Math.Min(width - ClipX, clipWidth)); ClipHeight = Math.Max(0, Math.Min(height - ClipY, clipHeight));
        }
        internal bool Same(Geometry other) => X == other.X && Y == other.Y && Width == other.Width && Height == other.Height &&
            ClipX == other.ClipX && ClipY == other.ClipY && ClipWidth == other.ClipWidth && ClipHeight == other.ClipHeight;
    }
    private readonly object _gate = new();
    private readonly ManualResetEventSlim _prepared = new(false);
    private readonly IWaylandCompositionNative _native;
    private readonly Action<Action> _post;
    private readonly Func<nint> _currentParent;
    private readonly Action _parentNeedsCommit;
    private readonly int _uiThread = Environment.CurrentManagedThreadId;
    private readonly nint _parent;
    private Geometry _geometry;
    private RenderSurfaceInfo _info = null!; // Assigned by the worker before posting any native preparation.
    private Exception? _prepareError;
    private bool _canceled, _disposed, _created, _started;
    public bool IsAndroid => false;
    public uint EglPlatform => 0x31d8; // EGL_PLATFORM_WAYLAND_KHR: never infer X11 from a wl_display pointer.
    public bool OwnsEglDisplay => false;
    // The bounded worker supplies cadence. An invisible subsurface must not block indefinitely
    // waiting for a compositor frame callback while GTK is trying to cancel its parent.
    public int SwapInterval => 0;

    public WaylandCompositionWindow(nint gdkDisplay, nint display, nint parent, Geometry geometry,
        Action<Action> post, Func<nint> currentParent, Action parentNeedsCommit)
        : this(CreateNative(gdkDisplay, display, parent, geometry, post, currentParent, parentNeedsCommit), parent, geometry, post, currentParent, parentNeedsCommit) { }

    /// <summary>Explicit HDR requires EGL scRGB plus a ready Wayland preferred HDR volume.</summary>
    public WaylandCompositionWindow(nint gdkDisplay, nint display, nint parent, Geometry geometry,
        Action<Action> post, Func<nint> currentParent, Action parentNeedsCommit, bool requireHdr)
        : this(CreateNative(gdkDisplay, display, parent, geometry, post, currentParent, parentNeedsCommit, requireHdr), parent, geometry, post, currentParent, parentNeedsCommit) { }

    private static IWaylandCompositionNative CreateNative(nint gdkDisplay, nint display, nint parent, Geometry geometry,
        Action<Action> post, Func<nint> currentParent, Action parentNeedsCommit, bool requireHdr = false)
    {
        if (parent == 0 || geometry.Width <= 0 || geometry.Height <= 0) throw new ArgumentException("A live parent and nonempty GTK allocation are required.");
        if (post is null || currentParent is null || parentNeedsCommit is null) throw new ArgumentNullException(nameof(post));
        return new WaylandCompositionNative(gdkDisplay, display, post, requireHdr);
    }

    internal WaylandCompositionWindow(IWaylandCompositionNative native, nint parent, Geometry geometry,
        Action<Action> post, Func<nint> currentParent, Action parentNeedsCommit)
    {
        if (parent == 0) throw new ArgumentException("A live GTK Wayland parent is required.", nameof(parent));
        _native = native; _parent = parent; _geometry = geometry;
        _post = post ?? throw new ArgumentNullException(nameof(post)); _currentParent = currentParent ?? throw new ArgumentNullException(nameof(currentParent));
        _parentNeedsCommit = parentNeedsCommit ?? throw new ArgumentNullException(nameof(parentNeedsCommit));
    }
    public nint OpenDisplay() { lock (_gate) { ThrowIfCanceled(); return _native.Display; } }
    public nint CreateWindow(int nativeVisualId, RenderSurfaceInfo info)
    {
        lock (_gate)
        {
            ThrowIfCanceled(); if (_started) throw new InvalidOperationException("Wayland window initialization is single-use.");
            _started = true; _info = info;
        }
        _native.DiscoverGlobals(); // Private queue; never dispatch GTK's default queue on this thread.
        _post(() =>
        {
            lock (_gate)
            {
                if (_canceled || _disposed) return;
                try
                {
                    CheckUiThread();
                    if (_currentParent() != _parent) throw new NotSupportedException("The GTK Wayland parent was replaced during initialization.");
                    _native.CreateSubsurface(_parent, _geometry, _info); _created = true;
                    _parentNeedsCommit(); // Initial role/position is parent-double-buffered. GTK commits its own state.
                }
                catch (Exception error) { _prepareError = error; }
                finally { _prepared.Set(); }
            }
        });
        if (!_prepared.Wait(TimeSpan.FromSeconds(10)))
        { lock (_gate) { _canceled = true; } throw new TimeoutException("GTK did not prepare the Wayland subsurface."); }
        lock (_gate) { ThrowIfCanceled(); if (_prepareError is not null) throw new InvalidOperationException("Wayland subsurface preparation failed.", _prepareError); }
        // Metadata replies wait on the private queue; cancellation must never wait on this gate.
        _native.PrepareEglWindow();
        lock (_gate)
        {
            ThrowIfCanceled();
            if (_prepareError is not null) throw new InvalidOperationException("Wayland subsurface preparation failed.", _prepareError);
            return _native.CreateEglWindow(info);
        }
    }
    public bool SetGeometry(Geometry geometry)
    {
        CheckUiThread();
        lock (_gate)
        {
            if (_canceled || _disposed || _geometry.Same(geometry)) return false;
            var parentStateChanged = _geometry.X != geometry.X || _geometry.Y != geometry.Y;
            _geometry = geometry;
            if (_created) { _native.SetGeometry(geometry, _info); if (parentStateChanged) _parentNeedsCommit(); }
            return true;
        }
    }
    public void Resize(RenderSurfaceInfo info)
    { lock (_gate) { ThrowIfCanceled(); _info = info; _native.ResizeEglWindow(info); } }
    public void GetPixelClip(RenderSurfaceInfo info, out int x, out int y, out int width, out int height)
    {
        lock (_gate)
        {
            var g = _geometry;
            x = Math.Min(info.PixelWidth, (int)Math.Ceiling((double)g.ClipX * info.PixelWidth / g.Width));
            y = Math.Min(info.PixelHeight, (int)Math.Ceiling((double)g.ClipY * info.PixelHeight / g.Height));
            var right = Math.Min(info.PixelWidth, (int)Math.Floor((double)(g.ClipX + g.ClipWidth) * info.PixelWidth / g.Width));
            var bottom = Math.Min(info.PixelHeight, (int)Math.Floor((double)(g.ClipY + g.ClipHeight) * info.PixelHeight / g.Height));
            width = Math.Max(0, right - x); height = Math.Max(0, bottom - y);
        }
    }
    public void BeforePresent() { lock (_gate) { ThrowIfCanceled(); _native.DispatchPending(); } }
    public void AfterPresent()
    {
        lock (_gate)
        {
            if (!_canceled && !_disposed && (_geometry.ClipWidth == 0 || _geometry.ClipHeight == 0)) _native.Unmap();
        }
    }
    /// <summary>Call on GTK before releasing the parent. Detaches the role and wakes initialization;
    /// it never joins the worker or waits for EGL/vsync.</summary>
    public void CancelOnUiThread()
    {
        CheckUiThread();
        lock (_gate)
        {
            if (_canceled || _disposed) return;
            _canceled = true;
            try { _native.DetachSubsurface(); } finally { _prepared.Set(); }
        }
    }
    private void CheckUiThread() { if (Environment.CurrentManagedThreadId != _uiThread) throw new InvalidOperationException("Wayland parent changes belong to GTK's thread."); }
    private void ThrowIfCanceled() { if (_canceled || _disposed) throw new ObjectDisposedException(nameof(WaylandCompositionWindow)); }
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return; _disposed = _canceled = true; _prepared.Set();
            try { _native.Dispose(); } finally { _prepared.Dispose(); }
        }
    }
}

internal interface IWaylandCompositionNative : IDisposable
{
    nint Display { get; }
    void DiscoverGlobals();
    void CreateSubsurface(nint parent, WaylandCompositionWindow.Geometry geometry, RenderSurfaceInfo info);
    void PrepareEglWindow();
    nint CreateEglWindow(RenderSurfaceInfo info);
    void SetGeometry(WaylandCompositionWindow.Geometry geometry, RenderSurfaceInfo info);
    void ResizeEglWindow(RenderSurfaceInfo info);
    void DispatchPending();
    void DetachSubsurface();
    void Unmap();
}
