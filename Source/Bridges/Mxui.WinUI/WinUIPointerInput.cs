using PointerUpdateKind = Microsoft.UI.Input.PointerUpdateKind;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Platform;

namespace MicroSugar.Mxui.WinUI;

// The same XAML lease serves factory panels and every drawing surface backend.
// Contacts are independent: ending a second finger must not end the first drag.
internal sealed class WinUIPointerInput : IDisposable
{
    private readonly FrameworkElement _root;
    private readonly Action<PointerEventArgs> _report;
    private readonly bool _consume;
    private readonly WindowsPointerContacts _contacts = new();
    private readonly Dictionary<int, Pointer> _captures = new();
    private readonly Dictionary<int, int> _mouseButtons = new();
    private bool _disposed;
    private readonly long _hitTestSubscription;
    private readonly long _visibilitySubscription;
    private DependencyObject? _scope;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DependencyObject, List<WeakReference<WinUIPointerInput>>> Scopes = new();
    internal WinUIPointerInput(FrameworkElement root, Action<PointerEventArgs> report, bool consume = false)
    {
        _root = root; _report = report; _consume = consume;
        root.PointerPressed += Pressed; root.PointerMoved += Moved; root.PointerReleased += Released;
        root.PointerEntered += Entered; root.PointerExited += Exited; root.PointerWheelChanged += Wheel;
        root.PointerCanceled += Canceled; root.PointerCaptureLost += Canceled;
        root.Loaded += Loaded; root.Unloaded += Unloaded;
        if (!consume) root.LostFocus += LostFocus; // Surface focus has its own settled transfer policy.
        _hitTestSubscription = root.RegisterPropertyChangedCallback(UIElement.IsHitTestVisibleProperty, (_, _) => { if (!EnabledInput) Cancel(); });
        _visibilitySubscription = root.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => { if (!EnabledInput) Cancel(); });
        RegisterScope();
    }
    private bool EnabledInput => !_disposed && _root.IsHitTestVisible && _root.Visibility == Visibility.Visible;
    private void Loaded(object sender, RoutedEventArgs e) => RegisterScope();
    private void RegisterScope()
    {
        var scope = _root.XamlRoot?.Content;
        if (ReferenceEquals(scope, _scope)) return;
        UnregisterScope(); _scope = scope;
        if (scope is not null) Scopes.GetOrCreateValue(scope).Add(new(this));
    }
    private void UnregisterScope()
    {
        if (_scope is not null && Scopes.TryGetValue(_scope, out var inputs))
            inputs.RemoveAll(item => !item.TryGetTarget(out var input) || ReferenceEquals(input, this));
        _scope = null;
    }
    internal static void CancelWindow(DependencyObject? content)
    {
        if (content is null || !Scopes.TryGetValue(content, out var inputs)) return;
        Exception? failure = null;
        foreach (var item in inputs.ToArray()) if (item.TryGetTarget(out var input))
            try { input.Cancel(); } catch (Exception error) { failure ??= error; }
        inputs.RemoveAll(item => !item.TryGetTarget(out _));
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private void Pressed(object sender, PointerRoutedEventArgs e)
    {
        if (!EnabledInput || DispatchMouseTransition(e) || _contacts.TryGet((int)e.Pointer.PointerId, out _)) return;
        var point = e.GetCurrentPoint(_root);
        if (!point.IsInContact) return;
        var args = Args(e, PointerPhase.Pressed);
        if (_consume) e.Handled = true;
        try { _contacts.Deliver(args, a =>
        {
            if (a.Phase == PointerPhase.Pressed && _root.CapturePointer(e.Pointer)) _captures[a.PointerId!.Value] = e.Pointer;
            _report(a);
        }); }
        catch { Release((int)e.Pointer.PointerId); throw; }
    }
    private void Moved(object sender, PointerRoutedEventArgs e)
    { if (EnabledInput && !DispatchMouseTransition(e)) Report(e, PointerPhase.Moved); }
    private void Entered(object sender, PointerRoutedEventArgs e)
    { if (EnabledInput) Report(e, PointerPhase.Entered); }
    private void Exited(object sender, PointerRoutedEventArgs e)
    { if (!_disposed) Report(e, PointerPhase.Exited); }
    private void Wheel(object sender, PointerRoutedEventArgs e)
    {
        if (!EnabledInput) return;
        var args = Args(e, PointerPhase.WheelChanged); _report(args); e.Handled |= args.Handled;
    }
    private void Report(PointerRoutedEventArgs e, PointerPhase phase)
    {
        var args = Args(e, phase);
        if (_contacts.Deliver(args, _report)) e.Handled |= _consume || args.Handled;
    }
    private void Released(object sender, PointerRoutedEventArgs e)
    {
        if (_disposed || DispatchMouseTransition(e)) return;
        var id = (int)e.Pointer.PointerId;
        try { Report(e, PointerPhase.Released); }
        finally { Release(id); }
    }
    private void Canceled(object sender, PointerRoutedEventArgs e)
    {
        var id = (int)e.Pointer.PointerId;
        try
        {
            if (_mouseButtons.Remove(id)) ReportMouseCancellation(id);
            _contacts.Cancel(id, _report);
        }
        finally { Release(id); }
    }
    private bool DispatchMouseTransition(PointerRoutedEventArgs e)
    {
        if (!_consume || e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Mouse) return false;
        var kind = e.GetCurrentPoint(_root).Properties.PointerUpdateKind;
        var (button, pressed) = kind switch
        {
            PointerUpdateKind.LeftButtonPressed => (MouseButton.Left, true),
            PointerUpdateKind.RightButtonPressed => (MouseButton.Right, true),
            PointerUpdateKind.MiddleButtonPressed => (MouseButton.Middle, true),
            PointerUpdateKind.XButton1Pressed => (MouseButton.X1, true),
            PointerUpdateKind.XButton2Pressed => (MouseButton.X2, true),
            PointerUpdateKind.LeftButtonReleased => (MouseButton.Left, false),
            PointerUpdateKind.RightButtonReleased => (MouseButton.Right, false),
            PointerUpdateKind.MiddleButtonReleased => (MouseButton.Middle, false),
            PointerUpdateKind.XButton1Released => (MouseButton.X1, false),
            PointerUpdateKind.XButton2Released => (MouseButton.X2, false),
            _ => (MouseButton.None, false),
        };
        if (button == MouseButton.None) return false;
        e.Handled = true;
        var id = (int)e.Pointer.PointerId;
        _mouseButtons.TryGetValue(id, out var before);
        var mask = 1 << (int)button;
        if (((before & mask) != 0) == pressed) return true;
        var after = pressed ? before | mask : before & ~mask;
        if (after == 0) _mouseButtons.Remove(id);
        else _mouseButtons[id] = after;
        try
        {
            if (pressed && before == 0 && _root.CapturePointer(e.Pointer)) _captures[id] = e.Pointer;
            _report(Args(e, pressed ? PointerPhase.Pressed : PointerPhase.Released, button));
        }
        catch
        {
            if (_mouseButtons.Remove(id)) ReportMouseCancellation(id);
            Release(id);
            throw;
        }
        finally { if (after == 0 && !_mouseButtons.ContainsKey(id)) Release(id); }
        return true;
    }

    private void ReportMouseCancellation(int id)
        => _report(new(PointerPhase.Cancelled, PointerDeviceType.Mouse) { PointerId = id });

    // Windows reports positive horizontal deltas for rightward input. Mxui
    // uses positive deltas for left/up, matching WinForms and Wasm.
    internal static (double? X, double? Y) WheelDeltas(bool horizontal, int delta)
        => horizontal ? (-(double)delta, null) : (null, delta);

    private PointerEventArgs Args(PointerRoutedEventArgs e, PointerPhase phase, MouseButton? mouseButton = null)
    {
        var point = e.GetCurrentPoint(_root); var props = point.Properties;
        var device = e.Pointer.PointerDeviceType switch
        {
            Microsoft.UI.Input.PointerDeviceType.Mouse => PointerDeviceType.Mouse,
            Microsoft.UI.Input.PointerDeviceType.Touch => PointerDeviceType.Touch,
            Microsoft.UI.Input.PointerDeviceType.Pen => props.IsEraser ? PointerDeviceType.Eraser : PointerDeviceType.Pen,
            _ => PointerDeviceType.Unknown
        };
        var id = (int)e.Pointer.PointerId;
        var button = _contacts.TryGet(id, out var press) ? press.Button :
            device == PointerDeviceType.Touch ? MouseButton.Left : props.IsEraser || props.IsBarrelButtonPressed || props.IsRightButtonPressed ? MouseButton.Right :
            props.IsLeftButtonPressed ? MouseButton.Left : props.IsMiddleButtonPressed ? MouseButton.Middle :
            props.IsXButton1Pressed ? MouseButton.X1 : props.IsXButton2Pressed ? MouseButton.X2 : MouseButton.None;
        var wheel = phase == PointerPhase.WheelChanged
            ? WheelDeltas(props.IsHorizontalMouseWheel, props.MouseWheelDelta)
            : default;
        return new(phase, device)
        {
            PointerId = id, X = point.Position.X, Y = point.Position.Y, Timestamp = point.Timestamp / 1000d,
            Button = phase is PointerPhase.Pressed or PointerPhase.Released ? mouseButton ?? button : MouseButton.None,
            Modifiers = ((e.KeyModifiers & Windows.System.VirtualKeyModifiers.Control) != 0 ? ModifierKeys.Ctrl : 0) |
                ((e.KeyModifiers & Windows.System.VirtualKeyModifiers.Shift) != 0 ? ModifierKeys.Shift : 0) |
                ((e.KeyModifiers & Windows.System.VirtualKeyModifiers.Menu) != 0 ? ModifierKeys.Alt : 0),
            Pressure = device is PointerDeviceType.Touch or PointerDeviceType.Pen or PointerDeviceType.Eraser ? props.Pressure : null,
            ContactWidth = device == PointerDeviceType.Touch ? props.ContactRect.Width : null,
            ContactHeight = device == PointerDeviceType.Touch ? props.ContactRect.Height : null,
            TiltX = device is PointerDeviceType.Pen or PointerDeviceType.Eraser ? props.XTilt : null,
            TiltY = device is PointerDeviceType.Pen or PointerDeviceType.Eraser ? props.YTilt : null,
            Twist = device is PointerDeviceType.Pen or PointerDeviceType.Eraser ? props.Twist : null,
            DeltaX = wheel.X,
            DeltaY = wheel.Y,
            // 120 units of a precision touchpad are also 120 DIP of travel.
            IsPreciseWheel = phase == PointerPhase.WheelChanged && e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Touchpad,
            NativeEvent = e
        };
    }
    private void Release(int id)
    {
        if (_captures.Remove(id, out var pointer)) _root.ReleasePointerCapture(pointer);
    }
    internal void Cancel()
    {
        var captures = _captures.Values.ToArray(); _captures.Clear();
        var mouse = _mouseButtons.Keys.ToArray();
        _mouseButtons.Clear();
        try
        {
            try { _contacts.Cancel(null, _report); }
            finally { foreach (var id in mouse) ReportMouseCancellation(id); }
        }
        finally { foreach (var pointer in captures) _root.ReleasePointerCapture(pointer); }
    }
    private void Unloaded(object sender, RoutedEventArgs e) { UnregisterScope(); Cancel(); }
    private void LostFocus(object sender, RoutedEventArgs e)
    {
        if (_root.DispatcherQueue.TryEnqueue(() => { if (!_disposed) ReconcileFocus(); })) return;
        ReconcileFocus();
    }
    private void ReconcileFocus()
    {
        // A transfer among native editors inside this root keeps the contact.
        var focused = _root.XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as DependencyObject : null;
        for (var node = focused; node is not null; node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, _root)) return;
        Cancel();
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        _root.PointerPressed -= Pressed; _root.PointerMoved -= Moved; _root.PointerReleased -= Released;
        _root.PointerEntered -= Entered; _root.PointerExited -= Exited; _root.PointerWheelChanged -= Wheel;
        _root.PointerCanceled -= Canceled; _root.PointerCaptureLost -= Canceled;
        _root.Loaded -= Loaded; _root.Unloaded -= Unloaded; _root.LostFocus -= LostFocus;
        _root.UnregisterPropertyChangedCallback(UIElement.IsHitTestVisibleProperty, _hitTestSubscription);
        _root.UnregisterPropertyChangedCallback(UIElement.VisibilityProperty, _visibilitySubscription);
        UnregisterScope();
        Cancel();
    }
}
