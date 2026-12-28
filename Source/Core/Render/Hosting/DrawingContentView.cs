namespace MicroSugar.Mxui.Rendering.Hosting;

/// <summary>Optional native-layout adapter, not a drawing control. Borrows Content; disposing
/// this view never disposes the drawing content. Dispose content separately.</summary>
public sealed class DrawingContentView : PointerView, Input.IPreservesTextInputFocus, Input.ITextInputPreeditTarget, Input.INativeFocusScope, IWindowProvisionalContentMeasure
{
    private readonly NativeDrawingStyleConnection? _styleConnection;
    private readonly NativeDrawingWindowConnection? _windowConnection;
    public IDrawingContent? Content { get; }
    private Size? _unboundedConstraint;
    private Size _unboundedDesired;
    private IDrawingContent? _observedContent;
    private bool _checkingDesired;
    private bool _desiredSizeRefreshPending;
    private bool _lastMeasureUnbounded;
    private void ContentInvalidated(object? sender, EventArgs e)
    {
        if (_checkingDesired || _desiredSizeRefreshPending || _unboundedConstraint is null ||
            sender is IDrawingContentLayout { IsMeasureValid: true } &&
            sender is not IDrawingDeferredContentLayout { HasDeferredMeasure: true }) return;
        if (IsDisposed || sender is not IDrawingContent { IsDisposed: false } content) { if (sender is IDrawingContent gone) gone.Invalidated -= ContentInvalidated; _observedContent = null; return; }
        // A popup surface can invalidate content attached to a different surface.
        if (RenderSurfaceController.IsDrawingOnCurrentThread)
        {
            _desiredSizeRefreshPending = true;
            if (RenderSurfaceController.TryRunAfterNativeFrame(RefreshDeferredDesiredSize)) return;
            _desiredSizeRefreshPending = false;
        }
        RefreshDesiredSize(content);
    }

    private void RefreshDeferredDesiredSize()
    {
        _desiredSizeRefreshPending = false;
        if (IsDisposed || _observedContent is not { IsDisposed: false } content) return;
        // Rendering may already have remeasured content at its bounded viewport.
        // The original unbounded measure still needs to be checked.
        try { RefreshDesiredSize(content); }
        catch (Exception error) { Fail(error); }
    }

    private void RefreshDesiredSize(IDrawingContent content)
    {
        if (_unboundedConstraint is not { } constraint) return;
        _checkingDesired = true;
        try
        {
            MeasureContent(content, constraint);
            if (content.DesiredSize != _unboundedDesired) InvalidateMeasure();
        }
        finally { _checkingDesired = false; }
    }
    public override void Measure(double widthConstraint, double heightConstraint)
    {
        // A warm text-only change may still look measure-valid until the scene is asked
        // for its geometry. Make an explicit unbounded measure reach that cache first.
        if (!_checkingDesired && !IsDisposed && !RenderSurfaceController.IsDrawingOnCurrentThread &&
            _unboundedConstraint is { } previous && previous == new Size(widthConstraint, heightConstraint) &&
            Content is { IsDisposed: false } content && content is IDrawingDeferredContentLayout { HasDeferredMeasure: true })
            RefreshDesiredSize(content);
        base.Measure(widthConstraint, heightConstraint);
    }
    /// <summary>An unbounded dimension (a window sizing to its content) asks the drawing content for its desired size;
    /// bounded measures keep the plain view behavior.</summary>
    protected override Size GetNaturalSize(Size constraint)
    {
        var natural = base.GetNaturalSize(constraint);
        // A size set on the view itself always wins over that of the content.
        var contentWidth = double.IsPositiveInfinity(constraint.Width) && !(Width > 0);
        var contentHeight = double.IsPositiveInfinity(constraint.Height) && !(Height > 0);
        if (!contentWidth && !contentHeight || IsDisposed || Content is not { IsDisposed: false } content)
        {
            // Two bounded measures in a row: the window no longer sizes to the content.
            if (!_lastMeasureUnbounded) _unboundedConstraint = null;
            _lastMeasureUnbounded = false; return natural;
        }
        MeasureContent(content, constraint);
        var desired = content.DesiredSize;
        // While a window sizes to this content, a content change that alters its desired size re-measures the window.
        _unboundedConstraint = constraint; _unboundedDesired = desired; _lastMeasureUnbounded = true;
        if (!ReferenceEquals(_observedContent, content)) { if (_observedContent is not null) _observedContent.Invalidated -= ContentInvalidated; content.Invalidated += ContentInvalidated; _observedContent = content; }
        return new Size(contentWidth ? desired.Width : natural.Width, contentHeight ? desired.Height : natural.Height);
    }
    private void MeasureContent(IDrawingContent content, Size constraint)
    {
        var width = Width > 0 ? Math.Min(Width, constraint.Width) : constraint.Width;
        var height = Height > 0 ? Math.Min(Height, constraint.Height) : constraint.Height;
        content.Measure(width, height);
        // Text needs the renderer, and the renderer starts with the first frame. A view that gets its size from its
        // content would stay empty and never have one, so such text is measured with the surface before it draws.
        // The direct content of a window has PrepareFirstShow for this.
        if (Parent is not IWindow && content is IDrawingDeferredContentLayout { HasDeferredMeasure: true } && content is IDrawingPreShowLayout early &&
            RecoveryController is null or { HasStartedRendering: false, LastError: null } && !RenderSurfaceController.IsDrawingOnCurrentThread)
            early.MeasureBeforeShow(() => content.Measure(width, height));
    }
    bool Input.INativeFocusScope.HasNativeFocus => !IsDisposed && Content is Input.INativeFocusScope { HasNativeFocus: true };
    bool Input.INativeFocusScope.TryEnterFocus(bool reverse)
        => !IsDisposed && Content is Input.INativeFocusScope scope && scope.TryEnterFocus(reverse);
    private Input.ITextInputTarget? PreeditTarget => !IsDisposed &&
        Content is MicroSugar.Mxui.DrawControls.IDrawingScene { IsDisposed: false, IsFocused: true, IsInputEnabled: true,
            FocusedElement: Input.ITextInputTarget target } ? target : null;
    private object? PreeditScope => (Content as IDrawingWindowContent)?.Window ?? (object?)Content;
    bool Input.ITextInputPreeditTarget.HasOwnedPreedit => PreeditTarget is { } target && Input.TextCompositionKeys.IsActive(target);
    void Input.ITextInputPreeditTarget.CancelOwnedPreedit()
    { if (PreeditTarget is { } target) Input.TextCompositionKeys.CancelExternal(target); }
    void Input.ITextInputPreeditTarget.ProcessPreeditKey(KeyEventArgs args, bool isDown)
    {
        if (IsDisposed || Content?.IsDisposed != false) return;
        // A commit can retire its session or move focus before key-up arrives.
        if (!isDown) { Input.TextCompositionKeys.KeyUp(args, PreeditScope); return; }
        if (args.Handled || PreeditTarget is not { } target) return;
        if (Handler is Input.ITextCompositionKeySource source) { source.TryHandleCompositionKey(args); return; }
        if (args.IsComposing || args.Key == Input.Key.ImeProcessed)
        { Input.TextCompositionKeys.CancelExternal(target); return; }
        Input.TextCompositionKeys.KeyDown(target, args, PreeditScope);
    }
    /// <summary>Optional renderer adapter chosen by the application before native attachment.</summary>
    public Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? RendererDecorator { get; }
    public Exception? LastRenderError { get; internal set; }
    public event EventHandler? RenderFailed;
    internal RenderSurfaceController? RecoveryController { get; set; }
    private bool _startupSizeMeasurePending;
    private bool _hiddenStartupMeasureQueued;
    private bool _useHiddenStartupMeasure;
    private bool _startupFrameReady;
    private bool _measuringBeforeShow;
    void IWindowProvisionalContentMeasure.PrepareFirstShow()
    {
        if (_measuringBeforeShow || RendererDecorator is not null || RenderSurfaceController.IsDrawingOnCurrentThread ||
            RecoveryController is not { HasStartedRendering: false, LastError: null } ||
            Content is not IDrawingPreShowLayout content) return;

        content.MeasureBeforeShow(() =>
        {
            _measuringBeforeShow = true;
            try { InvalidateMeasure(); }
            finally { _measuringBeforeShow = false; }
        });
    }

    WindowContentMeasure IWindowProvisionalContentMeasure.GetSizeToContentMeasure()
    {
        if (RecoveryController is not { } controller) return WindowContentMeasure.Provisional;
        if (_startupFrameReady || controller is { HasStartedRendering: true, LastError: null }) return WindowContentMeasure.Ready;
        _startupSizeMeasurePending = true;
        if (_measuringBeforeShow || controller.LastError is not null || _useHiddenStartupMeasure) return WindowContentMeasure.Provisional;
        if (!controller.IsRecoveryVisible && !QueueHiddenStartupWindowMeasure()) return WindowContentMeasure.Provisional;
        return WindowContentMeasure.AwaitingFrame;
    }
    internal bool QueueHiddenStartupWindowMeasure()
    {
        if (_hiddenStartupMeasureQueued || _useHiddenStartupMeasure) return true;
        if (!_startupSizeMeasurePending || RecoveryController is not { IsRecoveryVisible: false } controller) return false;
        // Window construction can measure while the surface is still hidden. Give
        // the ordinary Show operation a chance to make it visible on this UI turn.
        _hiddenStartupMeasureQueued = RenderSurfaceController.TryRunAfterNativeFrame(() =>
        {
            _hiddenStartupMeasureQueued = false;
            if (IsDisposed || !_startupSizeMeasurePending ||
                !ReferenceEquals(RecoveryController, controller) || controller.IsRecoveryVisible) return;
            _useHiddenStartupMeasure = true;
            InvalidateMeasure();
        });
        return _hiddenStartupMeasureQueued;
    }
    internal void RefreshFailedStartupWindowMeasure()
    {
        if (!_startupSizeMeasurePending || RecoveryController is not { LastError: not null } controller) return;
        void Refresh()
        {
            if (!IsDisposed && ReferenceEquals(RecoveryController, controller)) InvalidateMeasure();
        }
        if (!RenderSurfaceController.TryRunAfterNativeFrame(Refresh)) Refresh();
    }
    internal void RefreshStartupWindowMeasure()
    {
        _startupFrameReady = true;
        if (!_startupSizeMeasurePending) return;
        _startupSizeMeasurePending = false;
        _useHiddenStartupMeasure = false;
        // The controller has returned, but the platform still owns its native drawing callback.
        if (!RenderSurfaceController.TryRunAfterNativeFrame(InvalidateStartupWindowMeasure))
            InvalidateStartupWindowMeasure();
    }
    private void InvalidateStartupWindowMeasure()
    {
        if (!IsDisposed && RecoveryController?.HasStartedRendering == true) InvalidateMeasure();
    }
    internal event EventHandler? RecoveryChanged;
    internal void NotifyRecovery() { LastRenderError = RecoveryController?.LastError; RecoveryChanged?.Invoke(this, EventArgs.Empty); }
    internal void RefreshRecoveryGeometry() => _windowConnection?.RefreshRecoveryGeometry();
    internal bool RetryWindowRecovery() => _windowConnection?.RetryWindowRecovery() == true;
    public DrawingContentView(IDrawingContent content) : this(content, null) { }
    public DrawingContentView(IDrawingContent content,
        Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? rendererDecorator)
        : this(content, rendererDecorator, false) { }
    internal bool SuppressInitialFocus { get; }
    internal DrawingContentView(IDrawingContent content,
        Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? rendererDecorator, bool suppressInitialFocus)
    {
        try
        {
            Content = content ?? throw new ArgumentNullException(nameof(content));
            SuppressInitialFocus = suppressInitialFocus;
            RendererDecorator = rendererDecorator;
            if (content.IsDisposed) throw new ObjectDisposedException(nameof(content));
            if (content is MicroSugar.Mxui.DrawControls.IDrawingStyleScopeTarget target)
                _styleConnection = new NativeDrawingStyleConnection(this, target);
            if (content is IDrawingWindowContent windowContent)
                _windowConnection = new NativeDrawingWindowConnection(this, windowContent);
            if (content is Input.IDrawingDragHost drags)
            {
                var drop = DragDrop.EnableDropTarget(this);
                drop.DragEnter += (_, args) => drags.RouteDrag(Input.DragPhase.Enter, args);
                drop.DragOver += (_, args) => drags.RouteDrag(Input.DragPhase.Over, args);
                drop.DragLeave += (_, args) => drags.RouteDrag(Input.DragPhase.Leave, args);
                drop.Drop += (_, args) => drags.RouteDrag(Input.DragPhase.Drop, args);
            }
            else if (content is MicroSugar.Mxui.DrawControls.IDrawingDataTransferHost transfer)
            {
                var drop = DragDrop.EnableDropTarget(this);
                bool Can(Input.DragEventArgs args) => content is IDrawingFileImportHost files && files.CanImportFiles(args.Data, new(args.X, args.Y)) || transfer.CanDropData(args.Data.Data, new(args.X, args.Y));
                drop.DragEnter += (_, args) => args.Effect = Can(args) ? Input.DragEffect.Copy : Input.DragEffect.None;
                drop.DragOver += (_, args) => args.Effect = Can(args) ? Input.DragEffect.Copy : Input.DragEffect.None;
                drop.DragLeave += (_, _) => (content as MicroSugar.Mxui.DrawControls.IDrawingDataDropPreviewHost)?.ClearDataDropPreview();
                drop.Drop += (_, args) => args.Effect = (content is IDrawingFileImportHost files && files.ImportFiles(args.Data, new(args.X, args.Y)) || transfer.DropData(args.Data.Data, new(args.X, args.Y))) ? Input.DragEffect.Copy : Input.DragEffect.None;
            }
            Handler?.UpdateValue(nameof(Content));
        }
        catch (Exception error)
        {
            DrawingContentCleanup.Rollback(error, () => DrawingContentCleanup.Run(() => _windowConnection?.Dispose(), () => _styleConnection?.Dispose(), () => Handler?.DisconnectHandler()));
            throw;
        }
    }
    public void RetryRendering() => Handler?.Invoke(nameof(RetryRendering));
    internal void Fail(Exception? error) { LastRenderError = error; RenderFailed?.Invoke(this, EventArgs.Empty); }
    protected override void OnDispose(bool disposing)
    {
        if (disposing && _observedContent is { } content)
        {
            _observedContent = null;
            content.Invalidated -= ContentInvalidated;
        }
        try { if (disposing) { try { DrawingContentCleanup.Run(() => _windowConnection?.Dispose(), () => _styleConnection?.Dispose()); } finally { Handler?.DisconnectHandler(); } } }
        finally { base.OnDispose(disposing); }
    }
}
