using MicroSugar.Mxui.GTK.Native.Gtk;
using NativeEventSignal = MicroSugar.Mxui.GTK.Native.Gdk.EventSignal;
using NativePointer = MicroSugar.Mxui.GTK.Native.Gdk.PointerEvent;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK.Rendering;

// GTK3 events use application pixels; Core drawing content uses logical DIP.
// WindowHandler owns keyboard routing; this lease owns only pointer and focus signals.
internal sealed partial class GtkSurfaceInput : IRenderSurfaceInputFeature, IRenderSurfaceDirectInputFeature,
    IRenderSurfaceTextInputFeature, IDisposable, IKeyboardCompositionSource
{
    public bool IsComposing => _textBinding?.IsComposing == true;
    private readonly Widget _area;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private Binding? _binding;
    private TextBinding? _textBinding;
    private IntPtr _observedToplevel;
    private NativeEventSignal? _focusIn;
    private Native.Gdk.WidgetSignal? _topDestroy;
    private bool CanFocus => Native.Abi.gtk_widget_get_can_focus(_area.Handle) != 0;
    private bool Sensitive => Native.Abi.gtk_widget_get_sensitive(_area.Handle) != 0;
    private bool HasFocus => Native.Abi.gtk_widget_has_focus(_area.Handle) != 0;

    private IntPtr Toplevel
    {
        get
        {
            var top = Native.Abi.gtk_widget_get_toplevel(_area.Handle);
            return top != IntPtr.Zero && Native.Abi.g_type_check_instance_is_a(top, Native.Abi.gtk_window_get_type()) != 0
                ? top : IntPtr.Zero;
        }
    }
    // 启动焦点的防重标志：真正拿到焦点才消耗（语义同 Android 的 _initialFocusPending）。
    private bool _initialFocusPending = true;
    private bool _enabled = true;
    private bool _disposed;

    internal GtkSurfaceInput(Widget area) => _area = area;

    internal unsafe bool ForwardNativeScroll(IntPtr input)
    {
        if (_disposed || !_enabled || _binding is null) return false;
        var window = Native.Abi.gtk_widget_get_window(_area.Handle);
        var source = Native.Abi.gdk_event_get_window(input);
        if (source == IntPtr.Zero || window == IntPtr.Zero) return false;
        int sx, sy, ax, ay;
        Native.Abi.gdk_window_get_origin(source, (IntPtr)(&sx), (IntPtr)(&sy));
        Native.Abi.gdk_window_get_origin(window, (IntPtr)(&ax), (IntPtr)(&ay));
        var origin = CaretRectangle(_area, new Rect(0, 0, 0, 0));
        var e = new NativePointer(input);
        return _binding.DispatchWheel(e, e.X + sx - ax - origin.X, e.Y + sy - ay - origin.Y);
    }

    private void Check()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Input requires the GTK UI thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(GtkSurfaceInput));
    }

    public IDisposable BindInput(IView view, IPointerTarget target)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        return BindInput(target, view.OnGotFocus, view.OnLostFocus);
    }

    public IDisposable BindInput(IPointerTarget target, Action<EventArgs> gotFocus, Action<EventArgs> lostFocus)
    {
        Check();
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (gotFocus is null) throw new ArgumentNullException(nameof(gotFocus));
        if (lostFocus is null) throw new ArgumentNullException(nameof(lostFocus));
        if (_binding is not null) throw new InvalidOperationException("Input already bound.");
        return _binding = new Binding(this, target, gotFocus, lostFocus);
    }

    public void SetInputEnabled(bool enabled, bool focusable)
    {
        Check();
        if (!enabled) ReleasePointer();
        _enabled = enabled;
        Native.Abi.gtk_widget_set_sensitive(_area.Handle, enabled ? 1 : 0);
        Native.Abi.gtk_widget_set_can_focus(_area.Handle, enabled && focusable ? 1 : 0);
        if (enabled && focusable) RetryInitialFocus();
    }

    /// <summary>
    /// 把键盘焦点交给画布 —— <b>必须先让顶层窗口拿到键盘焦点</b>。
    ///
    /// <para>
    /// 2026-10-04 实测（RenderSample.GTK / GTK3，证据见
    /// <c>outputs/gtk3-textbox-no-input/</c>）：Input 页输入框不收任何字符。逐点诊断得到
    /// <c>canFocus=True realized=True</c>、场景也正常发布了光标矩形，但
    /// <c>GrabFocus()</c> <b>同步失败</b>（紧接着读回 <c>HasFocus</c> 已是 false），而同一时刻
    /// 顶层窗口报 <c>IsActive=False</c>、<c>CanFocus=False</c>，父链却是正常的
    /// <c>SurfaceArea → Layout → Layout → Window</c>、事件掩码也含 KeyPressMask。
    /// 结论：<b>焦点卡在顶层窗口这一层</b>，画布本身没问题。
    /// </para>
    ///
    /// <para>
    /// 连带后果（同一个前提）：<c>IMMulticontext.FocusIn()</c> 永不调用 ⇒
    /// <c>KeyPress</c> 处理器的 <c>if (_focused …)</c> 恒假 ⇒ 文本、方向键、Tab 遍历、
    /// AccessKey、KeyBinding 全部失效。日志里 <c>IM FocusIn / KeyPress / IM Commit</c>
    /// 三条一次都没出现，可作判别依据。
    /// </para>
    ///
    /// <para>
    /// 处置与 Android 桥的 <c>RetryInitialFocus</c> 同构：挂窗/窗口获焦时各补一次，
    /// 用 <c>_initialFocusPending</c> 防重入，拿到焦点才消耗该标志。
    /// </para>
    /// </summary>
    internal void RequestAreaFocus()
    {
        if (_disposed || !_enabled || !CanFocus || !Sensitive) return;
        ObserveToplevel();
        // 窗口还没 active 时 GrabFocus 会被 GTK 当场拒绝（见上方实测）；先把它点亮。
        if (_observedToplevel != IntPtr.Zero && Native.Abi.gtk_window_is_active(_observedToplevel) == 0) Native.Abi.gtk_window_present(_observedToplevel);
        Native.Abi.gtk_widget_grab_focus(_area.Handle);
        if (HasFocus) _initialFocusPending = false;
    }

    /// <summary>窗口真正拿到键盘焦点时补一次；与 Android 的窗口获焦重试同一时机。</summary>
    internal void RetryInitialFocus()
    {
        if (_disposed || !_initialFocusPending) return;
        if (!_enabled || !CanFocus || !Sensitive) return;
        var top = Toplevel;
        if (top == IntPtr.Zero || Native.Abi.gtk_window_is_active(top) == 0) return;
        RequestAreaFocus();
    }

    private void DisconnectToplevel()
    {
        _focusIn?.Disconnect(_observedToplevel);
        _topDestroy?.Disconnect(_observedToplevel);
        _focusIn = null;
        _topDestroy = null;
        _observedToplevel = IntPtr.Zero;
    }

    /// <summary>
    /// 订阅顶层窗口的获焦事件。<c>Widget.Toplevel</c> 在控件尚未接进层级时返回它自己，
    /// <c>as GtkWindow</c> 得到 null —— 所以每次需要时重挂一次，窗口换了也能跟上。
    /// </summary>
    private void ObserveToplevel()
    {
        var top = Toplevel;
        if (top == _observedToplevel) return;
        DisconnectToplevel();
        _observedToplevel = top;
        if (top == IntPtr.Zero) return;
        _topDestroy = new Native.Gdk.WidgetSignal(top, "destroy", DisconnectToplevel);
        _focusIn = new NativeEventSignal(top, "focus-in-event", _ => { RetryInitialFocus(); return false; });
    }

    public bool RequestFocus()
    {
        Check();
        if (!CanFocus || !Sensitive) return false;
        RequestAreaFocus();
        return HasFocus;
    }

    public void ReleasePointer()
    {
        Check();
        _binding?.Cancel();
    }

    public IDisposable BindTextInput(Action<TextInputEventArgs> committed,
        Action<TextCompositionEventArgs> composing)
    {
        Check();
        if (committed is null) throw new ArgumentNullException(nameof(committed));
        if (composing is null) throw new ArgumentNullException(nameof(composing));
        if (_textBinding is not null) throw new InvalidOperationException("Text input already bound.");
        _textBinding = new TextBinding(this, committed, composing); _textBinding.SetContentType(TextInputMethod.DirectInput(_contentType, _inputMethodEnabled));
        return _textBinding;
    }
    public void SetCaretBounds(Rect? bounds)
    {
        Check();
        _textBinding?.SetCaretBounds(bounds);
    }

    public void Dispose()
    {
        if (_disposed) return;
        Check();
        try
        {
            DisconnectToplevel();
            try { _textBinding?.Dispose(); } finally { _binding?.Dispose(); }
        }
        finally { _disposed = true; }
    }

    // CursorLocation is relative to ClientWindow. A windowless GLArea borrows
    // an ancestor GdkWindow, so its allocated origin must be included.
    internal static (int X, int Y, int Width, int Height) CaretRectangle(Widget area, Rect bounds)
    {
        var scale = GtkViewLayout.GetLogicalToGtkScale(area);
        var x = 0; var y = 0;
        if (Native.Abi.gtk_widget_get_has_window(area.Handle) == 0)
        {
            var owner = Native.Abi.gtk_widget_get_parent(area.Handle);
            while (owner != IntPtr.Zero && Native.Abi.gtk_widget_get_has_window(owner) == 0) owner = Native.Abi.gtk_widget_get_parent(owner);
            if (owner != IntPtr.Zero) Native.Gtk.Allocation.Translate(area.Handle, owner, 0, 0, out x, out y);
        }
        return (x + (int)Math.Round(bounds.X * scale), y + (int)Math.Round(bounds.Y * scale),
            Math.Max(1, (int)Math.Ceiling(bounds.Width * scale)), Math.Max(1, (int)Math.Ceiling(bounds.Height * scale)));
    }

    private sealed class TextBinding : IDisposable
    {
        private readonly GtkSurfaceInput _owner;
        private readonly Native.Gtk.InputContext _context = new();
        internal void SetContentType(TextInputContentType type) =>
            _context.SetPurpose((int)MicroSugar.Mxui.PlatformPreferences.GtkTextInputPurpose.For(type));
        internal void SetAutomaticKeyboard(bool automatic) => _context.SetAutomaticKeyboard(automatic);
        private readonly Action<TextInputEventArgs> _committed;
        private readonly Action<TextCompositionEventArgs> _composing;
        private Rect? _caretBounds;
        private readonly Native.Gdk.WidgetSignal _realize, _unrealize;
        private readonly NativeEventSignal[] _signals;
        private bool _disposed, _focused, _contextConnected;
        internal bool IsComposing { get; private set; }
        private void PreeditStart()
        { IsComposing = true; _composing(new TextCompositionEventArgs(string.Empty)); }

        internal TextBinding(GtkSurfaceInput owner, Action<TextInputEventArgs> committed,
            Action<TextCompositionEventArgs> composing)
        {
            _owner = owner; _committed = committed; _composing = composing;
            var area = owner._area;
            var handle = area.Handle;
            Native.Abi.gtk_widget_add_events(handle, (int)(Native.Gdk.EventMask.KeyPressMask | Native.Gdk.EventMask.KeyReleaseMask |
                Native.Gdk.EventMask.FocusChangeMask));
            _realize = new Native.Gdk.WidgetSignal(handle, "realize", ConnectContext);
            _unrealize = new Native.Gdk.WidgetSignal(handle, "unrealize", DisconnectContext);
            _signals = new[]
            {
                new NativeEventSignal(handle, "key-press-event", FilterKey),
                new NativeEventSignal(handle, "key-release-event", FilterKey),
                new NativeEventSignal(handle, "focus-in-event", _ => { FocusIn(); return false; }),
                new NativeEventSignal(handle, "focus-out-event", _ => { FocusOut(); return false; })
            };
            ConnectContext();
        }
        internal void SetCaretBounds(Rect? bounds)
        {
            if (bounds is Rect rect &&
                (double.IsNaN(rect.X) || double.IsInfinity(rect.X) ||
                 double.IsNaN(rect.Y) || double.IsInfinity(rect.Y) ||
                 double.IsNaN(rect.Width) || double.IsInfinity(rect.Width) ||
                 double.IsNaN(rect.Height) || double.IsInfinity(rect.Height) ||
                 rect.Width < 0 || rect.Height < 0))
                throw new ArgumentOutOfRangeException(nameof(bounds));
            // The host may publish a null caret on every frame. Resetting an already
            // inactive IM context can synchronously emit another preedit notification.
            if (bounds is null && _caretBounds is null) return;
            _caretBounds = bounds;
            if (bounds is null)
            {
                IsComposing = false;
                if (_focused) { _context.FocusOut(); _context.Reset(); _focused = false; }
                _composing(new TextCompositionEventArgs(string.Empty));
                return;
            }
            if (!_contextConnected) return;
            if (_owner.HasFocus && !_focused) { _context.FocusIn(); _focused = true; }
            var cursor = CaretRectangle(_owner._area, bounds.Value);
            _context.SetCursor(cursor.X, cursor.Y, cursor.Width, cursor.Height);
        }

        private void ConnectContext()
        {
            if (_contextConnected) return;
            var window = Native.Abi.gtk_widget_get_window(_owner._area.Handle);
            if (window == IntPtr.Zero) return;
            _context.Connect(window, Commit, PreeditStart, PreeditChanged, PreeditEnd);
            _contextConnected = true;
            if (_caretBounds is { } caret) SetCaretBounds(caret);
        }

        private void DisconnectContext()
        {
            if (!_contextConnected) return;
            _contextConnected = false;
            // Disconnect before resetting the IM context: reset may emit preedit signals.
            _context.Disconnect();
            var wasComposing = IsComposing;
            var reset = _focused || wasComposing;
            IsComposing = false;
            if (_focused) { _focused = false; _context.FocusOut(); }
            if (reset) _context.Reset();
            _context.ClearClient();
            // Reset can no longer publish signals after detaching the handlers.
            if (wasComposing) _composing(new TextCompositionEventArgs(string.Empty));
        }

        private void FocusIn()
        { if (_contextConnected && _caretBounds is not null && !_focused) { _context.FocusIn(); _focused = true; } }
        private void FocusOut()
        {
            IsComposing = false;
            if (_focused) { _context.FocusOut(); _context.Reset(); _focused = false; }
            _composing(new TextCompositionEventArgs(string.Empty));
        }
        private bool FilterKey(IntPtr ev) => _focused && _context.FilterKeypress(ev);
        private void Commit(string text)
        { if (_focused && text.Length != 0) _committed(new TextInputEventArgs(text)); }
        private void PreeditChanged(string text) => _composing(new TextCompositionEventArgs(text));
        private void PreeditEnd()
        { IsComposing = false; _composing(new TextCompositionEventArgs(string.Empty)); }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            var area = _owner._area;
            _realize.Disconnect(area.Handle);
            _unrealize.Disconnect(area.Handle);
            foreach (var signal in _signals) signal.Disconnect(area.Handle);
            DisconnectContext();
            _context.Dispose();
            _owner._textBinding = null;
        }
    }

    private sealed class Binding : IDisposable
    {
        private readonly GtkSurfaceInput _owner;
        private readonly IPointerTarget _target;
        private readonly Action<EventArgs> _gotFocus, _lostFocus;
        private bool _disposed;
        private int _buttonsDown;
        private readonly NativeEventSignal[] _signals;

        internal Binding(GtkSurfaceInput owner, IPointerTarget target,
            Action<EventArgs> gotFocus, Action<EventArgs> lostFocus)
        {
            _owner = owner;
            _target = target;
            _gotFocus = gotFocus;
            _lostFocus = lostFocus;
            var area = owner._area;
            Native.Abi.gtk_widget_add_events(area.Handle, (int)(Native.Gdk.EventMask.ButtonPressMask | Native.Gdk.EventMask.ButtonReleaseMask |
                Native.Gdk.EventMask.PointerMotionMask | Native.Gdk.EventMask.ScrollMask | Native.Gdk.EventMask.SmoothScrollMask |
                Native.Gdk.EventMask.EnterNotifyMask | Native.Gdk.EventMask.LeaveNotifyMask | Native.Gdk.EventMask.TouchpadGestureMask |
                Native.Gdk.EventMask.FocusChangeMask));
            var handle = area.Handle;
            _signals = new[]
            {
                new NativeEventSignal(handle, "event", TouchPad),
                new NativeEventSignal(handle, "button-press-event", ev => { Press(new NativePointer(ev)); return false; }),
                new NativeEventSignal(handle, "button-release-event", ev => { Release(new NativePointer(ev)); return false; }),
                new NativeEventSignal(handle, "motion-notify-event", ev => { Move(new NativePointer(ev)); return false; }),
                new NativeEventSignal(handle, "scroll-event", Wheel),
                new NativeEventSignal(handle, "enter-notify-event", _ => { Enter(); return false; }),
                new NativeEventSignal(handle, "leave-notify-event", _ => { Exit(); return false; }),
                new NativeEventSignal(handle, "focus-in-event", _ => { FocusIn(); return false; }),
                new NativeEventSignal(handle, "focus-out-event", _ => { FocusOut(); return false; })
            };
        }

        private PointerEventArgs Pointer(PointerPhase phase, double x, double y, uint time,
            MouseButton button = MouseButton.None, uint state = 0, object? nativeEvent = null) => new(phase, PointerDeviceType.Mouse)
        {
            X = x, Y = y, Timestamp = time, PointerId = 0, Button = button, Modifiers = GtkKeyMap.ToModifiers((Native.Gdk.ModifierType)state), NativeEvent = nativeEvent, ReleaseNativeCapture = _owner.ReleasePointer
        };

        private double ToLogical(double value) => value / GtkViewLayout.GetLogicalToGtkScale(_owner._area);

        private static MouseButton Button(uint button) => button switch
        {
            1 => MouseButton.Left,
            2 => MouseButton.Middle,
            3 => MouseButton.Right,
            8 => MouseButton.X1,
            9 => MouseButton.X2,
            _ => MouseButton.None,
        };

        private void Press(NativePointer e)
        {
            var button = Button(e.Button);
            if (button == MouseButton.None || !_owner.Sensitive) return;
            var mask = 1 << (int)button;
            if ((_buttonsDown & mask) != 0) return;
            _buttonsDown |= mask;
            if (button == MouseButton.Left && _owner.CanFocus) _owner.RequestAreaFocus();
            var token = new Native.Gdk.ButtonPress(e.Handle);
            try { _target.OnPointerPressed(Pointer(PointerPhase.Pressed, ToLogical(e.X), ToLogical(e.Y), e.Time, button, e.State, token)); }
            catch { Cancel(); throw; }
            finally { token.Invalidate(); }
        }

        private void Release(NativePointer e)
        {
            var button = Button(e.Button);
            var mask = 1 << (int)button;
            if ((_buttonsDown & mask) == 0) return;
            _buttonsDown &= ~mask;
            _target.OnPointerReleased(Pointer(PointerPhase.Released, ToLogical(e.X), ToLogical(e.Y), e.Time, button, e.State));
        }

        private void Move(NativePointer e) =>
            _target.OnPointerMoved(Pointer(PointerPhase.Moved, ToLogical(e.X), ToLogical(e.Y), e.Time, state: e.State));

        private bool Wheel(IntPtr ev)
        {
            var e = new NativePointer(ev);
            return DispatchWheel(e, e.X, e.Y);
        }

        internal bool DispatchWheel(NativePointer input, double x, double y)
        {
            if (_disposed || !_owner._enabled) return false;
            var scroll = new Native.Gdk.EventScroll(input.Handle);
            var delta = GtkScrollInput.GetDelta(scroll);
            var pointer = new PointerEventArgs(PointerPhase.WheelChanged, PointerDeviceType.Mouse)
            {
                X = ToLogical(x), Y = ToLogical(y), Timestamp = input.Time,
                DeltaX = delta.X, DeltaY = delta.Y, IsPreciseWheel = scroll.IsTouchpad, PointerId = 0,
                Modifiers = GtkKeyMap.ToModifiers((Native.Gdk.ModifierType)input.State)
            };
            _target.OnPointerWheelChanged(pointer);
            return pointer.Handled;
        }

        // GdkEventTouchpadPinch / GdkEventTouchpadSwipe fields were not bound by GdkSharp; read the 64-bit C layout:
        // type, window, send_event, phase @17, n_fingers, time, x @24, y @32, dx @40, dy @48, (pinch) angle_delta @56, scale @64.
        private double _pinchScale = 1;
        private bool TouchPad(IntPtr native)
        {
            var type = (Native.Gdk.EventType)Native.Abi.gdk_event_get_event_type(native);
            if (type is not (Native.Gdk.EventType.TouchpadPinch or Native.Gdk.EventType.TouchpadSwipe) || IntPtr.Size != 8 || _disposed || !_owner._enabled ||
                _target is not ITouchPadGestureTarget target) return false;
            var phase = System.Runtime.InteropServices.Marshal.ReadByte(native, 17);
            double Field(int offset) => BitConverter.Int64BitsToDouble(System.Runtime.InteropServices.Marshal.ReadInt64(native, offset));
            var x = ToLogical(Field(24)); var y = ToLogical(Field(32));
            TouchPadGestureEventArgs? args = null;
            if (type == Native.Gdk.EventType.TouchpadSwipe)
            { if (phase == 1) args = new(TouchPadGestureKind.Swipe, ToLogical(Field(40)), ToLogical(Field(48))) { X = x, Y = y }; }
            else if (phase == 0) _pinchScale = 1;
            else if (phase == 1)
            {
                var scale = Field(64); var angle = Field(56);
                if (scale > 0 && _pinchScale > 0 && scale != _pinchScale)
                    target.OnTouchPadGesture(new(TouchPadGestureKind.Magnify, scale / _pinchScale - 1) { X = x, Y = y });
                _pinchScale = scale > 0 ? scale : _pinchScale;
                // GTK reports clockwise radians; the shared contract uses counter-clockwise degrees.
                if (angle != 0) args = new(TouchPadGestureKind.Rotate, -angle * 180 / Math.PI) { X = x, Y = y };
            }
            if (args is null) return false;
            target.OnTouchPadGesture(args);
            return args.Handled;
        }

        private void Enter() =>
            _target.OnPointerEntered(new(PointerPhase.Entered, PointerDeviceType.Mouse));

        private void Exit() =>
            _target.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse));

        private void FocusIn() => _gotFocus(EventArgs.Empty);
        private void FocusOut()
        {
            try { Cancel(); }
            finally { _lostFocus(EventArgs.Empty); }
        }

        internal void Cancel()
        {
            var wasDown = _buttonsDown != 0;
            _buttonsDown = 0;
            if (wasDown) _target.OnPointerCancelled(new(PointerPhase.Cancelled, PointerDeviceType.Mouse) { PointerId = 0 });
        }

        public void Dispose()
        {
            if (_disposed) return;
            _owner.Check();
            _disposed = true;
            var area = _owner._area;
            foreach (var signal in _signals) signal.Disconnect(area.Handle);
            _owner._binding = null;
            DrawingSessionCleanup.Run(Cancel, () => _lostFocus(EventArgs.Empty));
        }
    }
}
