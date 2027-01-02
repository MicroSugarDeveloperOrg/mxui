using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;

namespace MicroSugar.Mxui.WinUI.Rendering.ThreeD;

/// <summary>Selects the WinUI 3D session dynamically from the attached host's actual GPU
/// resource rather than the application-wide drawing mode, and re-selects cleanly across
/// device loss and rebuild.</summary>
internal sealed class WinUIAdaptiveRender3DSession : IRender3DSession, IRender3DDeviceFailureSource, IRenderSurfaceContentChangeSource
{
    private static readonly Render3DCapabilities DefaultCapabilities =
        new("WinUI / adaptive GPU 3D session", true, true, true);

    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly Render3DViewportOptions? _options;
    private readonly Render3DFrameDiagnostics _detachedDiagnostics = new();
    private IRender3DSession? _inner;
    private Camera3D _camera = Camera3D.Default;
    private IRender3DContent? _content = new Cube3DContent();
    private bool _disposed;

    public WinUIAdaptiveRender3DSession(Render3DViewportOptions? options = null) => _options = options;

    public Render3DCapabilities Capabilities => _inner?.Capabilities ?? DefaultCapabilities;
    public Render3DFrameDiagnostics Diagnostics => _inner?.Diagnostics ?? _detachedDiagnostics;

    public event EventHandler? FrameRequested;
    private event EventHandler? ContentChanged;
    event EventHandler? IRenderSurfaceContentChangeSource.ContentChanged
    {
        add => ContentChanged += value;
        remove => ContentChanged -= value;
    }

    private void Check()
    {
        if (_thread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("3D session belongs to its surface UI/device thread.");
        if (_disposed)
            throw new ObjectDisposedException(nameof(WinUIAdaptiveRender3DSession));
    }

    public Camera3D Camera
    {
        get => _camera;
        set
        {
            Check();
            ArgumentNullException.ThrowIfNull(value);
            _camera = value;
            if (_inner is not null)
            {
                _inner.Camera = value;
                return;
            }
            ContentChanged?.Invoke(this, EventArgs.Empty);
            FrameRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    public IRender3DContent? Content
    {
        get => _content;
        set
        {
            Check();
            if (_inner is not null)
            {
                _inner.Content = value;
                _content = value;
                return;
            }
            if (value is not Scene3DGraph) _ = Render3DContent.GetBatches(value);
            if (_content is Scene3DGraph oldGraph) oldGraph.Changed -= OnDetachedGraphChanged;
            _content = value;
            if (_content is Scene3DGraph newGraph) newGraph.Changed += OnDetachedGraphChanged;
            ContentChanged?.Invoke(this, EventArgs.Empty);
            FrameRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnDetachedGraphChanged(object? sender, EventArgs e)
    {
        if (_disposed || _inner is not null) return;
        ContentChanged?.Invoke(this, EventArgs.Empty);
        FrameRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnInnerFrameRequested(object? sender, EventArgs e)
    {
        if (!_disposed) FrameRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnInnerContentChanged(object? sender, EventArgs e)
    {
        if (!_disposed) ContentChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool IsDeviceLost(Exception error)
    {
        if (_inner is IRender3DDeviceFailureSource source && source.IsDeviceLost(error))
            return true;
        if (error is AggregateException aggregate)
            return aggregate.Flatten().InnerExceptions.Any(IsDeviceLost);
        return unchecked((uint)error.HResult) is 0x887A0005 or 0x887A0006 or 0x887A0007 or 0x887A0020 or 0x8899000C;
    }

    public void Attach(IRenderSurfaceGpuFeature device)
    {
        Check();
        if (_inner is not null) throw new InvalidOperationException("Already attached.");
        ArgumentNullException.ThrowIfNull(device);

        var inner = CreateInnerSession(device);
        try
        {
            inner.Camera = _camera;
            inner.Content = _content;
            inner.Attach(device);
        }
        catch
        {
            inner.Dispose();
            throw;
        }

        if (_content is Scene3DGraph graph) graph.Changed -= OnDetachedGraphChanged;
        inner.FrameRequested += OnInnerFrameRequested;
        if (inner is IRenderSurfaceContentChangeSource contentSource)
            contentSource.ContentChanged += OnInnerContentChanged;
        _inner = inner;
    }

    private IRender3DSession CreateInnerSession(IRenderSurfaceGpuFeature device)
    {
        // 1. WinUI:NativeGpu exposes a shared Direct3D11Device producing Direct3D11Texture leases.
        if (device is Direct3D11Device || device is IRenderSurfaceGraphicsDeviceFeature { GraphicsDevice: Direct3D11Device })
            return new Direct3D11Session(_options);

        // 2. WinUI:SkiaGpu (and any same-queue GPU triangle host) implements IGpuTriangleSurfaceFeature.
        if (device is IGpuTriangleSurfaceFeature)
            return new TriangleSurfaceSession(_options);

        // 3. WinUI:Software (Win2D RasterSurface) exposes GpuBackend.Direct3D producing CanvasRenderTarget leases.
        if (device.GpuBackend == GpuBackend.Direct3D)
            return new WinUIDirect3D11Session(_options);

        throw new NotSupportedException("A WinUI Direct3D11, Win2D Direct3D, or GPU triangle surface is required.");
    }

    public void Resize(RenderSurfaceInfo info)
    {
        Check();
        if (_inner is null) throw new InvalidOperationException("Attach before Resize.");
        _inner.Resize(info);
    }

    public IGpuSurfaceLease? Render(RenderFrame frame)
    {
        Check();
        if (_inner is null) throw new InvalidOperationException("Attach and Resize before Render.");
        return _inner.Render(frame);
    }

    public void Detach()
    {
        Check();
        ReleaseInner(resubscribeDetachedGraph: true);
    }

    private void ReleaseInner(bool resubscribeDetachedGraph)
    {
        var inner = _inner;
        _inner = null;
        if (inner is null) return;
        inner.FrameRequested -= OnInnerFrameRequested;
        if (inner is IRenderSurfaceContentChangeSource contentSource)
            contentSource.ContentChanged -= OnInnerContentChanged;
        try { inner.Detach(); }
        finally
        {
            try { inner.Dispose(); }
            finally
            {
                if (resubscribeDetachedGraph && !_disposed && _content is Scene3DGraph graph)
                    graph.Changed += OnDetachedGraphChanged;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        Check();
        try { ReleaseInner(resubscribeDetachedGraph: false); }
        finally
        {
            if (_content is Scene3DGraph graph) graph.Changed -= OnDetachedGraphChanged;
            _disposed = true;
            ContentChanged = null;
            FrameRequested = null;
        }
    }
}
