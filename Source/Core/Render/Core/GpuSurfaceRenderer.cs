using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering;
/// <summary>Explicit native GPU host whose texture interop is valid only inside
/// its actual GPU draw callback. A presenter must defer attachment/allocation to
/// that callback, including later resize and device replacement.</summary>
public interface IDeferredGpuSurfaceInteropFeature : IRenderSurfaceFeature
{
}

/// <summary>Implement in an optional 2D/3D engine bridge. Scene/camera/depth/picking stay in the engine.</summary>
public interface IGpuSurfaceProducer : IDisposable
{
    void Attach(IRenderSurfaceGpuFeature device);
    void Resize(RenderSurfaceInfo info);
    IGpuSurfaceLease? Render(RenderFrame frame);
    void Detach();
}

/// <summary>Engine output presenter suitable for Viewport3D.Renderer. One lifecycle and one presentation
/// owner. A supplied fallback is used explicitly when GPU allocation/import is unavailable.</summary>
public sealed class GpuSurfaceRenderer : IRenderSurfaceRenderer, IRenderSurfaceRecoveryFeature, IRenderSurfaceContentChangeSource
{
    internal static Func<IGpuSurfaceProducer, EventHandler, IDisposable?>? SubscribeFallbackProducerChange;
    private readonly IGpuSurfaceProducer _producer;
    private EventHandler? _fallbackHandlers;
    private IDisposable? _fallbackSubscription;

    event EventHandler? IRenderSurfaceContentChangeSource.ContentChanged
    {
        add
        {
            if (_producer is IRenderSurfaceContentChangeSource source) { source.ContentChanged += value; return; }
            _fallbackHandlers += value;
            EnsureFallbackChangeSubscribed();
        }
        remove
        {
            if (_producer is IRenderSurfaceContentChangeSource source) { source.ContentChanged -= value; return; }
            _fallbackHandlers -= value;
            if (_fallbackHandlers is null)
            {
                _fallbackSubscription?.Dispose();
                _fallbackSubscription = null;
            }
        }
    }

    internal void EnsureFallbackChangeSubscribed()
    {
        if (_producer is IRenderSurfaceContentChangeSource || _fallbackHandlers is null || _fallbackSubscription is not null)
            return;
        _fallbackSubscription = SubscribeFallbackProducerChange?.Invoke(_producer, OnFallbackProducerChanged);
    }

    private void OnFallbackProducerChanged(object? sender, EventArgs args) => _fallbackHandlers?.Invoke(this, args);
    public bool IsRecovering => (_producer as IRenderSurfaceRecoveryFeature)?.IsRecovering == true;
    public bool IsRecoveryReady => (_producer as IRenderSurfaceRecoveryFeature)?.IsRecoveryReady ?? true;
    public bool RequestRecovery() => (_producer as IRenderSurfaceRecoveryFeature)?.RequestRecovery() ?? true;
    private readonly IRenderSurfaceRenderer? _fallback;
    private DrawingRenderer? _renderer;
    private RenderSurfaceInfo? _info;
    private bool _attached, _usingFallback;
    private IGpuSurfaceLease? _output;
    private ICompositionSurfaceInteropFeature? _import;
    private IGpuSurfacePresentationFeature? _presentation;
    private IRenderSurface? _lazySurface;
    private IRenderSurfaceGpuFeature? _lazyDevice;
    private Guid _lazyDeviceId;
    private bool _lazyResize;
    public GpuSurfaceRenderer(IGpuSurfaceProducer producer, IRenderSurfaceRenderer? fallback = null)
    {
        _producer = producer ?? throw new ArgumentNullException(nameof(producer));
        _fallback = fallback;
    }

    public void Attach(IRenderSurface surface)
    {
        if (_attached)
            throw new InvalidOperationException("GPU renderer is already attached.");
        var device = surface.GetFeature<IRenderSurfaceGpuFeature>();
        var presentation = surface.GetFeature<IGpuSurfacePresentationFeature>();
        var import = presentation ?? surface.GetFeature<ICompositionSurfaceInteropFeature>();
        if (presentation is null && surface.GetFeature<IDeferredGpuSurfaceInteropFeature>()is not null && surface.GetFeature<IRenderSurfaceGpuDrawingFeature>()is not null && surface.GetFeature<IDrawingSurfaceFeature>()is not null)
        {
            // GL hosts create their device in the first native render callback.
            // Allocation also requires that callback after subsequent resize or reattach.
            // Query it only after opening that callback's actual GPU draw session.
            var drawing = new DrawingRenderer((context, info, frame) =>
            {
                var current = surface.GetFeature<IRenderSurfaceGpuFeature>() ?? throw new NotSupportedException("The current GPU frame has no producer device.");
                var currentImport = surface.GetFeature<ICompositionSurfaceInteropFeature>() ?? throw new NotSupportedException("The current GPU frame has no texture import.");
                if (!ReferenceEquals(current, _lazyDevice) || current.DeviceId != _lazyDeviceId)
                {
                    if (_lazyDevice is not null)
                    {
                        _producer.Detach();
                        _lazyDevice = null;
                    }

                    try
                    {
                        _producer.Attach(current);
                    }
                    catch (Exception error)
                    {
                        Hosting.DrawingContentCleanup.Rollback(error, _producer.Detach);
                        throw;
                    }

                    _lazyDevice = current;
                    _lazyDeviceId = current.DeviceId;
                    _lazyResize = true;
                }

                if (_lazyResize)
                {
                    _producer.Resize(info);
                    _lazyResize = false;
                }

                var output = _producer.Render(frame);
                if (output is null || !output.IsValid)
                    return;
                if (!currentImport.CanImport(output.Descriptor))
                    throw new NotSupportedException("Producer output cannot be imported by the current GPU context.");
                (context as IGpuSurfaceDrawingContext ?? throw new NotSupportedException("Drawing session has no GPU import capability.")).DrawGpuSurface(output, new Rect(info.LogicalSize));
            });
            drawing.Attach(surface);
            _renderer = drawing;
            _lazySurface = surface;
            _attached = true;
            return;
        }

        if (device is null || import is null)
        {
            if (_fallback is null)
                throw new NotSupportedException("Surface does not support GPU producer import. Provide an explicit fallback renderer.");
            _fallback.Attach(surface);
            _usingFallback = _attached = true;
            return;
        }

        if (presentation is not null)
        {
            try
            {
                _producer.Attach(device);
            }
            catch (Exception error)
            {
                Hosting.DrawingContentCleanup.Rollback(error, _producer.Detach);
                throw;
            }

            _presentation = presentation;
            _import = import;
            _attached = true;
            return;
        }

        var renderer = new DrawingRenderer((context, info, frame) =>
        {
            var output = _output;
            if (output is null)
                return;
            if (!import.CanImport(output.Descriptor))
                throw new NotSupportedException("Producer output cannot be imported by this device/generation.");
            (context as IGpuSurfaceDrawingContext ?? throw new NotSupportedException("Drawing session has no GPU import capability.")).DrawGpuSurface(output, new Rect(info.LogicalSize));
        });
        renderer.Attach(surface);
        try
        {
            _producer.Attach(device);
        }
        catch (Exception error)
        {
            Hosting.DrawingContentCleanup.Rollback(error, () => Hosting.DrawingContentCleanup.Run(renderer.Detach, _producer.Detach));
            throw;
        }

        _renderer = renderer;
        _import = import;
        _attached = true;
    }

    public void Resize(RenderSurfaceInfo info)
    {
        if (!_attached)
            throw new InvalidOperationException("GPU renderer is not attached.");
        if (_usingFallback)
            _fallback!.Resize(info);
        else if (_lazySurface is not null)
        {
            _lazyResize = true;
            _renderer!.Resize(info);
        }
        else
        {
            _producer.Resize(info);
            _renderer?.Resize(info);
        }

        _info = info;
    }

    public void Render(RenderFrame frame)
    {
        if (!_attached || _info is null)
            throw new InvalidOperationException("Attach and Resize must precede Render.");
        if (_usingFallback)
        {
            _fallback!.Render(frame);
            return;
        }

        if (_lazySurface is not null)
        {
            _renderer!.Render(frame);
            return;
        }

        var output = _producer.Render(frame);
        if (output is null || !output.IsValid)
            return;
        if (!_import!.CanImport(output.Descriptor))
            throw new NotSupportedException("Producer output cannot be imported by this device/generation.");
        if (_presentation is not null)
        {
            _presentation.TryPresent(output, new Rect(_info.LogicalSize));
            return;
        }

        // No ready frame: keep the host's last presented output, rather than publish an empty
        // drawing session or wait for a GPU fence on the UI thread.
        if (!output.TryAcquireRead(out var ready))
            return;
        ready!.Dispose();
        _output = output;
        try
        {
            _renderer!.Render(frame);
        }
        finally
        {
            _output = null;
        }
    }

    public void Detach()
    {
        if (!_attached)
            return;
        try
        {
            if (_usingFallback)
                _fallback!.Detach();
            else
                Hosting.DrawingContentCleanup.Run(() => _renderer?.Detach(), () =>
                {
                    if (_lazySurface is null || _lazyDevice is not null)
                        _producer.Detach();
                });
        }
        finally
        {
            _renderer = null;
            _info = null;
            _import = null;
            _presentation = null;
            _output = null;
            _attached = _usingFallback = false;
            _lazySurface = null;
            _lazyDevice = null;
            _lazyDeviceId = Guid.Empty;
            _lazyResize = false;
        }
    }
}
