using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene : IDrawingWindowContent, IDrawingWindowGeometryContent
{
    private Point? _nativeContentOrigin;
    public Point? NativeContentOrigin
    {
        get => _nativeContentOrigin;
        set
        {
            if (value is { } point && (!DrawingRangeBase.Finite(point.X) || !DrawingRangeBase.Finite(point.Y))) throw new ArgumentOutOfRangeException(nameof(value));
            if (Nullable.Equals(_nativeContentOrigin, value)) return;
            _nativeContentOrigin = value; NativeContentOriginChanged?.Invoke(this, EventArgs.Empty);
            if (HasWindowLayoutFeatures || (HasPopupInputPaneOcclusions && _popups?.HasOpenPopups == true)) InvalidateMeasure();
        }
    }
    public event EventHandler? NativeContentOriginChanged;
    private Input.ICommandTarget? _commandHost;
    /// <inheritdoc />
    public Input.ICommandTarget? CommandHost { get => _commandHost; set => _commandHost = value; }
    internal override Input.ICommandTarget? HostCommandTarget => _commandHost;
    private IWindow? _window;
    public IWindow? Window
    {
        get => _window;
        set
        {
            if (ReferenceEquals(_window, value)) return;
            if (_window is { } old) { if (old is System.ComponentModel.INotifyPropertyChanged oldState) oldState.PropertyChanged -= WindowPropertyChanged; old.Activated -= WindowActivated; old.Deactivated -= WindowDeactivated; old.Closed -= WindowClosed; }
            var previousFeatures = HasWindowLayoutFeatures;
            if (_layoutEnvironment is not null) _layoutEnvironment.Changed -= WindowLayoutEnvironmentChanged;
            _window = value;
            _layoutEnvironment = value?.GetWindowEnvironment();
            if (_layoutEnvironment is not null) _layoutEnvironment.Changed += WindowLayoutEnvironmentChanged;
            if (previousFeatures || HasWindowLayoutFeatures) InvalidateMeasure();
            if (value is not null) { if (value is System.ComponentModel.INotifyPropertyChanged newState) newState.PropertyChanged += WindowPropertyChanged; value.Activated += WindowActivated; value.Deactivated += WindowDeactivated; value.Closed += WindowClosed; }
            IsWindowActive = value is not null && MxuiApplication.IsInitialized && ReferenceEquals(MxuiApplication.SharedApplication.Windows.Active, value);
            _forwardedBarColor = _forwardedSafeAreaPadding = _forwardedSizeToContent = false; ObserveSystemBars();
            WindowChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    public bool IsWindowActive { get; private set; }
    public event EventHandler? WindowChanged;
    private void WindowPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IWindow.WindowState) or nameof(IWindow.ResizeMode) or nameof(IWindow.ControlBox) or nameof(IWindow.CaptionButtonMode) or
            nameof(IWindow.MinimizeBox) or nameof(IWindow.MaximizeBox) or nameof(IWindow.VisibleCaptionButtons) or nameof(IWindow.EnabledCaptionButtons) or
            nameof(IWindow.TitleBarContent) or nameof(IWindow.IsFullScreen) or nameof(IWindow.IsInputTransparent)) WindowChanged?.Invoke(this, EventArgs.Empty);
    }
    private void WindowActivated(object? sender, EventArgs e) { IsWindowActive = true; WindowChanged?.Invoke(this, EventArgs.Empty); }
    private void WindowClosed(object? sender, EventArgs e) => Window = null;
    private void WindowDeactivated(object? sender, EventArgs e) { IsWindowActive = false; WindowChanged?.Invoke(this, EventArgs.Empty); }
    public bool HitTestWindowMaximize(Point point)
    {
        if (_window is not { } window || !WindowTitleBarPolicy.UsesDrawingButtons(window)) return false;
        for (var node = HitTest(point); node is not null; node = node.VisualParent)
            if (node is DrawingElement element && DrawingWindow.GetCaptionButton(element) == WindowCaptionButtons.Maximize)
                return node.IsInputEnabled;
        return false;
    }
    public void OnWindowCaptionPointer(PointerPhase phase, Point point)
    {
        var args = new PointerEventArgs(phase, PointerDeviceType.Mouse)
        { X = point.X, Y = point.Y, Button = phase is PointerPhase.Pressed or PointerPhase.Released ? MouseButton.Left : MouseButton.None };
        switch (phase)
        {
            case PointerPhase.Moved: OnPointerMoved(args); break;
            case PointerPhase.Pressed: OnPointerPressed(args); break;
            case PointerPhase.Released: OnPointerReleased(args); break;
            case PointerPhase.Exited: OnPointerExited(args); break;
            case PointerPhase.Cancelled: OnPointerCancelled(args); break;
        }
    }
    public Action? ValidateWindowPresentation { get; set; }
    public Func<WindowChromeRole, PointerEventArgs, bool>? WindowChromeHandler { get; set; }
    public Func<bool>? NeedsWindowInputRegion { get; set; }
    public event EventHandler? WindowInputRegionChanged;
    public WindowInputRegion? WindowInputRegion { get; private set; }
    private readonly record struct WindowNode(IDrawingElement Element, Rect Rect, DrawingTransform Transform,
        bool Visible, bool HitTest, bool Focusable, bool Owner, bool ClipBounds, object? Clip,
        CornerRadius Corners, long HitVersion, WindowChromeRole Chrome, DrawingWindowInputRole Role, WindowInputRegion? Geometry);
    private List<WindowNode>? _windowNodes;
    private Size _windowRegionSize;
    private long _windowUnknownHitVersion;
    private bool HandleWindowChrome(PointerEventArgs pointer)
    {
        if (WindowChromeHandler is not { } handler || pointer.X is not double x || pointer.Y is not double y) return false;
        var hit = HitTest(new Point(x, y));
        for (var current = hit; current is not null; current = current.VisualParent)
        {
            var role = DrawingWindow.GetChromeRole(current);
            if (role == WindowChromeRole.Client) return false;
            if (role != WindowChromeRole.Auto) return handler(role, pointer);
            if (current.Focusable || current is IDrawingPointerInputOwner { OwnsPointerInput: true }) return false;
        }
        return false;
    }
    /// <summary>Sample retained hit geometry only after settled layout, never framebuffer pixels.
    /// Unchanged geometry reuses the immutable snapshot even during color/opacity animations.</summary>
    private static WindowInputRegion? InputGeometry(IDrawingElement element) => DrawingWindow.GetInputGeometry(element) ??
        (element is DrawingElement drawing && DrawingWindow.GetImageAlphaThreshold(drawing) is int threshold &&
            element is IDrawingWindowInputGeometrySource source ? source.GetWindowInputGeometry((byte)threshold) : null);
    private void PublishWindowInputRegion()
    {
        if (NeedsWindowInputRegion?.Invoke() != true) { _windowNodes = null; return; }
        var nodes = new List<WindowNode>();
        var included = new List<IDrawingElement>(); var excluded = new List<IDrawingElement>();
        void Visit(IDrawingElement element)
        {
            var role = DrawingWindow.GetInputRole(element);
            var node = new WindowNode(element, element.LayoutRect, DrawingPresentation.GetTransform(element),
                element.IsVisible, element.IsHitTestVisible, element.Focusable,
                element is IDrawingPointerInputOwner { OwnsPointerInput: true }, element.ClipToBounds,
                (element as IDrawingGeometryClip)?.Clip, (element as DrawingElement)?.CornerRadius ?? default,
                element is IDrawingHitTestElement ? (element as IDrawingRenderRevision)?.DrawingContentVersion ?? ++_windowUnknownHitVersion : 0,
                DrawingWindow.GetChromeRole(element), role,
                element.IsVisible && element.IsHitTestVisible && !element.IsDisposed ? InputGeometry(element) : null);
            nodes.Add(node);
            if (!node.Visible || !node.HitTest || element.IsDisposed) return;
            if (role == DrawingWindowInputRole.Exclude) { excluded.Add(element); return; }
            if (!ReferenceEquals(element, this) && (role == DrawingWindowInputRole.Include || node.Geometry is not null || node.Focusable || node.Owner ||
                node.Chrome is not (WindowChromeRole.Auto or WindowChromeRole.Client))) included.Add(element);
            if (element is IDrawingContainer container)
                foreach (var child in container.Children) if (ReferenceEquals(child.VisualParent, element)) Visit(child);
        }
        Visit(this);
        var size = new Size(LayoutRect.Width, LayoutRect.Height);
        if (_windowNodes is { } previous && previous.SequenceEqual(nodes) && _windowRegionSize.Equals(size)) return;
        if (size.Width <= 0 || size.Height <= 0) return;
        if (double.IsNaN(size.Width) || double.IsInfinity(size.Width) || double.IsNaN(size.Height) || double.IsInfinity(size.Height) || size.Width > 16_777_216 || size.Height > 16_777_216)
            throw new InvalidOperationException("Automatic input geometry exceeds its sampling budget.");
        var width = (int)Math.Ceiling(size.Width); var height = (int)Math.Ceiling(size.Height);
        if ((long)width * height > 16_777_216) throw new InvalidOperationException("Automatic input geometry exceeds its sampling budget.");
        var mask = new bool[checked(width * height)];
        long assetSamples = 0;
        void Paint(IDrawingElement element, bool value)
        {
            if (DrawingVisualGeometry.GetBounds(this, element) is not { IsEmpty: false } bounds) return;
            bool[]? asset = null; var aw = 0; var ah = 0;
            if (InputGeometry(element) is { } geometry)
            {
                if (element.LayoutRect.Width > 16_777_216 || element.LayoutRect.Height > 16_777_216)
                    throw new InvalidOperationException("Automatic input asset geometry exceeds its sampling budget.");
                aw = Math.Max(1, (int)Math.Ceiling(element.LayoutRect.Width)); ah = Math.Max(1, (int)Math.Ceiling(element.LayoutRect.Height));
                assetSamples += (long)aw * ah;
                if (assetSamples > 16_777_216) throw new InvalidOperationException("Automatic input asset geometry exceeds its sampling budget.");
                asset = new bool[checked(aw * ah)];
                foreach (var rect in geometry.GetRectangles(aw, ah))
                    for (var py = (int)rect.Y; py < rect.Bottom; py++)
                        for (var px = (int)rect.X; px < rect.Right; px++) asset[py * aw + px] = true;
            }
            var x0 = Math.Max(0, (int)Math.Floor(bounds.Left / size.Width * width));
            var y0 = Math.Max(0, (int)Math.Floor(bounds.Top / size.Height * height));
            var x1 = Math.Min(width, (int)Math.Ceiling(bounds.Right / size.Width * width));
            var y1 = Math.Min(height, (int)Math.Ceiling(bounds.Bottom / size.Height * height));
            for (var y = y0; y < y1; y++) for (var x = x0; x < x1; x++)
            {
                var index = y * width + x;
                if (mask[index] == value) continue;
                var point = new Point((x + .5) / width * size.Width, (y + .5) / height * size.Height);
                if (!DrawingVisualGeometry.ContainsPoint(this, element, point)) continue;
                if (asset is not null)
                {
                    var local = DrawingVisualGeometry.ToLocal(this, element, point);
                    if (local is not { } p) continue;
                    var ax = (int)(p.X / element.LayoutRect.Width * aw); var ay = (int)(p.Y / element.LayoutRect.Height * ah);
                    if (ax < 0 || ay < 0 || ax >= aw || ay >= ah || !asset[ay * aw + ax]) continue;
                }
                mask[index] = value;
            }
        }
        foreach (var element in included) Paint(element, true);
        foreach (var element in excluded) Paint(element, false);
        var region = DrawingWindowInputRegion.Sample(width, height, (x, y) => mask[y * width + x]);
        _windowNodes = nodes; _windowRegionSize = size; WindowInputRegion = region;
        WindowInputRegionChanged?.Invoke(this, EventArgs.Empty);
    }
}
