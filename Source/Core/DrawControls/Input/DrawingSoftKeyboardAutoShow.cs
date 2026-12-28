using System.ComponentModel;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>One scene's automatic policy, driven by committed focus and observed
/// capabilities. It never opens a render host, queries on every frame or owns an input method.</summary>
internal sealed class DrawingSoftKeyboardAutoShow : IDisposable
{
    private sealed class NativeOwner { internal WeakReference<DrawingSoftKeyboardAutoShow>? Owner; }
    private static readonly ConditionalWeakTable<IWindow, NativeOwner> NativeOwners = new();
    private readonly DrawingScene _scene;
    private readonly IMxuiApplication _application;
    private readonly DrawingSoftKeyboardOptions _options;
    private readonly List<IDisposable> _subscriptions = new();
    private IWindow? _window;
    private IWindowEnvironment? _environment;
    private WindowTextInputFocus? _nativeFocus;
    private IDisposable? _environmentLease, _nativeLease, _targetLease;
    private IDisposable? _focusLossWork;
    private ITextInputTarget? _focusTarget;
    private DrawingSoftKeyboard? _keyboard, _automatic;
    private AutomaticAnchor? _anchor;
    private bool _dismissed, _ownsOpen, _changing, _updating, _again, _disposed, _settledFocusLoss;
    internal DrawingSoftKeyboardAutoShow(DrawingScene scene, IMxuiApplication application)
    {
        _scene = scene; _application = application; _options = application.GetDrawingSoftKeyboardOptions();
        try
        {
            scene.Loaded += Changed; scene.Unloaded += Unloaded; scene.GotFocus += Changed; scene.LostFocus += Changed;
            scene.WindowChanged += WindowChanged; scene.InputFocusChanged += Changed; scene.SoftKeyboardsChanged += Changed;
            _subscriptions.Add(new WeakPropertySubscription<DrawingSoftKeyboardAutoShow>(_options, this, static (owner, _, args) =>
            { if (args.PropertyName is null or nameof(DrawingSoftKeyboardOptions.AutoShow)) owner.Request(); }));
            if (application.Keyboard is IHardwareKeyboardSource hardware)
                _subscriptions.Add(new WeakEventSubscription<IHardwareKeyboardSource, DrawingSoftKeyboardAutoShow>(hardware, this,
                    static (source, handler) => source.HardwareKeyboardChanged += handler,
                    static (source, handler) => source.HardwareKeyboardChanged -= handler, static (owner, _, _) => owner.Request()));
            ConnectWindow(); Request();
        }
        catch { Dispose(); throw; }
    }
    private void Changed(object? sender, EventArgs args) => Request();
    private void WindowChanged(object? sender, EventArgs args) { ConnectWindow(); Request(); }
    private void ConnectWindow()
    {
        var window = _scene.Window;
        if (ReferenceEquals(window, _window)) return;
        ReleaseNativeOwner(); CloseOwned(); SetKeyboard(null); SetTarget(null);
        _environmentLease?.Dispose(); _nativeLease?.Dispose(); _environmentLease = _nativeLease = null;
        _window = window; _environment = window?.GetWindowEnvironment(); _nativeFocus = window is null ? null : WindowTextInputFocus.For(window);
        if (_environment is { } environment)
            _environmentLease = new WeakEventSubscription<IWindowEnvironment, DrawingSoftKeyboardAutoShow, WindowEnvironmentChangedEventArgs>(environment, this,
                static (source, handler) => source.Changed += handler, static (source, handler) => source.Changed -= handler,
                static (owner, _, _) => owner.Request());
        if (_nativeFocus is { } focus)
            _nativeLease = new WeakEventSubscription<WindowTextInputFocus, DrawingSoftKeyboardAutoShow>(focus, this,
                static (source, handler) => source.Changed += handler, static (source, handler) => source.Changed -= handler,
                static (owner, _, _) => owner.Request());
    }
    private void Request()
    {
        if (_disposed) return;
        if (_application.Dispatcher.IsInvokeRequired)
        {
            var weak = new WeakReference<DrawingSoftKeyboardAutoShow>(this);
            _application.Dispatcher.Invoke(() => { if (weak.TryGetTarget(out var owner)) owner.Request(); }); return;
        }
        if (_updating) { _again = true; return; }
        _updating = true;
        try
        {
            var remaining = 32;
            do { if (--remaining < 0) throw new InvalidOperationException("Automatic keyboard state did not converge after 32 changes."); _again = false; Refresh(); }
            while (_again && !_disposed);
        }
        finally { _updating = false; }
    }
    private ITextInputTarget? ActiveTarget()
    {
        if (!_scene.IsPresentationLoaded || _scene.IsPresentationSuspended || _scene.IsDisposed || _window is null || !_scene.IsWindowActive) return null;
        var target = _nativeFocus is { IsNativeScope: true } native ? native.Target : _scene.IsFocused ? _scene.FocusedElement as ITextInputTarget : null;
        if (!DrawingSoftKeyboard.IsEditableTarget(target)) return null;
        return _scene.AllowsSoftKeyboardInput(target as IDrawingElement) ? target : null;
    }
    private void Refresh()
    {
        if (!_options.AutoShow) { CancelFocusSettlement(); CloseOwned(); SetKeyboard(null); SetTarget(null); ReleaseNativeOwner(); RetireAutomaticIfClosed(); return; }
        var conditions = (_application.Keyboard as IHardwareKeyboardSource)?.HardwareKeyboard == HardwareKeyboardPresence.Absent &&
            _environment?.Current.IsInputPaneVisible == false;
        if (!conditions) CloseOwned();
        var target = ActiveTarget();
        if (target is null && _focusTarget is not null && !_settledFocusLoss && _scene.IsPresentationLoaded &&
            (!_scene.IsFocused || _scene.FocusedElement is null) && _nativeFocus is not { IsNativeScope: true, Target: null })
        { WaitForFocusSettlement(); return; }
        CancelFocusSettlement();
        SetTarget(target);
        // Keyboard.AutoHideOnFocusLost owns focus-gap and opt-out semantics. The
        // service retains its opening ownership so an explicit disable can clean up.
        if (target is null) { ReleaseNativeOwner(); return; }
        if (_dismissed || !conditions) return;
        var keyboard = DrawingSoftKeyboard.GetLoadedKeyboards(_scene)
            .FirstOrDefault(value => !value.IsAutomaticKeyboard && value.CanServeAutomaticTarget(target));
        if (target is not IDrawingElement && !ClaimNativeOwner(keyboard is not null)) return;
        keyboard ??= EnsureAutomatic();
        if (!keyboard.CanServeAutomaticTarget(target)) { CloseOwned(); return; }
        if (!ReferenceEquals(_keyboard, keyboard)) { CloseOwned(); SetKeyboard(keyboard); }
        if (!keyboard.IsOpen)
        {
            _ownsOpen = true; _changing = true;
            try { keyboard.IsOpen = true; } finally { _changing = false; }
        }
    }
    private void SetTarget(ITextInputTarget? target)
    {
        if (ReferenceEquals(target, _focusTarget)) return;
        _focusTarget = target; _dismissed = false;
        _targetLease?.Dispose(); _targetLease = null;
        if (target is INotifyPropertyChanged changes)
            _targetLease = new WeakPropertySubscription<DrawingSoftKeyboardAutoShow>(changes, this, static (owner, _, args) =>
            { if (args.PropertyName is null or "IsReadOnly" or "IsEnabled" or "IsVisible") owner.Request(); });
    }
    private void SetKeyboard(DrawingSoftKeyboard? keyboard)
    {
        if (ReferenceEquals(keyboard, _keyboard)) return;
        if (_keyboard is { } old) old.PropertyChanged -= KeyboardChanged;
        _keyboard = keyboard; _ownsOpen = false;
        if (keyboard is not null) keyboard.PropertyChanged += KeyboardChanged;
    }
    private void KeyboardChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (_changing || args.PropertyName != nameof(DrawingSoftKeyboard.IsOpen) || _keyboard is not { } keyboard) return;
        _ownsOpen = false;
        if (!keyboard.IsOpen && _focusTarget is not null) _dismissed = true;
    }
    private void CloseOwned()
    {
        if (!_ownsOpen) return; _ownsOpen = false;
        if (_keyboard is not { IsDisposed: false, IsOpen: true } keyboard) return;
        _changing = true; try { keyboard.IsOpen = false; } finally { _changing = false; }
    }
    private DrawingSoftKeyboard EnsureAutomatic()
    {
        if (_automatic is { IsDisposed: false } existing) return existing;
        var keyboard = _options.KeyboardFactory is { } create ? create(_application) ??
            throw new InvalidOperationException("The automatic keyboard factory returned null.") : new DrawingSoftKeyboard();
        if (keyboard.IsDisposed || keyboard.VisualParent is not null || keyboard.LogicalParent is not null)
            throw new InvalidOperationException("An automatic keyboard factory must create a live, unparented keyboard.");
        _automatic = keyboard;
        try
        {
            keyboard.IsAutomaticKeyboard = true; keyboard.IsOpen = false;
            keyboard.TemplateApplied += AutomaticTemplateApplied;
            if (_options.InputMethodFactory is { } method && keyboard.InputMethod is null) keyboard.InputMethod = method(_application);
            var anchor = _anchor = new AutomaticAnchor { Child = keyboard };
            _scene.Children.Add(anchor); keyboard.ApplyTemplate();
            if (!ContainsViewport(keyboard.TemplateRoot))
                throw new InvalidOperationException("Automatic drawing keyboards require a DrawingSoftKeyboardViewportPresenter in their theme template. Provide a compatible theme or KeyboardFactory; an inline-only template cannot be silently hidden.");
            return keyboard;
        }
        catch { RetireAutomatic(); throw; }
    }
    private static bool ContainsViewport(IDrawingElement? element) => element is DrawingSoftKeyboardViewportPresenter ||
        element is IDrawingContainer container && container.Children.Any(ContainsViewport);
    private static void AutomaticTemplateApplied(object? sender, EventArgs args)
    {
        if (sender is DrawingSoftKeyboard keyboard && !ContainsViewport(keyboard.TemplateRoot))
            throw new InvalidOperationException("The automatic keyboard theme must retain a DrawingSoftKeyboardViewportPresenter.");
    }
    private bool ClaimNativeOwner(bool preferManual)
    {
        if (_window is not { } window) return false;
        var entry = NativeOwners.GetValue(window, static _ => new());
        if (entry.Owner is { } weak && weak.TryGetTarget(out var other) && !ReferenceEquals(other, this) &&
            !other._disposed && other._options.AutoShow && ReferenceEquals(other._window, window) && other.ActiveTarget() is not null)
        {
            if (!preferManual || other._keyboard is { IsAutomaticKeyboard: false }) return false;
            entry.Owner = new(this); other.CloseOwned(); other.SetKeyboard(null); return true;
        }
        entry.Owner = new(this); return true;
    }
    private void ReleaseNativeOwner()
    {
        if (_window is { } window && NativeOwners.TryGetValue(window, out var entry) && entry.Owner is { } weak &&
            weak.TryGetTarget(out var owner) && ReferenceEquals(owner, this)) entry.Owner = null;
    }
    private void Unloaded(object? sender, EventArgs args)
    { CancelFocusSettlement(); CloseOwned(); SetKeyboard(null); SetTarget(null); ReleaseNativeOwner(); RetireAutomatic(); }
    private void WaitForFocusSettlement()
    {
        if (_focusLossWork is not null) return;
        _focusLossWork = _scene.SubscribeFrames(_scene, _ =>
        {
            _focusLossWork = null; _settledFocusLoss = true;
            try { Request(); } finally { _settledFocusLoss = false; }
            return false;
        });
    }
    private void CancelFocusSettlement() { var work = _focusLossWork; _focusLossWork = null; work?.Dispose(); }
    private void RetireAutomaticIfClosed() { if (_automatic is { IsOpen: false }) RetireAutomatic(); }
    private void RetireAutomatic()
    {
        var anchor = _anchor; var keyboard = _automatic; _anchor = null; _automatic = null;
        if (ReferenceEquals(_keyboard, keyboard)) SetKeyboard(null);
        var cleanup = new DrawingNotificationBatch();
        if (anchor is not null) cleanup.Run(() => _scene.Children.Remove(anchor));
        if (keyboard is not null) { keyboard.TemplateApplied -= AutomaticTemplateApplied; cleanup.Run(keyboard.Dispose); }
        if (anchor is not null) cleanup.Run(anchor.Dispose);
        cleanup.ThrowIfAny();
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        _scene.Loaded -= Changed; _scene.Unloaded -= Unloaded; _scene.GotFocus -= Changed; _scene.LostFocus -= Changed;
        _scene.WindowChanged -= WindowChanged; _scene.InputFocusChanged -= Changed; _scene.SoftKeyboardsChanged -= Changed;
        var cleanup = new DrawingNotificationBatch(); cleanup.Run(CancelFocusSettlement); cleanup.Run(CloseOwned); cleanup.Run(() => SetKeyboard(null));
        cleanup.Run(() => SetTarget(null)); cleanup.Run(ReleaseNativeOwner); cleanup.Run(RetireAutomatic);
        cleanup.Run(() => _environmentLease?.Dispose()); cleanup.Run(() => _nativeLease?.Dispose()); cleanup.Run(() => _targetLease?.Dispose());
        foreach (var subscription in _subscriptions) cleanup.Run(subscription.Dispose);
        _subscriptions.Clear(); _window = null; _environment = null; _nativeFocus = null; cleanup.ThrowIfAny();
    }
    private sealed class AutomaticAnchor : DrawingDecorator
    {
        public AutomaticAnchor() { Theme = null; Focusable = false; }
        protected override Size MeasureOverride(Size constraint) { Child?.Measure(0, 0); return Size.Zero; }
        protected override void ArrangeOverride(Size size) => Child?.Arrange(new Rect(0, 0, 0, 0));
        protected override void OnDraw(IDrawingContext context) { }
    }
}
