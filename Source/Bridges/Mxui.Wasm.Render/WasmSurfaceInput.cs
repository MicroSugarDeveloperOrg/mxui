using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering;

// Opt-in single-view binding. Keyboard events already route via the Wasm window handler.
// 坐标用 DOM 的 offsetX/Y：相对目标元素、CSS px = 逻辑像素，无需任何 DPI 换算（与 WinUI 同）。
// 与 WinForms/WinUI 版的差异只在事件源：这里挂 DOM pointer 事件（PointerEvent 已统一
// 鼠标/触摸/笔三类设备），按下/抬起时的指针捕获在 JS 侧完成（见 render.js 输入绑定一节）。
internal sealed partial class WasmSurfaceInput : IRenderSurfaceInputFeature, IRenderSurfaceDirectInputFeature,
    IRenderSurfaceTextInputFeature, IRenderSurfaceTextInputOptionsFeature, IDisposable, ISoftKeyboardController, IKeyboardCompositionSource
{
    public bool IsComposing => !_disposed && _textBinding?.IsComposing == true;
    public SoftKeyboardCapabilities SoftKeyboardCapabilities => (SoftKeyboardCapabilities)RenderInterop.SoftKeyboardCapabilities();
    public SoftKeyboardResult SetSoftKeyboardVisible(bool visible) { Check(); return (SoftKeyboardResult)RenderInterop.SetSoftKeyboardVisible(_canvas, visible); }
    public void ResetSoftKeyboardPolicy() { }
    private readonly JSObject _canvas;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private Binding? _binding;
    private TextBinding? _textBinding;
    private bool _disposed;
    private bool _inputEnabled, _surfaceFocusable;
    // 启动焦点的防重标志：handler 装配期间 SetInputEnabled 会被反复调用。
    private bool _initialFocusPending = true;

    internal WasmSurfaceInput(JSObject canvas) => _canvas = canvas;

    private void Check()
    {
        if (Environment.CurrentManagedThreadId != _thread) throw new InvalidOperationException("Input requires the browser UI thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(WasmSurfaceInput));
    }

    public IDisposable BindInput(IView view, IPointerTarget target)
    {
        Check();
        if (view is null) throw new ArgumentNullException(nameof(view));
        return BindInput(target, view.OnGotFocus, view.OnLostFocus);
    }

    public IDisposable BindInput(IPointerTarget target, Action<EventArgs> gotFocus, Action<EventArgs> lostFocus)
    {
        Check();
        if (target == null) throw new ArgumentNullException(nameof(target));
        if (gotFocus == null) throw new ArgumentNullException(nameof(gotFocus));
        if (lostFocus == null) throw new ArgumentNullException(nameof(lostFocus));
        if (_binding != null) throw new InvalidOperationException("Input already bound.");
        return _binding = new Binding(this, target, gotFocus, lostFocus);
    }

    public void SetInputEnabled(bool enabled, bool focusable)
    {
        Check();
        if (!enabled) ReleasePointer();
        _inputEnabled = enabled;
        _surfaceFocusable = enabled && focusable;
        RenderInterop.SetSurfaceInputState(_canvas, enabled, enabled && focusable);
        // 对齐 WinForms（TabStop）/GTK（CanFocus）的平台默认启动焦点：窗口显示时原生焦点
        // 落在第一个可聚焦控件上，场景收到 GOTFOCUS 后自动聚焦首个可聚焦元素（首个按钮的
        // 焦点线随之出现）。浏览器从不自动聚焦任何元素（activeElement 停在 body），故在
        // 首次可聚焦时主动取一次。装配时序里 SetVirtualView 先于 MapAdd 的 appendChild，
        // 首次取焦必然撞上 requestSurfaceFocus 的 isConnected 门槛 —— 只有真正取到焦点
        // 才消耗防重标志，未连接时保持挂起，由宿主连接回调（OnChanged）重试。
        if (enabled && focusable) RetryInitialFocus();
    }

    /// <summary>补取启动焦点：宿主连接回调（render.js refresh → changed → OnChanged）与
    /// SetInputEnabled 都会进入。requestSurfaceFocus 成功才消耗防重标志。</summary>
    internal void RetryInitialFocus()
    {
        if (_disposed || !_initialFocusPending || !_inputEnabled || !_surfaceFocusable) return;
        if (RenderInterop.RequestSurfaceFocus(_canvas)) _initialFocusPending = false;
    }

    public bool RequestFocus()
    {
        Check();
        return RenderInterop.RequestSurfaceFocus(_canvas);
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
        return _textBinding = new TextBinding(this, committed, composing);
    }

    public void SetCaretBounds(Rect? bounds)
    {
        Check();
        if (bounds is Rect rect && (!double.IsFinite(rect.X) || !double.IsFinite(rect.Y) ||
            !double.IsFinite(rect.Width) || !double.IsFinite(rect.Height) ||
            rect.Width < 0 || rect.Height < 0))
            throw new ArgumentOutOfRangeException(nameof(bounds));
        RenderInterop.SetTextCaret(_canvas, bounds is not null,
            bounds?.X ?? 0, bounds?.Y ?? 0, bounds?.Width ?? 0, bounds?.Height ?? 0);
    }
    public void SetTextInputOptions(bool isPassword, bool acceptsReturn)
    { Check(); RenderInterop.SetTextPassword(_canvas, isPassword); }

    public void Dispose()
    {
        if (_disposed) return;
        Check();
        try { try { _textBinding?.Dispose(); } finally { _binding?.Dispose(); } }
        finally { _disposed = true; }
    }

    private sealed class TextBinding : IDisposable
    {
        private readonly WasmSurfaceInput _owner;
        private readonly Action _onCommit, _onCompose;
        private readonly int _handle;
        private bool _disposed;

        internal bool IsComposing { get; private set; }

        internal TextBinding(WasmSurfaceInput owner, Action<TextInputEventArgs> committed,
            Action<TextCompositionEventArgs> composing)
        {
            _owner = owner;
            _onCommit = () => { IsComposing = false; committed(new TextInputEventArgs(RenderInterop.GetLastTextData())); };
            _onCompose = () =>
            {
                IsComposing = RenderInterop.IsTextComposing(owner._canvas);
                composing(new TextCompositionEventArgs(RenderInterop.GetLastTextData()));
            };
            _handle = RenderInterop.AttachTextInput(owner._canvas, ViewCallbacks.Weak(_onCommit), ViewCallbacks.Weak(_onCompose));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _owner.Check();
            _disposed = true;
            RenderInterop.DetachTextInput(_handle);
            _owner._textBinding = null;
        }
    }

    private sealed class Binding : IDisposable
    {
        private readonly WasmSurfaceInput _owner;
        private readonly IPointerTarget _target;
        // 互操作委托必须留根（与主桥 ButtonHandler._onDomClick 同理），
        // 否则委托被回收后 DOM 监听还在、回调永远不来。
        private readonly Action _onDown, _onMove, _onUp, _onEnter, _onLeave, _onCancel, _onFocus, _onBlur;
        private readonly int _downHandle, _moveHandle, _upHandle, _enterHandle, _leaveHandle, _cancelHandle, _captureLostHandle, _wheelHandle, _focusHandle, _blurHandle;
        private readonly Func<bool> _onContext, _onWheel, _onTouchPad;
        private readonly int _gestureStartHandle, _gestureChangeHandle;
        private readonly int _contextHandle, _nativePreviewHandle;
        private readonly Func<bool> _onNativePreview;
        private int _buttonsDown;
        private bool _handledContextPress;
        private int _pressedPointerId;
        private PointerDeviceType _pressedDevice;
        private bool _focused;

        internal Binding(WasmSurfaceInput owner, IPointerTarget target, Action<EventArgs> gotFocus, Action<EventArgs> lostFocus)
        {
            _owner = owner; _target = target;
            _onContext = () =>
            {
                if (_handledContextPress)
                {
                    _handledContextPress = false;
                    return true;
                }
                return TryParseArgs(PointerPhase.Pressed, out var args) && args.X is double x && args.Y is double y &&
                    _target is IContextMenuSource context && context.TryOpenContextMenu(new Point(x, y));
            };
            _onNativePreview = () => _target is DrawControls.IDrawingNativePointerPreview preview &&
                TryParseArgs(PointerPhase.Pressed, out var args) && preview.PreviewNativePointerPressed(args);
            _onDown = Down; _onMove = Move; _onUp = Up; _onEnter = Enter; _onLeave = Leave;
            _onCancel = () => { if (_buttonsDown == 0 || TryParseArgs(PointerPhase.Cancelled, out var args) && (args.PointerId ?? 0) != _pressedPointerId) return; Cancel(); }; _onWheel = Wheel;
            _onFocus = () =>
            {
                if (_focused) return;
                _focused = true;
                gotFocus(EventArgs.Empty);
            };
            _onBlur = () =>
            {
                if (RenderInterop.IsSurfaceTextFocusTransfer(owner._canvas)) return;
                if (!_focused) return;
                _focused = false;
                try { Cancel(); } finally { lostFocus(EventArgs.Empty); }
            };
            var canvas = owner._canvas;
            _nativePreviewHandle = RenderInterop.AttachNativePointerPreviewListener(canvas, ViewCallbacks.Weak(_onNativePreview));
            _contextHandle = RenderInterop.AttachContextMenuListener(canvas, ViewCallbacks.Weak(_onContext));
            _downHandle = RenderInterop.AttachPointerListener(canvas, "pointerdown", ViewCallbacks.Weak(_onDown));
            _moveHandle = RenderInterop.AttachPointerListener(canvas, "pointermove", ViewCallbacks.Weak(_onMove));
            _upHandle = RenderInterop.AttachPointerListener(canvas, "pointerup", ViewCallbacks.Weak(_onUp));
            _enterHandle = RenderInterop.AttachPointerListener(canvas, "pointerenter", ViewCallbacks.Weak(_onEnter));
            _leaveHandle = RenderInterop.AttachPointerListener(canvas, "pointerleave", ViewCallbacks.Weak(_onLeave));
            _cancelHandle = RenderInterop.AttachPointerListener(canvas, "pointercancel", ViewCallbacks.Weak(_onCancel));
            _captureLostHandle = RenderInterop.AttachPointerListener(canvas, "lostpointercapture", ViewCallbacks.Weak(_onCancel));
            _wheelHandle = RenderInterop.AttachWheelListener(canvas, ViewCallbacks.Weak(_onWheel));
            _onTouchPad = TouchPad;
            _gestureStartHandle = RenderInterop.AttachTouchPadListener(canvas, "gesturestart", ViewCallbacks.Weak(_onTouchPad));
            _gestureChangeHandle = RenderInterop.AttachTouchPadListener(canvas, "gesturechange", ViewCallbacks.Weak(_onTouchPad));
            _focusHandle = RenderInterop.AttachListener(canvas, "focus", ViewCallbacks.Weak(_onFocus));
            _blurHandle = RenderInterop.AttachListener(canvas, "blur", ViewCallbacks.Weak(_onBlur));
        }

        private void Down()
        {
            if (TryParseArgs(PointerPhase.Pressed, out var args)) Press(args, fromDown: true);
        }

        private void Press(PointerEventArgs args, bool fromDown = false)
        {
            if (args.Button == MouseButton.None) return;
            var id = args.PointerId ?? 0;
            var mask = 1 << (int)args.Button;
            if (_buttonsDown != 0 && (_pressedPointerId != id || (_buttonsDown & mask) != 0)) return;
            _buttonsDown |= mask;
            _pressedPointerId = id;
            _pressedDevice = args.Device;
            if (args.Device == PointerDeviceType.Mouse) _handledContextPress = false;
            try
            {
                _target.OnPointerPressed(args);
                // WebKit needs the proxy focus inside the original gesture. Only the
                // editor left focused by the full route can request it, before its first paint.
                if (fromDown && args.Button == MouseButton.Left && _owner._binding == this &&
                    _owner._textBinding is not null && _pressedPointerId == id && (_buttonsDown & mask) != 0 &&
                    _target is ITextEditingStateSource { EditingState: { UseSystemSoftKeyboard: true } state } &&
                    state.EditorToken is not DrawControls.IDrawingTextEditorPart { IsReadOnly: true })
                    RenderInterop.FocusPressedEditor(_owner._canvas);
                if (args.Button == MouseButton.Right && args.Device == PointerDeviceType.Mouse)
                    _handledContextPress = args.Handled;
            }
            catch { Cancel(); throw; }
        }

        private void Move()
        {
            if (!TryParseArgs(PointerPhase.Moved, out var args, includeMouseButtonChanges: true)) return;
            switch (args.Phase)
            {
                case PointerPhase.Pressed: Press(args); break;
                case PointerPhase.Released: Release(args); break;
                default: _target.OnPointerMoved(args); break;
            }
        }

        private void Up()
        {
            if (TryParseArgs(PointerPhase.Released, out var args)) Release(args);
        }

        private void Release(PointerEventArgs args)
        {
            var mask = 1 << (int)args.Button;
            if ((_buttonsDown & mask) == 0 || (args.PointerId ?? 0) != _pressedPointerId) return;
            _buttonsDown &= ~mask;
            _target.OnPointerReleased(args);
        }

        private static bool IsTouchPadPinch()
        {
            try { using var doc = System.Text.Json.JsonDocument.Parse(RenderInterop.GetLastPointerData()); return doc.RootElement.TryGetProperty("touchpadPinch", out var value) && value.ValueKind == System.Text.Json.JsonValueKind.True; }
            catch (System.Text.Json.JsonException) { return false; }
        }
        private bool TouchPad()
        {
            if (_target is not ITouchPadGestureTarget gestures) return false;
            using var doc = System.Text.Json.JsonDocument.Parse(RenderInterop.GetLastTouchPadData());
            var root = doc.RootElement; var x = root.GetProperty("x").GetDouble(); var y = root.GetProperty("y").GetDouble();
            var handled = false;
            if (root.GetProperty("magnify").GetDouble() is var scale && scale != 0 && !double.IsNaN(scale) && !double.IsInfinity(scale))
            { var magnify = new TouchPadGestureEventArgs(TouchPadGestureKind.Magnify, scale) { X = x, Y = y }; gestures.OnTouchPadGesture(magnify); handled |= magnify.Handled; }
            if (root.GetProperty("rotate").GetDouble() is var angle && angle != 0 && !double.IsNaN(angle) && !double.IsInfinity(angle))
            { var rotate = new TouchPadGestureEventArgs(TouchPadGestureKind.Rotate, angle) { X = x, Y = y }; gestures.OnTouchPadGesture(rotate); handled |= rotate.Handled; }
            return handled;
        }
        private void Enter() { if (TryParseArgs(PointerPhase.Entered, out var args)) _target.OnPointerEntered(args); }
        private void Leave() { if (TryParseArgs(PointerPhase.Exited, out var args)) _target.OnPointerExited(args); }
        private bool Wheel()
        {
            if (!TryParseArgs(PointerPhase.WheelChanged, out var args)) return false;
            // A synthesized ctrl+wheel is a touchpad pinch; unhandled, it still scrolls/zooms as a wheel.
            if (_target is ITouchPadGestureTarget gestures && args.DeltaY is double pinch && pinch != 0 && IsTouchPadPinch())
            {
                var magnify = new TouchPadGestureEventArgs(TouchPadGestureKind.Magnify, -pinch / 100) { X = args.X, Y = args.Y, Modifiers = args.Modifiers & ~ModifierKeys.Ctrl };
                gestures.OnTouchPadGesture(magnify);
                if (magnify.Handled) return true;
            }
            _target.OnPointerWheelChanged(args);
            return args.Handled;
        }

        internal void Cancel()
        {
            var wasDown = _buttonsDown != 0;
            _buttonsDown = 0;
            try
            {
                if (wasDown)
                    _target.OnPointerCancelled(new(PointerPhase.Cancelled, _pressedDevice) { PointerId = _pressedPointerId });
            }
            finally
            {
                // The command/cancel callback can synchronously destroy this surface.
                // Disposal already released capture while its JSObject was still alive.
                if (!_owner._disposed) RenderInterop.ReleasePointerCapture(_owner._canvas);
            }
        }

        public void Dispose()
        {
            foreach (var handle in new[] { _downHandle, _moveHandle, _upHandle, _enterHandle, _leaveHandle, _cancelHandle, _captureLostHandle, _wheelHandle, _focusHandle, _blurHandle, _contextHandle, _nativePreviewHandle, _gestureStartHandle, _gestureChangeHandle })
                if (handle != 0) RenderInterop.DetachListener(handle);
            try { Cancel(); } finally { _owner._binding = null; }
        }
    }

    /// <summary>
    /// 解析 JS 侧缓存的最近一次指针事件 JSON，构造 <see cref="PointerEventArgs"/>。
    /// 与主桥 PanelHandler.TryParsePointerArgs 同一份数据形状（render.js 与 mxui.js 的
    /// 事件缓存字段一致），但本桥不引用主桥，解析在此自持。解析失败返回 false（不抛）。
    /// </summary>
    private static bool TryParseArgs(PointerPhase phase, out PointerEventArgs args, bool includeMouseButtonChanges = false)
    {
        args = null!;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(RenderInterop.GetLastPointerData());
            var root = doc.RootElement;

            var device = root.GetProperty("pointerType").GetString() switch
            {
                "mouse" => PointerDeviceType.Mouse,
                "touch" => PointerDeviceType.Touch,
                "pen" => PointerDeviceType.Pen,
                _ => PointerDeviceType.Unknown,
            };

            // 与 WinForms/WinUI 版同口径：物理字段不冒充 —— 鼠标无压感，触摸仅在 pressure>0
            // 时填压感与接触面，笔填压感/倾斜/旋转（取舍理由见 PanelHandler 同名解析）。
            double? pressure = null, contactWidth = null, contactHeight = null;
            double? tiltX = null, tiltY = null, twist = null;
            if (device == PointerDeviceType.Touch)
            {
                // Optional 防御读取（与 pen 分支对齐）：JS 侧缓存缺键时 GetProperty 会抛
                // KeyNotFoundException → TryParseArgs 吞掉 → 触摸事件被静默丢弃（2026-10-01 修）。
                pressure = Optional(root, "pressure");
                pressure = pressure is > 0 ? pressure : null;   // 触摸仅在 pressure>0 时填（原语义）
                contactWidth = pressure is null ? null : Optional(root, "width");
                contactHeight = pressure is null ? null : Optional(root, "height");
            }
            else if (device == PointerDeviceType.Pen)
            {
                pressure = Optional(root, "pressure");
                tiltX = Optional(root, "tiltX");
                tiltY = Optional(root, "tiltY");
                twist = Optional(root, "twist");
            }

            var buttonNumber = root.TryGetProperty("button", out var number) ? number.GetInt32() : -1;
            // PointerEvent down/up describe the first/last mouse button. Browsers
            // report intermediate button changes on pointermove with button >= 0.
            if (includeMouseButtonChanges && device == PointerDeviceType.Mouse && buttonNumber is >= 0 and <= 4 &&
                root.TryGetProperty("buttons", out var buttons))
            {
                var bit = buttonNumber switch { 1 => 4, 2 => 2, _ => 1 << buttonNumber };
                phase = (buttons.GetInt32() & bit) != 0 ? PointerPhase.Pressed : PointerPhase.Released;
            }

            args = new PointerEventArgs(phase, device)
            {
                Button = phase is PointerPhase.Pressed or PointerPhase.Released ? buttonNumber switch
                {
                    0 => MouseButton.Left,
                    1 => MouseButton.Middle,
                    2 => MouseButton.Right,
                    3 => MouseButton.X1,
                    4 => MouseButton.X2,
                    _ => MouseButton.None,
                } : MouseButton.None,
                Modifiers = (root.GetProperty("ctrlKey").GetBoolean() ? ModifierKeys.Ctrl : ModifierKeys.None)
                    | (root.GetProperty("shiftKey").GetBoolean() ? ModifierKeys.Shift : ModifierKeys.None)
                    | (root.GetProperty("altKey").GetBoolean() ? ModifierKeys.Alt : ModifierKeys.None)
                    | (root.GetProperty("metaKey").GetBoolean() ? ModifierKeys.Cmd : ModifierKeys.None),
                X = root.GetProperty("x").GetDouble(),
                Y = root.GetProperty("y").GetDouble(),
                // DOM positive deltas mean right/down; framework wheel deltas mean left/up.
                // render.js normalizes DOM line/page units to CSS pixels.
                IsPreciseWheel = phase == PointerPhase.WheelChanged && root.TryGetProperty("isPreciseWheel", out var precise) && precise.GetBoolean(),
                DeltaX = phase == PointerPhase.WheelChanged ? -Optional(root, "deltaX") : null,
                DeltaY = phase == PointerPhase.WheelChanged ? -Optional(root, "deltaY") : null,
                PointerId = root.GetProperty("pointerId").GetInt32(),
                Pressure = pressure,
                ContactWidth = contactWidth,
                ContactHeight = contactHeight,
                TiltX = tiltX,
                TiltY = tiltY,
                Twist = twist,
            };
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static double? Optional(System.Text.Json.JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == System.Text.Json.JsonValueKind.Number
            ? value.GetDouble() : null;
}
