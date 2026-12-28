using MicroSugar.Mxui.Typography;
using AppKit;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using CoreVideo;
using System.Threading;
using System.Runtime.Versioning;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using System.Linq;
using System.Globalization;

namespace MicroSugar.Mxui.macOS.Rendering;

/// <summary>Engine-independent AppKit layer host. Uses a view display link on macOS 14+.
/// Create, access and dispose on the main thread while AppKit is alive.</summary>
public sealed partial class MacOSRenderSurfaceHost : IRenderSurfaceHost, IFontCoverageSource, IRenderSurface, IMacOSLayerFeature, IDrawingSurfaceFeature, IDetachedLayoutSource, IRenderSurfaceTransientPreShowTextLayoutFeature, IRenderSurfaceTextInputMethodFeature,
    IRenderSurfaceInputFeature, IRenderSurfaceTextInputFeature, IRenderSurfaceSemanticFeature, IRenderSurfaceCursorFeature, IRenderSurfaceFrameClockFeature, IRenderSurfaceExposeHost, IRenderSurfaceRasterFrameFeature
{
    public string FrameClock => OperatingSystem.IsMacOSVersionAtLeast(14) ? "AppKit view display link" : "CoreVideo display link";
    public bool IsDisplaySynchronized => true;
    public Exception? SynchronizationError => null;
    private NSCursor _cursor = NSCursor.ArrowCursor;
    public void SetCursor(CursorShape shape)
    {
        CheckThread();
        if (_disposed) return;
        _cursor = PanelHandler.MapCursor(shape) ?? NSCursor.ArrowCursor;
        if (_view.Window is not { } window) return;
        window.InvalidateCursorRectsForView(_view);
        var point = _view.ConvertPointFromView(window.ConvertPointFromScreen(NSEvent.CurrentMouseLocation), null);
        if (_view.Bounds.Contains(point)) _cursor.Set();
    }
    private sealed class TextProxy : NSTextView
    {
        internal Action? Changed;
        public override void DidChangeText()
        {
            base.DidChangeText();
            Changed?.Invoke();
        }
    }
    private class SemanticElement : NSAccessibilityElement
    {
    }
    private sealed class SemanticButtonElement : SemanticElement
    {
        private readonly MacOSRenderSurfaceHost _owner;
        private readonly int _id;
        public SemanticButtonElement(MacOSRenderSurfaceHost owner, int id) { _owner = owner; _id = id; }
        [Export("accessibilityPerformPress")]
        public bool Press() => _owner._semantics.Invoke(_id);
    }
    private sealed class SemanticTextElement : SemanticElement
    {
        private readonly MacOSRenderSurfaceHost _owner;
        private readonly int _id;
        private DrawingSemanticTextState? _lastState;
        public SemanticTextElement(MacOSRenderSurfaceHost owner, int id) { _owner = owner; _id = id; }
        // Read-only text remains selectable/copyable; only text replacement requires writability.
        public override bool IsAccessibilitySelectorAllowed(ObjCRuntime.Selector selector)
        {
            if (selector.Name is "setAccessibilityValue:" or "setAccessibilitySelectedText:")
                return _owner._semantics.TryGetNode(_id, out var node) && node.IsEnabled &&
                    _owner._semantics.TryGetTextState(_id, out var state) && !state.IsReadOnly;
            if (selector.Name == "setAccessibilitySelectedTextRange:")
                return _owner._semantics.TryGetNode(_id, out var rangeNode) && rangeNode.IsEnabled;
            return base.IsAccessibilitySelectorAllowed(selector);
        }
        public void RefreshText()
        {
            if (!_owner._semantics.TryGetTextState(_id, out var current)) return;
            AccessibilityRole = current.AcceptsReturn || current.Text.IndexOfAny(['\r', '\n']) >= 0
                ? NSAccessibilityRoles.TextAreaRole : NSAccessibilityRoles.TextFieldRole;
            var previous = _lastState;
            _lastState = current;
            if (previous is not { } old || _owner._view.Window is null) return;
            if (old.Text != current.Text)
                NSAccessibility.PostNotification(this, ValueChangedNotification);
            if (old.Selection != current.Selection || old.Caret != current.Caret)
                NSAccessibility.PostNotification(this, SelectedTextChangedNotification);
        }
        [Export("accessibilityPerformPress")]
        public bool Press() => _owner._semantics.Focus(_id);
        public override NSObject? AccessibilityValue
        {
            get => _owner._semantics.TryGetTextState(_id, out var state) ? new NSString(state.Text) : null;
            set { if (value?.ToString() is { } text) _owner._semantics.SetText(_id, text); }
        }
        public override nint AccessibilityNumberOfCharacters
        {
            get => _owner._semantics.TryGetTextState(_id, out var state) ? state.Text.Length : 0;
            set { }
        }
        public override NSRange AccessibilitySelectedTextRange
        {
            get => _owner._semantics.TryGetTextState(_id, out var state)
                ? new NSRange(state.Selection.Start, state.Selection.Length) : new NSRange(0, 0);
            set
            {
                if (value.Location < 0 || value.Length < 0 || value.Location > int.MaxValue ||
                    value.Length > int.MaxValue || value.Location + value.Length > int.MaxValue) return;
                _owner._semantics.SetSelection(_id, (int)value.Location,
                    (int)(value.Location + value.Length));
            }
        }
        public override string? AccessibilitySelectedText
        {
            get
            {
                if (!_owner._semantics.TryGetTextState(_id, out var state)) return null;
                var selection = state.Selection;
                return state.Text.Substring(selection.Start, selection.Length);
            }
            set
            {
                if (value is null || !_owner._semantics.TryGetTextState(_id, out var state)) return;
                var selection = state.Selection;
                var replacement = state.Text.Remove(selection.Start, selection.Length).Insert(selection.Start, value);
                if (_owner._semantics.ReplaceTextRange(_id, selection.Start, selection.Length, value))
                    _owner._semantics.SetSelection(_id, selection.Start + value.Length,
                        selection.Start + value.Length);
            }
        }
        private bool Text(out DrawingSemanticTextState state)
            => _owner._semantics.TryGetTextState(_id, out state);
        private bool Geometry(out DrawingSemanticTextState state, out DrawingSemanticTextGeometry geometry)
        {
            geometry = null!;
            return Text(out state) && _owner._semantics.TryGetTextGeometry(_id, out geometry);
        }
        private static bool ValidRange(NSRange range, string text)
            => range.Location >= 0 && range.Length >= 0 && range.Location <= text.Length &&
                range.Length <= text.Length - range.Location;
        private bool TryScreenRect(Rect local, out CGRect screen)
        {
            screen = CGRect.Empty;
            if (!_owner._semantics.TryMapTextBounds(_id, local, out var root) ||
                _owner._view.Window is not { } window) return false;
            var viewRect = new CGRect(root.X, root.Y, root.Width, root.Height);
            screen = window.ConvertRectToScreen(_owner._view.ConvertRectToView(viewRect, null));
            return true;
        }
        public override string? GetAccessibilityString(NSRange range)
            => Text(out var state) && ValidRange(range, state.Text)
                ? state.Text.Substring((int)range.Location, (int)range.Length) : null;
        public override NSRange AccessibilityVisibleCharacterRange
        {
            get => Geometry(out _, out var geometry) &&
                geometry.TryGetVisibleTextRange(out var start, out var end)
                ? new NSRange(start, end - start) : new NSRange(0, 0);
            set { }
        }
        public override CGRect GetAccessibilityFrame(NSRange range)
        {
            if (!Geometry(out var state, out var geometry) || !ValidRange(range, state.Text))
                return CGRect.Empty;
            if (range.Length == 0)
                return geometry.TryGetCaretBounds((int)range.Location, out var caret) &&
                    caret.Right > geometry.ClipBounds.Left && caret.Left < geometry.ClipBounds.Right &&
                    TryScreenRect(caret, out var caretScreen) ? caretScreen : CGRect.Empty;
            var found = false;
            var bounds = CGRect.Empty;
            foreach (var local in geometry.GetVisibleRangeBounds((int)range.Location, (int)range.Length))
            {
                if (!TryScreenRect(local, out var screen)) continue;
                bounds = found ? CGRect.Union(bounds, screen) : screen;
                found = true;
            }
            return found ? bounds : CGRect.Empty;
        }
        public override NSRange GetAccessibilityRange(nint index)
        {
            if (!Text(out var state) || index < 0 || index >= state.Text.Length)
                return new NSRange(0, 0);
            var starts = StringInfo.ParseCombiningCharacters(state.Text);
            var position = Array.BinarySearch(starts, (int)index);
            if (position < 0) position = ~position - 1;
            var start = starts[position];
            var end = position + 1 < starts.Length ? starts[position + 1] : state.Text.Length;
            return new NSRange(start, end - start);
        }
        public override NSRange GetAccessibilityRange(CGPoint point)
        {
            if (!Geometry(out var state, out var geometry) || _owner._view.Window is not { } window)
                return new NSRange(0, 0);
            var inWindow = window.ConvertRectFromScreen(new CGRect(point.X, point.Y, 0, 0)).Location;
            var inView = _owner._view.ConvertPointFromView(inWindow, null);
            if (!_owner._semantics.ContainsPoint(_id, new Point(inView.X, inView.Y)))
                return new NSRange(0, 0);
            if (!_owner._semantics.TryMapTextBounds(_id, geometry.ClipBounds, out var clip) ||
                inView.X < clip.Left || inView.X >= clip.Right ||
                inView.Y < clip.Top || inView.Y >= clip.Bottom)
                return new NSRange(0, 0);
            var best = -1;
            var verticalDistance = double.PositiveInfinity;
            var horizontalDistance = double.PositiveInfinity;
            foreach (var offset in geometry.Boundaries)
            {
                if (!geometry.TryGetCaretBounds(offset, out var local) ||
                    !_owner._semantics.TryMapTextBounds(_id, local, out var root)) continue;
                var dx = Math.Abs(root.X - inView.X);
                var dy = Math.Max(0, Math.Max(root.Top - inView.Y, inView.Y - root.Bottom));
                if (dy > verticalDistance || dy == verticalDistance && dx >= horizontalDistance) continue;
                verticalDistance = dy;
                horizontalDistance = dx;
                best = offset;
            }
            if (best < 0 || state.Text.Length == 0) return new NSRange(0, 0);
            return GetAccessibilityRange(best == state.Text.Length ? best - 1 : best);
        }
        private IReadOnlyList<int> LineStarts(string text)
            => _owner._semantics.TryGetTextGeometry(_id, out var geometry)
                ? geometry.LineStarts : DrawingSemanticTextGeometry.GetParagraphStarts(text);
        public override NSRange GetAccessibilityRangeForLine(nint line)
        {
            if (!Text(out var state)) return new NSRange(0, 0);
            var starts = LineStarts(state.Text);
            if (line < 0 || line >= starts.Count) return new NSRange(0, 0);
            var start = starts[(int)line];
            var end = line + 1 < starts.Count ? starts[(int)line + 1] : state.Text.Length;
            return new NSRange(start, end - start);
        }
        public override nint GetAccessibilityLine(nint index)
        {
            if (!Text(out var state) || index < 0 || index > state.Text.Length) return -1;
            var starts = LineStarts(state.Text);
            var line = 0;
            while (line + 1 < starts.Count && starts[line + 1] <= index) line++;
            return line;
        }
    }
    private readonly DrawingSemanticBridge _semantics;
    private readonly Dictionary<int, SemanticElement> _semanticElements = new();
    private readonly DrawingNativeImageCache<MacOSDrawingSession.CachedImage> _imageCache = new();
    private readonly Dictionary<int, DrawingSemanticNode> _semanticNodes = new();
    private int[] _semanticOrder = Array.Empty<int>();
    public void SetSemanticRoot(IDrawingContent? content)
    { CheckThread(); _semantics.SetRoot(content); }
    private void UpdateSemantics()
    {
        if (_disposed) return;
        var nodes = _semantics.Snapshot();
        var live = new HashSet<int>();
        var elements = new List<NSObject>();
        var order = nodes.Select(node => node.Id).ToArray();
        var structureChanged = !_semanticOrder.SequenceEqual(order);
        var layoutChanged = structureChanged;
        foreach (var node in nodes)
        {
            live.Add(node.Id);
            if (!_semanticElements.TryGetValue(node.Id, out var element))
                _semanticElements.Add(node.Id, element = node.ValueState.HasValue || node.RangeState.HasValue || node.HasSelection || node.SelectionOwnerId > 0 || node.ExpansionState.HasValue || node.Role==DrawingSemanticRole.ScrollViewer ? new SemanticPatternElement(this, node.Id) : node.Role switch
                {
                    DrawingSemanticRole.Button or DrawingSemanticRole.ToggleButton or DrawingSemanticRole.CheckBox or DrawingSemanticRole.RadioButton or DrawingSemanticRole.Cell or DrawingSemanticRole.ColumnHeader => new SemanticButtonElement(this, node.Id),
                    DrawingSemanticRole.TextBox => new SemanticTextElement(this, node.Id),
                    _ => new SemanticElement()
                });
            elements.Add(element);
            if (element is SemanticTextElement textElement) textElement.RefreshText();
            if (_semanticNodes.TryGetValue(node.Id, out var previousNode) && previousNode.Equals(node)) continue;
            if (previousNode.ValueState is { } previousValue && node.ValueState is { } scalar && previousValue.Value != scalar.Value && _view.Window is not null)
                NSAccessibility.PostNotification(element, NSAccessibilityElement.ValueChangedNotification);
            // Preserve AppKit's generic accessibility refresh for observable node changes,
            // while avoiding notifications for visual-only hover/paint invalidations.
            layoutChanged = true;
            _semanticNodes[node.Id] = node;
            element.AccessibilityRole = node.Role switch
            {
                DrawingSemanticRole.Group => NSAccessibilityRoles.GroupRole,
                DrawingSemanticRole.Slider => NSAccessibilityRoles.SliderRole, DrawingSemanticRole.ScrollBar => NSAccessibilityRoles.ScrollBarRole,
                DrawingSemanticRole.ProgressBar => NSAccessibilityRoles.ProgressIndicatorRole, DrawingSemanticRole.SpinButton => NSAccessibilityRoles.IncrementorRole,
                DrawingSemanticRole.List => NSAccessibilityRoles.ListRole, DrawingSemanticRole.ListItem => NSAccessibilityRoles.RowRole,
                DrawingSemanticRole.ComboBox => NSAccessibilityRoles.ComboBoxRole, DrawingSemanticRole.ScrollViewer => NSAccessibilityRoles.ScrollAreaRole,
                DrawingSemanticRole.Tree => NSAccessibilityRoles.OutlineRole, DrawingSemanticRole.TreeItem => NSAccessibilityRoles.RowRole,
                DrawingSemanticRole.Tab => NSAccessibilityRoles.TabGroupRole, DrawingSemanticRole.TabItem => NSAccessibilityRoles.RadioButtonRole,
                DrawingSemanticRole.Expander => NSAccessibilityRoles.DisclosureTriangleRole,
                DrawingSemanticRole.Image => NSAccessibilityRoles.ImageRole,
                DrawingSemanticRole.TextBox => element.AccessibilityRole ?? NSAccessibilityRoles.TextFieldRole,
                DrawingSemanticRole.CheckBox or DrawingSemanticRole.ToggleButton => NSAccessibilityRoles.CheckBoxRole,
                DrawingSemanticRole.RadioButton => NSAccessibilityRoles.RadioButtonRole,
                DrawingSemanticRole.DataGrid => NSAccessibilityRoles.TableRole,
                DrawingSemanticRole.TreeGrid => NSAccessibilityRoles.OutlineRole,
                DrawingSemanticRole.Row => NSAccessibilityRoles.RowRole,
                DrawingSemanticRole.Cell => NSAccessibilityRoles.CellRole,
                DrawingSemanticRole.ColumnHeader => NSAccessibilityRoles.ButtonRole,
                _ => NSAccessibilityRoles.ButtonRole
            };
            element.AccessibilityLabel = node.Name;
            // Standard AutomationProperties: help, identifier, role description (item type), required, labelled-by title element.
            var automation = node.Automation;
            element.AccessibilityHelp = automation?.HelpText;
            element.AccessibilityIdentifier = automation?.AutomationId ?? string.Empty;
            element.AccessibilityRoleDescription = automation?.ItemType ?? (automation is { HeadingLevel: > 0 } ? "heading" : null);
            element.AccessibilityRequired = automation?.IsRequiredForForm == true;
            element.AccessibilityTitleUIElement = automation is { LabeledById: > 0 } && _semanticElements.TryGetValue(automation.LabeledById, out var title) ? title : null;
            var value = node.Role == DrawingSemanticRole.TextBox &&
                _semantics.TryGetTextState(node.Id, out var text) ? text.Text : node.IsCheckable ?
                    (node.IsChecked is null ? "2" : node.IsChecked == true ? "1" : "0") : null;
            if (element is not SemanticPatternElement && node.Role != DrawingSemanticRole.TextBox && element.AccessibilityValue?.ToString() != value)
                element.AccessibilityValue = node.IsCheckable ? new NSNumber(node.IsChecked is null ? 2 : node.IsChecked == true ? 1 : 0) : null;
            element.AccessibilityEnabled = node.IsEnabled;
            if (element is not SemanticPatternElement) element.AccessibilitySelected = node.IsSelected;
            element.AccessibilityFrameInParentSpace = new CGRect(node.Bounds.X, node.Bounds.Y,
                node.Bounds.Width, node.Bounds.Height);
            element.AccessibilityParent = node.ParentId > 0 && _semanticElements.TryGetValue(node.ParentId, out var parentElement) ? parentElement : _view;
        }
        if (structureChanged)
        {
            var children = nodes.GroupBy(node => node.ParentId).ToDictionary(group => group.Key, group => group.Select(node => (NSObject)_semanticElements[node.Id]).ToArray());
            foreach (var node in nodes)
            {
                var element = _semanticElements[node.Id];
                element.AccessibilityParent = node.ParentId > 0 ? _semanticElements[node.ParentId] : _view;
                element.AccessibilityChildren = children.TryGetValue(node.Id, out var descendants) ? descendants : Array.Empty<NSObject>();
            }
            _view.AccessibilityChildren = children.TryGetValue(0, out var roots) ? roots : Array.Empty<NSObject>();
        }
        _semanticOrder = order;
        foreach (var id in _semanticElements.Keys.Where(id => !live.Contains(id)).ToArray())
        { _semanticElements[id].Dispose(); _semanticElements.Remove(id); _semanticNodes.Remove(id); }
        if (layoutChanged && _view.Window is not null)
            NSAccessibility.PostNotification(_view, NSAccessibilityElement.LayoutChangedNotification);
    }
    // The SDK binding does not expose this AppKit notification constant.
    private static readonly NSString OcclusionChanged = new("NSWindowDidChangeOcclusionStateNotification");
    private sealed class SurfaceView : NSView
    {
        private WeakReference<MacOSRenderSurfaceHost>? _owner;
        internal MacOSRenderSurfaceHost? Owner
        {
            get => _owner is { } reference && reference.TryGetTarget(out var host) ? host : null;
            set => _owner = value is null ? null : new(value);
        }
        public override void ResetCursorRects()
        {
            base.ResetCursorRects();
            if (Owner is { } owner) AddCursorRect(Bounds, owner._cursor);
        }
        public override bool IsFlipped => true;
        public override bool IsOpaque => false;
        public override bool AcceptsFirstResponder() => Owner?._inputFocusable == true;
        // Native drawing popups use NSPanel. AppKit otherwise consumes the first
        // mouse-down only to activate that panel, so drawn buttons need two clicks.
        public override bool AcceptsFirstMouse(NSEvent? e) => Window is NSPanel
            ? Owner?._inputEnabled == true : base.AcceptsFirstMouse(e);
        private NSTrackingArea? _trackingArea;
        public override void UpdateTrackingAreas()
        {
            base.UpdateTrackingAreas();
            if (_trackingArea is not null) RemoveTrackingArea(_trackingArea);
            _trackingArea = new NSTrackingArea(Bounds,
                NSTrackingAreaOptions.MouseEnteredAndExited | NSTrackingAreaOptions.MouseMoved |
                NSTrackingAreaOptions.ActiveAlways | NSTrackingAreaOptions.InVisibleRect, this, null);
            AddTrackingArea(_trackingArea);
        }
        public override void MouseDown(NSEvent e) { base.MouseDown(e); Owner?.RouteMouse(e, PointerPhase.Pressed); }
        public override void RightMouseDown(NSEvent e) { base.RightMouseDown(e); Owner?.RouteMouse(e, PointerPhase.Pressed, MouseButton.Right); }
        public override void MouseUp(NSEvent e) { base.MouseUp(e); Owner?.RouteMouse(e, PointerPhase.Released); }
        public override void RightMouseUp(NSEvent e) { base.RightMouseUp(e); Owner?.RouteMouse(e, PointerPhase.Released, MouseButton.Right); }
        public override void RightMouseDragged(NSEvent e) { base.RightMouseDragged(e); Owner?.RouteMouse(e, PointerPhase.Moved); }
        public override void MouseMoved(NSEvent e) { base.MouseMoved(e); Owner?.RouteMouse(e, PointerPhase.Moved); }
        public override void MouseDragged(NSEvent e) { base.MouseDragged(e); Owner?.RouteMouse(e, PointerPhase.Moved); }
        public override void MouseEntered(NSEvent e) { base.MouseEntered(e); Owner?.RouteMouse(e, PointerPhase.Entered); }
        public override void MouseExited(NSEvent e) { base.MouseExited(e); Owner?.RouteMouse(e, PointerPhase.Exited); }
        public override void ScrollWheel(NSEvent e) { base.ScrollWheel(e); Owner?.RouteMouse(e, PointerPhase.WheelChanged); }
        // Native touchpad gestures (magnification is relative, rotation in degrees counter-clockwise, swipe direction).
        public override void MagnifyWithEvent(NSEvent e) { base.MagnifyWithEvent(e); Owner?.RouteTouchPad(e, TouchPadGestureKind.Magnify, e.Magnification, 0); }
        public override void RotateWithEvent(NSEvent e) { base.RotateWithEvent(e); Owner?.RouteTouchPad(e, TouchPadGestureKind.Rotate, e.Rotation, 0); }
        public override void SwipeWithEvent(NSEvent e) { base.SwipeWithEvent(e); Owner?.RouteTouchPad(e, TouchPadGestureKind.Swipe, e.DeltaX, e.DeltaY); }
        public override void ViewWillMoveToWindow(NSWindow? newWindow)
        {
            DrawingSessionCleanup.Run(() =>
            {
                // AppKit can detach this view while releasing the already-collected window.
                if (Owner is { } owner && Window != newWindow)
                    DrawingSessionCleanup.Run(owner.LoseSurface, () => owner._closing = false);
            }, () => base.ViewWillMoveToWindow(newWindow));
        }
        public override void ViewDidMoveToWindow() { base.ViewDidMoveToWindow(); Owner?.GainSurface(); }
        public override void Layout() { base.Layout(); Owner?.RefreshState(); }
        public override void ViewDidHide() { base.ViewDidHide(); Owner?.RefreshState(); }
        public override void ViewDidUnhide() { base.ViewDidUnhide(); Owner?.RefreshState(); }
    }

    private readonly SurfaceView _view;
    private readonly CALayer _container;
    private readonly CALayer? _drawingLayer;
    private readonly AppleFrameBufferPool _frameBuffers = new();
    private readonly AppleFrameBufferPool _rasterFrameBuffers = new();
    private readonly MacOSBitmapDamage? _bitmapDamage;
    private readonly MacOSBitmapTiles? _bitmapTiles;
    IFontCoverage IFontCoverageSource.FontCoverage => AppleTextLayout.Coverage;
    private readonly AppleTextLayout.SurfaceOwner _layoutOwner;
    private readonly DrawingRasterEffectCache _effectCache = new();
    public DrawingRasterEffectStatistics EffectStatistics => _effectCache.Statistics;
    private MacOSDrawingSession? _drawingSession;
    private bool _drawing;
    private readonly List<NSObject> _notifications = new();
    private CVDisplayLink? _legacyLink;
    private LegacyFrameRequest? _legacyRequest;
    private sealed class LegacyFrameRequest { internal int Posted; }
    private CADisplayLink? _displayLink;
    private DisplayFrameReceiver? _displayReceiver;
    // The main run loop retains a parked link. It must not keep a detached window alive.
    private sealed class DisplayFrameReceiver(MacOSRenderSurfaceHost owner) : NSObject
    {
        private readonly WeakReference<MacOSRenderSurfaceHost> _owner = new(owner);
        [Export("mxuiDisplayFrame:")]
        public void DisplayFrame(CADisplayLink link)
        {
            if (_owner.TryGetTarget(out var host)) host.OnDisplayFrame(link);
            else link.Invalidate();
        }
    }
    private bool _available, _visible, _disposed, _closing;
    private IView? _inputView;
    private IPointerTarget? _inputTarget;
    private TextBinding? _textBinding;
    private bool _transferringTextFocus;
    private bool _inputEnabled, _inputFocusable;
    private int _mouseButtons;
    private MouseButton _leftButton;
    private long _generation;
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; }
    public bool IsAvailable => !_disposed && _available;
    public bool IsVisible => !_disposed && _visible;
    public RenderSurfaceInfo Info { get; private set; } = new(Size.Zero, 0, 0, 1, 0);
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;
    private event EventHandler<RenderSurfaceExposeEventArgs>? Exposed;
    event EventHandler<RenderSurfaceExposeEventArgs>? IRenderSurfaceExposeHost.Exposed
    { add => Exposed += value; remove => Exposed -= value; }

    CALayer IMacOSLayerFeature.ContainerLayer
    {
        get
        {
            CheckThread();
            if (_disposed) throw new ObjectDisposedException(nameof(MacOSRenderSurfaceHost));
            return _container;
        }
    }

    public MacOSRenderSurfaceHost() : this(false) { }

    /// <summary>Opt in to software CoreGraphics bitmap snapshots. No GPU device is selected.</summary>
    public MacOSRenderSurfaceHost(bool enableDrawing) : this(enableDrawing, enablePartialRepaint: false) { }

    internal MacOSRenderSurfaceHost(bool enableDrawing, bool enablePartialRepaint)
    {
        if (enableDrawing && enablePartialRepaint)
        {
            _bitmapDamage = new();
            _bitmapTiles = new();
        }
        _layoutOwner = new(() => _disposed ? null : Info);
        _semantics = new DrawingSemanticBridge(UpdateSemantics, true, text =>
        {
            if (!_disposed && _view is { Window: not null })
            {
                using var message = new Foundation.NSString(text);
                using var priority = Foundation.NSNumber.FromInt32((int)NSAccessibilityPriorityLevel.Low);
                using var info = Foundation.NSDictionary.FromObjectsAndKeys(new Foundation.NSObject[] { message, priority },
                    new Foundation.NSObject[] { NSAccessibilityNotificationUserInfoKeys.AnnouncementKey, NSAccessibilityNotificationUserInfoKeys.PriorityKey });
                NSAccessibility.PostNotification(_view, NSApplication.AnnouncementRequestedNotification, info);
            }
        });
        try
        {
            CheckThread();
            _view = new SurfaceView();
            _view.WantsLayer = true;
            _view.Layer!.Opaque = false;
            _container = new CALayer { Opaque = false };
            _view.Layer!.AddSublayer(_container);
            if (enableDrawing)
            {
                _drawingLayer = new CALayer { Opaque = false };
                _container.AddSublayer(_drawingLayer);
            }
            _view.Owner = this;
            PlatformView = new PlatformView<NSView>(_view, _view.Handle.Handle, Dispose);
            Watch(NSWindow.DidChangeBackingPropertiesNotification);
            Watch(NSWindow.DidChangeScreenNotification);
            Watch(OcclusionChanged);
            Watch(NSWindow.DidMiniaturizeNotification);
            Watch(NSWindow.DidDeminiaturizeNotification);
            Watch(NSWindow.DidUpdateNotification);
            Watch(NSWindow.WillCloseNotification);
        }
        catch (Exception error)
        {
            // Construction has not exposed this host: suppress detach notifications during rollback.
            StateChanged = null; Frame = null;
            _available = _visible = false;
            DrawingSessionCleanup.Rollback(error, Dispose);
            throw;
        }
    }

    private void Watch(NSString name)
    {
        var center = NSNotificationCenter.DefaultCenter;
        var reference = new WeakReference<MacOSRenderSurfaceHost>(this);
        NSObject? token = null;
        token = center.AddObserver(name, notification =>
        {
            if (reference.TryGetTarget(out var host))
            {
                host.OnWindowNotification(notification);
                return;
            }
            if (token is { } retired)
            {
                token = null;
                center.RemoveObserver(retired);
                retired.Dispose();
            }
        });
        var registered = token;
        try { _notifications.Add(registered); }
        catch (Exception error)
        {
            DrawingSessionCleanup.Rollback(error,
                () => center.RemoveObserver(registered), registered.Dispose);
            throw;
        }
    }

    private void OnWindowNotification(NSNotification notification)
    {
        if (notification.Object is not NSWindow window || window != _view.Window) return;
        if (notification.Name == NSWindow.WillCloseNotification)
        {
            _closing = true;
            _textBinding?.SuspendCallbacks();
            LoseSurface();
            return;
        }
        if (notification.Name == NSWindow.DidChangeScreenNotification && _displayLink is { } current)
        {
            var requested = !current.Paused;
            CancelFrame();
            RefreshState();
            if (requested) RequestFrame();
            return;
        }
        // A retained closed NSWindow may be ordered front again without reparenting its views.
        if (_closing && window.IsVisible && !window.IsMiniaturized &&
            notification.Name == OcclusionChanged &&
            (window.OcclusionState & NSWindowOcclusionState.Visible) != 0)
        {
            _closing = false;
            GainSurface();
        }
        RefreshState();
    }

    private SharedSurfaceCompositionFeature? _compositionFeature;
    private AppleIndependentComposition? _independentComposition;
    TextLayout IRenderSurfaceTextLayoutFeature.CreateTextLayout(TextLayoutRequest request)
    {
        CheckThread();
        var generation = Info.Generation;
        TextLayout Shape(TextLayoutRequest value) => AppleTextLayout.Create(value, _layoutOwner, generation);
        return AdvancedTextLayout.RequiresComposition(request)
            ? AdvancedTextLayout.CreateFromShaper(Shape, request) : Shape(request);
    }

    public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
    {
        if ((typeof(TFeature) == typeof(IRenderSurfaceTextLayoutFeature) ||
            typeof(TFeature) == typeof(IRenderSurfacePreShowTextLayoutFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTransientPreShowTextLayoutFeature)) &&
            (_disposed || _disposing || _drawingLayer is null)) return null;
        if (typeof(TFeature) == typeof(IRenderSurfaceDamageFeature) || typeof(TFeature) == typeof(IRenderSurfaceRegionDamageFeature))
            return _bitmapDamage as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfacePresentedTextInputFeature)) return PresentedTextInputFeature.ForHost(this) as TFeature;
        if (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.AtomicScenePresentation))
            return MicroSugar.Mxui.Rendering.Composition.AtomicScenePresentation.Instance as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionTreeFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionContentFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfacePresentationObserverFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentScrollFeature) || typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionActivationFeature))))))
        {
            CheckThread();
            if (_disposed || _disposing || _drawingLayer is null) return null;
            return (_independentComposition ??= new(this, _container,
                (info, publish) => new MacOSDrawingSession(info, _layoutOwner, publish, () => { }),
                action => _view.BeginInvokeOnMainThread(action))) as TFeature;
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceCompositionFeature))
        {
            CheckThread();
            if (_disposed || !(_drawingLayer is not null)) return null;
            return (TFeature)(object)(_compositionFeature ??= new(this, "macOS CoreGraphics / retained replay"));
        }
        CheckThread();
        if (_disposed) return null;
        if (typeof(TFeature) == typeof(IRenderSurfaceInputFeature))
            return (TFeature)(object)(IRenderSurfaceInputFeature)this;
        if ((typeof(TFeature) == typeof(IDrawingSurfaceFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceRasterFrameFeature)) && _drawingLayer is null)
            return null;
        if (typeof(TFeature) == typeof(IRenderSurfaceNativeOverlayFeature))
        {
            CheckThread();
            return _disposing ? null : (TFeature)(object)(_nativeOverlay ??= new MacOSNativeOverlay(_view));
        }
        return this as TFeature;
    }
    private MacOSNativeOverlay? _nativeOverlay;

    public IDisposable BindInput(IView view, IPointerTarget target)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(MacOSRenderSurfaceHost));
        if (view is null) throw new ArgumentNullException(nameof(view));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (_inputTarget is not null) throw new InvalidOperationException("Input already bound.");
        _inputView = view;
        _inputTarget = target;
        return new InputLease(this, target);
    }

    public void SetInputEnabled(bool enabled, bool focusable)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(MacOSRenderSurfaceHost));
        if (!enabled) { ReleasePointer(); _textBinding?.SetCaretBounds(null); }
        _inputEnabled = enabled;
        _inputFocusable = enabled && focusable;
    }

    public bool RequestFocus()
    {
        CheckThread();
        if (_disposed || !_inputFocusable || _view.Window is not { } window) return false;
        var target = _textBinding?.CaretActive == true ? (NSResponder)_textBinding.Proxy : _view;
        if (!window.MakeFirstResponder(target)) return false;
        _inputView?.OnGotFocus(EventArgs.Empty);
        return true;
    }

    // Standard InputMethod.IsInputMethodEnabled: the text proxy's input context only offers Roman input sources while it is off.
    private bool _inputMethodEnabled = true;
    public void SetInputMethodEnabled(bool enabled)
    {
        if (_inputMethodEnabled == enabled) return;
        _inputMethodEnabled = enabled; ApplyInputSources();
    }
    private void ApplyInputSources()
    {
        if (_textBinding?.Proxy.InputContext is not { } context) return;
        context.AllowedInputSourceLocales = _inputMethodEnabled ? null! : new[] { "NSAllRomanInputSourcesLocaleIdentifier" };
    }

    public IDisposable BindTextInput(Action<TextInputEventArgs> committed,
        Action<TextCompositionEventArgs> composing)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(MacOSRenderSurfaceHost));
        ArgumentNullException.ThrowIfNull(committed);
        ArgumentNullException.ThrowIfNull(composing);
        if (_textBinding is not null) throw new InvalidOperationException("Text input already bound.");
        return _textBinding = new TextBinding(this, committed, composing);
    }

    public void SetCaretBounds(Rect? bounds)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(MacOSRenderSurfaceHost));
        _textBinding?.SetCaretBounds(bounds);
    }

    private sealed class TextBinding : IDisposable
    {
        private readonly MacOSRenderSurfaceHost _owner;
        private readonly Action<TextInputEventArgs> _committed;
        private readonly Action<TextCompositionEventArgs> _composing;
        private IDisposable? _ended;
        private bool _disposed, _suppress;
        internal TextProxy Proxy { get; }
        internal bool CaretActive { get; private set; }

        internal TextBinding(MacOSRenderSurfaceHost owner, Action<TextInputEventArgs> committed,
            Action<TextCompositionEventArgs> composing)
        {
            _owner = owner; _committed = committed; _composing = composing;
            Proxy = new TextProxy
            {
                Frame = new CGRect(0, 0, 1, 1), AlphaValue = 0.01f,
                TextColor = NSColor.Clear, InsertionPointColor = NSColor.Clear,
                DrawsBackground = false, Editable = true, Selectable = true
            };
            owner._view.AddSubview(Proxy);
            ResumeCallbacks();
        }

        internal void ResumeCallbacks()
        {
            if (_disposed || _ended is not null) return;
            var weak = new WeakReference<TextBinding>(this);
            Proxy.Changed = () => { if (weak.TryGetTarget(out var binding)) binding.Changed(); };
            _ended = WeakViewNotification.Observe(NSText.DidEndEditingNotification,
                this, static (binding, _) => binding.EndEditing(), Proxy);
        }

        private void EndEditing()
        {
            _composing(new TextCompositionEventArgs(string.Empty));
            if (_owner._transferringTextFocus || _disposed || _owner._disposed) return;
            // AppKit ends text editing before delivering a click to SurfaceView.
            // Verify the settled responder so this internal handoff cannot close
            // scene popups or cancel the click's logical input session.
            _owner._view.BeginInvokeOnMainThread(() =>
            {
                if (_disposed || _owner._disposed || !ReferenceEquals(_owner._textBinding, this)) return;
                var window = _owner._view.Window;
                if (window?.IsKeyWindow == true &&
                    (window.FirstResponder == _owner._view || window.FirstResponder == Proxy)) return;
                _owner._inputView?.OnLostFocus(EventArgs.Empty);
            });
        }

        internal void SuspendCallbacks()
        {
            Proxy.Changed = null;
            _ended?.Dispose();
            _ended = null;
        }

        private void Changed()
        {
            if (_suppress || _disposed) return;
            var value = Proxy.Value ?? string.Empty;
            if (Proxy.HasMarkedText)
            { _composing(new TextCompositionEventArgs(value)); return; }
            _composing(new TextCompositionEventArgs(string.Empty));
            if (value.Length == 0) return;
            _suppress = true;
            try { Proxy.Value = string.Empty; }
            finally { _suppress = false; }
            _committed(new TextInputEventArgs(value));
        }

        internal void SetCaretBounds(Rect? bounds)
        {
            if (bounds is Rect rect && (!double.IsFinite(rect.X) || !double.IsFinite(rect.Y) ||
                !double.IsFinite(rect.Width) || !double.IsFinite(rect.Height) ||
                rect.Width < 0 || rect.Height < 0))
                throw new ArgumentOutOfRangeException(nameof(bounds));
            CaretActive = bounds is not null;
            if (bounds is Rect caret)
            {
                Proxy.Frame = new CGRect(caret.X, caret.Y, Math.Max(1, caret.Width), Math.Max(1, caret.Height));
                if (_owner._view.Window is { } window && window.FirstResponder == _owner._view)
                    window.MakeFirstResponder(Proxy);
                _owner.ApplyInputSources();
            }
            else if (_owner._view.Window is { } window && window.FirstResponder == Proxy)
            {
                _owner._transferringTextFocus = true;
                try { window.MakeFirstResponder(_owner._view); }
                finally { _owner._transferringTextFocus = false; }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            CheckThread();
            _disposed = true;
            SuspendCallbacks();
            Proxy.RemoveFromSuperview(); Proxy.Dispose();
            _owner._textBinding = null;
        }
    }

    public void ReleasePointer()
    {
        CheckThread();
        if (_mouseButtons == 0) return;
        _mouseButtons = 0;
        _inputTarget?.OnPointerCancelled(new PointerEventArgs(PointerPhase.Cancelled, PointerDeviceType.Mouse) { PointerId = 0 });
    }

    private void RouteTouchPad(NSEvent e, TouchPadGestureKind kind, double deltaX, double deltaY)
    {
        if (_disposed || !_inputEnabled || _inputTarget is not ITouchPadGestureTarget target || double.IsNaN(deltaX) || double.IsNaN(deltaY)) return;
        var point = _view.ConvertPointFromView(e.LocationInWindow, null);
        target.OnTouchPadGesture(new TouchPadGestureEventArgs(kind, deltaX, deltaY)
        {
            X = point.X, Y = point.Y,
            Modifiers =
                ((e.ModifierFlags & NSEventModifierMask.ControlKeyMask) != 0 ? ModifierKeys.Ctrl : ModifierKeys.None) |
                ((e.ModifierFlags & NSEventModifierMask.ShiftKeyMask) != 0 ? ModifierKeys.Shift : ModifierKeys.None) |
                ((e.ModifierFlags & NSEventModifierMask.AlternateKeyMask) != 0 ? ModifierKeys.Alt : ModifierKeys.None) |
                ((e.ModifierFlags & NSEventModifierMask.CommandKeyMask) != 0 ? ModifierKeys.Cmd : ModifierKeys.None)
        });
    }
    private void RouteMouse(NSEvent e, PointerPhase phase, MouseButton button = MouseButton.Left)
    {
        if (_disposed || !_inputEnabled || _inputTarget is not { } target) return;
        if ((phase is PointerPhase.Pressed or PointerPhase.Released) && e.ButtonNumber == 0)
        {
            if (phase == PointerPhase.Pressed)
                _leftButton = (e.ModifierFlags & NSEventModifierMask.ControlKeyMask) != 0 ? MouseButton.Right : MouseButton.Left;
            button = _leftButton;
        }
        var mask = 1 << (int)button;
        if (phase == PointerPhase.Pressed)
        {
            if ((_mouseButtons & mask) != 0) return;
            _mouseButtons |= mask;
            if (button == MouseButton.Left && _inputFocusable) RequestFocus();
        }
        else if (phase == PointerPhase.Released)
        {
            if ((_mouseButtons & mask) == 0) return;
            _mouseButtons &= ~mask;
        }
        var point = _view.ConvertPointFromView(e.LocationInWindow, null);
        var args = new PointerEventArgs(phase, PointerDeviceType.Mouse)
        {
            PointerId = 0, X = point.X, Y = point.Y,
            Button = phase is PointerPhase.Pressed or PointerPhase.Released ? button : MouseButton.None,
            IsPreciseWheel = phase == PointerPhase.WheelChanged && e.HasPreciseScrollingDeltas,
            DeltaX = phase == PointerPhase.WheelChanged ? AppleWheel.MacDelta(e.ScrollingDeltaX, e.HasPreciseScrollingDeltas) : null,
            DeltaY = phase == PointerPhase.WheelChanged ? AppleWheel.MacDelta(e.ScrollingDeltaY, e.HasPreciseScrollingDeltas) : null,
            Modifiers =
                ((e.ModifierFlags & NSEventModifierMask.ControlKeyMask) != 0 ? ModifierKeys.Ctrl : ModifierKeys.None) |
                ((e.ModifierFlags & NSEventModifierMask.ShiftKeyMask) != 0 ? ModifierKeys.Shift : ModifierKeys.None) |
                ((e.ModifierFlags & NSEventModifierMask.AlternateKeyMask) != 0 ? ModifierKeys.Alt : ModifierKeys.None) |
                ((e.ModifierFlags & NSEventModifierMask.CommandKeyMask) != 0 ? ModifierKeys.Cmd : ModifierKeys.None),
            Timestamp = e.Timestamp * 1000.0, NativeEvent = e, ReleaseNativeCapture = ReleasePointer
        };
        try
        {
            switch (phase)
            {
                case PointerPhase.Pressed: target.OnPointerPressed(args); break;
                case PointerPhase.Released: target.OnPointerReleased(args); break;
                case PointerPhase.Moved: target.OnPointerMoved(args); break;
                case PointerPhase.Entered: target.OnPointerEntered(args); break;
                case PointerPhase.Exited: target.OnPointerExited(args); break;
                case PointerPhase.WheelChanged: target.OnPointerWheelChanged(args); break;
            }
        }
        catch
        {
            ReleasePointer();
            throw;
        }
    }

    private void UnbindInput(IPointerTarget? target)
    {
        if (target is null || !ReferenceEquals(_inputTarget, target)) return;
        DrawingSessionCleanup.Run(ReleasePointer, () =>
        {
            var view = _inputView;
            _inputView = null;
            _inputTarget = null;
            _inputEnabled = _inputFocusable = false;
            view?.OnLostFocus(EventArgs.Empty);
        });
    }

    private sealed class InputLease(MacOSRenderSurfaceHost owner, IPointerTarget target) : IDisposable
    {
        private MacOSRenderSurfaceHost? _owner = owner;
        public void Dispose()
        {
            var host = _owner;
            if (host is null) return;
            CheckThread();
            _owner = null;
            host.UnbindInput(target);
        }
    }

    public IDrawingSession BeginDraw()
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(MacOSRenderSurfaceHost));
        if (_drawingLayer is null) throw new NotSupportedException("Software drawing was not enabled for this host.");
        if (!_drawing || !IsAvailable) throw new InvalidOperationException("BeginDraw is only valid inside Render.");
        if (_drawingSession != null) throw new InvalidOperationException("Nested drawing sessions are not supported.");
        var info = Info;
        var (previousPixels, damage, damageRegions) = _bitmapDamage?.Acquire(info) ?? default;
        var drawing = _drawingSession = new MacOSDrawingSession(info, _layoutOwner, image =>
        {
            if (!IsAvailable || !ReferenceEquals(info, Info)) throw new InvalidOperationException("Surface changed during drawing.");
            using (RenderPerformanceDiagnostics.Begin("macOS.Software.LayerSubmit", nameof(MacOSRenderSurfaceHost)))
            {
                CATransaction.Begin();
                DrawingSessionCleanup.Run(() =>
                {
                    CATransaction.DisableActions = true;
                    // Bitmap commands already use top-left coordinates. Do not change the
                    // existing AppKit/container geometry orientation a second time.
                    _drawingLayer.Frame = new CGRect(0, 0, info.LogicalSize.Width, info.LogicalSize.Height);
                    _drawingLayer.ContentsScale = (nfloat)info.ScaleX;
                    using (RenderPerformanceDiagnostics.Begin("macOS.Software.LayerContents", nameof(MacOSRenderSurfaceHost)))
                    {
                        if (_bitmapTiles is { } tiles && _drawingSession is { RepaintBounds: Rect repair } frame)
                            tiles.Publish(_drawingLayer, info, frame.FramePixels, repair, frame.RepaintRegions, _view.IsFlipped,
                                previousPixels);
                        else
                        {
                            _bitmapTiles?.Clear();
                            _drawingLayer.Contents = image;
                        }
                    }
                }, static () =>
                {
                    using (RenderPerformanceDiagnostics.Begin("macOS.Software.LayerCommit", nameof(MacOSRenderSurfaceHost)))
                        CATransaction.Commit();
                });
            }
            if (_bitmapDamage is { } bitmap && _drawingSession is { } session)
                bitmap.Presented(info, image, session.FramePixels);
        }, () => _drawingSession = null, _effectCache, _imageCache, _frameBuffers, previousPixels, damage, damageRegions);
        if (_bitmapDamage is not null && RenderPerformanceDiagnostics.IsEnabled)
        {
            RenderPerformanceDiagnostics.Count("macOS.Software.Repaint", drawing.RepaintBounds is { } repaint
                ? FormattableString.Invariant($"{repaint.X},{repaint.Y},{repaint.Width},{repaint.Height}") : "full");
            if (damageRegions is not null && drawing.RepaintBounds == damage)
                foreach (var region in damageRegions)
                    RenderPerformanceDiagnostics.Count("macOS.Software.RepaintRegion",
                        FormattableString.Invariant($"{region.X},{region.Y},{region.Width},{region.Height}"));
        }
        return drawing;
    }

    RasterFrameChannelOrder IRenderSurfaceRasterFrameFeature.ChannelOrder => RasterFrameChannelOrder.Rgba32;

    bool IRenderSurfaceRasterFrameFeature.TryPresentRasterFrame(
        RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        CheckThread();
        if (!ReferenceEquals(Info, info)) return false;
        using var drawing = (MacOSDrawingSession)BeginDraw();
        try
        {
            using var image = _rasterFrameBuffers.CopyRgbaFrame(info, pixels, rowBytes);
            drawing.DrawRasterFrame(image);
        }
        catch (Exception error)
        {
            DrawingSessionCleanup.Rollback(error, drawing.Abort);
            throw;
        }
        return true;
    }

    /// <summary>Publishes pending accessibility changes on the UI thread.</summary>
    public void FlushSemanticUpdates() => _semantics.FlushUpdates();

    public void SetFrame(Rect rect)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(MacOSRenderSurfaceHost));
        if (_drawing) throw new InvalidOperationException("AppKit layout cannot change during drawing.");
        _view.Frame = new CGRect(rect.X, rect.Y, Math.Max(0, rect.Width), Math.Max(0, rect.Height));
        RefreshState();
    }

    public void RequestFrame()
    {
        CheckThread();
        if (_disposed || _legacyRequest is not null || _displayLink is { Paused: false } || !IsAvailable || !IsVisible) return;
        DrawingFrameScheduling.Register(() =>
        {
            if (OperatingSystem.IsMacOSVersionAtLeast(14))
            {
                if (_displayLink is { } parked)
                {
                    parked.Paused = false;
                    return;
                }
                _displayReceiver = new DisplayFrameReceiver(this);
                _displayLink = _view.GetDisplayLink(_displayReceiver, new ObjCRuntime.Selector("mxuiDisplayFrame:"));
                _displayLink.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
            }
            else
            {
                _legacyLink ??= CreateLegacyDisplayLink();
                if (_view.Window?.Screen?.DeviceDescription["NSScreenNumber"] is NSNumber number)
                    CheckDisplayLink(_legacyLink.SetCurrentDisplay(number.Int32Value));
                _legacyRequest = new LegacyFrameRequest();
                CheckDisplayLink(_legacyLink.Start());
            }
        }, CancelFrame);
    }

    public void CancelFrame()
    {
        CheckThread();
        var displayLink = _displayLink; _displayLink = null;
        var receiver = _displayReceiver; _displayReceiver = null;
        if (displayLink is not null) DrawingSessionCleanup.Run(displayLink.Invalidate, displayLink.Dispose, () => receiver?.Dispose());
        Interlocked.Exchange(ref _legacyRequest, null);
        if (!OperatingSystem.IsMacOSVersionAtLeast(14) && _legacyLink is { IsRunning: true } legacy) legacy.Stop();
    }

    private void OnDisplayFrame(CADisplayLink link)
    {
        if (_disposed || !ReferenceEquals(link, _displayLink) || link.Paused) return;
        RefreshState();
        if (!ReferenceEquals(link, _displayLink)) return;
        var timestamp = TimeSpan.FromSeconds(link.Timestamp); var target = TimeSpan.FromSeconds(link.TargetTimestamp);
        var timing = new RenderSurfaceFrameEventArgs(timestamp, "apple-display-link", target >= timestamp ? target : null,
            useCallbackTimeForAnimation: true);
        // Consume the request before drawing. A nested RequestFrame can re-arm this same link.
        link.Paused = true;
        PresentFrame(timing);
    }
    private static void CheckDisplayLink(CVReturn result)
    { if (result != CVReturn.Success) throw new InvalidOperationException("CoreVideo display link failed: " + result); }
    [UnsupportedOSPlatform("macos14.0")]
    private CVDisplayLink CreateLegacyDisplayLink()
    {
        var link = new CVDisplayLink();
        try { CheckDisplayLink(link.SetOutputCallback(LegacyDisplayFrame)); return link; }
        catch { link.Dispose(); throw; }
    }
    private CVReturn LegacyDisplayFrame(CVDisplayLink link, ref CVTimeStamp now, ref CVTimeStamp output,
        CVOptionFlags flags, ref CVOptionFlags result)
    {
        // CoreVideo calls off the main thread. Only sample immutable time data and post;
        // never inspect the NSView, invoke drawing, or wait for the UI from this callback.
        var request = Volatile.Read(ref _legacyRequest);
        if (request is null || Interlocked.Exchange(ref request.Posted, 1) != 0) return CVReturn.Success;
        var timestamp = now.VideoTimeScale > 0 ? TimeSpan.FromSeconds((double)now.VideoTime / now.VideoTimeScale) : (TimeSpan?)null;
        var target = output.VideoTimeScale > 0 ? TimeSpan.FromSeconds((double)output.VideoTime / output.VideoTimeScale) : (TimeSpan?)null;
        var timing = timestamp is { } time ? new RenderSurfaceFrameEventArgs(time, "corevideo-video-time", target >= time ? target : null,
            useCallbackTimeForAnimation: true)
            : RenderSurfaceFrameEventArgs.MonotonicNow();
        try
        {
            _view.BeginInvokeOnMainThread(() =>
            {
                if (_disposed || !ReferenceEquals(request, _legacyRequest)) return;
                RefreshState(); if (!ReferenceEquals(request, _legacyRequest)) return;
                CancelFrame(); PresentFrame(timing);
            });
        }
        catch { /* AppKit may have ended; lifecycle cancellation retires the pending ticket. */ }
        return CVReturn.Success;
    }
    private void PresentFrame(RenderSurfaceFrameEventArgs timing)
    {
        if (!IsAvailable || !IsVisible || _drawing) return;
        // A display-link callback may run outside an implicit Core Animation transaction.
        // Keep the bitmap update and any retiring overlay in the same display commit.
        var compose = _independentComposition is not null;
        if (compose) CATransaction.Begin();
        try
        {
            _drawing = true;
            DrawingSessionCleanup.Run(
                () =>
                {
                    if (_bitmapDamage?.PrepareFrame(Info) is { } exposed) Exposed?.Invoke(this, exposed);
                    Frame?.Invoke(this, timing);
                },
                () => _drawingSession?.Dispose(),
                () => { _drawingSession = null; _bitmapDamage?.CompleteFrame(); _drawing = false; },
                _semantics.FlushUpdates);
        }
        finally { if (compose) CATransaction.Commit(); }
    }

    private void GainSurface()
    {
        if (_disposed || _available || _closing || _view.Window is null) return;
        _available = true;
        _generation++;
        _textBinding?.ResumeCallbacks();
        RefreshState();
    }

    private void LoseSurface()
    {
        if (_disposed || !_available) return;
        _available = _visible = false;
        DrawingSessionCleanup.Run(
            CancelFrame,
            () => _bitmapDamage?.Clear(),
            _frameBuffers.Clear,
            _rasterFrameBuffers.Clear,
            () => { _legacyLink?.Dispose(); _legacyLink = null; },
            _effectCache.Clear,
            // 表面失效 ≠ 宿主销毁：_imageCache 是宿主级 readonly 字段，GainSurface 不会重建它。
            // 用 Dispose 会让重挂后的任何 DrawingImage 绘制抛 ObjectDisposedException（与 iOS 对齐用 Clear）。
            _imageCache.Clear,
            ReleasePointer,
            () => StateChanged?.Invoke(this, EventArgs.Empty),
            () =>
            {
                if (_drawingLayer is null) return;
                CATransaction.Begin();
                DrawingSessionCleanup.Run(
                    () =>
                    {
                        CATransaction.DisableActions = true;
                        _bitmapTiles?.Clear();
                        _drawingLayer.Contents = null;
                    },
                    CATransaction.Commit);
            });
    }
    /// <summary>Refresh after external ancestor alpha changes or changes that do not trigger AppKit
    /// layout/visibility notifications. No background polling is retained while idle.</summary>
    public void RefreshState()
    {
        CheckThread();
        if (_disposed) return;
        var window = _view.Window;
        var visible = _available && !_closing && window is not null && window.IsVisible && !window.IsMiniaturized &&
            !_view.IsHiddenOrHasHiddenAncestor && (window.OcclusionState & NSWindowOcclusionState.Visible) != 0;
        for (NSView? node = _view; visible && node is not null; node = node.Superview)
            visible = node.AlphaValue > 0;
        var scale = (double)(window?.BackingScaleFactor ?? 1);
        if (!double.IsFinite(scale) || scale <= 0) scale = 1;
        var bounds = _view.Bounds;
        var width = Math.Max(0, (double)bounds.Width);
        var height = Math.Max(0, (double)bounds.Height);
        var px = checked((int)Math.Ceiling(width * scale));
        var py = checked((int)Math.Ceiling(height * scale));
        var changed = Info.LogicalSize.Width != width || Info.LogicalSize.Height != height ||
            Info.ScaleX != scale || Info.Generation != _generation;
        if (changed)
        {
            _bitmapDamage?.Clear();
            _frameBuffers.Clear();
            _rasterFrameBuffers.Clear();
            Info = new RenderSurfaceInfo(new Size(width, height), px, py, scale, _generation);
            CATransaction.Begin();
            try
            {
                CATransaction.DisableActions = true;
                _container.Frame = bounds;
                _container.ContentsScale = (nfloat)scale;
                // AppKit flips the view's backing layer. Do not flip this sublayer again.
            }
            finally { CATransaction.Commit(); }
        }
        var visibilityChanged = visible != _visible;
        _visible = visible;
        if (!visible) CancelFrame();
        if (changed || visibilityChanged) StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void CheckThread()
    {
        if (!NSThread.IsMain) throw new InvalidOperationException("Render host must be accessed on the AppKit main thread.");
    }

    private bool _disposing;

    public void Dispose()
    {
        CheckThread();
        if (_disposed || _disposing) return;
        if (_drawing) throw new InvalidOperationException("Apple host cannot be disposed during drawing.");
        _disposing = true;
        DrawingSessionCleanup.Run(
            () => _nativeOverlay?.Dispose(),
            _semantics.Dispose,
            () => _independentComposition?.Dispose(),
            _frameBuffers.Dispose,
            _rasterFrameBuffers.Dispose,
            LoseSurface,
            _effectCache.Clear,
            // 宿主级缓存的生命周期终点：LoseSurface 只 Clear（表面可恢复），Dispose 才不可逆。
            _imageCache.Dispose,
            () => _textBinding?.Dispose(),
            () => UnbindInput(_inputTarget),
            () => _disposed = true,
            CancelFrame,
            () => DrawingSessionCleanup.Run(_notifications.Select(token => (Action)(() =>
                DrawingSessionCleanup.Run(
                    () => NSNotificationCenter.DefaultCenter.RemoveObserver(token),
                    token.Dispose))).ToArray()),
            () => _notifications.Clear(),
            () => _view.Owner = null,
            () => { _legacyLink?.Dispose(); _legacyLink = null; },
            () => _drawingLayer?.RemoveFromSuperLayer(),
            () => _drawingLayer?.Dispose(),
            () => _container?.RemoveFromSuperLayer(),
            () => _container?.Dispose(),
            () => _view?.RemoveFromSuperview(),
            () => _view?.Dispose(),
            () => { StateChanged = null; Frame = null; Exposed = null; });
    }
}
