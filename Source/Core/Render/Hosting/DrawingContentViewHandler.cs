using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Hosting;

// Only the surface adapter participates in native layout/focus. Drawing content has no handler.
internal sealed class DrawingContentViewHandler : IViewHandler, IKeyboardCompositionSource, ISoftKeyboardController, ITextCompositionKeySource
{
    private ISoftKeyboardController? SoftKeyboardBackend => _input as ISoftKeyboardController ?? _host.Surface as ISoftKeyboardController;
    public SoftKeyboardCapabilities SoftKeyboardCapabilities => !_disposed ? SoftKeyboardBackend?.SoftKeyboardCapabilities ?? SoftKeyboardCapabilities.None : SoftKeyboardCapabilities.None;
    public SoftKeyboardResult SetSoftKeyboardVisible(bool visible)
    {
        if (_disposed || (_scene as ITextCaretSource)?.CaretBounds is null) return SoftKeyboardResult.NoFocusedEditor;
        return SoftKeyboardBackend?.SetSoftKeyboardVisible(visible) ?? SoftKeyboardResult.Unsupported;
    }
    public void ResetSoftKeyboardPolicy() => SoftKeyboardBackend?.ResetSoftKeyboardPolicy();
    public bool IsComposing => !_disposed &&
        (_input is IKeyboardCompositionSource { IsComposing: true } ||
         _scene is ITextEditingStateSource editor && editor.EditingState?.Composition is not null);
    public bool TryHandleCompositionKey(KeyEventArgs args)
    {
        if (_disposed || _scene is not IDrawingScene { FocusedElement: ITextInputTarget target }) return false;
        if (args.IsComposing || args.Key == Key.ImeProcessed || _input is IKeyboardCompositionSource { IsComposing: true })
        { TextCompositionKeys.CancelExternal(target); return false; }
        return TextCompositionKeys.KeyDown(target, args, (object?)((_scene as IDrawingWindowContent)?.Window) ?? _scene);
    }
    private IDisposable? _presentation;
    private NativeDrawingPopupHost? _popupHost;
    private readonly IRenderSurfaceHost _host;
    private readonly Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? _defaultDecorator;
    private readonly RenderSurfaceController _controller;
    private readonly IRenderSurfaceInputFeature _input;
    private IDisposable? _binding;
    private IDisposable? _dragSourceBinding;
    private IDisposable? _textBinding;
    private IDisposable? _selectionBinding;
    private IDisposable? _compositionRegionBinding;
    private IDisposable? _textActionBinding;
    private IRenderSurfacePresentedTextInputFeature? _presentedTextInput;
    private IDisposable? _presentedCaretBinding;
    private DrawingContentView? _view;
    private IDrawingContent? _scene;
    private bool _inputStateKnown, _inputEnabled, _inputFocusable, _cursorKnown, _caretKnown, _editingKnown;
    private CursorShape _lastCursor;
    private Rect? _lastCaret;
    private TextEditingState? _lastEditing;
    private IDrawingElement? _lastTextFocus;
    private void UpdateCursor()
    {
        if (_disposed) return;
        var cursor = (_scene is IDrawingCursorSource source ? source.CurrentCursor : _scene?.Cursor)
            ?? _view?.Cursor ?? CursorShape.Default;
        if (_cursorKnown && _lastCursor == cursor) return;
        _host.Surface.GetFeature<IRenderSurfaceCursorFeature>()?.SetCursor(cursor);
        _lastCursor = cursor; _cursorKnown = true;
    }
    private void CursorChanged(object? sender, EventArgs e) => UpdateCursor();
    private bool _disposed, _syncing, _contentLoaded;
    private bool _inputSurfaceReady;
    private bool _hasBeenInputSurfaceReady;
    private uint _stateRevision;
    internal event EventHandler? InputSurfaceReady;
    private DrawingAdaptiveViewportScope? _viewport;
    private Rect? _observedFrame, _deferredFrame;
    private Size? _nativeFrameRequest;
    private Size _nativeFrameSize;
    private void LoadContent()
    {
        if (_disposed || _contentLoaded || _scene == null) return;
        _contentLoaded = true;
        _viewport?.SetLoaded(true);
        if (_disposed) return;
        if (_scene is IDrawingPopupSurfaceSource source && _popupHost is not null) source.SetPopupSurfaceHost(_popupHost);
        if (_scene is IDrawingNativeOverlaySource overlaySource && _view is not null &&
            _host.Surface.GetFeature<IRenderSurfaceNativeOverlayFeature>() is { } overlay)
            overlaySource.SetNativeOverlayHost(new DrawingNativeOverlayHost(_view, overlay));
        _scene.OnLoaded();
    }
    private void UnloadContent(IDrawingContent? content)
    {
        if (!_contentLoaded) return;
        _contentLoaded = false;
        DrawingContentCleanup.Run(
            () => _viewport?.SetLoaded(false),
            () => (content as IDrawingPopupSurfaceSource)?.SetPopupSurfaceHost(null),
            () => (content as IDrawingNativeOverlaySource)?.SetNativeOverlayHost(null),
            () => content?.OnUnloaded());
    }
    private void Loaded(object? sender, EventArgs e) => LoadContent();
    private void Unloaded(object? sender, EventArgs e) => UnloadContent(_scene);
    public DrawingContentViewHandler(IRenderSurfaceHost host,
        Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? defaultDecorator = null)
    {
        _defaultDecorator = defaultDecorator;
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _inputSurfaceReady = IsInputSurfaceReady;
        _hasBeenInputSurfaceReady = _inputSurfaceReady;
        try { _input = host.Surface.GetFeature<IRenderSurfaceInputFeature>()
            ?? throw new NotSupportedException($"Render host '{host.GetType().FullName}' has no {nameof(IRenderSurfaceInputFeature)}."); }
        catch (Exception error)
        {
            DrawingContentCleanup.Rollback(error, host.Dispose);
            throw;
        }
        _controller = new RenderSurfaceController(host);
        _controller.Failed += Failed;
        _controller.RecoveryChanged += RecoveryChanged;
        host.StateChanged += StateChanged;
    }
    public IVirtualView? VirtualView => _view;
    internal bool IsInputSurfaceReady => !_disposed && _host.Surface.IsAvailable && _host.IsVisible;
    public IPlatformView? PlatformView => _disposed ? null : _host.PlatformView;
    internal void EnablePopupAlpha() => _host.Surface.GetFeature<IRenderSurfacePopupAlphaFeature>()?.EnablePopupAlpha();
    public void SetVirtualView(IVirtualView view)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingContentViewHandler));
        if (view is not DrawingContentView adapter) throw new ArgumentException("Expected DrawingContentView.", nameof(view));
        if (_view != null) { if (ReferenceEquals(_view, adapter)) return; throw new InvalidOperationException("Handler already bound."); }
        _view = adapter; adapter.Handler = this;
        adapter.RecoveryController = _controller;
        _host.Frame += OnStartupFrame;
        adapter.GotFocus += GotFocus; adapter.LostFocus += LostFocus;
        adapter.KeyDown += KeyDown; adapter.KeyUp += KeyUp;
        adapter.Loaded += Loaded; adapter.Unloaded += Unloaded;
        UpdateValue(nameof(DrawingContentView.Content));
    }
    private void OnStartupFrame(object? sender, EventArgs args)
    {
        if (!_controller.HasStartedRendering || _controller.LastError is not null) return;
        _host.Frame -= OnStartupFrame;
        _view?.RefreshStartupWindowMeasure();
    }
    public void UpdateValue(string property)
    {
        if (_disposed || _view == null) return;
        if (_scene == null && _view.Content is { } scene)
        {
            using var timing = RenderPerformanceDiagnostics.Begin("Surface.Mount", _host.GetType().Name);
            if (scene.IsDisposed) throw new ObjectDisposedException(nameof(scene));
            _presentation = scene.AcquirePresentation();
            _scene = scene;
            try
            {
                _viewport = new DrawingAdaptiveViewportScope(scene, ApplyFrame);
                if (_observedFrame is { } observed) _viewport.ObserveWidth(observed.Width);
                if (scene is IDrawingLayoutSurfaceContent layoutContent) layoutContent.SetLayoutSurface(_host.Surface);
                _host.Surface.GetFeature<IRenderSurfaceSemanticFeature>()?.SetSemanticRoot(scene);
                if (scene is ISystemDragSource dragSource && MxuiApplication.IsInitialized)
                    _dragSourceBinding = MxuiApplication.SharedApplication.DragDrop.BindDragSource(_host.PlatformView, dragSource);
                _binding = _input.BindInput(_view, scene);
                if (scene is IDrawingPopupSurfaceSource popupSource)
                {
                    _popupHost = new NativeDrawingPopupHost(_view, _defaultDecorator);
                    popupSource.SetPopupSurfaceHost(_popupHost);
                }
                if (scene is ITextInputTarget textTarget &&
                    _host.Surface.GetFeature<IRenderSurfaceTextInputFeature>() is { } textFeature)
                    _textBinding = textFeature.BindTextInput(textTarget.OnTextInput, args =>
                    {
                        if (_input is IKeyboardCompositionSource { IsComposing: true } &&
                            scene is IDrawingScene { FocusedElement: ITextInputTarget focused })
                            TextCompositionKeys.CancelExternal(focused);
                        textTarget.OnTextComposition(args);
                    });
                if (scene is ITextSelectionTarget selectionTarget &&
                    _host.Surface.GetFeature<IRenderSurfaceTextEditingFeature>() is { } editingFeature)
                    _selectionBinding = editingFeature.BindSelection(selectionTarget.SelectText);
                if (_host.Surface.GetFeature<IRenderSurfaceTextInputKeyboardFeature>() is { } keyboard)
                    _textActionBinding = keyboard.BindTextInputAction(PerformTextInputAction);
                if (scene is ITextCompositionRegionTarget compositionTarget &&
                    _host.Surface.GetFeature<IRenderSurfaceTextEditingFeature>() is { } compositionFeature)
                    _compositionRegionBinding = compositionFeature.BindCompositionRegion(
                        compositionTarget.SetCompositionRegion);
                scene.Invalidated += Changed; scene.FocusRequested += FocusRequested; scene.Disposed += SceneDisposed;
                if (scene is IDrawingWindowGeometryContent geometry) geometry.NativeContentOriginChanged += NativeGeometryChanged;
                if (scene is IDrawingCursorSource cursor) cursor.CursorChanged += CursorChanged;
                scene.Arrange(new Rect(0, 0, _view.LayoutRect.Width, _view.LayoutRect.Height));
                var renderer = scene.CreateRenderer();
                if (_view.RendererDecorator is { } decorate)
                    renderer = decorate(renderer) ?? throw new InvalidOperationException("Renderer decorator returned null.");
                else if (_defaultDecorator is { } defaultDecorator)
                    renderer = defaultDecorator(renderer) ?? throw new InvalidOperationException("Default renderer decorator returned null.");
                else if (_host.Surface.GetFeature<IRenderSurfaceDefaultRendererFeature>() is { } platformDefault)
                    renderer = platformDefault.DecorateRenderer(renderer) ??
                        throw new InvalidOperationException("Platform default renderer decorator returned null.");
                _controller.Renderer = renderer;
                LoadContent();
            }
            catch (Exception error)
            {
                DrawingContentCleanup.Rollback(error, DisconnectHandler);
                throw;
            }
        }
        if (_disposed) return; // Loaded callbacks may dispose the content/view.
        SynchronizeInput();
        UpdateCursor();
        UpdateCaret();
        if (!_disposed) _controller.InvalidateVisual();
    }
    private void SynchronizeInput()
    {
        if (_syncing || _disposed || _view == null || _scene == null) return;
        _syncing = true;
        try
        {
            var revision = _stateRevision;
            var enabled = !_scene.IsDisposed;
            _view.Focusable = enabled && _scene.Focusable;
            if (!IsCurrentState(revision)) return;
            if (_inputStateKnown && _inputEnabled == enabled && _inputFocusable == _view.Focusable) return;
            if (!enabled) _input.ReleasePointer();
            if (!IsCurrentState(revision)) return;
            if (!_view.Focusable) _view.OnLostFocus(EventArgs.Empty);
            if (!IsCurrentState(revision)) return;
            if (_view.SuppressInitialFocus && _input is IRenderSurfaceInitialFocusFeature initialFocus) initialFocus.SuppressInitialFocus();
            if (!IsCurrentState(revision)) return;
            _input.SetInputEnabled(enabled, _view.Focusable);
            if (!IsCurrentState(revision)) return;
            _inputEnabled = enabled; _inputFocusable = _view.Focusable; _inputStateKnown = true;
        }
        finally { _syncing = false; }
    }
    public bool Invoke(string command, object? args = null)
    {
        if (_disposed) return false;
        if (command == LayoutCommands.SetFrame && args is Rect rect)
        {
            _observedFrame = rect;
            if (_controller.IsInNativeFrame && DeferFrame(rect)) return true;
            _deferredFrame = null;
            if (_viewport is { } viewport) viewport.SetFrame(rect); else ApplyFrame(rect);
        }
        else if (command == nameof(IView.Focus)) return _input.RequestFocus();
        else if (command == nameof(DrawingContentView.RetryRendering))
        { if (_view?.RetryWindowRecovery() != true) _controller.Retry(); if (_view != null) _view.LastRenderError = _controller.LastError; }
        else return false;
        return true;
    }
    // Native code can reallocate this view from inside its own frame, e.g. a window
    // resized by a LayoutUpdated handler. Hosts reject layout while drawing, so the
    // latest allocation is applied once the native drawing callback has returned.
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
        if (_disposed || _deferredFrame is not { } rect) return;
        _deferredFrame = null;
        try { Invoke(LayoutCommands.SetFrame, rect); }
        catch (Exception error) { _view?.Fail(error); }
    }
    private void ApplyFrame(Rect rect)
    {
        if (_disposed) return;
        var previous = _host.Surface.Info;
        _host.SetFrame(rect);
        if (_disposed) return;
        var current = _host.Surface.Info;
        var requestedSize = rect.Size;
        if (!previous.LogicalSize.Equals(current.LogicalSize) || previous.PixelWidth != current.PixelWidth ||
            previous.PixelHeight != current.PixelHeight || previous.ScaleX != current.ScaleX ||
            previous.ScaleY != current.ScaleY || previous.Generation != current.Generation)
        {
            // A synchronous native allocation already resized the renderer. Use
            // that same geometry, including fractional CSS/DPI quantization.
            _nativeFrameRequest = requestedSize; _nativeFrameSize = current.LogicalSize;
        }
        else if (_nativeFrameRequest != requestedSize || !_nativeFrameSize.Equals(current.LogicalSize))
            _nativeFrameRequest = null;
        var size = _nativeFrameRequest is not null ? _nativeFrameSize : requestedSize;
        _scene?.Arrange(new Rect(size));
        // Same local caret can have a different native origin after the host moves.
        _caretKnown = false;
        if (!_disposed) UpdateCaret();
    }
    private void Changed(object? sender, EventArgs e)
    {
        if (_disposed) return;
        SynchronizeInput(); UpdateCursor(); UpdateCaret();
        if (_disposed) return;
        if (_scene is IDrawingDamageSource source)
        {
            if (source is IDrawingContinuationDamageSource { HasPendingDamage: false }) _controller.InvalidateContinuation();
            else if (source is IDrawingRegionDamageSource { PendingDamageRegions: { } regions } &&
                source.PendingDamage is Rect bounds) _controller.InvalidateRegions(bounds, regions);
            else if (source.PendingDamage is Rect damage) _controller.InvalidateVisual(damage);
            else _controller.InvalidateVisual();
        }
        else _controller.InvalidateVisual();
    }
    private void NativeGeometryChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        // Local geometry can be identical while the native IME anchor has moved.
        _caretKnown = false; UpdateCaret();
    }
    private bool _updatingCaret, _caretUpdatePending;
    private void UpdateCaret()
    {
        if (_updatingCaret) { _caretUpdatePending = true; return; }
        _updatingCaret = true;
        try
        {
            do { _caretUpdatePending = false; UpdateCaretCore(); } while (_caretUpdatePending && !_disposed);
        }
        finally { _updatingCaret = false; }
    }
    private void UpdateCaretCore()
    {
        if (_disposed) return;
        var presented = _host.Surface.GetFeature<IRenderSurfacePresentedTextInputFeature>();
        if (!ReferenceEquals(presented, _presentedTextInput))
        {
            var old = _presentedCaretBinding; _presentedCaretBinding = null; _presentedTextInput = presented; old?.Dispose();
            _presentedCaretBinding = presented?.BindCaret(() => (_scene as ITextCaretSource)?.CaretBounds,
                () => (_scene as IDrawingScene)?.FocusedElement is ITextCaretSource && (_scene as ITextEditingStateSource)?.EditingState is not null);
        }
        _presentedTextInput?.RefreshObservation();
        var focus = (_scene as IDrawingScene)?.FocusedElement;
        var focusChanged = !ReferenceEquals(focus, _lastTextFocus);
        if (focusChanged) ResetSoftKeyboardPolicy();
        var state = _scene is ITextEditingStateSource editor ? editor.EditingState : null;
        if (!_editingKnown || focusChanged || !SameEditingState(state, _lastEditing))
        {
            _host.Surface.GetFeature<IRenderSurfaceTextEditingFeature>()?.SetEditingState(state);
            _host.Surface.GetFeature<IRenderSurfaceTextInputOptionsFeature>()?.SetTextInputOptions(state?.IsPassword == true, state?.AcceptsReturn == true);
            _host.Surface.GetFeature<IRenderSurfaceTextInputKeyboardFeature>()?.SetTextInputKeyboardOptions(state?.ReturnKey ?? TextInputReturnKey.Default, state?.UseSystemSoftKeyboard ?? true);
            _host.Surface.GetFeature<IRenderSurfaceTextInputContentFeature>()?.SetTextInputContentType(state?.ContentType ?? TextInputContentType.Normal);
            _host.Surface.GetFeature<IRenderSurfaceTextInputMethodFeature>()?.SetInputMethodEnabled(state?.IsInputMethodEnabled ?? true);
            _lastEditing = state; _editingKnown = true;
        }
        if (_host.Surface.GetFeature<IRenderSurfaceTextInputFeature>() is not { } feature)
        { _lastTextFocus = focus; return; }
        var caret = _scene is ITextCaretSource source ? source.CaretBounds : null;
        if (!_caretKnown || focusChanged || !Nullable.Equals(caret, _lastCaret))
        { feature.SetCaretBounds(caret); _lastCaret = caret; _caretKnown = true; }
        if (focusChanged && state?.UseSystemSoftKeyboard == false) SoftKeyboardBackend?.SetSoftKeyboardVisible(false);
        _lastTextFocus = focus;
    }
    private static bool SameEditingState(TextEditingState? left, TextEditingState? right)
        => ReferenceEquals(left, right) || left is not null && right is not null &&
            left.Text == right.Text && left.Selection.Equals(right.Selection) && left.Caret == right.Caret && left.IsPassword == right.IsPassword && left.AcceptsReturn == right.AcceptsReturn && left.IsInputMethodEnabled == right.IsInputMethodEnabled && left.ReturnKey == right.ReturnKey && left.ContentType == right.ContentType && left.UseSystemSoftKeyboard == right.UseSystemSoftKeyboard &&
            Nullable.Equals(left.Composition, right.Composition) && ReferenceEquals(left.EditorToken, right.EditorToken);
    private bool PerformTextInputAction()
    {
        if (_disposed || _scene is not ITextEditingStateSource { EditingState: { Composition: null } state } || state.ReturnKey is TextInputReturnKey.Default or TextInputReturnKey.Return) return false;
        var focus = (_scene as IDrawingScene)?.FocusedElement;
        if (focus is not ITextInputActionTarget target || !target.PerformTextInputAction(state.ReturnKey)) return false;
        return true;
    }
    private void FocusRequested(object? sender, EventArgs e)
    {
        // Descendant requests first pass through the scene, which may hand focus
        // to a factory-native leaf. Only the scene's own activation request needs
        // the drawing surface; activating it again would steal that native focus.
        if ((ReferenceEquals(sender, _scene) || _scene is not IDrawingScene) && _scene?.IsDisposed == false) _view?.Focus();
    }
    private void GotFocus(object? sender, EventArgs e) => _scene?.OnGotFocus(e);
    private void LostFocus(object? sender, EventArgs e) => _scene?.OnLostFocus(e);
    private void KeyDown(object? sender, KeyEventArgs e)
    {
        if (_input is IKeyboardCompositionSource { IsComposing: true }) e.IsComposing = true;
        _scene?.OnKeyDown(e);
    }
    private void KeyUp(object? sender, KeyEventArgs e) => _scene?.OnKeyUp(e);
    private void SceneDisposed(object? sender, EventArgs e) => DisconnectHandler();
    private void Failed(object? sender, EventArgs e)
    {
        _view?.Fail(_controller.LastError);
        _view?.RefreshFailedStartupWindowMeasure();
    }
    private void RecoveryChanged(object? sender, EventArgs e) => _view?.NotifyRecovery();
    private bool IsCurrentState(uint revision) => !_disposed && revision == _stateRevision;
    private void StateChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        // Native parents may destroy the surface before the virtual DrawingContentView is disposed.
        // The scene can still invalidate while its generated tree is being torn down.
        if (_host.PlatformView.IsDisposed) { DisconnectHandler(); return; }
        var revision = ++_stateRevision;
        var ready=IsInputSurfaceReady;
        var becameReady=ready && !_inputSurfaceReady;
        _inputSurfaceReady=ready;
        _hasBeenInputSurfaceReady |= ready;
        if (!_host.IsVisible || !_host.Surface.IsAvailable)
        {
            // Initial native allocation can report size before Loaded. The popup
            // bridge is already configured; this is not an unload of that bridge.
            if (_hasBeenInputSurfaceReady && !_host.IsVisible && _scene is IDrawingPopupSurfaceSource source) source.SetPopupSurfaceHost(null);
            if (!IsCurrentState(revision)) return;
            _input.ReleasePointer();
            if (!IsCurrentState(revision)) return;
            _scene?.OnPointerCancelled();
            if (!IsCurrentState(revision)) return;
            // Losing a drawable buffer (resize, recreation or drawing failure)
            // does not revoke native input focus. Actual hide or native
            // LostFocus remains responsible for clearing the editor/session.
            if (!_host.IsVisible) _view?.OnLostFocus(EventArgs.Empty);
        }
        else
        {
            if (_scene is IDrawingPopupSurfaceSource source && _popupHost is not null) source.SetPopupSurfaceHost(_popupHost);
            if (!IsCurrentState(revision)) return;
            _popupHost?.Geometry(sender,e);
            if (!IsCurrentState(revision)) return;
            _caretKnown = _editingKnown = _cursorKnown = _inputStateKnown = false;
            SynchronizeInput();
            if (!IsCurrentState(revision)) return;
            UpdateCursor();
            if (!IsCurrentState(revision)) return;
            UpdateCaret();
        }
        if (IsCurrentState(revision))
        {
            if (!_host.IsVisible) _view?.QueueHiddenStartupWindowMeasure();
            if (becameReady) InputSurfaceReady?.Invoke(this,EventArgs.Empty);
        }
    }
    public void DisconnectHandler()
    {
        if (_disposed) return;
        _disposed = true;
        _stateRevision++;
        InputSurfaceReady=null;
        var view = _view; var scene = _scene; _view = null; _scene = null;
        _lastTextFocus = null; _lastEditing = null; _lastCaret = null;
        if (scene != null)
        {
            scene.Invalidated -= Changed; scene.FocusRequested -= FocusRequested; scene.Disposed -= SceneDisposed;
            if (scene is IDrawingWindowGeometryContent geometry) geometry.NativeContentOriginChanged -= NativeGeometryChanged;
            if (scene is IDrawingCursorSource cursor) cursor.CursorChanged -= CursorChanged;
        }
        if (view != null)
        {
            view.RecoveryController = null; view.NotifyRecovery();
            view.GotFocus -= GotFocus; view.LostFocus -= LostFocus; view.KeyDown -= KeyDown; view.KeyUp -= KeyUp;
            view.Loaded -= Loaded; view.Unloaded -= Unloaded;
            if (view.Handler == this) view.Handler = null;
        }
        var popupHost = _popupHost; _popupHost = null;
        _host.StateChanged -= StateChanged; _host.Frame -= OnStartupFrame; _controller.Failed -= Failed;
        _controller.RecoveryChanged -= RecoveryChanged;
        var binding = _binding; _binding = null;
        var dragSourceBinding = _dragSourceBinding; _dragSourceBinding = null;
        var textBinding = _textBinding; _textBinding = null;
        var selectionBinding = _selectionBinding; _selectionBinding = null;
        var compositionRegionBinding = _compositionRegionBinding; _compositionRegionBinding = null;
        var textActionBinding = _textActionBinding; _textActionBinding = null;
        var presentedCaretBinding = _presentedCaretBinding; _presentedCaretBinding = null; _presentedTextInput = null;
        var presentation = _presentation; _presentation = null;
        DrawingContentCleanup.Run(
            () => _viewport?.Dispose(),
            () => (scene as IDrawingLayoutSurfaceContent)?.SetLayoutSurface(null),
            () => (scene as IDrawingPopupSurfaceSource)?.SetPopupSurfaceHost(null),
            () => popupHost?.Dispose(),
            () => presentedCaretBinding?.Dispose(),
            () => dragSourceBinding?.Dispose(),
            () => _host.Surface.GetFeature<IRenderSurfaceSemanticFeature>()?.SetSemanticRoot(null),
            () => textBinding?.Dispose(),
            () => selectionBinding?.Dispose(),
            () => compositionRegionBinding?.Dispose(),
            () => textActionBinding?.Dispose(),
            () => binding?.Dispose(),
            () => UnloadContent(scene),
            () => _host.Surface.GetFeature<IRenderSurfaceCursorFeature>()?.SetCursor(CursorShape.Default),
            () => scene?.OnPointerCancelled(),
            () => scene?.OnLostFocus(EventArgs.Empty),
            () => view?.OnLostFocus(EventArgs.Empty),
            _controller.Dispose,
            _host.Dispose,
            () => presentation?.Dispose());
    }
}
