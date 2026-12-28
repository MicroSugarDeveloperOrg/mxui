using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Native content inside a drawing tree. The drawing-side
/// counterpart of <c>NativeViewHost</c>: same factory/destroy hook shape, plus a <see cref="Content"/>
/// form that hosts an ordinary Mxui native view subtree (native layouts, Button, WebView...).
///
/// <para>The element is a layout slot. Its native content is mounted on the owning DrawingContentView's
/// native overlay and follows the slot's position and ancestor clip every frame. Airspace rules of
/// native hosts apply: native content is always above drawing content; ancestor
/// rotation, skew, opacity and effects are ignored (the transformed bounding box is used).
/// Drawing popups automatically switch to native presentation while a slot is mounted.</para>
///
/// <para>Content and the factory hook are exclusive; Content wins. Mounting, unmounting and geometry
/// sync are driven by the framework; applications never call them.</para>
/// </summary>
// The XAML compiler treats this native-View content slot as native markup (content mode "Native"),
// supported in DrawingUserControl pages.
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Content))]
public class DrawingNativeViewHost : DrawingControl, IVirtualView, IDrawingTabStop
{
    public static readonly RoutedCommand NavigateNativeCommand = new("NavigateNative", typeof(DrawingNativeViewHost));

    static DrawingNativeViewHost()
    {
        FocusableProperty.OverrideMetadata<DrawingNativeViewHost, bool>(true);
        ControlKeyMap.Register<DrawingNativeViewHost>(
            static (owner, input, target, _) => { if (ReferenceEquals(owner, target)) owner.NavigateNative(input); },
            GestureModifiers.Shift, (Key.Tab, NavigateNativeCommand));
    }

    bool IDrawingTabStop.IsTabStop => IsTabStop && IsNativeMounted && (Content is not null || _nativeFocus is not null);

    internal bool TryEnterNativeFocus(bool reverse)
    {
        if (!IsNativeMounted || IsDisposed || !IsInputEnabled || _scene?.AllowsSoftKeyboardInput(this) == false) return false;
        if (_factoryView) return _nativeFocus?.TryFocus(reverse) == true;
        if (Content is not { } content) return false;
        var stops = new List<IView>(); CollectNativeStops(content, stops);
        if (reverse) stops.Reverse();
        foreach (var stop in stops)
            if (stop.Focus()) return true;
        return false;
    }

    private KeyEventArgs? _factoryNavigationKey;
    private void NavigateNative(KeyEventArgs e)
    {
        if (ReferenceEquals(e, _factoryNavigationKey))
        {
            if (!e.IsRepeat && HasFactoryNativeFocus)
                e.Handled = _scene?.MoveFocusFromNativeHost(this, (e.Modifiers & ModifierKeys.Shift) != 0) == true;
            return;
        }
        if (e.Handled || e.IsComposing || e.IsTextInputReserved || e.IsRepeat ||
            !IsNativeMounted || !IsInputEnabled || _scene?.Window?.FocusedView is not { } current || Content is not { } content) return;
        var stops = new List<IView>(); CollectNativeStops(content, stops);
        var index = stops.FindIndex(item => ReferenceEquals(item, current));
        if (index < 0) return;
        var reverse = (e.Modifiers & ModifierKeys.Shift) != 0;
        var next = index + (reverse ? -1 : 1);
        if (next >= 0 && next < stops.Count) e.Handled = stops[next].Focus();
        else e.Handled = _scene.MoveFocusFromNativeHost(this, reverse);
    }

    private static void CollectNativeStops(IVirtualView node, List<IView> stops, int depth = 0)
    {
        if (depth > 1024 || node is MxObject { IsDisposed: true }) return;
        if (node is IButton { IsEnabledEffective: false }) return;
        if (node is IView { Focusable: true } view) stops.Add(view);
        if (node is IPanel panel)
            foreach (var child in panel.Children) CollectNativeStops(child, stops, depth + 1);
    }

    public static readonly BindableProperty<DrawingNativeViewHost, MicroSugar.Mxui.View?> ContentProperty =
        BindableProperty<DrawingNativeViewHost, MicroSugar.Mxui.View?>.Create(nameof(Content), null,
            options: BindablePropertyOptions.AffectsMeasure,
            validateValue: static (host, value) => value is null || value.Parent is null || ReferenceEquals(value.Parent, host),
            propertyChanged: static (host, oldValue, newValue) => host.ChangeContent(oldValue, newValue));

    /// <summary>Native view subtree shown in this slot. The host becomes its native parent: layout
    /// invalidation of the native subtree bubbles into drawing layout, and the native parent chain
    /// continues at the owning DrawingContentView. (Native views have no DataContext/Binding yet.)
    /// Replacing Content does not dispose the previous view; disposing the host disposes the current one.</summary>
    public MicroSugar.Mxui.View? Content { get => GetValue(ContentProperty); set => SetValue(ContentProperty, value); }

    /// <summary>Platform object currently mounted (Content's platform view or the factory result).</summary>
    public object? NativeView { get; private set; }

    /// <summary>True while the native view is mounted on a surface overlay.</summary>
    public bool IsNativeMounted => _slot is not null && NativeView is not null;

    /// <summary>Factory hook (same shape as NativeViewHost / the standard NativeControlHost pattern). Called when the
    /// host is mounted and no Content is set; return a view of the running platform or null.</summary>
    protected virtual object? CreateNativeViewCore() => null;

    /// <summary>Optional native focus adapter for a factory view. Return null for a non-keyboard view.
    /// The framework binds/unbinds it with each mount; the factory owns the adapter and its platform object.
    /// Native traversal and editor keys stay with the adapter; only unhandled Tab at its edge returns
    /// to the drawing tree. Ordinary Mxui views should use Content instead.</summary>
    protected virtual IDrawingNativeFocusNavigation? CreateNativeFocusNavigationCore(object nativeView)
        => nativeView as IDrawingNativeFocusNavigation;

    internal bool HasFactoryNativeFocus => IsNativeMounted && _factoryView && _nativeFocus?.IsFocusWithin == true;

    internal Func<bool>? CaptureNativeFocusRestore()
    {
        if (!HasFactoryNativeFocus || _nativeFocus is not { } navigation) return null;
        var generation = _nativeFocusGeneration;
        var scene = _scene;
        var restore = (navigation as IDrawingNativeFocusRestoration)?.CaptureFocusRestore();
        return () => CanRestoreNativeFocus(navigation, generation, scene) &&
            (restore?.Invoke() ?? TryEnterNativeFocus(false));
    }

    private bool CanRestoreNativeFocus(IDrawingNativeFocusNavigation navigation, int generation, DrawingScene? scene)
    {
        if (!IsCurrentNativeFocus(navigation, generation) || scene is null || !ReferenceEquals(_scene, scene) ||
            !ReferenceEquals(VisualRoot, scene) || !scene.AllowsSoftKeyboardInput(this)) return false;
        for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
            if (!node.IsVisible || !node.IsInputEnabled || node is IDrawingPopupPresentation { IsOpen: false }) return false;
        return true;
    }

    private void BindNativeFocus(object view)
    {
        if (!_factoryView || CreateNativeFocusNavigationCore(view) is not { } navigation) return;
        _nativeFocus = navigation;
        var generation = _nativeFocusGeneration;
        var weak = new WeakReference<DrawingNativeViewHost>(this);
        var lease = navigation.Bind(
            () => { if (weak.TryGetTarget(out var host) && host.IsCurrentNativeFocus(navigation, generation)) host._scene?.NativeHostFocusChanged(host); },
            e => weak.TryGetTarget(out var host) && host.LeaveNativeFocus(navigation, generation, e));
        if (IsCurrentNativeFocus(navigation, generation)) _nativeFocusBinding = lease;
        else lease.Dispose(); // Binding can reenter and remove/remount the host.
    }

    private bool IsCurrentNativeFocus(IDrawingNativeFocusNavigation navigation, int generation)
        => !IsDisposed && IsNativeMounted && _factoryView && generation == _nativeFocusGeneration && ReferenceEquals(_nativeFocus, navigation);

    private bool LeaveNativeFocus(IDrawingNativeFocusNavigation navigation, int generation, KeyEventArgs e)
    {
        if (!IsCurrentNativeFocus(navigation, generation) || !navigation.IsFocusWithin || !IsInputEnabled ||
            e.Handled || e.IsComposing || e.IsTextInputReserved) return false;
        if (e.Key == Key.Escape && e.Modifiers == ModifierKeys.None)
            return _scene?.DismissFactoryPopupKey(this, e) == true;
        if (e.IsRepeat) return false;
        var previous = _factoryNavigationKey;
        _factoryNavigationKey = e;
        try { return ControlKeyMap.Forward(this, e, NavigateNativeCommand); }
        finally { _factoryNavigationKey = previous; }
    }

    /// <summary>Called with the factory-created view when it is unmounted.</summary>
    protected virtual void DestroyNativeViewCore(object nativeView) { }

    private IDrawingNativeOverlayHost? _overlay;
    private INativeOverlaySlot? _slot;
    private bool _factoryView, _contentLoaded;
    private IDrawingNativeFocusNavigation? _nativeFocus;
    private IDisposable? _nativeFocusBinding;
    private int _nativeFocusGeneration;
    private Rect _lastBounds, _lastClip;
    private bool? _lastVisible;
    private int _lastOrder = -1;
    private DrawingScene? _scene;

    // IVirtualView: the native parent chain of hosted content continues at the owning DrawingContentView.
    IViewHandler? IVirtualView.Handler
    {
        get => null;
        set { if (value is not null) throw new NotSupportedException("DrawingNativeViewHost is a drawing element and has no native handler."); }
    }
    IVirtualView? IVirtualView.Parent
    {
        get => _overlay?.OwnerView as IVirtualView;
        set { if (value is not null) throw new NotSupportedException("DrawingNativeViewHost's native parent is the DrawingContentView that shows its scene."); }
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var size = base.MeasureOverride(constraint);
        if (Content is not { } content) return size;
        content.Measure(constraint.Width, constraint.Height);
        var desired = content.DesiredSize;
        return new Size(Math.Min(constraint.Width, Math.Max(size.Width, desired.Width)),
            Math.Min(constraint.Height, Math.Max(size.Height, desired.Height)));
    }

    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size);
        Content?.Arrange(new Rect(0, 0, size.Width, size.Height));
    }

    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    {
        (e.OldRoot as DrawingScene)?.UnregisterNativeHost(this);
        base.OnVisualRootChanged(e);
        if (!IsDisposed && ReferenceEquals(VisualRoot, e.NewRoot)) (e.NewRoot as DrawingScene)?.RegisterNativeHost(this);
    }

    private void ChangeContent(MicroSugar.Mxui.View? oldValue, MicroSugar.Mxui.View? newValue)
    {
        var overlay = _overlay;
        if (overlay is not null) Disconnect();
        if (oldValue is not null && ReferenceEquals(oldValue.Parent, this)) oldValue.Parent = null;
        if (newValue is not null) newValue.Parent = this;
        if (overlay is not null && _scene is not null) Connect(_scene, overlay);
    }

    internal void Connect(DrawingScene scene, IDrawingNativeOverlayHost overlay)
    {
        if (IsDisposed) return;
        if (_overlay is not null) Disconnect();
        _scene = scene; _overlay = overlay;
        RefreshNativeThemeScope();
        var slot = overlay.CreateSlot();
        try
        {
            _slot = slot;
            object? view;
            if (Content is { } content) { view = content.Handler?.PlatformView?.View; _factoryView = false; }
            else { view = CreateNativeViewCore(); _factoryView = view is not null; }
            NativeView = view;
            if (view is null || !slot.Mount(view, fill: _factoryView))
            {
                var rejectedFactory = _factoryView;
                _factoryView = false; NativeView = null;
                if (rejectedFactory && view is not null) DestroyNativeViewCore(view);
                view = null;
            }
            NativeView = view;
            if (view is not null) BindNativeFocus(view);
            _lastVisible = null; _lastOrder = -1;
            if (view is not null && Content is { } loaded) { loaded.OnLoaded(); _contentLoaded = true; }
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch();
            cleanup.Run(() => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw());
            cleanup.Run(Disconnect); _scene = null;
            cleanup.ThrowIfAny(); throw;
        }
        InvalidateVisual();
    }

    // Hosted native content follows the area it is drawn in. The variant that the scene takes over from the application
    // is not a request: such content follows the application by itself.
    internal void RefreshNativeThemeScope()
    {
        ThemeVariant? variant = null;
        for (DrawingElement? node = this; node is not null; node = node.InheritedParentElement)
        {
            var source = node.GetValueSource(ThemeVariantProperty);
            if (source is ValueSource.Inherited or ValueSource.Default) continue;
            if (node is not DrawingScene || source != ValueSource.Theme) variant = node.ActualThemeVariant;
            break;
        }
        NativeThemeScope.Set(this, variant);
    }

    internal void Disconnect()
    {
        var slot = _slot; var view = NativeView; var factory = _factoryView; var loaded = _contentLoaded;
        var focusBinding = _nativeFocusBinding;
        _nativeFocusBinding = null; _nativeFocus = null; unchecked { _nativeFocusGeneration++; }
        _slot = null; NativeView = null; _factoryView = false; _contentLoaded = false; _overlay = null;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Dispose(focusBinding);
        if (slot is not null) { cleanup.Run(slot.Unmount); cleanup.Run(slot.Dispose); }
        if (loaded && Content is { } content) cleanup.Run(content.OnUnloaded);
        if (factory && view is not null) cleanup.Run(() => DestroyNativeViewCore(view));
        cleanup.ThrowIfAny();
    }

    internal void ForgetScene(DrawingScene scene)
    {
        if (!ReferenceEquals(_scene, scene)) return;
        Disconnect(); _scene = null;
    }

    /// <summary>Pushes surface geometry. Only changed values reach the platform.</summary>
    internal void SyncOverlay(Rect bounds, Rect clip, bool visible, int order)
    {
        if (_slot is not { } slot || NativeView is null) return;
        if (order != _lastOrder) { slot.SetOrder(order); _lastOrder = order; }
        if (_lastVisible == visible && (!visible || (_lastBounds.Equals(bounds) && _lastClip.Equals(clip)))) return;
        slot.Update(bounds, clip, visible);
        _lastBounds = bounds; _lastClip = clip; _lastVisible = visible;
    }

    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => _scene?.UnregisterNativeHost(this));
        cleanup.Run(Disconnect);
        if (Content is { } content)
        {
            cleanup.Run(() => { if (ReferenceEquals(content.Parent, this)) content.Parent = null; });
            cleanup.Run(content.Dispose);
        }
        cleanup.Run(base.OnDispose);
        cleanup.ThrowIfAny();
    }
}
