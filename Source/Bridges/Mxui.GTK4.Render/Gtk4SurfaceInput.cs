using Gtk;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK4.Rendering;

// The window's key controller already routes keys through Core's focused view.
// This lease owns only the drawing area's pointer and native focus signals.
internal sealed partial class Gtk4SurfaceInput : IRenderSurfaceInputFeature, IRenderSurfaceDirectInputFeature,
    IRenderSurfaceTextInputFeature, IDisposable, IKeyboardCompositionSource
{
    public bool IsComposing => _textBinding?.IsComposing == true;
    private readonly DrawingArea _area;
    private readonly Func<bool>? _isAlive;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private Binding? _binding;
    private TextBinding? _textBinding;
    private bool _disposed;

    internal Gtk4SurfaceInput(DrawingArea area, Func<bool>? isAlive = null)
    { _area = area; _isAlive = isAlive; }
    private bool IsAlive => !_disposed && _isAlive?.Invoke() != false;

    private void Check()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Input requires the GTK4 UI thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(Gtk4SurfaceInput));
    }

    public IDisposable BindInput(IView view, IPointerTarget target)
    {
        ArgumentNullException.ThrowIfNull(view);
        return BindInput(target, view.OnGotFocus, view.OnLostFocus);
    }

    public IDisposable BindInput(IPointerTarget target, Action<EventArgs> gotFocus, Action<EventArgs> lostFocus)
    {
        Check();
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(gotFocus);
        ArgumentNullException.ThrowIfNull(lostFocus);
        if (_binding is not null) throw new InvalidOperationException("Input already bound.");
        return _binding = new Binding(this, target, gotFocus, lostFocus);
    }

    public void SetInputEnabled(bool enabled, bool focusable)
    {
        Check();
        if (!enabled) ReleasePointer();
        Gtk4NativeDrawingPhase.Run(() =>
        {
            if (!IsAlive) return;
            _area.SetSensitive(enabled);
            _area.SetFocusable(enabled && focusable);
        });
    }

    public bool RequestFocus()
    {
        Check();
        if (!IsAlive) return false;
        if (Gtk4NativeDrawingPhase.IsDeferred)
        {
            var binding = _binding;
            Gtk4NativeDrawingPhase.Run(() =>
            { if (IsAlive && ReferenceEquals(_binding, binding)) _area.GrabFocus(); });
            return true; // Accepted request; native focus is confirmed by its focus signal.
        }
        return _area.GrabFocus();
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
        ArgumentNullException.ThrowIfNull(committed);
        ArgumentNullException.ThrowIfNull(composing);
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
        try { try { _textBinding?.Dispose(); } finally { _binding?.Dispose(); } }
        finally { _disposed = true; }
    }

    private sealed class TextBinding : IDisposable
    {
        internal void SetContentType(TextInputContentType type)
        { var purpose = MicroSugar.Mxui.PlatformPreferences.GtkTextInputPurpose.For(type); if (_context.InputPurpose != purpose) _context.InputPurpose = purpose; }
        internal void SetAutomaticKeyboard(bool automatic)
        { var inhibit = (Gtk.InputHints)128; var hints = automatic ? _context.InputHints & ~inhibit : _context.InputHints | inhibit; if (_context.InputHints != hints) _context.InputHints = hints; }
        private readonly Gtk4SurfaceInput _owner;
        private readonly Gtk4OwnedSignals _signals = new();
        private readonly IMMulticontext _context;
        private readonly EventControllerKey _key;
        private readonly EventControllerFocus _focus;
        private readonly GObject.ReturningSignalHandler<EventControllerKey,
            EventControllerKey.KeyPressedSignalArgs, bool> _pressed;
        private readonly GObject.SignalHandler<EventControllerKey,
            EventControllerKey.KeyReleasedSignalArgs> _released;
        private readonly GObject.SignalHandler<EventControllerFocus> _focusEnter, _focusLeave;
        private readonly GObject.SignalHandler<IMContext, IMContext.CommitSignalArgs> _commit;
        private readonly GObject.SignalHandler<IMContext> _preeditChanged, _preeditEnd, _preeditStart;
        private readonly Action<TextInputEventArgs> _committed;
        private readonly Action<TextCompositionEventArgs> _composing;
        private Rect? _caretBounds;
        private bool _disposed, _focused;
        internal bool IsComposing { get; private set; }

        internal TextBinding(Gtk4SurfaceInput owner, Action<TextInputEventArgs> committed,
            Action<TextCompositionEventArgs> composing)
        {
            _owner = owner; _committed = committed; _composing = composing;
            var area = owner._area;
            _context = IMMulticontext.New();
            _context.SetClientWidget(area);
            _commit = (_, e) =>
            {
                if (_disposed || !_owner.IsAlive || !_focused || string.IsNullOrEmpty(e.Str)) return;
                // IBus can commit without preedit-end. Release navigation before dispatching the commit.
                IsComposing = false;
                _committed(new TextInputEventArgs(e.Str));
            };
            _preeditChanged = (_, _) =>
            {
                if (_disposed || !_owner.IsAlive) return;
                _context.GetPreeditString(out var value, out var attrs, out _);
                // The next preedit can also arrive without another preedit-start.
                if (!string.IsNullOrEmpty(value)) IsComposing = true;
                try { _composing(new TextCompositionEventArgs(value ?? string.Empty)); }
                finally { attrs?.Dispose(); }
            };
            _preeditStart = (_, _) => { if (!_disposed && _owner.IsAlive) { IsComposing = true; _composing(new TextCompositionEventArgs(string.Empty)); } };
            _preeditEnd = (_, _) => { if (!_disposed && _owner.IsAlive) { IsComposing = false; _composing(new TextCompositionEventArgs(string.Empty)); } };
            _commit = _signals.Weak(_commit);
            _preeditChanged = _signals.Weak(_preeditChanged);
            _preeditStart = _signals.Weak(_preeditStart);
            _preeditEnd = _signals.Weak(_preeditEnd);
            _context.OnCommit += _commit;
            _context.OnPreeditChanged += _preeditChanged;
            _context.OnPreeditStart += _preeditStart;
            _context.OnPreeditEnd += _preeditEnd;

            _key = EventControllerKey.New();
            _key.SetPropagationPhase(PropagationPhase.Bubble);
            _pressed = (sender, _) => _focused && sender.GetCurrentEvent() is { } keyEvent &&
                _context.FilterKeypress(keyEvent);
            _released = (sender, _) =>
            { if (_focused && sender.GetCurrentEvent() is { } keyEvent) _context.FilterKeypress(keyEvent); };
            _pressed = _signals.Weak(_pressed);
            _released = _signals.Weak(_released);
            _key.OnKeyPressed += _pressed;
            _key.OnKeyReleased += _released;
            area.AddController(_key);

            _focus = EventControllerFocus.New();
            _focusEnter = (_, _) =>
            { if (!_disposed && _owner.IsAlive && _caretBounds is not null && !_focused) { _context.FocusIn(); _focused = true; } };
            _focusLeave = (_, _) =>
            {
                if (_disposed || !_owner.IsAlive) return;
                IsComposing = false;
                if (_focused) { _context.FocusOut(); _context.Reset(); _focused = false; }
                _composing(new TextCompositionEventArgs(string.Empty));
            };
            _focusEnter = _signals.Weak(_focusEnter);
            _focusLeave = _signals.Weak(_focusLeave);
            _focus.OnEnter += _focusEnter;
            _focus.OnLeave += _focusLeave;
            area.AddController(_focus);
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
            // Avoid sending another empty preedit while an inactive IM context is
            // already being synchronized with the host's null caret.
            if (bounds is null && _caretBounds is null) return;
            _caretBounds = bounds;
            if (bounds is null)
            {
                IsComposing = false;
                if (_focused) { _context.FocusOut(); _context.Reset(); _focused = false; }
                _composing(new TextCompositionEventArgs(string.Empty));
                return;
            }
            if (_owner._area.HasFocus && !_focused) { _context.FocusIn(); _focused = true; }
            var scale = GtkViewLayout.GetLogicalToGtkScale(_owner._area);
            var value = bounds.Value;
            using var location = new Gdk.Rectangle
            {
                X = (int)Math.Round(value.X * scale), Y = (int)Math.Round(value.Y * scale),
                Width = Math.Max(1, (int)Math.Ceiling(value.Width * scale)),
                Height = Math.Max(1, (int)Math.Ceiling(value.Height * scale))
            };
            _context.SetCursorLocation(location);
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            IsComposing = false;
            var focused = _focused; _focused = false;
            _owner._textBinding = null;
            Gtk4NativeDrawingPhase.Run(() => DisposeNative(focused));
        }
        private void DisposeNative(bool focused)
        {
            var area = _owner._area;
            _key.OnKeyPressed -= _pressed;
            _key.OnKeyReleased -= _released;
            _focus.OnEnter -= _focusEnter;
            _focus.OnLeave -= _focusLeave;
            area.RemoveController(_key);
            area.RemoveController(_focus);
            _context.OnCommit -= _commit;
            _context.OnPreeditChanged -= _preeditChanged;
            _context.OnPreeditStart -= _preeditStart;
            _context.OnPreeditEnd -= _preeditEnd;
            if (focused) { _context.FocusOut(); _context.Reset(); }
            _key.Dispose(); _focus.Dispose(); _context.Dispose();
        }
    }

    internal bool ForwardNativeScroll(EventControllerScroll controller, double dx, double dy, Point? position)
    {
        if (!IsAlive || !_area.GetSensitive() || _binding is null) return false;
        Point? local = null;
        if (position is { } point && controller.GetWidget() is { } source &&
            source.TranslateCoordinates(_area, point.X, point.Y, out var x, out var y)) local = new Point(x, y);
        return _binding.DispatchNativeScroll(controller, dx, dy, local);
    }

    private sealed class Binding : IDisposable
    {
        private readonly Gtk4SurfaceInput _owner;
        private readonly Gtk4OwnedSignals _signals = new();
        private readonly IPointerTarget _target;
        private readonly Action<EventArgs> _gotFocus, _lostFocus;
        private readonly EventControllerMotion _motion;
        private readonly GestureClick _click;
        private readonly EventControllerScroll _scroll;
        private readonly EventControllerLegacy _touchpad;
        private readonly GObject.ReturningSignalHandler<EventControllerLegacy, EventControllerLegacy.EventSignalArgs, bool> _touchpadEvent;
        private double _pinchScale = 1;
        private readonly EventControllerFocus _focus;
        // Keep the GirCore signal wrapper identities for reliable removal.
        private readonly Gtk4PointerPosition _pointerPosition = new();
        private readonly GObject.SignalHandler<EventControllerMotion, EventControllerMotion.EnterSignalArgs> _enter;
        private readonly GObject.SignalHandler<EventControllerMotion, EventControllerMotion.MotionSignalArgs> _move;
        private readonly GObject.SignalHandler<EventControllerMotion> _exit;
        private readonly GObject.SignalHandler<GestureClick, GestureClick.PressedSignalArgs> _press;
        private readonly GObject.SignalHandler<GestureClick, GestureClick.ReleasedSignalArgs> _release;
        private readonly GObject.SignalHandler<Gesture, Gesture.CancelSignalArgs> _cancel;
        private readonly GObject.ReturningSignalHandler<EventControllerScroll, EventControllerScroll.ScrollSignalArgs, bool> _wheel;
        private readonly GObject.SignalHandler<EventControllerFocus> _focusEnter, _focusLeave;
        private bool _disposed, _down;
        private int _mouseButtons;

        internal Binding(Gtk4SurfaceInput owner, IPointerTarget target,
            Action<EventArgs> gotFocus, Action<EventArgs> lostFocus)
        {
            _owner = owner;
            _target = target;
            _gotFocus = gotFocus;
            _lostFocus = lostFocus;
            var area = owner._area;

            _motion = EventControllerMotion.New();
            _enter = (_, e) => Send(PointerPhase.Entered, e.X, e.Y, _target.OnPointerEntered);
            _move = (_, e) => Send(PointerPhase.Moved, e.X, e.Y, _target.OnPointerMoved);
            _exit = (_, _) =>
            {
                if (_disposed || !_owner.IsAlive) return;
                _pointerPosition.Clear();
                _target.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse));
            };
            _enter = _signals.Weak(_enter);
            _move = _signals.Weak(_move);
            _exit = _signals.Weak(_exit);
            _motion.OnEnter += _enter;
            _motion.OnMotion += _move;
            _motion.OnLeave += _exit;
            area.AddController(_motion);

            _click = GestureClick.New();
            _click.SetTouchOnly(true);
            _click.SetButton(1);
            _press = (_, e) =>
            {
                if (_disposed || !_owner.IsAlive || _down || !area.GetSensitive()) return;
                _down = true;
                if (area.GetFocusable()) area.GrabFocus();
                try { Send(PointerPhase.Pressed, e.X, e.Y, _target.OnPointerPressed, MouseButton.Left); }
                catch { Cancel(); throw; }
            };
            _release = (_, e) =>
            {
                if (_disposed || !_owner.IsAlive || !_down) return;
                _down = false;
                Send(PointerPhase.Released, e.X, e.Y, _target.OnPointerReleased, MouseButton.Left);
            };
            _cancel = (_, _) => { if (!_disposed && _owner.IsAlive) Cancel(resetGesture: false); };
            _press = _signals.Weak(_press);
            _release = _signals.Weak(_release);
            _cancel = _signals.Weak(_cancel);
            _click.OnPressed += _press;
            _click.OnReleased += _release;
            _click.OnCancel += _cancel;
            area.AddController(_click);

            _scroll = EventControllerScroll.New(EventControllerScrollFlags.BothAxes);
            _wheel = (controller, e) =>
            {
                if (_disposed || !_owner.IsAlive) return false;
                // Prefer the same widget's current enter/motion position. A scroll
                // event need not provide a usable surface position/translation.
                // If no pointer position is known, retain the current-event path.
                var pointer = GtkScrollInput.Create(area, controller, e.Dx, e.Dy,
                    _pointerPosition.Get(area.GetWidth(), area.GetHeight()));
                _target.OnPointerWheelChanged(pointer);
                return pointer.Handled;
            };
            _wheel = _signals.Weak(_wheel);
            _scroll.OnScroll += _wheel;
            area.AddController(_scroll);

            _touchpad = EventControllerLegacy.New();
            // GirCore cannot extract GdkEvent from this signal's GValue. The controller
            // exposes the same event through its typed getter while the signal runs.
            _touchpadEvent = (controller, _) => !_disposed && _owner.IsAlive &&
                controller.GetCurrentEvent() is { } input && (MouseEvent(input, area) || TouchPad(input, area));
            _touchpadEvent = _signals.Weak(_touchpadEvent);
            _touchpad.OnEvent += _touchpadEvent;
            area.AddController(_touchpad);

            _focus = EventControllerFocus.New();
            _focusEnter = (_, _) => { if (!_disposed && _owner.IsAlive && _focus.GetIsFocus()) _gotFocus(EventArgs.Empty); };
            _focusLeave = (_, _) => { if (!_disposed && _owner.IsAlive) { try { Cancel(); } finally { _lostFocus(EventArgs.Empty); } } };
            _focusEnter = _signals.Weak(_focusEnter);
            _focusLeave = _signals.Weak(_focusLeave);
            _focus.OnEnter += _focusEnter;
            _focus.OnLeave += _focusLeave;
            area.AddController(_focus);
        }

        // GtkGestureSingle resets an active mouse sequence when a different button
        // arrives. GTK owns the implicit widget grab; route its button stream directly.
        private bool MouseEvent(Gdk.Event input, Widget area)
        {
            var type = input.GetEventType();
            if (type == Gdk.EventType.GrabBroken)
            {
                if (_mouseButtons != 0) Cancel();
                return false;
            }
            if (type is not (Gdk.EventType.ButtonPress or Gdk.EventType.ButtonRelease) ||
                input.GetDevice()?.GetSource() == Gdk.InputSource.Touchscreen) return false;
            // GirCore returns the base Event wrapper even for GdkButtonEvent.
            var button = Gtk4NativePointerEvent.Button(input.Handle) switch
            {
                1 => MouseButton.Left,
                2 => MouseButton.Middle,
                3 => MouseButton.Right,
                8 => MouseButton.X1,
                9 => MouseButton.X2,
                _ => MouseButton.None,
            };
            if (button == MouseButton.None || !input.GetPosition(out var x, out var y) ||
                area.GetNative() is not { } host || host is not Widget native) return false;
            host.GetSurfaceTransform(out var tx, out var ty);
            if (!native.TranslateCoordinates(area, x + tx, y + ty, out var localX, out var localY)) return false;

            var mask = 1 << (int)button;
            var pressed = type == Gdk.EventType.ButtonPress;
            if (((_mouseButtons & mask) != 0) == pressed || pressed && !area.GetSensitive()) return false;
            if (pressed) _mouseButtons |= mask;
            else _mouseButtons &= ~mask;
            _pointerPosition.Track(localX, localY);
            var scale = GtkViewLayout.GetLogicalToGtkScale(area);
            var pointer = new PointerEventArgs(pressed ? PointerPhase.Pressed : PointerPhase.Released, PointerDeviceType.Mouse)
            {
                X = localX / scale, Y = localY / scale, PointerId = 0, Button = button, NativeEvent = input,
                ReleaseNativeCapture = _owner.ReleasePointer,
                Modifiers = Gtk4KeyMap.ToModifiers(_touchpad.GetCurrentEventState()),
            };
            if (pressed)
            {
                if (button == MouseButton.Left && area.GetFocusable()) area.GrabFocus();
                try { _target.OnPointerPressed(pointer); }
                catch { Cancel(); throw; }
            }
            else _target.OnPointerReleased(pointer);
            return button != MouseButton.Left && pointer.Handled;
        }

        // Touchpad pinch (relative scale, clockwise radians) and swipe, at the last known pointer position.
        private bool TouchPad(Gdk.Event input, Widget area)
        {
            var type = input.GetEventType();
            if (type is not (Gdk.EventType.TouchpadPinch or Gdk.EventType.TouchpadSwipe) || _target is not ITouchPadGestureTarget target) return false;
            var native = input.Handle;
            var phase = Gtk4NativePointerEvent.Phase(native);
            var position = _pointerPosition.Get(area.GetWidth(), area.GetHeight());
            TouchPadGestureEventArgs Args(TouchPadGestureKind kind, double dx, double dy = 0) => new(kind, dx, dy) { X = position?.X, Y = position?.Y };
            var handled = false;
            if (type == Gdk.EventType.TouchpadSwipe)
            {
                if (phase != 1) return false;
                Gtk4NativePointerEvent.Deltas(native, out var dx, out var dy);
                var swipe = Args(TouchPadGestureKind.Swipe, dx, dy); target.OnTouchPadGesture(swipe); return swipe.Handled;
            }
            if (phase == 0) { _pinchScale = 1; return false; }
            if (phase != 1) return false;
            var scale = Gtk4NativePointerEvent.PinchScale(native); var angle = Gtk4NativePointerEvent.PinchAngleDelta(native);
            if (scale > 0 && scale != _pinchScale) { var magnify = Args(TouchPadGestureKind.Magnify, scale / _pinchScale - 1); target.OnTouchPadGesture(magnify); handled |= magnify.Handled; }
            if (scale > 0) _pinchScale = scale;
            if (angle != 0) { var rotate = Args(TouchPadGestureKind.Rotate, -angle * 180 / Math.PI); target.OnTouchPadGesture(rotate); handled |= rotate.Handled; }
            return handled;
        }

        private void Send(PointerPhase phase, double x, double y,
            Action<PointerEventArgs> dispatch, MouseButton button = MouseButton.None)
        {
            if (_disposed || !_owner.IsAlive) return;
            var nativeEvent = phase == PointerPhase.Pressed ? _click.GetCurrentEvent() : null;
            _pointerPosition.Track(x, y);
            var scale = GtkViewLayout.GetLogicalToGtkScale(_owner._area);
            dispatch(new(phase, PointerDeviceType.Mouse)
            {
                X = x / scale,
                Y = y / scale,
                PointerId = 0,
                NativeEvent = nativeEvent,
                ReleaseNativeCapture = _owner.ReleasePointer,
                Button = button,
                Modifiers = Gtk4KeyMap.ToModifiers((phase is PointerPhase.Moved or PointerPhase.Entered ? (EventController)_motion : _click).GetCurrentEventState()),
            });
        }

        internal bool DispatchNativeScroll(EventControllerScroll controller, double dx, double dy, Point? position)
        {
            if (_disposed || !_owner.IsAlive) return false;
            var pointer = GtkScrollInput.Create(_owner._area, controller, dx, dy, position);
            _target.OnPointerWheelChanged(pointer);
            return pointer.Handled;
        }

        internal void Cancel(bool resetGesture = true)
        {
            var wasDown = _down || _mouseButtons != 0;
            _down = false;
            _mouseButtons = 0;
            _pointerPosition.Clear();
            try
            {
                if (wasDown)
                    _target.OnPointerCancelled(new(PointerPhase.Cancelled, PointerDeviceType.Mouse) { PointerId = 0 });
            }
            finally { if (resetGesture) _click.Reset(); }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _owner.Check();
            _disposed = true;
            _pointerPosition.Clear();
            _owner._binding = null;
            // Cancel logical capture now; GTK controller removal/reset must wait.
            DrawingSessionCleanup.Run(() => Cancel(resetGesture: false),
                () => _lostFocus(EventArgs.Empty),
                () => Gtk4NativeDrawingPhase.Run(DisposeNative));
        }
        private void DisposeNative()
        {
            var area = _owner._area;
            _motion.OnEnter -= _enter;
            _motion.OnMotion -= _move;
            _motion.OnLeave -= _exit;
            _click.OnPressed -= _press;
            _click.OnReleased -= _release;
            _click.OnCancel -= _cancel;
            _scroll.OnScroll -= _wheel;
            _touchpad.OnEvent -= _touchpadEvent;
            _focus.OnEnter -= _focusEnter;
            _focus.OnLeave -= _focusLeave;
            area.RemoveController(_motion);
            area.RemoveController(_click);
            area.RemoveController(_scroll);
            area.RemoveController(_touchpad);
            area.RemoveController(_focus);
            DrawingSessionCleanup.Run(
                _click.Reset,
                _motion.Dispose,
                _click.Dispose,
                _scroll.Dispose,
                _focus.Dispose);
        }
    }
}

// Native accessors for event subtypes that GirCore does not wrap at ingress.
internal static class Gtk4NativePointerEvent
{
    private static readonly int Os = System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows) ? 0 :
        System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX) ? 1 : 2;
    internal static uint Button(IntPtr e) => Os == 0 ? ButtonW(e) : Os == 1 ? ButtonM(e) : ButtonL(e);
    internal static int Phase(IntPtr e) => Os == 0 ? PhaseW(e) : Os == 1 ? PhaseM(e) : PhaseL(e);
    internal static double PinchScale(IntPtr e) => Os == 0 ? ScaleW(e) : Os == 1 ? ScaleM(e) : ScaleL(e);
    internal static double PinchAngleDelta(IntPtr e) => Os == 0 ? AngleW(e) : Os == 1 ? AngleM(e) : AngleL(e);
    internal static void Deltas(IntPtr e, out double dx, out double dy) { if (Os == 0) DeltasW(e, out dx, out dy); else if (Os == 1) DeltasM(e, out dx, out dy); else DeltasL(e, out dx, out dy); }
    private const string W = "libgtk-4-1.dll", M = "libgtk-4.1.dylib", L = "libgtk-4.so.1";
    [System.Runtime.InteropServices.DllImport(W, EntryPoint = "gdk_button_event_get_button")] private static extern uint ButtonW(IntPtr e);
    [System.Runtime.InteropServices.DllImport(M, EntryPoint = "gdk_button_event_get_button")] private static extern uint ButtonM(IntPtr e);
    [System.Runtime.InteropServices.DllImport(L, EntryPoint = "gdk_button_event_get_button")] private static extern uint ButtonL(IntPtr e);
    [System.Runtime.InteropServices.DllImport(W, EntryPoint = "gdk_touchpad_event_get_gesture_phase")] private static extern int PhaseW(IntPtr e);
    [System.Runtime.InteropServices.DllImport(M, EntryPoint = "gdk_touchpad_event_get_gesture_phase")] private static extern int PhaseM(IntPtr e);
    [System.Runtime.InteropServices.DllImport(L, EntryPoint = "gdk_touchpad_event_get_gesture_phase")] private static extern int PhaseL(IntPtr e);
    [System.Runtime.InteropServices.DllImport(W, EntryPoint = "gdk_touchpad_event_get_pinch_scale")] private static extern double ScaleW(IntPtr e);
    [System.Runtime.InteropServices.DllImport(M, EntryPoint = "gdk_touchpad_event_get_pinch_scale")] private static extern double ScaleM(IntPtr e);
    [System.Runtime.InteropServices.DllImport(L, EntryPoint = "gdk_touchpad_event_get_pinch_scale")] private static extern double ScaleL(IntPtr e);
    [System.Runtime.InteropServices.DllImport(W, EntryPoint = "gdk_touchpad_event_get_pinch_angle_delta")] private static extern double AngleW(IntPtr e);
    [System.Runtime.InteropServices.DllImport(M, EntryPoint = "gdk_touchpad_event_get_pinch_angle_delta")] private static extern double AngleM(IntPtr e);
    [System.Runtime.InteropServices.DllImport(L, EntryPoint = "gdk_touchpad_event_get_pinch_angle_delta")] private static extern double AngleL(IntPtr e);
    [System.Runtime.InteropServices.DllImport(W, EntryPoint = "gdk_touchpad_event_get_deltas")] private static extern void DeltasW(IntPtr e, out double dx, out double dy);
    [System.Runtime.InteropServices.DllImport(M, EntryPoint = "gdk_touchpad_event_get_deltas")] private static extern void DeltasM(IntPtr e, out double dx, out double dy);
    [System.Runtime.InteropServices.DllImport(L, EntryPoint = "gdk_touchpad_event_get_deltas")] private static extern void DeltasL(IntPtr e, out double dx, out double dy);
}
