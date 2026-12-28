using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingPopupHost
{
    private readonly Dictionary<IDrawingPopupPresentation, NativeSession> _nativePopups = new();
    private static void CloseNow(IDrawingPopupPresentation popup)
    { if (popup is IDrawingPopupCloseTransition transition) transition.CloseImmediately(); else popup.Close(false); }
    internal void CloseNativePopups()
    {
        var cleanup = new DrawingNotificationBatch();
        foreach (var popup in _nativePopups.Keys.ToArray()) cleanup.Run(() => CloseNow(popup));
        cleanup.ThrowIfAny();
    }
    /// <summary>Requested mode, except that Scene popups switch to native presentation while native
    /// views are mounted above the surface: scene popups would otherwise be hidden under them (airspace).
    /// Viewport overlays and scenes without a native popup mapping keep Scene.</summary>
    internal DrawingPopupPresentationMode ResolvePresentationMode(IDrawingPopupPresentation popup)
    {
        if (popup is DrawingPopup { ShouldUseOverlayLayer: true } or DrawingPopup { InheritsTransform: true }) return DrawingPopupPresentationMode.Scene;
        var requested = (popup as IDrawingPopupPresentationMode)?.PresentationMode ?? DrawingPopupPresentationMode.Scene;
        if (requested == DrawingPopupPresentationMode.Native) return requested;
        return popup is not IDrawingViewportPopupPresentation &&
            _root is DrawingScene { PopupSurfaceHost: not null, HasMountedNativeHosts: true }
            ? DrawingPopupPresentationMode.Native : DrawingPopupPresentationMode.Scene;
    }
    private void MountNativePopup(IDrawingPopupPresentation popup)
    {
        if (_root is not DrawingScene { PopupSurfaceHost: { } host } scene)
            throw new NotSupportedException("Native DrawingPopup requires a mounted DrawingContentView and native Popup mapping.");
        var session = new NativeSession(scene, popup, host, RefreshBorrowedContext);
        _nativePopups.Add(popup, session);
        session.Open();
    }
    private sealed class BorrowedRoot() : DrawingPanel(DrawingChildRelationship.Visual)
    {
        internal Thickness Padding;
        protected override bool DrawOwnBackground => false;
        protected override Size MeasureOverride(Size constraint)
        {
            var size = new Size(0,0);
            foreach (var child in Children)
            { child.Measure(Math.Max(0,constraint.Width-Padding.Left-Padding.Right),Math.Max(0,constraint.Height-Padding.Top-Padding.Bottom)); size = new Size(Math.Max(size.Width,child.DesiredSize.Width),Math.Max(size.Height,child.DesiredSize.Height)); }
            return new(size.Width+Padding.Left+Padding.Right,size.Height+Padding.Top+Padding.Bottom);
        }
        protected override void ArrangeOverride(Size size)
        { foreach (var child in Children) child.Arrange(new Rect(Padding.Left,Padding.Top,Math.Max(0,size.Width-Padding.Left-Padding.Right),Math.Max(0,size.Height-Padding.Top-Padding.Bottom))); }
    }
    private sealed class NativeSession : IDisposable
    {
        /// <summary>Owner-scene region the native surface can occupy (exact placement is the platform's).</summary>
        internal Rect? ApproximateBounds { get; private set; }
        private readonly DrawingScene _owner, _content;
        private readonly BorrowedRoot _root = new();
        private readonly IDrawingPopupPresentation _popup;
        private readonly IDrawingPopupSurfaceHost _host;
        private readonly Action<IDrawingPopupPresentation,IDrawingElement> _refreshContext;
        private IDrawingPopupSurface? _surface;
        private IDisposable? _keys;
        private IDisposable? _refreshWork;
        private bool _disposed, _refreshing, _refreshPending;
        internal NativeSession(DrawingScene owner, IDrawingPopupPresentation popup, IDrawingPopupSurfaceHost host, Action<IDrawingPopupPresentation,IDrawingElement> refreshContext)
        {
            _owner = owner; _popup = popup; _host = host; _refreshContext = refreshContext;
            _content = new DrawingScene(owner.Application);
            _content.NativePopupNavigationRoot = owner.NativePopupNavigationRoot ?? owner;
            _content.NativePopupKeyHandler = NativeKey;
        }
        private bool NativeKey(KeyEventArgs args)
        {
            if (args.Key == Key.Escape)
            {
                if (args.Handled || args.IsComposing || args.Modifiers != ModifierKeys.None) return false;
                if (args.IsRepeat) { args.Handled = true; return true; }
                return _popup.DismissFromKey(args);
            }
            if (args.Key != Key.Tab || _popup is not IDrawingPopupInputPolicy { DismissOnTab: true }) return false;
            var root = _content.NativePopupNavigationRoot;
            var origin = _content.FocusedElement;
            _popup.DismissFromKey(args);
            if (!args.Handled && root is { IsDisposed: false }) { root.Focus(); root.ForwardPopupTab(args, origin); }
            args.Handled = true;
            return true;
        }
        internal void Open()
        {
            _content.Content = _root; _root.Children.Add(_popup);
            _keys = DrawingTree.AddHandler(_popup, DrawingInputRoutedEvents.KeyDown, (_, e) =>
            { if (!e.Handled && e.Key.Key != Key.Escape && _popup.DismissFromKey(e.Key)) e.Handled = true; });
            _host.GeometryChanged += GeometryChanged;
            _popup.Invalidated += Invalidated;
            // Native focus and window sizing are synchronous. Settle borrowed
            // templates just as the scene-local mount does before placement.
            DrawingStyleUpdateBatch.FlushPending();
            _surface = _host.CreatePopup(_content, _popup, CloseFromSurface);
            Refresh();
        }
        private void CloseFromSurface()
        {
            if (_disposed) return;
            var focus = (_popup as DrawingPopup)?.PreviousFocus ?? _popup.PlacementTarget;
            var restore = _surface is IDrawingNativePopupSurface { RestoreFocusAfterDismissal: true } &&
                _owner.Application is not IApplicationStateHost { ApplicationState.Current.Activity: ApplicationActivity.Inactive } &&
                (_owner.FocusedElement is null || ReferenceEquals(_owner.FocusedElement, focus));
            var version = _owner.TemplateFocusVersion;
            CloseNow(_popup);
            if (restore && _owner.TemplateFocusVersion == version && focus is { IsDisposed: false, Focusable: true } &&
                ReferenceEquals(DrawingTree.GetVisualRoot(focus), _owner))
                focus.Focus();
        }
        private void GeometryChanged(object? sender, EventArgs e) => Refresh();
        private void Invalidated(object? sender, EventArgs e) => Refresh();
        internal void Refresh()
        {
            if (_disposed) return;
            // Text preparation can invalidate popup measure during its own native paint.
            // A new platform frame/size must never be submitted from that drawing session.
            if (_content.IsRendering)
            {
                _refreshWork ??= _owner.ScheduleBeforeRender(() => { _refreshWork=null; Refresh(); }, () => _refreshWork=null);
                _owner.InvalidateVisual(); return;
            }
            if (_refreshing) { _refreshPending = true; return; }
            _refreshing = true;
            try
            {
                for (var pass = 0; pass < 3; pass++)
                {
                    _refreshPending = false;
                    _popup.ValidatePlacement();
                    if (_disposed || _popup.PlacementTarget is not { } target || _surface is null) return;
                    _refreshContext(_popup,target);
                    if (_disposed) return;
                    var matrix = DrawingTransform.Identity;
                    for (var element = target; element is not null && !ReferenceEquals(element, _owner); element = element.VisualParent)
                        matrix = DrawingTransform.Translation(element.LayoutRect.X, element.LayoutRect.Y).Concat(DrawingPresentation.GetTransform(element)).Concat(matrix);
                    var local = (_popup as IDrawingPopupAnchorBounds)?.PlacementAnchorBounds ??
                        new Rect(0, 0, target.LayoutRect.Width, target.LayoutRect.Height);
                    if (_popup.PlacementAnchor is { } point) local = new Rect(point.X, point.Y, 0, 0);
                    var a = matrix.TransformPoint(new Point(local.Left, local.Top));
                    var b = matrix.TransformPoint(new Point(local.Right, local.Top));
                    var c = matrix.TransformPoint(new Point(local.Left, local.Bottom));
                    var d = matrix.TransformPoint(new Point(local.Right, local.Bottom));
                    var left = Math.Min(Math.Min(a.X,b.X),Math.Min(c.X,d.X));
                    var top = Math.Min(Math.Min(a.Y,b.Y),Math.Min(c.Y,d.Y));
                    var right = Math.Max(Math.Max(a.X,b.X),Math.Max(c.X,d.X));
                    var bottom = Math.Max(Math.Max(a.Y,b.Y),Math.Max(c.Y,d.Y));
                    var anchor = new Rect(left, top, right - left, bottom - top);
                    var padding = (_popup as IDrawingNativePopupPadding)?.NativeSurfacePadding ?? default;
                    var region = _surface switch
                    {
                        IDrawingNestedPopupSurface { InheritedPlacementRegion: { } inherited } => inherited,
                        IDrawingNativePopupSurface => _owner.GetNativePopupRegion(anchor),
                        _ => null
                    };
                    var width = _popup.MatchTargetWidth ? Math.Max(_popup.MinWidth, right-left) :
                        (DrawingElement.IsExplicitLayoutLength(_popup.MaxWidth) ? _popup.MaxWidth :
                            DrawingElement.IsExplicitLayoutLength(_popup.Width) ? _popup.Width : double.PositiveInfinity);
                    var height = _popup.MaxPopupHeight;
                    if (region is { } area)
                    {
                        var availableWidth = area.Width - padding.Left - padding.Right;
                        var availableHeight = area.Height - padding.Top - padding.Bottom;
                        if (availableWidth < 1 || availableHeight < 1) { CloseNow(_popup); return; }
                        width = Math.Min(width, availableWidth);
                        height = Math.Min(height, availableHeight);
                    }
                    var desired = _popup.MeasureForPlacement(width,height);
                    var size = new Size(Math.Max(1,_popup.MatchTargetWidth ? width : Math.Min(width,desired.Width)),Math.Max(1,Math.Min(height,desired.Height)));
                    if (!_root.Padding.Equals(padding)) { _root.Padding=padding; _root.InvalidateMeasure(); }
                    var outer = new Size(size.Width+padding.Left+padding.Right,size.Height+padding.Top+padding.Bottom);
                    _content.Measure(outer.Width,outer.Height);
                    _content.Arrange(new Rect(0,0,outer.Width,outer.Height));
                    if (!_disposed)
                    {
                        if (_surface is IDrawingNativePopupSurface native) native.Present(anchor, outer, region);
                        else _surface.Present(anchor, outer);
                    }
                    // The platform places the surface beside the target; this covers every side it may choose.
                    var aroundAnchor = new Rect(left-outer.Width,top-outer.Height,right-left+2*outer.Width,bottom-top+2*outer.Height);
                    ApproximateBounds = region is { } constrained ? WindowEnvironmentSnapshot.Intersect(aroundAnchor, constrained) : aroundAnchor;
                    // First native paint can publish text metrics while Present is
                    // still on the stack. Do not lose that placement invalidation.
                    if (_disposed || !_refreshPending) break;
                }
                if (!_disposed && _refreshPending) _owner.InvalidateVisual();
            }
            finally { _refreshing = false; }
        }
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            _host.GeometryChanged -= GeometryChanged; _popup.Invalidated -= Invalidated;
            var surface = _surface; _surface = null;
            var keys = _keys; _keys = null;
            var refreshWork=_refreshWork;_refreshWork=null;
            var cleanup = new DrawingNotificationBatch();
            cleanup.Dispose(refreshWork);
            cleanup.Dispose(keys);
            // Release rendering/input before removing borrowed content, then dispose only the temporary scene.
            cleanup.Dispose(surface);
            cleanup.Run(() => _root.Children.Remove(_popup));
            cleanup.Run(() => _content.Content = null);
            cleanup.Dispose(_root);
            cleanup.Dispose(_content);
            cleanup.Run(_owner.NativePopupClosed);
            cleanup.ThrowIfAny();
        }
    }
}
