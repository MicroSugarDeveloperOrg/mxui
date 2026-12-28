using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene : IDrawingPopupHost, IDrawingPopupSurfaceSource, IDrawingSemanticScope, IDrawingNativePointerPreview
{
    bool IDrawingSemanticScope.IsSemanticScopeActive => _popups?.SemanticModal is not null;
    bool IDrawingSemanticScope.IsInSemanticScope(IDrawingElement element) => _popups?.AllowsSemanticElement(element) != false;
    private DrawingPopupHost? _popups;
    private IDrawingPopupSurfaceHost? _popupSurfaceHost;
    internal Func<KeyEventArgs,bool>? NativePopupKeyHandler { get; set; }
    internal DrawingScene? NativePopupNavigationRoot { get; set; }
    private bool _popupEscapeHeld;
    private DrawingScene PopupKeyboardRoot => NativePopupNavigationRoot ?? this;
    internal bool AllowsSoftKeyboardInput(IDrawingElement? element) => PopupKeyboardRoot._popups?.AllowsTextInput(element) != false;
    private void RememberPopupKey(KeyEventArgs e)
    { if (e.Key == Key.Escape && e.Modifiers == ModifierKeys.None) { PopupKeyboardRoot._popupEscapeHeld = true; } }
    private bool DismissNativePopupKey(KeyEventArgs e)
    { if (NativePopupKeyHandler?.Invoke(e) != true) return false; RememberPopupKey(e); return true; }
    internal bool AllowsNativeViewportScroll(DrawingPopup? popup = null)
    {
        if (_captures.Count != 0) return false;
        var root = PopupKeyboardRoot;
        return popup is null ? root._popups?.HasOpenPopups != true :
            ReferenceEquals(this, root) && root._popups?.IsTopmostOverlay(popup) == true;
    }
    private bool HasNativePopups => _popups?.HasNativePopups == true;
    internal void NativePopupClosed()
    {
        if (IsDisposed || IsFocused || HasNativePopups) return;
        // The last native child may close after application deactivation, with
        // no pointer-exit notification from the owner. Retire its retained hover.
        _cursorPosition = null;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(CancelInputSessions); cleanup.Run(() => SetHover(null, null));
        cleanup.Run(ClearFocus); cleanup.ThrowIfAny();
    }
    internal IDrawingPopupSurfaceHost? PopupSurfaceHost => _popupSurfaceHost;
    internal DrawingPopupPresentationMode ResolvePopupPresentationMode(IDrawingPopupPresentation popup) =>
        (_popups ??= new(this)).ResolvePresentationMode(popup);
    public void SetPopupSurfaceHost(IDrawingPopupSurfaceHost? host)
    {
        if (ReferenceEquals(_popupSurfaceHost, host)) return;
        _popups?.CloseNativePopups();
        _popupSurfaceHost = host;
    }
    private void ClosePopupsForFocusLoss() => _popups?.DismissForFocusLoss(
        _nativeFocusTransfer ?? (TryGetNativeFocus(out var host, out _) ? host : null));
    void IDrawingPopupHost.MountPopup(IDrawingPopupPresentation popup)
    { (_popups ??= new(this)).MountPopup(popup); SyncNativeHosts(); }
    void IDrawingPopupHost.UnmountPopup(IDrawingPopupPresentation popup)
    { _popups?.UnmountPopup(popup); SyncNativeHosts(); }
    internal DrawingPopupHost.ViewportBackdrop? FindPopupBackdrop(IDrawingViewportPopupPresentation popup) =>
        _popups?.FindBackdrop(popup);
    internal void FocusPopupContent(DrawingPopup popup)
    {
        if (TabOrderElements(popup).FirstOrDefault(element => element.Focusable && Usable(element) && IsSequentialTabStop(element)) is { } first)
            FocusSequentialElement(first, reverse: false);
    }
    private void RefreshPopups() { _popups?.Refresh(); RefreshEffectiveViewports(); }
    private bool DismissPopup(PointerEventArgs e) => e.X is double x && e.Y is double y &&
        _popups?.DismissPointer(e, HitTest(new Point(x, y))) == true;
    public bool PreviewNativePointerPressed(PointerEventArgs args)
    {
        if (args is null) throw new ArgumentNullException(nameof(args));
        if (IsDisposed || !IsInputEnabled || args.Handled) return true;
        if (_popups?.HasOpenPopups != true || args.Phase != PointerPhase.Pressed || !PrimaryPress(args) ||
            args.X is not double x || args.Y is not double y || double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y)) return false;
        using var presentation = DrawingPresentationScope.Enter();
        using var timing = RenderPerformanceDiagnostics.Begin("Scene.Input.NativePointerPreview", nameof(DrawingScene));
        using var update = BeginUpdate();
        // The native editor owns focus, selection and capture. Only the common
        // popup policy runs here, including its pass-through and modal rules.
        return DismissPopup(args);
    }
    internal IDrawingSequentialFocusScope? PopupTabScope { get; private set; }
    internal void ForwardPopupTab(KeyEventArgs e, IDrawingElement? origin)
    {
        var previous = PopupTabScope; PopupTabScope = SequentialFocusScope(origin);
        try { OnKeyDown(e); }
        finally { PopupTabScope = previous; }
    }
    private bool DismissPopup(KeyEventArgs e)
    {
        var previous = PopupTabScope;
        if (MatchSceneCommand(e, DrawingSceneCommands.MoveFocusNext, DrawingSceneCommands.MoveFocusPrevious) is not null) PopupTabScope = SequentialFocusScope(_focused) ?? previous;
        try { if (_popups?.DismissKey(e) != true) return false; RememberPopupKey(e); return true; }
        finally { PopupTabScope = previous; }
    }
    private void ClosePopups() => _popups?.CloseAll();
}
