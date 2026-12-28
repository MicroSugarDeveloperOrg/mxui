using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering.Hosting;

/// <summary>Adapts existing IPopup mappings; neither owns drawing content nor registers an application window.</summary>
internal sealed class NativeDrawingPopupHost : IDrawingPopupSurfaceHost, IDisposable
{
    private readonly DrawingContentView _anchor;
    private readonly List<MxObject> _ancestors = new();
    private readonly List<Surface> _surfaces = new();
    private Surface? _parentSurface;
    private readonly Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? _decorate;
    private IWindow? _window;
    private bool _disposed;
    internal long GeometryVersion { get; private set; }
    private long _parentPlacementVersion;
    public event EventHandler? GeometryChanged;
    internal NativeDrawingPopupHost(DrawingContentView anchor, Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? decorate)
    {
        _anchor = anchor; _decorate = anchor.RendererDecorator ?? decorate;
        _anchor.LayoutChanged += Geometry;
        _anchor.ParentChanged += Ancestry;
        _anchor.LostFocus += LostFocus;
        RefreshAncestry();
    }
    private void Ancestry(object? sender, EventArgs e) { RefreshAncestry(); Geometry(sender,e); }
    private void RefreshAncestry()
    {
        if (_window is not null) { _window.LocationChanged -= Geometry; _window.SizeChanged -= Geometry; _window.Hidden -= Hidden; _window.Closed -= Hidden; _window.Shown -= Shown; }
        foreach (var ancestor in _ancestors) ancestor.ParentChanged -= Ancestry;
        _ancestors.Clear(); _window = null; _parentSurface = null;
        for (var node = _anchor.Parent; node is not null; node = node.Parent)
        {
            if (node is MxObject mx) { _ancestors.Add(mx); mx.ParentChanged += Ancestry; }
            if (_parentSurface is null && node is NativePopup popup) _parentSurface = popup.Owner;
            if (node is IWindow window) { _window = window; break; }
        }
        if (_window is not null) { _window.LocationChanged += Geometry; _window.SizeChanged += Geometry; _window.Hidden += Hidden; _window.Closed += Hidden; _window.Shown += Shown; }
    }
    private void Shown(object? sender, EventArgs e)
    { if (!_disposed && _anchor.Content is IDrawingPopupSurfaceSource source) source.SetPopupSurfaceHost(this); }
    private void Hidden(object? sender, EventArgs e)
    { if (_anchor.Content is IDrawingPopupSurfaceSource source) source.SetPopupSurfaceHost(null); }
    internal void Geometry(object? sender, EventArgs e)
    { if (!_disposed) { GeometryVersion++; GeometryChanged?.Invoke(this,EventArgs.Empty); } }
    private void ParentPlacementChanged()
    {
        _parentPlacementVersion++;
        Geometry(this, EventArgs.Empty);
    }
    private void LostFocus(object? sender, EventArgs e)
    { foreach (var surface in _surfaces.ToArray()) surface.Root.ScheduleFocusCheck(); }
    public IDrawingPopupSurface CreatePopup(IDrawingContent content, IDrawingPopupPresentation popup, Action closed)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(NativeDrawingPopupHost));
        return new Surface(this,content,popup,closed);
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        _anchor.LayoutChanged -= Geometry; _anchor.ParentChanged -= Ancestry;
        _anchor.LostFocus -= LostFocus;
        if (_window is not null) { _window.LocationChanged -= Geometry; _window.SizeChanged -= Geometry; _window.Hidden -= Hidden; _window.Closed -= Hidden; _window.Shown -= Shown; }
        foreach (var ancestor in _ancestors) ancestor.ParentChanged -= Ancestry;
        _ancestors.Clear(); _window = null; GeometryChanged = null;
    }
    private sealed class Surface : IDrawingNestedPopupSurface
    {
        private readonly NativeDrawingPopupHost _host;
        private readonly IDrawingPopupPresentation _source;
        private readonly DrawingContentView _content;
        private DrawingContentViewHandler? _contentHandler;
        private readonly NativePopup _popup;
        private readonly Surface? _parent;
        private readonly List<Surface> _children = new();
        internal Surface Root => _parent?.Root ?? this;
        internal bool TakesFocus => _source is not IDrawingPopupInputPolicy { TakesFocusOnOpen: false };
        internal bool IsEnableTransparent => _source is not IDrawingNativePopupTransparency { IsEnableTransparent:false };
        internal bool DismissOnTab => _source is IDrawingPopupInputPolicy { DismissOnTab: true };
        private readonly Action _closed;
        private (Rect Anchor, Size Size, Rect? Region, PopupPlacement Placement, double X, double Y, bool Dismiss, long Version)? _last;
        private bool _disposed;
        private IDisposable? _pendingClose;
        private IDisposable? _focusCheck;
        private bool _opening;
        private long _closeFocusVersion;
        public bool RestoreFocusAfterDismissal { get; private set; }
        public Rect? InheritedPlacementRegion => _parent?._regionForChildren;
        private Rect? _mappedBounds, _regionForChildren;
        private long _publishedParentPlacementVersion;
        private PopupPlacementResult? _actualPlacement;
        internal Surface(NativeDrawingPopupHost host, IDrawingContent content, IDrawingPopupPresentation popup, Action closed)
        {
            _host = host; _source = popup; _closed = closed;
            _parent = host._parentSurface;
            _popup = new NativePopup(this) { PlacementTarget = host._anchor, Parent = host._anchor };
            if (_popup.IsEnableTransparent)
                _popup.Background=new MicroSugar.Mxui.Media.SolidColorBrush(new MicroSugar.Mxui.Media.Color(0,0,0,0));
            try
            {
                if (!_popup.IsPopupSupported()) throw new NotSupportedException("The selected platform has no native Popup mapping.");
                if (_popup.Handler is IPopupBorderSetter border) border.SetPopupBorderVisible(false);
                _content = new DrawingContentView(content,host._decorate,suppressInitialFocus:true);
                _contentHandler=_content.Handler as DrawingContentViewHandler;
                if (_popup.IsEnableTransparent) _contentHandler?.EnablePopupAlpha();
                if (_contentHandler is not null) _contentHandler.InputSurfaceReady+=ContentInputSurfaceReady;
                _content.RenderFailed += Failed;
                _content.Parent = _popup; _popup.Child = _content;
                _popup.Handler?.UpdateValue(nameof(IPopup.Child));
                _popup.Closed += Closed;
                _content.LostFocus += ContentLostFocus;
                _content.GotFocus += ContentGotFocus;
                host._surfaces.Add(this);
                _parent?._children.Add(this);
                _parent?.RefreshPolicy();
            }
            catch (Exception error)
            {
                DrawingContentCleanup.Rollback(error, () => DrawingContentCleanup.Run(
                    () => { host._surfaces.Remove(this); _parent?._children.Remove(this); _parent?.RefreshPolicy(); },
                    () => { if (_contentHandler is not null) _contentHandler.InputSurfaceReady-=ContentInputSurfaceReady;
                        if (_content is not null) { _content.RenderFailed -= Failed; _content.Dispose(); } }, _popup.Dispose));
                throw;
            }
        }
        private void Closed(object? sender, EventArgs e)
        {
            if (_disposed || _pendingClose is not null) return;
            _closeFocusVersion = View.FocusRequestVersion;
            using var timing=RenderPerformanceDiagnostics.Begin("Popup.NativeClosed",_source.GetType().Name);
            // The emitting native popup may still touch its handle after Closed returns.
            // Reuse the owner's UI frame queue instead of disposing it inside that callback.
            if (_host._anchor.Content is IDrawingFrameScheduler scheduler)
                _pendingClose = scheduler.ScheduleBeforeRender(CompleteClose,CompleteClose);
            if (_pendingClose is null && !_disposed) CompleteClose(); // Unmounted owner: no live render queue remains.
        }
        private void Failed(object? sender, EventArgs e)
        {
            if (_disposed) return;
            try { _host._anchor.Fail(_content.LastRenderError); }
            finally { Closed(sender,e); }
        }
        private void CompleteClose()
        {
            _pendingClose = null;
            if (_disposed) return;
            // A child light-dismiss inside its parent closes one level. Outside the
            // family (or application deactivation) closes the root and all descendants.
            var dismissed = _parent is not null && !Root.HasFocus(except: this) ? Root : this;
            var focused = View.CurrentlyFocusedView;
            dismissed.RestoreFocusAfterDismissal = dismissed.TakesFocus && View.FocusRequestVersion == _closeFocusVersion &&
                (focused is null || ReferenceEquals(focused, dismissed._host._anchor) || dismissed.ContainsFocusView(focused));
            dismissed._closed();
        }
        private bool ContainsFocusView(View view) => ReferenceEquals(view, _content) || _children.Any(child => child.ContainsFocusView(view));
        private bool HasPendingDismissal() => _pendingClose is not null || _children.Any(child => child.HasPendingDismissal());
        private bool HasFocus(Surface? except = null) => !_disposed &&
            (!ReferenceEquals(this,except) && (_content.IsFocused || !TakesFocus && _host._anchor.IsFocused) || _children.Any(child => child.HasFocus(except)));
        private void ContentLostFocus(object? sender, EventArgs e) => Root.ScheduleFocusCheck();
        private void ContentInputSurfaceReady(object? sender, EventArgs e)
        {
            if (_disposed || !_opening) return;
            // The initial focus request may precede native attachment. Complete
            // that request once, at surface readiness, before testing light-dismiss.
            if (TakesFocus) _content.Handler?.Invoke(nameof(IView.Focus));
            Root.ScheduleFocusCheck();
        }
        private void ContentGotFocus(object? sender, EventArgs e)
        {
            // View.Focus publishes logical focus before the asynchronous native
            // host has loaded. Only its ready surface can complete that handoff.
            if (_content.Handler is not DrawingContentViewHandler { IsInputSurfaceReady:false }) _opening=false;
        }
        private bool HasPendingFocusHandoff()
        {
            if (_disposed) return false;
            if (_opening)
            {
                if (_content.Handler is DrawingContentViewHandler { IsInputSurfaceReady:false }) return true;
                _opening=false;
            }
            return _children.Any(child => child.HasPendingFocusHandoff());
        }
        internal void ScheduleFocusCheck()
        {
            if (_disposed || !_source.IsLightDismissEnabled || _focusCheck is not null) return;
            if (_host._anchor.Content is IDrawingFrameScheduler scheduler)
                _focusCheck = scheduler.ScheduleBeforeRender(CheckFocus,CheckFocus);
        }
        private void CheckFocus()
        {
            _focusCheck = null;
            if (_disposed || !_popup.IsOpen) return;
            // WinUI maps a windowed Popup asynchronously. The owner's focus can
            // be lost before its drawing surface has received Loaded. Do not
            // dismiss that pending handoff before surface readiness is observed.
            if (HasPendingFocusHandoff() || HasPendingDismissal()) return;
            if (!HasFocus() && _popup.Handler is not IPopupOwnerFocusPolicy { KeepOpenWhileOwnerFocused:true })
            { using var timing=RenderPerformanceDiagnostics.Begin("Popup.FocusClose",_source.GetType().Name); _closed(); }
        }
        private void RefreshPolicy()
        { if (!_disposed && _last is { } last) { _last = null; Present(last.Anchor,last.Size,last.Region); } }
        public void Present(Rect anchorBounds, Size size) => Present(anchorBounds, size, null);
        public void Present(Rect anchorBounds, Size size, Rect? region)
        {
            if (_disposed || _pendingClose is not null) return;
            var rtl = DrawingFlowLayout.IsRightToLeft(_source.PlacementTarget);
            var placement = rtl ? _source.Placement switch { PopupPlacement.Left => PopupPlacement.Right, PopupPlacement.Right => PopupPlacement.Left, _ => _source.Placement } : _source.Placement;
            var offset = rtl ? -_source.HorizontalOffset : _source.HorizontalOffset;
            var vertical = _source.VerticalOffset;
            var padding = (_source as IDrawingNativePopupPadding)?.NativeSurfacePadding ?? default;
            var innerSize = new Size(size.Width-padding.Left-padding.Right,size.Height-padding.Top-padding.Bottom);
            if (_source is IDrawingNativePopupPlacement positioned)
            {
                var intent = positioned.GetNativePlacement(anchorBounds.Size,innerSize,rtl);
                placement = intent.Placement; offset = intent.HorizontalOffset; vertical = intent.VerticalOffset;
            }
            // Pointer: the anchor is already the pointer point; native popups place relative to it.
            if (placement == PopupPlacement.Pointer) placement = PopupPlacement.Relative;
            var inner = PopupAnchorPlacement.Place(anchorBounds,innerSize,placement,offset,vertical);
            var outerOrigin = PopupAnchorPlacement.Place(anchorBounds,size,placement);
            offset = inner.X-padding.Left-outerOrigin.X; vertical = inner.Y-padding.Top-outerOrigin.Y;
            var dismiss = _source.IsLightDismissEnabled && TakesFocus && _children.Count == 0;
            var state = (anchorBounds,size,region,placement,offset,vertical,dismiss,_host.GeometryVersion);
            if (_last.HasValue && _last.Value.Equals(state)) return;
            using var timing = RenderPerformanceDiagnostics.Sink is null ? default : RenderPerformanceDiagnostics.Begin("Popup.NativePresent",$"{placement}; anchor={anchorBounds}; size={size}");
            _last = state;
            _popup.AnchorBounds = anchorBounds; _popup.Placement = placement; _popup.PlacementRegion = region;
            _popup.HorizontalOffset = offset; _popup.VerticalOffset = vertical;
            _popup.StaysOpen = !dismiss;
            _popup.Width = size.Width; _popup.Height = size.Height;
            _content.Width = size.Width; _content.Height = size.Height;
            _popup.Measure(size.Width,size.Height); _popup.Arrange(new Rect(0,0,size.Width,size.Height));
            var wasOpen = _popup.IsOpen;
            if (!wasOpen) _opening=TakesFocus;
            _popup.Open();
            if (!wasOpen && _popup.IsOpen)
            {
                if (TakesFocus) _content.Focus();
                else if (!Root.HasFocus()) _host._anchor.Focus(); // A hover child must not activate its unfocused parent surface.
            }
            if (!_popup.IsOpen) throw new InvalidOperationException("The native Popup did not acknowledge opening. Its placement target must be mounted.");
            PublishRegionForChildren();
        }
        internal void PlacementResolved(PopupPlacementResult result)
        {
            if (_disposed || !_popup.IsOpen) return;
            var frameChanged = _mappedBounds != result.ContentBounds;
            _mappedBounds = result.ContentBounds;
            PublishRegionForChildren(frameChanged);
            if (_disposed || _source is not IDrawingNativePopupPlacementObserver observer) return;
            var padding = (_source as IDrawingNativePopupPadding)?.NativeSurfacePadding ?? default;
            var b=result.ContentBounds;
            result=result with { ContentBounds=new Rect(b.X+padding.Left,b.Y+padding.Top,Math.Max(0,b.Width-padding.Left-padding.Right),Math.Max(0,b.Height-padding.Top-padding.Bottom)) };
            if (_actualPlacement == result) return;
            _actualPlacement=result;
            observer.OnNativePopupPlaced(result);
        }
        private void PublishRegionForChildren(bool frameChanged = false)
        {
            // The child anchors live in this native surface. Use the mapped outer
            // frame before removing shadow padding or interpreting popup gravity.
            Rect? next = _popup.PlacementRegion is { } region && _mappedBounds is { } frame
                ? region.Offset(-frame.X, -frame.Y) : null;
            // The native frame can move in the platform even if its parent's
            // local coordinates, and the now-unconstrained pane, are unchanged.
            var ancestorMoved = _publishedParentPlacementVersion != _host._parentPlacementVersion;
            _publishedParentPlacementVersion = _host._parentPlacementVersion;
            if (_regionForChildren == next && !frameChanged && !ancestorMoved) return;
            _regionForChildren = next;
            if (_children.Count == 0) return;
            foreach (var host in _children.Select(child => child._host).Distinct().ToArray())
                host.ParentPlacementChanged();
        }
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            _popup.Closed -= Closed;
            _content.RenderFailed -= Failed;
            _content.LostFocus -= ContentLostFocus;
            _content.GotFocus -= ContentGotFocus;
            if (_contentHandler is not null) _contentHandler.InputSurfaceReady-=ContentInputSurfaceReady;
            _contentHandler=null;
            var pending = _pendingClose; _pendingClose = null; pending?.Dispose();
            var focusCheck = _focusCheck; _focusCheck = null; focusCheck?.Dispose();
            _host._surfaces.Remove(this); _parent?._children.Remove(this);
            DrawingContentCleanup.Run(
                () => { foreach (var child in _children.ToArray()) if (!child._disposed) child._closed(); },
                _popup.Close,
                () => { _popup.Child = null; _content.Parent = null; },
                _content.Dispose, _popup.Dispose, () => _parent?.RefreshPolicy());
        }
    }
    // Implements the Core contract directly so Render does not depend on the native Controls assembly.
    private sealed class NativePopup(Surface owner) : View, IPopup, IPopupAnchorBounds, IPopupPlacementRegion, IDrawingPopupInputPolicy, IPopupPlacementFeedback, IPopupDrawingSurface
    {
        public void OnPlacementResolved(PopupPlacementResult result) => owner.PlacementResolved(result);
        public bool IsEnableTransparent => owner.IsEnableTransparent;
        internal Surface Owner => owner;
        public bool TakesFocusOnOpen => owner.TakesFocus;
        public bool DismissOnTab => owner.DismissOnTab;
        public IVirtualView? Child { get; set; }
        public IVirtualView? PlacementTarget { get; set; }
        public Rect? AnchorBounds { get; set; }
        public Rect? PlacementRegion { get; set; }
        public PopupPlacement Placement { get; set; }
        public double HorizontalOffset { get; set; }
        public double VerticalOffset { get; set; }
        public bool HasArrow { get; set; }
        public bool StaysOpen { get; set; }
        public bool FlipOnOverflow { get; set; } = true;
        public bool IsOpen { get; private set; }
        public event EventHandler? Opened;
        public event EventHandler? Closed;
        public void Open() => Handler?.Invoke(PopupCommands.Open);
        public void Close() { if (IsOpen) Handler?.Invoke(PopupCommands.Close); }
        public void OnOpened(EventArgs e) { if (IsOpen) return; IsOpen = true; Opened?.Invoke(this,e); }
        public void OnClosed(EventArgs e) { if (!IsOpen) return; IsOpen = false; Closed?.Invoke(this,e); }
        public bool IsPopupSupported()
        { var request = new PopupSupportRequest(); return Handler?.Invoke(nameof(IsPopupSupported),request) == true && request.Result; }
        protected override Size MeasureOverride(Size constraint)
        { if (Child is IView child) child.Measure(constraint.Width,constraint.Height); return new Size(Width,Height); }
        protected override void ArrangeOverride(Size size)
        { if (Child is IView child) child.Arrange(new Rect(0,0,size.Width,size.Height)); }
    }
}
