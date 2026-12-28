using MicroSugar.Mxui.Typography;
using CoreGraphics;
using Foundation;
using CoreAnimation;
using UIKit;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using System.Linq;

namespace MicroSugar.Mxui.iOS.Rendering;

/// <summary>UIKit layer host. Default mode does not allocate a device, drawable or swapchain;
/// optional software drawing publishes CoreGraphics bitmap snapshots to a dedicated sublayer.
/// All operations and callbacks must run on the main thread; dispose before UIKit shuts down.</summary>
public sealed partial class IOSRenderSurfaceHost : IRenderSurfaceHost, IFontCoverageSource, IRenderSurface, IIOSLayerFeature, IDrawingSurfaceFeature, IDetachedLayoutSource, IRenderSurfaceTransientPreShowTextLayoutFeature, IRenderSurfaceRasterFrameFeature,
    IRenderSurfaceInputFeature, IRenderSurfaceTextInputFeature, IRenderSurfaceSemanticFeature, IRenderSurfaceDamageHost, IRenderSurfaceFrameClockFeature, MicroSugar.Mxui.Input.ISoftKeyboardController
{
    public MicroSugar.Mxui.Input.SoftKeyboardCapabilities SoftKeyboardCapabilities => MicroSugar.Mxui.Input.SoftKeyboardCapabilities.Show | MicroSugar.Mxui.Input.SoftKeyboardCapabilities.HideKeepingFocus;
    public MicroSugar.Mxui.Input.SoftKeyboardResult SetSoftKeyboardVisible(bool visible)
    {
        if (_textBinding is not { CaretActive: true } binding) return MicroSugar.Mxui.Input.SoftKeyboardResult.NoFocusedEditor;
        return IOSSoftKeyboard.Request(binding.Document.IsFirstResponder ? binding.Document : binding.Proxy, visible);
    }
    public void ResetSoftKeyboardPolicy()
    { if (_textBinding is { } binding) { IOSSoftKeyboard.Reset(binding.Proxy); IOSSoftKeyboard.Reset(binding.Document); } }
    public string FrameClock => "UIKit display link";
    public bool IsDisplaySynchronized => true;
    public Exception? SynchronizationError => null;
    private sealed class TextProxy : UITextField
    {
        internal Action? DeleteAtEmpty;
        internal Action? MarkedTextEnded;
        public override void DeleteBackward()
        {
            if (MarkedTextRange is null && string.IsNullOrEmpty(Text))
            { DeleteAtEmpty?.Invoke(); return; }
            base.DeleteBackward();
        }
        public override void UnmarkText()
        {
            base.UnmarkText();
            // Unmarking is not guaranteed to raise a text-change notification. Defer until
            // UIKit has installed the candidate; Changed is idempotent if it already did.
            BeginInvokeOnMainThread(() => MarkedTextEnded?.Invoke());
        }
    }
    private class SemanticElement : UIAccessibilityElement
    {
        internal int SemanticId;
        public SemanticElement(IOSRenderSurfaceHost owner) : base(owner._view) { }
    }
    private sealed class SemanticButtonElement : SemanticElement
    {
        private readonly IOSRenderSurfaceHost _owner;
        private readonly int _id;
        public SemanticButtonElement(IOSRenderSurfaceHost owner, int id) : base(owner) { _owner = owner; _id = id; }
        [Export("accessibilityActivate")]
        public bool Activate() => _owner._semantics.Invoke(_id);
    }
    private sealed class SemanticTextElement : SemanticElement
    {
        private readonly IOSRenderSurfaceHost _owner;
        private readonly int _id;
        public SemanticTextElement(IOSRenderSurfaceHost owner, int id) : base(owner)
        {
            _owner = owner; _id = id;
            // These actions operate on the Core document, never on the transient IME proxy.
            AccessibilityCustomActions =
            [
                new UIAccessibilityCustomAction(Localization.ControlTextResources.GetForCurrentApplication("Text.SelectAll"),
                    (Func<UIAccessibilityCustomAction, bool>)(_ => SelectAll())),
                new UIAccessibilityCustomAction("Move Cursor Left",
                    (Func<UIAccessibilityCustomAction, bool>)(_ => MoveCaret(-1, false))),
                new UIAccessibilityCustomAction("Move Cursor Right",
                    (Func<UIAccessibilityCustomAction, bool>)(_ => MoveCaret(1, false))),
                new UIAccessibilityCustomAction("Extend Selection Left",
                    (Func<UIAccessibilityCustomAction, bool>)(_ => MoveCaret(-1, true))),
                new UIAccessibilityCustomAction("Extend Selection Right",
                    (Func<UIAccessibilityCustomAction, bool>)(_ => MoveCaret(1, true)))
            ];
        }
        private bool SelectAll()
        {
            if (!_owner._semantics.TryGetTextState(_id, out var state) || state.Text.Length == 0 ||
                state.Selection.Start == 0 && state.Selection.Length == state.Text.Length) return false;
            return _owner._semantics.SetSelection(_id, 0, state.Text.Length);
        }
        private bool MoveCaret(int direction, bool extend)
        {
            if (!_owner._semantics.TryGetTextState(_id, out var state)) return false;
            var anchor = state.Selection.Length == 0 ? state.Caret :
                state.Caret == state.Selection.Start ? state.Selection.End : state.Selection.Start;
            var navigation = new TextEditBuffer { Text = state.Text };
            navigation.Select(anchor, state.Caret);
            if (direction < 0) navigation.MoveLeft(extend);
            else navigation.MoveRight(extend);
            if (navigation.Caret == state.Caret && (extend || state.Selection.Length == 0)) return false;
            return _owner._semantics.SetSelection(_id, extend ? anchor : navigation.Caret,
                navigation.Caret);
        }
        [Export("accessibilityActivate")]
        public bool Activate()
        {
            if (!_owner._semantics.Focus(_id)) return false;
            _owner._textBinding?.SetActiveSemanticTextId(_id);
            return _owner.RequestFocus();
        }
        public override string? AccessibilityValue
        {
            get => _owner._semantics.TryGetTextState(_id, out var state) ? state.Text : null;
            set { if (value is not null) _owner._semantics.SetText(_id, value); }
        }
    }
    private readonly DrawingSemanticBridge _semantics;
    private readonly Dictionary<int, SemanticElement> _semanticElements = new();
    public void SetSemanticRoot(IDrawingContent? content)
    { CheckThread(); _semantics.SetRoot(content); }
    private readonly Dictionary<int, DrawingSemanticValueState> _semanticValues = new();
    private void UpdateSemantics()
    {
        if (_disposed) return;
        var focusedTextId = _semantics.FocusedTextId;
        if (IsAccessibilityActive)
        {
            var structureChanged = false;
            var valuesChanged = false;
            foreach (var node in _semantics.Snapshot()) {
                if (node.IsVirtual) continue;
                if (node.ValueState is { } scalar) {
                    valuesChanged |= _semanticValues.TryGetValue(node.Id, out var previous) && previous != scalar;
                    _semanticValues[node.Id] = scalar;
                }
                structureChanged |= !_semanticElements.ContainsKey(node.Id);
                GetSemanticElement(node.Id);
            }
            foreach (var id in _semanticElements.Keys.Where(id => !_semantics.TryGetNode(id, out var node) || node.IsVirtual).ToArray())
            { structureChanged = true; _semanticElements[id].Dispose(); _semanticElements.Remove(id); _semanticValues.Remove(id); }
            if (structureChanged || valuesChanged)
                UIAccessibility.PostNotification(UIAccessibilityPostNotification.LayoutChanged, null);
        }
        else if (_semanticElements.Count > 0)
        {
            foreach (var element in _semanticElements.Values) element.Dispose();
            _semanticElements.Clear();
            _semanticValues.Clear();
        }
        _textBinding?.SetActiveSemanticTextId(focusedTextId);
    }

    private SemanticElement? GetSemanticElement(int id)
    {
        if (_disposed || !_semantics.TryGetNode(id, out var node)) return null;
        if (!_semanticElements.TryGetValue(id, out var element))
        {
            element = node.Role is DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid ? new SemanticTableElement(this, id) :
                node.Role == DrawingSemanticRole.Cell && node.TableId > 0 ? new SemanticTableCellElement(this, id) : node.HasSelection || node.Role is DrawingSemanticRole.ScrollViewer or DrawingSemanticRole.Row or DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid or DrawingSemanticRole.TreeItem
                ? new SemanticContainerElement(this, id)
                : node.ValueState.HasValue || node.RangeState.HasValue || node.SelectionOwnerId > 0 || node.ExpansionState.HasValue
                    ? new SemanticPatternElement(this, id) : node.Role switch
                    {
                        DrawingSemanticRole.Button or DrawingSemanticRole.ToggleButton or DrawingSemanticRole.CheckBox or DrawingSemanticRole.RadioButton or DrawingSemanticRole.Cell or DrawingSemanticRole.ColumnHeader => new SemanticButtonElement(this, id),
                        DrawingSemanticRole.TextBox => new SemanticTextElement(this, id),
                        _ => new SemanticElement(this)
                    };
            element.SemanticId = id;
            _semanticElements.Add(id, element);
        }
        element.AccessibilityLabel = node.Name;
        element.IsAccessibilityElement = element is not SemanticContainerElement;
        element.AccessibilityTraits = (ulong)((node.Role switch
        {
            DrawingSemanticRole.Group => 0,
            DrawingSemanticRole.Image => UIAccessibilityTrait.Image,
            DrawingSemanticRole.TextBox or DrawingSemanticRole.DataGrid or DrawingSemanticRole.TreeGrid or DrawingSemanticRole.Row or DrawingSemanticRole.List or DrawingSemanticRole.Tree or DrawingSemanticRole.Tab or DrawingSemanticRole.ProgressBar => 0,
            DrawingSemanticRole.Slider or DrawingSemanticRole.ScrollBar or DrawingSemanticRole.SpinButton => node.RangeState is { IsReadOnly: false } ? UIAccessibilityTrait.Adjustable : 0,
            _ => UIAccessibilityTrait.Button
        }) | (node.IsEnabled ? 0 : UIAccessibilityTrait.NotEnabled) |
            (node.IsSelected || node.IsCheckable && node.IsChecked == true ? UIAccessibilityTrait.Selected : 0));
        if (element is not SemanticPatternElement && node.Role != DrawingSemanticRole.TextBox)
            element.AccessibilityValue = node.IsCheckable ? node.IsChecked is null ? "mixed" : node.IsChecked == true ? "checked" : "unchecked" : null;
        if (element is SemanticPatternElement pattern) pattern.RefreshActions(node);
        element.AccessibilityHint = node.HierarchyState is { } hierarchy ? $"Level {hierarchy.Level}, {hierarchy.PositionInSet} of {hierarchy.SetSize}" : null;
        // Standard AutomationProperties: help text as the hint, automation id, heading trait, item status as the value.
        element.AccessibilityIdentifier = node.Automation?.AutomationId;
        if (node.Automation is { } automation)
        {
            if (!string.IsNullOrEmpty(automation.HelpText)) element.AccessibilityHint = automation.HelpText;
            if (automation.HeadingLevel > 0) element.AccessibilityTraits |= (ulong)UIAccessibilityTrait.Header;
            if (!string.IsNullOrEmpty(automation.ItemStatus) && element.AccessibilityValue is null) element.AccessibilityValue = automation.ItemStatus;
        }
        var parentId = node.ParentId;
        var parent = parentId == 0 ? null : GetSemanticElement(parentId);
        element.AccessibilityContainer = (NSObject?)parent ?? _view;
        var parentBounds = parentId > 0 && _semantics.TryGetNode(parentId, out var parentNode) ? parentNode.Bounds : Rect.Zero;
        element.AccessibilityFrameInContainerSpace = new CGRect(node.Bounds.X - parentBounds.X, node.Bounds.Y - parentBounds.Y, node.Bounds.Width, node.Bounds.Height);
        if (element is SemanticContainerElement container) container.RefreshHeader(node);
        return element;
    }
    /// <summary>是否有辅助技术正在消费语义元素（VoiceOver / 切换控制）。</summary>
    private bool IsAccessibilityActive =>
        UIAccessibility.IsVoiceOverRunning || UIAccessibility.IsSwitchControlRunning;

    /// <summary>Only semantic text areas participate; a held selection handle
    /// retains its existing touch stream instead of starting another gesture.</summary>
    private sealed class TextEditPressDelegate : UIGestureRecognizerDelegate
    {
        public override bool ShouldBegin(UIGestureRecognizer recognizer)
        {
            if (recognizer.View is not SurfaceView { Owner: { _disposed: false } owner }) return false;
            if (owner._inputTarget is ITextTouchSelectionSource { IsTouchSelectionDragging: true }) return false;
            var point = recognizer.LocationInView(owner._view);
            foreach (var node in owner._semantics.Snapshot())
                if (node.Role == DrawingSemanticRole.TextBox && node.IsEnabled &&
                    owner._semantics.ContainsPoint(node.Id, new Point(point.X, point.Y))) return true;
            return false;
        }
    }
    private sealed class SurfaceView : UIView, IUIAccessibilityContainer
    {
        private WeakReference<IOSRenderSurfaceHost>? _owner;
        internal IOSRenderSurfaceHost? Owner
        {
            get => _owner?.TryGetTarget(out var host) == true ? host : null;
            set => _owner = value is null ? null : new(value);
        }
        [Export("accessibilityElementCount")]
        public nint AccessibilityElementCount() => Owner is { _disposed: false } owner ? owner._semantics.GetPresentedChildCount(0) : 0;
        [Export("accessibilityElementAtIndex:")]
        public NSObject GetAccessibilityElementAt(nint index) => (Owner is { _disposed: false } owner && index >= 0 && index <= int.MaxValue
            ? owner.GetSemanticElement(owner._semantics.GetPresentedChild(0, (int)index)) : null)!;
        [Export("indexOfAccessibilityElement:")]
        public nint GetIndexOfAccessibilityElement(NSObject element) => element is SemanticElement peer && Owner is { _disposed: false } owner
            ? owner._semantics.GetPresentedChildIndex(0, peer.SemanticId) : -1;
        public override bool CanBecomeFirstResponder => Owner?._inputFocusable == true;
        public override void TouchesBegan(NSSet touches, UIEvent? evt)
        {
            base.TouchesBegan(touches, evt);
            Owner?.RouteTouches(touches, PointerPhase.Pressed);
        }
        public override void TouchesMoved(NSSet touches, UIEvent? evt)
        {
            base.TouchesMoved(touches, evt);
            Owner?.RouteTouches(touches, PointerPhase.Moved);
        }
        public override void TouchesEnded(NSSet touches, UIEvent? evt)
        {
            base.TouchesEnded(touches, evt);
            Owner?.RouteTouches(touches, PointerPhase.Released);
        }
        public override void TouchesCancelled(NSSet touches, UIEvent? evt)
        {
            base.TouchesCancelled(touches, evt);
            Owner?.RouteTouches(touches, PointerPhase.Cancelled);
        }
        public override void WillMoveToWindow(UIWindow? window)
        {
            DrawingSessionCleanup.Run(
                () => { if (Window != window) Owner?.LoseSurface(); },
                () => base.WillMoveToWindow(window));
        }
        public override void MovedToWindow() { base.MovedToWindow(); Owner?.GainSurface(); }
        public override void LayoutSubviews()
        {
            base.LayoutSubviews();
            if (Owner?._textBinding is { } binding) binding.Document.Frame = Bounds;
            Owner?.RefreshState();
        }
        public override bool Hidden
        {
            get => base.Hidden;
            set { base.Hidden = value; Owner?.RefreshState(); }
        }
        public override nfloat Alpha
        {
            get => base.Alpha;
            set { base.Alpha = value; Owner?.RefreshState(); }
        }
        public override void TraitCollectionDidChange(UITraitCollection? previousTraitCollection)
        {
            if (!OperatingSystem.IsIOSVersionAtLeast(17)) base.TraitCollectionDidChange(previousTraitCollection);
            Owner?.RefreshState();
        }
    }

    private readonly SurfaceView _view;
    private UIPanGestureRecognizer? _continuousScroll;
    private UIPanGestureRecognizer? _discreteScroll;
    private UILongPressGestureRecognizer? _textEditPress;
    private UIAlertController? _textEditMenu;
    private readonly CALayer _container;
    private readonly CALayer? _drawingLayer;
    IFontCoverage IFontCoverageSource.FontCoverage => AppleTextLayout.Coverage;
    private readonly AppleTextLayout.SurfaceOwner _layoutOwner;
    private readonly DrawingRasterEffectCache _effectCache = new();
    public DrawingRasterEffectStatistics EffectStatistics => _effectCache.Statistics;
    // 图片上传缓存必须在宿主上跨帧存活：session 每帧新建，session 级缓存等于每帧全量重传。
    private readonly IOSImageCache _imageCache = new();
    private readonly AppleFrameBufferPool _rasterFrameBuffers = new();
    private readonly DrawingKeyedEffectCache _keyedEffects = new(static native => ((IOSImageCache.CachedImage)native).Dispose());
    private IOSDrawingSession? _drawingSession;
    private bool _drawing;
    private readonly List<IDisposable> _notifications = new();
    private CADisplayLink? _displayLink;
    private UIScreen? _displayScreen;
    private DisplayFrameReceiver? _displayReceiver;
    // The main run loop retains a parked link. It must not keep a detached window alive.
    private sealed class DisplayFrameReceiver(IOSRenderSurfaceHost owner) : NSObject
    {
        private readonly WeakReference<IOSRenderSurfaceHost> _owner = new(owner);
        [Export("mxuiDisplayFrame:")]
        public void DisplayFrame(CADisplayLink link)
        {
            if (_owner.TryGetTarget(out var host)) host.OnDisplayFrame(link);
            else link.Invalidate();
        }
    }
    private IUITraitChangeRegistration? _traitRegistration;
    private bool _applicationSuspended, _sceneSuspended;
    private bool _available, _visible, _disposed;
    private IView? _inputView;
    private IPointerTarget? _inputTarget;
    private TextBinding? _textBinding;
    private bool _transferringTextFocus;
    private bool _inputEnabled, _inputFocusable;
    // 局部重绘：控制器经 SetDamage 下发的场景空间脏区（null = 全帧）；上一帧位图
    // 作下一帧的打底（帧生命周期由本宿主持有，见 BeginDraw 的 publisherRetainsFrame）。
    private Rect? _sceneDamage;
    private CGImage? _lastPresentedImage;
    private readonly HashSet<int> _activeTouches = new();
    private long _generation;
    public IRenderSurface Surface => this;
    public IPlatformView PlatformView { get; }
    public bool IsAvailable => !_disposed && _available;
    public bool IsVisible => !_disposed && _visible;
    public RenderSurfaceInfo Info { get; private set; } = new(Size.Zero, 0, 0, 1, 0);
    public event EventHandler? StateChanged;
    public event EventHandler? Frame;

    CALayer IIOSLayerFeature.ContainerLayer
    {
        get
        {
            CheckThread();
            if (_disposed) throw new ObjectDisposedException(nameof(IOSRenderSurfaceHost));
            return _container;
        }
    }

    public IOSRenderSurfaceHost() : this(false) { }

    /// <summary>Opt in to the software CoreGraphics bitmap backend; default hosts remain engine-independent.</summary>
    public IOSRenderSurfaceHost(bool enableDrawing)
    {
        _layoutOwner = new(() => _disposed ? null : Info);
        _semantics = new DrawingSemanticBridge(UpdateSemantics, true, text =>
        {
            if (!_disposed && _view is { Window: not null })
            {
                using var queued = Foundation.NSNumber.FromBoolean(true);
                using var attributes = Foundation.NSDictionary.FromObjectAndKey(queued, UIApplication.SpeechAttributeQueueAnnouncement);
                using var message = new Foundation.NSAttributedString(text, attributes);
                UIAccessibility.PostNotification(UIAccessibilityPostNotification.Announcement, message);
            }
        });
        try
        {
            CheckThread();
            _view = new SurfaceView();
            _view.ClipsToBounds = true;
            _view.Opaque = false;
            _view.MultipleTouchEnabled = true;
            _view.Owner = this;
            if (OperatingSystem.IsIOSVersionAtLeast(13, 4))
            {
                _continuousScroll = AttachWheel(UIScrollTypeMask.Continuous);
                _discreteScroll = AttachWheel(UIScrollTypeMask.Discrete);
            }
            _textEditPress = new UILongPressGestureRecognizer(static gesture =>
                (gesture.View as SurfaceView)?.Owner?.OnTextEditLongPress(gesture)) { CancelsTouchesInView = false };
            // The accepted menu/selection request explicitly ends its scene capture.
            // UIKit must not independently cancel a held selection handle when this
            // recognizer fires and the source suppresses the second long press.
            _textEditPress.Delegate = new TextEditPressDelegate();
            _view.AddGestureRecognizer(_textEditPress);
            _container = new CALayer();
            _view.Layer.AddSublayer(_container);
            if (enableDrawing)
            {
                _drawingLayer = new CALayer();
                _container.AddSublayer(_drawingLayer);
            }
            if (OperatingSystem.IsIOSVersionAtLeast(17))
                _traitRegistration = _view.RegisterForTraitChanges(new[] { typeof(UITraitDisplayScale) }, static (environment, _) => (environment as SurfaceView)?.Owner?.RefreshState());
            PlatformView = new PlatformView<UIView>(_view, _view.Handle.Handle, Dispose);
            // 辅助功能状态切换时重建语义元素（平时门控跳过，见 UpdateSemantics 注释）。
            Watch(UIApplication.VoiceOverStatusDidChangeNotification, static (host, _) => host.UpdateSemantics());
            Watch(UIApplication.SwitchControlStatusDidChangeNotification, static (host, _) => host.UpdateSemantics());
            Watch(UIApplication.DidBecomeActiveNotification);
            Watch(UIApplication.WillResignActiveNotification);
            Watch(UIApplication.DidEnterBackgroundNotification);
            Watch(UIApplication.WillEnterForegroundNotification);
            Watch(UIScene.DidActivateNotification);
            Watch(UIScene.WillDeactivateNotification);
            Watch(UIScene.DidEnterBackgroundNotification);
            Watch(UIScene.WillEnterForegroundNotification);
            Watch(UIWindow.DidBecomeVisibleNotification);
            Watch(UIWindow.DidBecomeHiddenNotification);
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

    private void Watch(NSString name, Action<IOSRenderSurfaceHost, NSNotification>? callback = null)
    {
        callback ??= static (host, notification) => host.StateNotification(notification);
        var token = WeakViewNotification.Observe(name, this, callback);
        try { _notifications.Add(token); }
        catch (Exception error)
        {
            DrawingSessionCleanup.Rollback(error, token.Dispose);
            throw;
        }
    }

    private void StateNotification(NSNotification notification)
    {
        // "Will" notifications may arrive before the corresponding native state changes.
        if (notification.Name == UIApplication.WillResignActiveNotification) _applicationSuspended = true;
        if (notification.Name == UIApplication.DidBecomeActiveNotification) _applicationSuspended = false;
        if (notification.Object is UIScene scene && scene == _view.Window?.WindowScene)
        {
            if (notification.Name == UIScene.WillDeactivateNotification) _sceneSuspended = true;
            if (notification.Name == UIScene.DidActivateNotification) _sceneSuspended = false;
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
        // GainSurface advances the generation. Only metrics survive the first attachment.
        if ((typeof(TFeature) == typeof(IRenderSurfaceTextLayoutFeature) ||
            typeof(TFeature) == typeof(IRenderSurfacePreShowTextLayoutFeature) ||
            typeof(TFeature) == typeof(IRenderSurfaceTransientPreShowTextLayoutFeature)) &&
            (_disposed || _disposing || _drawingLayer is null)) return null;
        if (typeof(TFeature) == typeof(IRenderSurfacePresentedTextInputFeature)) return PresentedTextInputFeature.ForHost(this) as TFeature;
        if (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.AtomicScenePresentation))
            return MicroSugar.Mxui.Rendering.Composition.AtomicScenePresentation.Instance as TFeature;
        if (typeof(TFeature) == typeof(IRenderSurfaceIndependentCompositionFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionTreeFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionContentFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfacePresentationObserverFeature) || (typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentScrollFeature) || typeof(TFeature) == typeof(MicroSugar.Mxui.Rendering.Composition.IRenderSurfaceIndependentCompositionActivationFeature))))))
        {
            CheckThread();
            if (_disposed || _disposing || _drawingLayer is null) return null;
            return (_independentComposition ??= new(this, _container,
                (info, publish) => new IOSDrawingSession(info, _layoutOwner, publish, () => { }),
                action => _view.BeginInvokeOnMainThread(action))) as TFeature;
        }
        if (typeof(TFeature) == typeof(IRenderSurfaceCompositionFeature))
        {
            CheckThread();
            if (_disposed || !(_drawingLayer is not null)) return null;
            return (TFeature)(object)(_compositionFeature ??= new(this, "iOS CoreGraphics / retained replay"));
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
            return _disposing ? null : (TFeature)(object)(_nativeOverlay ??= new IOSNativeOverlay(_view));
        }
        return this as TFeature;
    }
    private IOSNativeOverlay? _nativeOverlay;

    public IDisposable BindInput(IView view, IPointerTarget target)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(IOSRenderSurfaceHost));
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
        if (_disposed) throw new ObjectDisposedException(nameof(IOSRenderSurfaceHost));
        if (!enabled) { ReleasePointer(); _textBinding?.SetCaretBounds(null); }
        _inputEnabled = enabled;
        _inputFocusable = enabled && focusable;
        _view.UserInteractionEnabled = enabled;
    }

    public bool RequestFocus()
    {
        CheckThread();
        if (_disposed || !_inputFocusable || _view.Window is null) return false;
        var target = _textBinding?.CaretActive == true ? _textBinding.Responder : _view;
        if (!target.IsFirstResponder && !target.BecomeFirstResponder()) return false;
        _inputView?.OnGotFocus(EventArgs.Empty);
        return true;
    }

    public IDisposable BindTextInput(Action<TextInputEventArgs> committed,
        Action<TextCompositionEventArgs> composing)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(IOSRenderSurfaceHost));
        ArgumentNullException.ThrowIfNull(committed);
        ArgumentNullException.ThrowIfNull(composing);
        if (_textBinding is not null) throw new InvalidOperationException("Text input already bound.");
        _textBinding = new TextBinding(this, committed, composing);
        MicroSugar.Mxui.iOS.IOSTextInputContent.Apply(_textBinding.Proxy, EffectiveContentType); MicroSugar.Mxui.iOS.IOSTextInputContent.Apply(_textBinding.Document, EffectiveContentType);
        return _textBinding;
    }

    public void SetCaretBounds(Rect? bounds)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(IOSRenderSurfaceHost));
        _textBinding?.SetActiveSemanticTextId(_semantics.FocusedTextId);
        _textBinding?.SetCaretBounds(bounds);
    }

    private sealed class TextBinding : IDisposable
    {
        private readonly IOSRenderSurfaceHost _owner;
        private readonly Action<TextInputEventArgs> _committed;
        private readonly Action<TextCompositionEventArgs> _composing;
        private readonly IDisposable _changed, _ended;
        private bool _disposed, _suppress;
        private string _lastComposition = string.Empty;
        internal bool IsComposing { get; private set; }
        private int? _lastCompositionCaret;
        internal TextProxy Proxy { get; }
        internal CoreTextInput Document { get; }
        internal UIResponder Responder => Document.ActiveId != 0 ? Document : Proxy;
        internal bool CaretActive { get; private set; }

        internal TextBinding(IOSRenderSurfaceHost owner, Action<TextInputEventArgs> committed,
            Action<TextCompositionEventArgs> composing)
        {
            _owner = owner;
            _committed = args => { IsComposing = false; committed(args); };
            _composing = args => { IsComposing = args.Text.Length != 0; composing(args); };
            Proxy = new TextProxy
            {
                Frame = new CGRect(0, 0, 1, 1), Alpha = 0.01f,
                TextColor = UIColor.Clear, TintColor = UIColor.Clear,
                BackgroundColor = UIColor.Clear, BorderStyle = UITextBorderStyle.None,
                IsAccessibilityElement = false
            };
            CoreTextInput? document = null;
            IDisposable? changed = null;
            try
            {
                Document = document = new CoreTextInput(owner, WeakCallback(_committed), WeakCallback(_composing))
                {
                    Frame = owner._view.Bounds,
                    Alpha = 1,
                    TextColor = UIColor.Clear,
                    TintColor = UIColor.Clear,
                    BackgroundColor = UIColor.Clear,
                    BorderStyle = UITextBorderStyle.None,
                    IsAccessibilityElement = false,
                    // 隐藏桥接字段禁用智能替换：自动更正/智能引号等会在键盘侧改写文本，
                    // 经镜像回写 Core 文档时引入用户没有输入的字符。
                    AutocorrectionType = UITextAutocorrectionType.No,
                    SpellCheckingType = UITextSpellCheckingType.No,
                    SmartQuotesType = UITextSmartQuotesType.No,
                    SmartDashesType = UITextSmartDashesType.No,
                    SmartInsertDeleteType = UITextSmartInsertDeleteType.No
                };
                // 内联预测（iOS 17 起 UITextField 上的 InlinePredictionType）与上面那组同一动机：
                // 它会把预测文字直接画进字段、并被"空格/继续输入"接受为真实内容 —— 对这个只作
                // 镜像用的隐藏字段来说同样是"用户没输入的内容"。
                // ⚠ 必须守在版本门里，不能无条件写：setInlinePredictionType: 是 iOS 17 才有的
                // selector，低版本发这条消息是 unrecognized selector（崩进程），不是无害 no-op。
                // 本工程 SupportedOSPlatformVersion = 15.0（iOS 27 SDK 的硬下限，见 csproj），
                // 所以 15~16 上直接跳过 —— 那些版本本来也没有内联预测这个能力，跳过即语义等价。
                if (OperatingSystem.IsIOSVersionAtLeast(17))
                    document.InlinePredictionType = UITextInlinePredictionType.No;
                owner._view.AddSubview(Document);
                // 原生存储镜像：键盘直插（字母/数字）经 TextKit2 写入本字段自己的存储并
                // 触发 EditingChanged —— 在这里回写 Core 文档与选区（见 TextInput.cs 镜像注释）。
                document.EditingChanged += static (sender, _) => ((CoreTextInput)sender!).SyncNativeEditToCore();
                BindProxy();
                owner._view.AddSubview(Proxy);
                SetActiveSemanticTextId(owner._semantics.Snapshot().FirstOrDefault(node =>
                    node.Role == DrawingSemanticRole.TextBox && node.IsFocused && node.IsEnabled).Id);
                changed = WeakViewNotification.Observe(UITextField.TextFieldTextDidChangeNotification,
                    this, static (binding, _) => binding.Changed(), Proxy);
                _ended = WeakViewNotification.Observe(UITextField.TextDidEndEditingNotification,
                    this, static (binding, _) => binding.EndEditing(), Proxy);
                _changed = changed;
            }
            catch
            {
                changed?.Dispose();
                Proxy.DidChangeSelection -= _selectionChanged;
                Proxy.DeleteAtEmpty = null;
                Proxy.MarkedTextEnded = null;
                Proxy.RemoveFromSuperview();
                Proxy.Dispose();
                document?.RemoveFromSuperview();
                document?.Dispose();
                throw;
            }
        }

        private static Action<T> WeakCallback<T>(Action<T> callback)
        {
            var weak = new WeakReference<Action<T>>(callback);
            return args => { if (weak.TryGetTarget(out var action)) action(args); };
        }

        private EventHandler? _selectionChanged;

        private void BindProxy()
        {
            var weak = new WeakReference<TextBinding>(this);
            Proxy.DeleteAtEmpty = () =>
            {
                if (weak.TryGetTarget(out var binding))
                    binding._committed(new TextInputEventArgs(TextInputAction.DeleteBackward));
            };
            Proxy.MarkedTextEnded = () => { if (weak.TryGetTarget(out var binding)) binding.Changed(); };
            Proxy.ShouldReturn = field => field.MarkedTextRange is not null ||
                !weak.TryGetTarget(out var binding) || !binding._owner._textActions.Invoke();
            Proxy.DidChangeSelection += _selectionChanged = WeakViewNotification.Handler(this,
                static (binding, sender, args) => binding.SelectionChanged(sender, args),
                static (sender, callback) => ((UITextField)sender).DidChangeSelection -= callback);
        }

        private void EndEditing()
        {
            IsComposing = false;
            // UIKit may finalize a candidate without a did-change notification.
            // Consume any settled value once, then discard a still-marked preview.
            if (Proxy.MarkedTextRange is null) Changed();
            if (_lastComposition.Length != 0)
                _composing(new TextCompositionEventArgs(string.Empty));
            _lastComposition = string.Empty;
            _lastCompositionCaret = null;
            _suppress = true;
            try { Proxy.Text = string.Empty; }
            finally { _suppress = false; }
            if (!_owner._transferringTextFocus && _owner._textEditMenu is null)
                _owner._inputView?.OnLostFocus(EventArgs.Empty);
        }

        private void Changed()
        {
            if (_suppress || _disposed) return;
            var value = Proxy.Text ?? string.Empty;
            if (Proxy.MarkedTextRange is not null)
            {
                // The proxy is a transient IME buffer, not a copy of the Core document.
                // Keep its entire provisional value so unmarked prefix/suffix characters
                // are not lost while a candidate is still active.
                var caret = Proxy.SelectedTextRange is { } selected
                    ? (int?)Math.Clamp((long)Proxy.GetOffsetFromPosition(
                        Proxy.BeginningOfDocument, selected.End), 0, value.Length)
                    : null;
                if (_lastComposition != value || _lastCompositionCaret != caret)
                {
                    _lastComposition = value;
                    _lastCompositionCaret = caret;
                    _composing(new TextCompositionEventArgs(value, caret));
                }
                return;
            }
            if (_lastComposition.Length != 0)
            {
                _lastComposition = string.Empty;
                _composing(new TextCompositionEventArgs(string.Empty));
            }
            _lastCompositionCaret = null;
            if (value.Length == 0) return;
            _suppress = true;
            try { Proxy.Text = string.Empty; }
            finally { _suppress = false; }
            _committed(new TextInputEventArgs(value));
        }

        private void SelectionChanged(object? sender, EventArgs e)
        {
            if (Proxy.MarkedTextRange is not null) Changed();
        }

        internal void SetActiveSemanticTextId(int id)
        {
            if (_disposed) return;
            if (Document.ActiveId == id) { Document.SynchronizeDocument(); return; }
            IsComposing = false;
            Document.SetActiveId(id);
            if (CaretActive && Proxy.IsFirstResponder && id != 0)
            {
                _owner._transferringTextFocus = true;
                try { Document.BecomeFirstResponder(); }
                finally { _owner._transferringTextFocus = false; }
            }
            else if (Document.IsFirstResponder && id == 0)
            {
                _owner._transferringTextFocus = true;
                try { (CaretActive ? (UIResponder)Proxy : _owner._view).BecomeFirstResponder(); }
                finally { _owner._transferringTextFocus = false; }
            }
        }

        internal void SetCaretBounds(Rect? bounds)
        {
            if (bounds is Rect rect && (!double.IsFinite(rect.X) || !double.IsFinite(rect.Y) ||
                !double.IsFinite(rect.Width) || !double.IsFinite(rect.Height) ||
                rect.Width < 0 || rect.Height < 0))
                throw new ArgumentOutOfRangeException(nameof(bounds));
            CaretActive = bounds is not null;
            if (bounds is null) IsComposing = false;
            Document.Frame = _owner._view.Bounds;
            Document.SetFallbackCaret(bounds);
            if (bounds is Rect caret)
            {
                Proxy.Frame = new CGRect(caret.X, caret.Y, Math.Max(1, caret.Width), Math.Max(1, caret.Height));
                if (_owner._view.IsFirstResponder) Responder.BecomeFirstResponder();
            }
            else if (Proxy.IsFirstResponder || Document.IsFirstResponder)
            {
                _owner._transferringTextFocus = true;
                try { _owner._view.BecomeFirstResponder(); }
                finally { _owner._transferringTextFocus = false; }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            CheckThread();
            _disposed = true;
            _changed.Dispose(); _ended.Dispose();
            IsComposing = false;
            IOSSoftKeyboard.Reset(Proxy); IOSSoftKeyboard.Reset(Document);
            Proxy.DidChangeSelection -= _selectionChanged;
            Proxy.DeleteAtEmpty = null;
            Proxy.MarkedTextEnded = null;
            if (Proxy.IsFirstResponder) Proxy.ResignFirstResponder();
            Proxy.RemoveFromSuperview(); Proxy.Dispose();
            if (Document.IsFirstResponder) Document.ResignFirstResponder();
            Document.RemoveFromSuperview(); Document.Dispose();
            _owner._textBinding = null;
        }
    }

    public void ReleasePointer()
    {
        CheckThread();
        var target = _inputTarget;
        var active = _activeTouches.ToArray();
        _activeTouches.Clear();
        if (target is null) return;
        foreach (var id in active)
            target.OnPointerCancelled(new PointerEventArgs(PointerPhase.Cancelled, PointerDeviceType.Touch) { PointerId = id });
    }

    [System.Runtime.Versioning.SupportedOSPlatform("ios13.4")]
    private UIPanGestureRecognizer AttachWheel(UIScrollTypeMask kind)
    {
        var gesture = new UIPanGestureRecognizer(static pan =>
            (pan.View as SurfaceView)?.Owner?.RouteWheel(pan))
        {
            AllowedScrollTypesMask = kind,
            AllowedTouchTypes = [],
            CancelsTouchesInView = false
        };
        _view.AddGestureRecognizer(gesture);
        return gesture;
    }

    private void ReleaseWheel(ref UIPanGestureRecognizer? slot)
    {
        if (slot is not { } gesture) return;
        slot = null;
        _view.RemoveGestureRecognizer(gesture);
        gesture.Dispose();
    }

    private void RouteWheel(UIPanGestureRecognizer gesture)
    {
        if (gesture.State is not (UIGestureRecognizerState.Began or UIGestureRecognizerState.Changed or UIGestureRecognizerState.Ended))
            return;
        var translation = gesture.TranslationInView(_view);
        gesture.SetTranslation(CGPoint.Empty, _view);
        if (_disposed || !_inputEnabled || _inputTarget is not { } target ||
            (translation.X == 0 && translation.Y == 0)) return;
        var point = gesture.LocationInView(_view);
        bool precise = ReferenceEquals(gesture, _continuousScroll);
        var delta = AppleWheel.IPadDelta(translation.X, translation.Y, precise);
        target.OnPointerWheelChanged(new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse)
        {
            X = point.X, Y = point.Y, DeltaX = delta.X, DeltaY = delta.Y, IsPreciseWheel = precise
        });
    }

    private void RouteTouches(NSSet touches, PointerPhase phase)
    {
        if (_disposed || !_inputEnabled || _inputTarget is not { } target) return;
        if (phase == PointerPhase.Pressed && _textBinding?.Document.IsFirstResponder == true)
            _textBinding.Document.UnmarkText();
        if (phase == PointerPhase.Pressed && _inputFocusable) RequestFocus();
        foreach (var touch in touches.OfType<UITouch>())
        {
            var id = (int)touch.Handle;
            if (phase == PointerPhase.Pressed) _activeTouches.Add(id);
            else if (!_activeTouches.Contains(id)) continue;
            if (phase is PointerPhase.Released or PointerPhase.Cancelled) _activeTouches.Remove(id);
            var point = touch.LocationInView(_view);
            var args = new PointerEventArgs(phase, PointerDeviceType.Touch)
            {
                PointerId = id, X = point.X, Y = point.Y,
                Pressure = touch.MaximumPossibleForce > 0 ? (double?)(touch.Force / touch.MaximumPossibleForce) : null,
                ContactWidth = touch.MajorRadius > 0 ? (double?)(touch.MajorRadius * 2) : null,
                ContactHeight = touch.MajorRadius > 0 ? (double?)(touch.MajorRadius * 2) : null
            };
            try
            {
                switch (phase)
                {
                    case PointerPhase.Pressed: target.OnPointerPressed(args); break;
                    case PointerPhase.Moved: target.OnPointerMoved(args); break;
                    case PointerPhase.Released: target.OnPointerReleased(args); break;
                    case PointerPhase.Cancelled: target.OnPointerCancelled(args); break;
                }
            }
            catch
            {
                ReleasePointer();
                throw;
            }
        }
    }

    private void OnTextEditLongPress(UILongPressGestureRecognizer gesture)
    {
        if (gesture.State != UIGestureRecognizerState.Began || _disposed || !_inputEnabled) return;
        if (_inputTarget is ITextTouchSelectionSource { IsTouchSelectionDragging: true }) return;
        var point = gesture.LocationInView(_view);
        if (_inputTarget is IContextMenuSource context && context.TryOpenContextMenu(new Point(point.X, point.Y)))
        { ReleasePointer(); return; }
        if (_inputTarget is ITextTouchSelectionSource touch && touch.TryBeginTouchSelection(new Point(point.X, point.Y))) return;
        if (
            _inputTarget is not ITextEditMenuSource source || _view.Window is null || _textEditMenu is not null) return;
        ReleasePointer();
        if (!source.TryGetTextEditMenu(new Point(point.X, point.Y), out var menu) || menu is null) return;
        var presenter = _view.Window.RootViewController;
        if (presenter?.ViewIfLoaded?.Window is null) return;
        var alert = UIAlertController.Create(null, null, UIAlertControllerStyle.ActionSheet);
        alert.ModalInPresentation = true;
        _textEditMenu = alert;
        foreach (var action in menu.Actions)
        {
            var selected = action;
            alert.AddAction(UIAlertAction.Create(TextEditActionLabel(action), UIAlertActionStyle.Default,
                selectedAction => { _textEditMenu = null; _ = menu.ExecuteAsync(selected); }));
        }
        alert.AddAction(UIAlertAction.Create(Localization.ControlTextResources.GetForCurrentApplication("Common.Cancel"), UIAlertActionStyle.Cancel, _ => _textEditMenu = null));
        if (alert.PopoverPresentationController is { } popover)
        {
            popover.SourceView = _view;
            popover.SourceRect = new CGRect(point.X, point.Y, 1, 1);
        }
        try { presenter.PresentViewController(alert, true, null); }
        catch { _textEditMenu = null; alert.Dispose(); }
    }

    private static string TextEditActionLabel(TextEditMenuAction action) => action switch
    {
        TextEditMenuAction.SelectAll => Localization.ControlTextResources.GetForCurrentApplication("Text.SelectAll"),
        TextEditMenuAction.Copy => Localization.ControlTextResources.GetForCurrentApplication("Text.Copy"),
        TextEditMenuAction.Cut => Localization.ControlTextResources.GetForCurrentApplication("Text.Cut"),
        TextEditMenuAction.Paste => Localization.ControlTextResources.GetForCurrentApplication("Text.Paste"),
        TextEditMenuAction.Undo => Localization.ControlTextResources.GetForCurrentApplication("Text.Undo"),
        TextEditMenuAction.Redo => Localization.ControlTextResources.GetForCurrentApplication("Text.Redo"),
        _ => action.ToString()
    };

    private void UnbindInput(IPointerTarget? target)
    {
        if (target is null || !ReferenceEquals(_inputTarget, target)) return;
        _textEditMenu?.DismissViewController(false, null);
        _textEditMenu = null;
        DrawingSessionCleanup.Run(ReleasePointer, () =>
        {
            var view = _inputView;
            _inputView = null;
            _inputTarget = null;
            _inputEnabled = _inputFocusable = false;
            view?.OnLostFocus(EventArgs.Empty);
        });
    }

    private sealed class InputLease(IOSRenderSurfaceHost owner, IPointerTarget target) : IDisposable
    {
        private IOSRenderSurfaceHost? _owner = owner;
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
        if (_disposed) throw new ObjectDisposedException(nameof(IOSRenderSurfaceHost));
        if (_drawingLayer is null) throw new NotSupportedException("Software drawing was not enabled for this host.");
        if (!_drawing || !IsAvailable) throw new InvalidOperationException("BeginDraw is only valid inside Render.");
        if (_drawingSession != null) throw new InvalidOperationException("Nested drawing sessions are not supported.");
        var info = Info;
        // 局部重绘：有脏区且上一帧位图与当前表面同尺寸时，以上一帧打底、裁剪到脏区；
        // 否则退回全帧重绘（首次挂载、尺寸变化、无脏区）。
        var damage = _sceneDamage;
        // Consume this frame's damage before the controller can schedule another frame.
        _sceneDamage = null;
        var preserve = damage is not null && _lastPresentedImage is { } previous &&
            previous.Width == info.PixelWidth && previous.Height == info.PixelHeight ? previous : null;
        if (preserve is null) damage = null;
        return _drawingSession = new IOSDrawingSession(info, _layoutOwner, image =>
        {
            if (!IsAvailable || !ReferenceEquals(info, Info)) throw new InvalidOperationException("Surface changed during drawing.");
            CATransaction.Begin();
            DrawingSessionCleanup.Run(() =>
            {
                CATransaction.DisableActions = true;
                _drawingLayer.Frame = new CGRect(0, 0, info.LogicalSize.Width, info.LogicalSize.Height);
                _drawingLayer.ContentsScale = (nfloat)info.ScaleX;
                _drawingLayer.Contents = image;
            }, CATransaction.Commit);
            // 本帧位图保留作下一帧打底（publisherRetainsFrame），替换并释放上一帧。
            var previousFrame = _lastPresentedImage;
            _lastPresentedImage = image;
            previousFrame?.Dispose();
        }, () => _drawingSession = null, _effectCache, _imageCache, keyedEffects: _keyedEffects,
            preserveUnderneath: preserve, logicalDamage: damage, publisherRetainsFrame: true);
    }

    RasterFrameChannelOrder IRenderSurfaceRasterFrameFeature.ChannelOrder => RasterFrameChannelOrder.Rgba32;

    bool IRenderSurfaceRasterFrameFeature.TryPresentRasterFrame(RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        CheckThread();
        if (!ReferenceEquals(info, Info)) return false;
        using var image = _rasterFrameBuffers.CopyRgbaFrame(info, pixels, rowBytes);
        using var drawing = (IOSDrawingSession)BeginDraw();
        drawing.DrawRasterFrame(image);
        return true;
    }

    // <summary>局部重绘：接收控制器合并后的场景空间脏区（null = 全帧重绘）。</summary>
    void IRenderSurfaceDamageHost.SetDamage(Rect? logicalBounds)
    {
        CheckThread();
        if (_disposed) return;
        _sceneDamage = logicalBounds;
    }

    /// <summary>Publishes pending accessibility changes on the UI thread.</summary>
    public void FlushSemanticUpdates() => _semantics.FlushUpdates();

    public void SetFrame(Rect rect)
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(IOSRenderSurfaceHost));
        if (_drawing) throw new InvalidOperationException("UIKit layout cannot change during drawing.");
        // Existing SafeAreaContentHost has already established the content coordinate system.
        _view.Frame = new CGRect(rect.X, rect.Y, Math.Max(0, rect.Width), Math.Max(0, rect.Height));
        RefreshState();
    }

    public void RequestFrame()
    {
        CheckThread();
        if (_disposed || _displayLink is { Paused: false } || !IsAvailable || !IsVisible) return;
        DrawingFrameScheduling.Register(() =>
        {
            if (_displayLink is { } parked)
            {
                parked.Paused = false;
                return;
            }
            _displayScreen = _view.Window?.WindowScene?.Screen;
            _displayReceiver = new DisplayFrameReceiver(this);
            _displayLink = CADisplayLink.Create(_displayReceiver, new ObjCRuntime.Selector("mxuiDisplayFrame:"));
            _displayLink.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
        }, CancelFrame);
    }

    public void CancelFrame()
    {
        CheckThread();
        var link = _displayLink; _displayLink = null;
        var receiver = _displayReceiver; _displayReceiver = null;
        _displayScreen = null;
        if (link is null) receiver?.Dispose();
        else DrawingSessionCleanup.Run(link.Invalidate, link.Dispose, () => receiver?.Dispose());
    }

    private void OnDisplayFrame(CADisplayLink link)
    {
        if (_disposed || !ReferenceEquals(link, _displayLink) || link.Paused) return;
        RefreshState();
        if (!ReferenceEquals(link, _displayLink)) return;
        var timestamp = TimeSpan.FromSeconds(link.Timestamp);
        var targetTime = TimeSpan.FromSeconds(link.TargetTimestamp);
        var timing = new RenderSurfaceFrameEventArgs(timestamp, "apple-display-link", targetTime >= timestamp ? targetTime : null,
            useCallbackTimeForAnimation: true);
        // Consume the request before drawing. A nested RequestFrame can re-arm this same link.
        link.Paused = true;
        if (!IsAvailable || !IsVisible || _drawing) return;
        // A display-link callback may run outside an implicit Core Animation transaction.
        // Keep the bitmap update and any retiring overlay in the same display commit.
        var compose = _independentComposition is not null;
        if (compose) CATransaction.Begin();
        try
        {
            _drawing = true;
            DrawingSessionCleanup.Run(
                () => Frame?.Invoke(this, timing),
                _semantics.FlushUpdates,
                () => _drawingSession?.Dispose(),
                () => { _drawingSession = null; _drawing = false; });
        }
        finally { if (compose) CATransaction.Commit(); }
    }

    private void GainSurface()
    {
        if (_disposed || _available || _view.Window is null) return;
        _available = true;
        _sceneSuspended = false;
        _generation++;
        RefreshState();
    }

    private void LoseSurface()
    {
        if (_disposed || !_available) return;
        _available = _visible = false;
        DrawingSessionCleanup.Run(
            CancelFrame,
            // 表面已失效：丢弃上一帧打底与脏区，重新挂载后走全帧重绘。
            () => { _lastPresentedImage?.Dispose(); _lastPresentedImage = null; _sceneDamage = null; },
            _effectCache.Clear,
            _imageCache.Clear,
            _rasterFrameBuffers.Clear,
            _keyedEffects.Clear,
            ReleasePointer,
            () => StateChanged?.Invoke(this, EventArgs.Empty),
            () =>
            {
                if (_drawingLayer is null) return;
                CATransaction.Begin();
                DrawingSessionCleanup.Run(
                    () => { CATransaction.DisableActions = true; _drawingLayer.Contents = null; },
                    CATransaction.Commit);
            });
    }
    /// <summary>
    /// Re-evaluate size, scale and effective visibility. Call after external ancestor Hidden/Alpha
    /// changes that do not cause layout, especially to resume a paused surface. UIKit does not
    /// provide a general descendant notification for these changes. No polling is kept alive while idle.
    /// </summary>
    public void RefreshState()
    {
        CheckThread();
        if (_disposed) return;
        var window = _view.Window;
        var active = window?.WindowScene is { } scene
            ? scene.ActivationState == UISceneActivationState.ForegroundActive
            : UIApplication.SharedApplication.ApplicationState == UIApplicationState.Active;
        var visible = _available && window is not null && active && !_applicationSuspended && !_sceneSuspended;
        for (UIView? node = _view; visible && node is not null; node = node.Superview)
        {
            if (!node.Hidden && node.Alpha > 0) continue;
            // UIKit hides the popover's live content while it animates a snapshot.
            // Keep the mounted surface ready so the focus handoff survives that animation.
            visible = PopupHandler.IsContentAppearing(_view);
            break;
        }
        var scale = (double)_view.TraitCollection.DisplayScale;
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
            Info = new RenderSurfaceInfo(new Size(width, height), px, py, scale, _generation);
            CATransaction.Begin();
            try
            {
                CATransaction.DisableActions = true;
                _container.Frame = bounds;
                _container.ContentsScale = (nfloat)scale;
            }
            finally { CATransaction.Commit(); }
        }
        var visibilityChanged = visible != _visible;
        _visible = visible;
        if (!visible) CancelFrame();
        else if (_displayLink is { } current && _displayScreen != window?.WindowScene?.Screen)
        {
            var requested = !current.Paused;
            CancelFrame();
            if (requested) RequestFrame();
        }
        if (changed || visibilityChanged) StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private static void CheckThread()
    {
        if (!NSThread.IsMain) throw new InvalidOperationException("Render host must be accessed on the UIKit main thread.");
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
            _semanticValues.Clear,
            () => _independentComposition?.Dispose(),
            LoseSurface,
            _effectCache.Clear,
            _keyedEffects.Clear,
            _imageCache.Dispose,
            _rasterFrameBuffers.Dispose,
            () => _textBinding?.Dispose(),
            () => UnbindInput(_inputTarget),
            () => _disposed = true,
            CancelFrame,
            () => DrawingSessionCleanup.Run(_notifications.Select(token => (Action)token.Dispose).ToArray()),
            () => _notifications.Clear(),
            () => { if (OperatingSystem.IsIOSVersionAtLeast(17) && _traitRegistration is not null)
                _view.UnregisterForTraitChanges(_traitRegistration); },
            () => _view.Owner = null,
            () => ReleaseWheel(ref _continuousScroll),
            () => ReleaseWheel(ref _discreteScroll),
            () => { _textEditMenu?.DismissViewController(false, null); _textEditMenu = null;
                if (_textEditPress is { } press) { _view.RemoveGestureRecognizer(press); press.Dispose(); }
                _textEditPress = null; },
            () => _drawingLayer?.RemoveFromSuperLayer(),
            () => _drawingLayer?.Dispose(),
            () => _container?.RemoveFromSuperLayer(),
            () => _container?.Dispose(),
            () => _view?.RemoveFromSuperview(),
            () => _view?.Dispose(),
            () => { StateChanged = null; Frame = null; });
    }
}
