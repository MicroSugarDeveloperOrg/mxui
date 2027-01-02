namespace MicroSugar.Mxui.Rendering;

/// <summary>Uses the host's native PlatformView so existing layout containers can embed the surface.</summary>
/// <remarks>
/// This handler implements <c>IViewHandler</c> directly instead of deriving from <c>ViewHandler</c>,
/// so the shared <c>ViewHandler.ViewMapper</c> upstream never runs for a render surface:
/// neither <see cref="IView.Background"/> nor <see cref="IView.ClipToBounds"/> reaches the host
/// through that channel (<c>UpdateValue</c> only forwards <c>Renderer</c> / <c>RenderMode</c>).
/// <para>
/// That is deliberate for <c>Background</c> — a render surface owns its whole pixel budget, so
/// a framework-painted background on top of it would be a second writer of the same pixels.
/// For <c>ClipToBounds</c> it means the property is currently a Core-side declaration only:
/// a surface <b>is</b> its own canvas, so drawing is clipped to it by construction on every
/// platform and <c>false</c> is not expressible (same honest position as WinForms / GTK3).
/// If a future surface needs a *smaller* clip than its own bounds, the right place is
/// <see cref="IDrawingContext.ClipRectangle"/> inside the renderer — not this property.
/// </para>
/// </remarks>
public sealed class RenderSurfaceHandler : IViewHandler
{
    private readonly IRenderSurfaceHost _host;
    private readonly RenderSurfaceController _controller;
    private readonly Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? _decorate;
    private IRenderSurfaceRenderer? _sourceRenderer, _adaptedRenderer;
    private IRenderSurfaceView? _view;
    private IDisposable? _input;
    private Rect? _deferredFrame;
    private bool _disconnected;
    public RenderSurfaceHandler(IRenderSurfaceHost host)
        : this(host, null) { }
    public RenderSurfaceHandler(IRenderSurfaceHost host, Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? decorate)
    {
        _decorate = decorate;
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _controller = new RenderSurfaceController(host);
        _controller.Failed += OnFailed;
        _controller.RecoveryChanged += OnRecoveryChanged;
    }
    public IVirtualView? VirtualView => _view;
    public IPlatformView? PlatformView => _disconnected ? null : _host.PlatformView;
    public void SetVirtualView(IVirtualView virtualView)
    {
        if (_disconnected) throw new ObjectDisposedException(nameof(RenderSurfaceHandler));
        if (virtualView is not IRenderSurfaceView view) throw new ArgumentException("Expected render surface view.", nameof(virtualView));
        if (_view is not null && !ReferenceEquals(_view, view)) throw new InvalidOperationException("Handler already attached.");
        _view = view; view.Handler = this;
        if (_input is null && view is IPointerTarget target && _host.Surface.GetFeature<IRenderSurfaceInputFeature>() is { } input)
        {
            var lease = input.BindInput(view, target);
            try { input.SetInputEnabled(true, false); _input = lease; }
            catch { lease.Dispose(); throw; }
        }
        _controller.RenderMode = view.RenderMode;
        _controller.Renderer = Decorate(view.Renderer);
    }
    public void UpdateValue(string property)
    {
        if (_view is null || _disconnected) return;
        if (property == nameof(IRenderSurfaceView.Renderer)) _controller.Renderer = Decorate(_view.Renderer);
        else if (property == nameof(IRenderSurfaceView.RenderMode)) _controller.RenderMode = _view.RenderMode;
    }
    private IRenderSurfaceRenderer? Decorate(IRenderSurfaceRenderer? renderer)
    {
        if (ReferenceEquals(renderer, _sourceRenderer)) return _adaptedRenderer;
        var adapted = renderer is null || _decorate is null ? renderer : _decorate(renderer) ?? throw new InvalidOperationException("Renderer decorator returned null.");
        _sourceRenderer = renderer; _adaptedRenderer = adapted;
        return adapted;
    }
    public bool Invoke(string command, object? args = null)
    {
        if (_disconnected) return false;
        if (command == LayoutCommands.SetFrame && args is Rect rect)
        {
            if (_controller.IsInNativeFrame && DeferFrame(rect)) return true;
            _deferredFrame = null;
            _host.SetFrame(rect);
        }
        else if (command == RenderSurfaceCommands.InvalidateVisual) _controller.InvalidateVisual();
        else if (command == RenderSurfaceCommands.Retry)
        { _controller.Retry(); if (_controller.LastError is { } error) _view?.OnRenderFailed(error); }
        else return false;
        return true;
    }
    private bool DeferFrame(Rect rect)
    {
        var scheduled = _deferredFrame is not null;
        _deferredFrame = rect;
        if (scheduled || RenderSurfaceController.TryRunAfterNativeFrame(ApplyDeferredFrame)) return true;
        _deferredFrame = null;
        return false;
    }
    private void ApplyDeferredFrame()
    {
        if (_disconnected || _deferredFrame is not { } rect) return;
        _deferredFrame = null;
        try { Invoke(LayoutCommands.SetFrame, rect); }
        catch (Exception error) { _view?.OnRenderFailed(error); }
    }
    private void OnFailed(object? sender, EventArgs args)
        => _view?.OnRenderFailed(_controller.LastError!);
    private void OnRecoveryChanged(object? sender, EventArgs args)
    {
        if (_controller.LastError is null && _view is RenderSurfaceView surfaceView)
            surfaceView.ClearRenderError();
    }
    public void DisconnectHandler()
    {
        if (_disconnected) return;
        _disconnected = true;
        _deferredFrame = null;
        try { try { _input?.Dispose(); } finally { _input = null; _controller.Dispose(); } }
        finally
        {
            _controller.Failed -= OnFailed;
            _controller.RecoveryChanged -= OnRecoveryChanged;
            if (_view?.Handler == this) _view.Handler = null;
            _view = null; _sourceRenderer = null; _adaptedRenderer = null;
            _host.Dispose();
        }
    }
}
