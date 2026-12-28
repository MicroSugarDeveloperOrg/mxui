using System.ComponentModel;

namespace MicroSugar.Mxui.Rendering.Hosting;

/// <summary>Owns only subscriptions and a normalized input contribution. Temporary removal releases the connection.</summary>
internal sealed class NativeDrawingWindowConnection : IDisposable
{
    private readonly DrawingContentView _view;
    private readonly IDrawingWindowContent _content;
    private readonly List<MxObject> _ancestors = new();
    private IWindow? _window;
    private bool _title, _disposed, _refreshing, _validationDirty = true;
    private WindowInputRegion? _lastRegion;
    private Rect _lastArea;
    private readonly WindowCaptionTarget _captionTarget;
    private WindowRenderRecovery? _recovery;
    internal bool RetryWindowRecovery()
    { if (_recovery is null) return false; _recovery.Retry(); return true; }
    internal void RefreshRecoveryGeometry() { _lastRegion = null; _validationDirty = true; Refresh(); }
    internal NativeDrawingWindowConnection(DrawingContentView view, IDrawingWindowContent content)
    {
        _view = view; _content = content;
        // Routed commands the drawing tree leaves unhandled continue at the hosting view, up to the window.
        _content.CommandHost = view;
        _captionTarget = new(point => _title && _window is not null && _content.HitTestWindowMaximize(CaptionPoint(point)),
            (phase, point) => _content.OnWindowCaptionPointer(phase, CaptionPoint(point)), () => _view.Handler?.PlatformView?.Handle ?? 0);
        _content.ValidateWindowPresentation = Validate;
        _content.WindowChromeHandler = Handle;
        _content.NeedsWindowInputRegion = NeedsRegion;
        _content.WindowInputRegionChanged += Changed;
        try { Refresh(); } catch { Dispose(); throw; }
    }
    private bool Handle(WindowChromeRole role, Input.PointerEventArgs pointer)
        => _window is { } window && WindowChrome.Handle(window, _view, role, pointer);
    private bool NeedsRegion() => !_disposed && _window is { AutoInputRegion: true, InputRegion: null, IsInputTransparent: false } && !_title &&
        _ancestors.All(a => !a.IsDisposed);
    private void Changed(object? sender, EventArgs args) => RefreshGeometry();
    private void AncestryChanged(object? sender, EventArgs args) => Refresh();
    private void PropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (ReferenceEquals(sender, _window) && args.PropertyName is nameof(IWindow.Backdrop) or nameof(IWindow.WindowStyle) or
            nameof(IWindow.TitleBarContent) or nameof(IWindow.IsFullScreen) or nameof(IWindow.TitleBarLayoutMode) or nameof(IWindow.CaptionButtonsArea) or nameof(IWindow.CaptionButtonsMargin) or
            nameof(IWindow.VisibleCaptionButtons) or nameof(IWindow.CaptionButtonMode) or nameof(IWindow.ControlBox) or nameof(IWindow.Shape) or nameof(IWindow.CornerRadius) or
            nameof(IWindow.InputRegion) or nameof(IWindow.AutoInputRegion) or nameof(IWindow.IsInputTransparent))
        { _validationDirty = true; _view.Content?.InvalidateVisual(); }
        if (args.PropertyName is nameof(IWindow.AutoInputRegion) or nameof(IWindow.InputRegion)) _view.Content?.InvalidateVisual();
        if (args.PropertyName is nameof(IWindow.AutoInputRegion) or nameof(IWindow.InputRegion) or
            nameof(IWindow.IsInputTransparent) or nameof(IWindow.ClientWidth) or nameof(IWindow.ClientHeight) or nameof(IWindow.TitleBarLayout) ||
            sender is IScrollViewer && args.PropertyName is nameof(IScrollViewer.HorizontalOffset) or nameof(IScrollViewer.VerticalOffset)) RefreshGeometry();
    }
    private void Unsubscribe()
    {
        foreach (var node in _ancestors)
        {
            node.ParentChanged -= AncestryChanged; node.Disposed -= AncestryChanged; node.PropertyChanged -= PropertyChanged;
            if (node is View view) view.LayoutChanged -= Changed;
        }
        _ancestors.Clear();
    }
    private void Refresh()
    {
        if (_disposed || _refreshing) return;
        _refreshing = true;
        try
        {
            Unsubscribe(); var old = _window; _window = null; _title = false;
            IVirtualView? child = null;
            var seen = new HashSet<IVirtualView>();
            for (IVirtualView? node = _view; node is not null && seen.Add(node); child = node, node = node.Parent)
            {
                // Native popup content has its own platform surface and must not contribute
                // caption/input geometry or recovery state to the anchor's application window.
                if (node is IPopup) break;
                if (node is MxObject mx)
                {
                    if (mx.IsDisposed) break;
                    _ancestors.Add(mx); mx.ParentChanged += AncestryChanged; mx.Disposed += AncestryChanged; mx.PropertyChanged += PropertyChanged;
                    if (mx is View view) view.LayoutChanged += Changed;
                }
                if (node is IWindow window) { _window = window; _title = ReferenceEquals(child, window.TitleBarContent); break; }
            }
            if (!ReferenceEquals(old, _window))
            {
                _recovery?.Remove(_view); _recovery = null;
                if (_window is not null && MxuiApplication.IsInitialized && RenderApplication.TryFor(MxuiApplication.SharedApplication, out var application))
                { _recovery = application!.GetWindowRecovery(_window); _recovery.Add(_view); }
                if (old is not null) { WindowInputRegions.SetContribution(old, this, null); WindowCaptionInput.SetSource(old, this, null); }
                _lastRegion = null; _validationDirty = true;
            }
            _content.Window = _window;
            if (_window is not null) WindowCaptionInput.SetSource(_window, this, _title ? _captionTarget : null);
            RefreshGeometry();
        }
        finally { _refreshing = false; }
    }
    private Point CaptionPoint(Point point)
    {
        var origin = ContentOrigin();
        double x = (_window?.TitleBarLayout.ContentBounds.X ?? 0) + origin.X, y = (_window?.TitleBarLayout.ContentBounds.Y ?? 0) + origin.Y;
        return new(point.X - x, point.Y - y);
    }
    private Point ContentOrigin()
    {
        double x = 0, y = 0;
        foreach (var ancestor in _ancestors)
        {
            if (ReferenceEquals(ancestor, _window)) break;
            if (ancestor is IView view) { x += view.LayoutRect.X; y += view.LayoutRect.Y; }
            // Native scroll viewers arrange content in extent coordinates. Their physical
            // translation is reported separately in logical units, without another layout.
            if (ancestor is IScrollViewer scroll) { x -= scroll.HorizontalOffset; y -= scroll.VerticalOffset; }
        }
        return new(x, y);
    }
    private void Validate()
    {
        if (!_validationDirty || _disposed || _window is not { } window || !MxuiApplication.IsInitialized) return;
        if (RenderApplication.TryFor(MxuiApplication.SharedApplication, out var rendering))
            rendering!.GetWindowCapabilities(window).ThrowIfUnsupported();
        _validationDirty = false;
    }
    private void RefreshGeometry()
    {
        if (!_disposed && _content is IDrawingWindowGeometryContent geometry)
        {
            geometry.NativeContentOrigin = _window is null || _title ? null : ContentOrigin();
        }
        if (_disposed || _window is not { } window) return;
        if (!NeedsRegion() || _content.WindowInputRegion is not { } region || window.ClientWidth <= 0 || window.ClientHeight <= 0)
        { WindowInputRegions.SetContribution(window, this, null); _lastRegion = null; return; }
        var origin = ContentOrigin();
        var size = _view.LayoutRect;
        var area = new Rect(origin.X / window.ClientWidth, origin.Y / window.ClientHeight, size.Width / window.ClientWidth, size.Height / window.ClientHeight);
        if (area.IsEmpty) { WindowInputRegions.SetContribution(window, this, null); _lastRegion = null; return; }
        if (ReferenceEquals(region, _lastRegion) && area.Equals(_lastArea)) return;
        var projected = WindowInputRegions.Project(region, area);
        _lastRegion = region; _lastArea = area;
        WindowInputRegions.SetContribution(window, this, projected);
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        Unsubscribe(); _content.WindowInputRegionChanged -= Changed;
        _recovery?.Remove(_view); _recovery = null;
        _content.ValidateWindowPresentation = null;
        _content.Window = null;
        if (_content is IDrawingWindowGeometryContent geometry) geometry.NativeContentOrigin = null;
        _content.WindowChromeHandler = null; _content.NeedsWindowInputRegion = null;
        if (ReferenceEquals(_content.CommandHost, _view)) _content.CommandHost = null;
        if (_window is { } window) { WindowInputRegions.SetContribution(window, this, null); WindowCaptionInput.SetSource(window, this, null); }
        _window = null;
    }
}
