using System.Windows.Forms;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.WinForms.Rendering;

// Namespace retained for source compatibility; this adapter belongs to Mxui.WinForms.Render.
namespace MicroSugar.Mxui.WinForms.DrawControls;

public enum DrawingScenePlacement { Region, Overlay }

/// <summary>Mounts one shared drawing surface into an existing WinForms container without MxObject/IViewHandler.
/// Overlay means frontmost opaque child, NOT transparent WebView composition or hit-test passthrough.
/// Bounds are container-local logical pixels. Caller owns the scene and updates bounds as its layout changes.</summary>
public sealed class WinFormsDrawingSceneMount : IDisposable, IMessageFilter
{
    private readonly IDrawingContent _scene;
    private readonly WinFormsRenderSurfaceHost _host;
    private readonly RenderSurfaceController _controller;
    private readonly Control _control;
    private readonly IRenderSurfaceDirectInputFeature _input;
    private readonly DrawingAdaptiveViewportScope _viewport;
    private IDisposable? _binding;
    private IDisposable? _dragSourceBinding;
    private IDisposable? _textBinding;
    private IDisposable? _presentation;
    private bool _disposed, _ready, _contentLoaded;
    private void UpdateCursor()
    {
        if (_disposed) return;
        _host.SetCursor((_scene is IDrawingCursorSource source ? source.CurrentCursor : _scene.Cursor) ?? CursorShape.Default);
    }
    private void CursorChanged(object? sender, EventArgs e) => UpdateCursor();
    private void UpdateLoaded()
    {
        var loaded = !_disposed && _ready && _control.Parent != null;
        if (loaded == _contentLoaded) return;
        _contentLoaded = loaded;
        DrawingContentCleanup.Run(
            () => _viewport.SetLoaded(loaded),
            () => { if (loaded) { if (!_disposed) _scene.OnLoaded(); } else _scene.OnUnloaded(); });
    }
    private void ParentChanged(object? sender, EventArgs e) => UpdateLoaded();
    private readonly int _thread = Environment.CurrentManagedThreadId;
    public Exception? LastRenderError => _controller.LastError;
    public event EventHandler? RenderFailed;

    public WinFormsDrawingSceneMount(Control container, IDrawingContent scene, Rect bounds,
        DrawingScenePlacement placement = DrawingScenePlacement.Region)
        : this(container, scene, bounds, placement, null) { }

    public WinFormsDrawingSceneMount(Control container, IDrawingContent scene, Rect bounds,
        DrawingScenePlacement placement,
        Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? rendererDecorator)
    {
        if (container == null) throw new ArgumentNullException(nameof(container));
        if (container.IsDisposed) throw new ObjectDisposedException(nameof(container));
        if (container.InvokeRequired) throw new InvalidOperationException("Mount on the container UI thread.");
        _scene = scene ?? throw new ArgumentNullException(nameof(scene));
        if (scene.IsDisposed) throw new ObjectDisposedException(nameof(scene));
        if (!Enum.IsDefined(placement)) throw new ArgumentOutOfRangeException(nameof(placement));
        _host = new WinFormsRenderSurfaceHost();
        _controller = new RenderSurfaceController(_host);
        _control = (Control)_host.PlatformView.View!;
        _input = _host.GetFeature<IRenderSurfaceDirectInputFeature>()!;
        _viewport = new DrawingAdaptiveViewportScope(scene, ApplyBounds);
        try
        {
            _presentation = scene.AcquirePresentation();
            _host.SetSemanticRoot(scene);
            if (scene is ISystemDragSource dragSource && MxuiApplication.IsInitialized)
                _dragSourceBinding = MxuiApplication.SharedApplication.DragDrop.BindDragSource(_host.PlatformView, dragSource);
            _binding = _input.BindInput(scene, scene.OnGotFocus, scene.OnLostFocus);
            if (scene is ITextInputTarget textTarget &&
                _host.GetFeature<IRenderSurfaceTextInputFeature>() is { } textFeature)
                _textBinding = textFeature.BindTextInput(textTarget.OnTextInput, args =>
                {
                    if (_input is IKeyboardCompositionSource { IsComposing: true } &&
                        scene is IDrawingScene { FocusedElement: ITextInputTarget focused })
                        TextCompositionKeys.CancelExternal(focused);
                    textTarget.OnTextComposition(args);
                });
            scene.Invalidated += Invalidated; scene.FocusRequested += FocusRequested; scene.Disposed += SceneDisposed;
            if (scene is IDrawingCursorSource cursor) cursor.CursorChanged += CursorChanged;
            _host.StateChanged += StateChanged; _controller.Failed += Failed;
            _control.Disposed += NativeDisposed;
            _control.ParentChanged += ParentChanged;
            _control.TabStop = true;
            container.Controls.Add(_control);
            SetBounds(bounds);
            var renderer = scene.CreateRenderer();
            _controller.Renderer = rendererDecorator is null ? renderer :
                rendererDecorator(renderer) ?? throw new InvalidOperationException("Renderer decorator returned null.");
            if (_controller.LastError != null) throw new InvalidOperationException("Cannot attach drawing scene.", _controller.LastError);
            if (placement == DrawingScenePlacement.Overlay) _control.BringToFront();
            System.Windows.Forms.Application.AddMessageFilter(this);
            _ready = true;
            UpdateLoaded();
            UpdateCursor();
            if (!_disposed) UpdateCaret();
        }
        catch { Dispose(); throw; }
    }
    private void Check()
    {
        if (Environment.CurrentManagedThreadId != _thread) throw new InvalidOperationException("Mount requires its UI thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(WinFormsDrawingSceneMount));
    }
    public void SetBounds(Rect bounds)
    { Check(); _viewport.SetFrame(bounds); }
    private void ApplyBounds(Rect bounds)
    {
        if (_disposed) return;
        _scene.Arrange(new Rect(0, 0, bounds.Width, bounds.Height));
        if (_disposed) return;
        _host.SetFrame(bounds);
        if (!_disposed) UpdateCaret();
    }
    public void RetryRendering() { Check(); _controller.Retry(); }
    private void Invalidated(object? sender, EventArgs e)
    {
        if (_disposed) return;
        UpdateCursor();
        UpdateCaret();
        if (_scene is MicroSugar.Mxui.DrawControls.IDrawingDamageSource drawing)
        {
            if (drawing is MicroSugar.Mxui.DrawControls.IDrawingContinuationDamageSource { HasPendingDamage: false }) _controller.InvalidateContinuation();
            else if (drawing is IDrawingRegionDamageSource { PendingDamageRegions: { Count: > 1 } regions } &&
                drawing.PendingDamage is Rect bounds)
                _controller.InvalidateRegions(bounds, regions);
            else if (drawing.PendingDamage is Rect damage) _controller.InvalidateVisual(damage);
            else _controller.InvalidateVisual();
        }
        else _controller.InvalidateVisual();
    }
    private void FocusRequested(object? sender, EventArgs e)
    { if (!_disposed && (ReferenceEquals(sender, _scene) || _scene is not IDrawingScene)) _input.RequestFocus(); }
    private void UpdateCaret() => _host.GetFeature<IRenderSurfaceTextInputFeature>()?.SetCaretBounds(
        _scene is ITextCaretSource source ? source.CaretBounds : null);
    private void StateChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        if (!_host.IsVisible || !_host.IsAvailable)
        {
            _input.ReleasePointer();
            if (!_host.IsVisible) _scene.OnLostFocus(EventArgs.Empty);
        }
        else UpdateCaret(); // DPI can change without changing scene-local bounds.
    }
    private void Failed(object? sender, EventArgs e) => RenderFailed?.Invoke(this, e);
    private void SceneDisposed(object? sender, EventArgs e) => Dispose();
    private void NativeDisposed(object? sender, EventArgs e) => Dispose();
    public bool PreFilterMessage(ref Message message)
    {
        if (_disposed || !_control.IsHandleCreated || message.HWnd != _control.Handle) return false;
        var down = message.Msg is 0x100 or 0x104;
        if (!down && message.Msg is not (0x101 or 0x105)) return false;
        var key = (Key)(int)message.WParam;
        if (!Enum.IsDefined(key)) return false;
        var modifiers = ModifierKeys.None;
        var native = Control.ModifierKeys;
        if ((native & Keys.Shift) != 0) modifiers |= ModifierKeys.Shift;
        if ((native & Keys.Control) != 0) modifiers |= ModifierKeys.Ctrl;
        if ((native & Keys.Alt) != 0) modifiers |= ModifierKeys.Alt;
        var args = new MicroSugar.Mxui.KeyEventArgs(key, modifiers, down && ((long)message.LParam & (1L << 30)) != 0);
        if (_input is IKeyboardCompositionSource { IsComposing: true }) args.IsComposing = true;
        if (down) _scene.OnKeyDown(args); else _scene.OnKeyUp(args);
        return args.Handled;
    }
    public void Dispose()
    {
        if (_disposed) return;
        Check(); _disposed = true;
        System.Windows.Forms.Application.RemoveMessageFilter(this);
        _scene.Invalidated -= Invalidated; _scene.FocusRequested -= FocusRequested; _scene.Disposed -= SceneDisposed;
        if (_scene is IDrawingCursorSource cursor) cursor.CursorChanged -= CursorChanged;
        _host.StateChanged -= StateChanged; _controller.Failed -= Failed; _control.Disposed -= NativeDisposed;
        _control.ParentChanged -= ParentChanged;
        try { try { _viewport.Dispose(); } finally { try { _dragSourceBinding?.Dispose(); } finally { try { _textBinding?.Dispose(); } finally { _binding?.Dispose(); } } } }
        finally
        {
            try
            {
                _host.SetSemanticRoot(null);
                try { UpdateLoaded(); }
                finally { if (_presentation != null) _scene.OnLostFocus(EventArgs.Empty); }
            }
            finally
            {
                try { _controller.Dispose(); }
                finally { try { _host.Dispose(); } finally { _presentation?.Dispose(); } }
            }
        }
    }
}
