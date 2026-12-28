using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.HotReload;

/// <summary>Development-only view host. Owns factory content and borrows its window's
/// scene while mounted. Closing the window or removing the host unregisters it.</summary>
public sealed class HotReloadView : DrawingDecorator
{
    private readonly HotReloadService _service;
    private readonly Func<IDrawingElement> _create;
    private readonly string _key = Guid.NewGuid().ToString("N");
    private DrawingScene? _scene;
    private IWindow? _window;
    private IDisposable? _viewLease, _sceneLease;

    /// <summary>Code-only pages use the same mounted host and state restoration as MXAML pages.</summary>
    public static HotReloadView Create(HotReloadService service, Func<IDrawingElement> create) => new(service, create);

    public HotReloadView(HotReloadService service, Func<IDrawingElement> create)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _create = create ?? throw new ArgumentNullException(nameof(create));
        Child = create() ?? throw new InvalidOperationException("View factory returned null.");
    }

    public override void OnVisualRootChanged(DrawingRootChangedEventArgs args)
    {
        base.OnVisualRootChanged(args);
        if (ReferenceEquals(_scene, VisualRoot)) return;
        Disconnect();
        if (_scene is not null) _scene.WindowChanged -= WindowChanged;
        _scene = VisualRoot as DrawingScene;
        if (_scene is not null) _scene.WindowChanged += WindowChanged;
        Connect();
    }

    private void WindowChanged(object? sender, EventArgs args) => Connect();
    private void Connect()
    {
        var window = _scene?.Window;
        if (ReferenceEquals(window, _window)) return;
        Disconnect();
        if (IsDisposed || window is null) return;
        var sceneLease = _service.TrackSharedScene(_scene!);
        try { _viewLease = _service.RegisterView(_key, this, _create); }
        catch { sceneLease.Dispose(); throw; }
        _sceneLease = sceneLease; _window = window;
    }
    private void Disconnect()
    {
        _window = null;
        try { _viewLease?.Dispose(); }
        finally { _viewLease = null; _sceneLease?.Dispose(); _sceneLease = null; }
    }
    protected override void OnDispose()
    {
        try
        {
            Disconnect();
            if (_scene is not null) _scene.WindowChanged -= WindowChanged;
            _scene = null;
            var owned = Child; Child = null;
            if (owned is not null) _service.DisposeTree(owned, null);
        }
        finally { base.OnDispose(); }
    }
}
