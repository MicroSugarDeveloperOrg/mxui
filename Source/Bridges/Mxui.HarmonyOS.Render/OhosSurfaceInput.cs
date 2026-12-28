using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

/// <summary>OH_NativeXComponent_TouchEventType (ace/xcomponent/native_interface_xcomponent.h).</summary>
public enum OhosTouchEventType : int
{
    Down = 0,
    Up = 1,
    Move = 2,
    Cancel = 3,
    Unknown = 4,
    Enter = 5,
    Leave = 6,
    Wheel = 7,
}

/// <summary>OH_NativeXComponent_TouchEventToolType (API 12+).</summary>
public enum OhosTouchToolType : int
{
    Unknown = 0,
    Finger = 1,
    Pen = 2,
    Rubber = 3,
    Brush = 4,
    Pencil = 5,
    Airbrush = 6,
    Mouse = 7,
    Lens = 8,
}

/// <summary>Normalized snapshot of a single native HarmonyOS pointer contact.</summary>
public readonly record struct OhosRawPointerSample(
    OhosTouchEventType EventType,
    OhosTouchToolType ToolType,
    int PointerId,
    double XPx,
    double YPx,
    double Density,
    float Pressure = 1.0f,
    float TiltX = 0f,
    float TiltY = 0f,
    MouseButton Button = MouseButton.Left,
    ModifierKeys Modifiers = ModifierKeys.None)
{
    public double? Timestamp { get; init; }
    public double DeltaX { get; init; }
    public double DeltaY { get; init; }
}

/// <summary>
/// HarmonyOS 5.0 XComponent input, libohinputmethod.so IME, and ArkUI accessibility
/// bridge for a single drawing surface. Normalizes raw platform facts without
/// hardcoding any upper-layer user behavior or gestures (AGENTS.md 2026-12-11).
/// </summary>
public sealed class OhosSurfaceInput :
    IRenderSurfaceInputFeature,
    IRenderSurfaceTextInputFeature,
    IRenderSurfaceTextEditingFeature,
    IRenderSurfaceTextInputKeyboardFeature,
    IRenderSurfaceSemanticFeature,
    IKeyboardCompositionSource,
    ISoftKeyboardController
{
    private readonly TextInputActionChannel _actionChannel = new();
    private Action<Rect?>? _notifyCursorUpdate;
    private Action? _onTextInputBound;
    private Action? _onTextInputUnbound;
    private Action? _onFocusOrTapEditor;
    private IPointerTarget? _pointerTarget;
    private readonly Dictionary<(PointerDeviceType Device, int Id, MouseButton Button), Capture> _captures = new();
    private readonly HashSet<Key> _pressed = new();
    internal Action<bool>? SetNativeFocusable { get; set; }
    internal Action? RequestNativeFocus { get; set; }
    internal Func<OhosDragSource?>? FindDragSource { get; set; }
    internal int CaptureCount => _captures.Count;
    internal ModifierKeys Modifiers { get; private set; }
    private IView? _inputView;
    private Action<TextInputEventArgs>? _committed;
    private Action<TextCompositionEventArgs>? _composing;
    internal OhosAccessibilityTree? Semantics { get; private set; }
    internal Action<OhosAccessibilityTree>? AttachAccessibility { get; set; }
    private bool _enabled = true;
    private bool _focusable;
    private bool _focused;
    private bool _isComposing;
    private string _composingText = string.Empty;
    private Rect? _caretBounds;
    private Action<int, int>? _select;
    private Func<int, int, bool>? _markComposition;
    private volatile TextEditingState? _editing;
    internal TextEditingState? Editing => _editing;
    internal event Action<TextEditingState?, TextEditingState?>? EditingChanged;

    public OhosSurfaceInput(Action<Rect?>? notifyCursorUpdate = null)
    {
        _notifyCursorUpdate = notifyCursorUpdate;
    }

    internal void AttachImeHooks(
        Action<Rect?> notifyCursorUpdate,
        Action onTextInputBound,
        Action onTextInputUnbound,
        Action? onFocusOrTapEditor = null)
    {
        _notifyCursorUpdate = notifyCursorUpdate;
        _onTextInputBound = onTextInputBound;
        _onTextInputUnbound = onTextInputUnbound;
        _onFocusOrTapEditor = onFocusOrTapEditor;
    }

    public bool IsComposing => _isComposing;
    public bool IsInputEnabled => _enabled;
    public bool IsFocusable => _focusable;
    public bool HasFocus => _focused;
    public Rect? CaretBounds => _caretBounds;
    /// <summary>A contact or key. The point is null for a key without a caret.</summary>
    internal Action<Point?>? UserInput { get; set; }
    public IDrawingContent? SemanticRoot => Semantics?.Bridge.Root;
    public TextInputReturnKey ReturnKey => _actionChannel.ReturnKey;
    public bool UseSystemSoftKeyboard => _actionChannel.UseSystemSoftKeyboard;

    // An explicit hide outlasts caret repaints and focus requests. Another editor or a tap on this one ends it.
    internal bool SoftKeyboardHidden { get; private set; }
    internal Func<bool, SoftKeyboardResult>? RequestKeyboard { get; set; }

    public SoftKeyboardCapabilities SoftKeyboardCapabilities => RequestKeyboard is null
        ? SoftKeyboardCapabilities.None : SoftKeyboardCapabilities.Show | SoftKeyboardCapabilities.HideKeepingFocus;

    public SoftKeyboardResult SetSoftKeyboardVisible(bool visible)
    {
        if (RequestKeyboard is not { } request) return SoftKeyboardResult.Unsupported;
        if (_caretBounds is null) return SoftKeyboardResult.NoFocusedEditor;
        // An editor that opted out of the system keyboard has no session to hide or show.
        if (!UseSystemSoftKeyboard) return visible ? SoftKeyboardResult.Rejected : SoftKeyboardResult.Submitted;
        SoftKeyboardHidden = !visible;
        return request(visible);
    }

    public void ResetSoftKeyboardPolicy() => SoftKeyboardHidden = false;

    public IDisposable BindInput(IView view, IPointerTarget target)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(target);
        if (_pointerTarget is not null)
            throw new InvalidOperationException("Surface input is already bound.");

        _inputView = view;
        _pointerTarget = target;
        return new Lease(() =>
        {
            if (ReferenceEquals(_pointerTarget, target))
            {
                ResetInput();
                _pointerTarget = null;
                _inputView = null;
                _focused = false;
            }
        });
    }

    public void SetInputEnabled(bool enabled, bool focusable)
    {
        _enabled = enabled;
        _focusable = enabled && focusable;
        if (!enabled) ResetInput();
        else if (!focusable) ClearKeys();
        SetNativeFocusable?.Invoke(_focusable);
    }

    public bool RequestFocus()
    {
        if (!_enabled || !_focusable)
            return false;
        RequestNativeFocus?.Invoke();
        bool wasFocused = _focused;
        _focused = true;
        if (!wasFocused || _inputView?.IsFocused != true) _inputView?.OnGotFocus(EventArgs.Empty);
        if (_caretBounds is not null && _actionChannel.UseSystemSoftKeyboard && !SoftKeyboardHidden)
            _onFocusOrTapEditor?.Invoke();
        return true;
    }

    internal OhosTouchToolType ContactTool(int id)
        => _captures.TryGetValue((PointerDeviceType.Pen, id, MouseButton.None), out var pen)
            ? pen.Last.ToolType : OhosTouchToolType.Finger;

    public void ReleasePointer() => CancelContacts(null);

    internal void CancelContacts(bool? mouse = false)
    {
        FindDragSource?.Invoke()?.Cancelled();
        if (_captures.Count == 0) return;
        // A cancellation can synchronously detach the surface or start another contact.
        foreach (var capture in _captures.Values.ToArray())
        {
            var sample = capture.Last;
            var device = MapToolType(sample.ToolType);
            if (mouse.HasValue && mouse.Value != (device == PointerDeviceType.Mouse)) continue;
            if (!_captures.TryGetValue((device, sample.PointerId, sample.Button), out var current) ||
                !ReferenceEquals(capture, current)) continue;
            capture.Release();
            _pointerTarget?.OnPointerCancelled(CreateArgs(capture.Last, PointerPhase.Cancelled, null));
        }
    }

    public IDisposable BindTextInput(
        Action<TextInputEventArgs> committed,
        Action<TextCompositionEventArgs> composing)
    {
        ArgumentNullException.ThrowIfNull(committed);
        ArgumentNullException.ThrowIfNull(composing);
        if (_committed is not null || _composing is not null)
            throw new InvalidOperationException("Surface text input is already bound.");

        _committed = committed;
        _composing = composing;
        _onTextInputBound?.Invoke();
        return new Lease(() =>
        {
            if (ReferenceEquals(_committed, committed))
            {
                CancelComposition();
                _committed = null;
                _composing = null;
                _caretBounds = null;
                SetEditingState(null);
                _onTextInputUnbound?.Invoke();
            }
        });
    }

    public IDisposable BindSelection(Action<int, int> select)
    {
        if (_select is not null) throw new InvalidOperationException("Selection already bound.");
        _select = select ?? throw new ArgumentNullException(nameof(select));
        return new Lease(() => _select = null);
    }

    public IDisposable BindCompositionRegion(Func<int, int, bool> mark)
    {
        if (_markComposition is not null) throw new InvalidOperationException("Composition already bound.");
        _markComposition = mark ?? throw new ArgumentNullException(nameof(mark));
        return new Lease(() => _markComposition = null);
    }

    public void SetEditingState(TextEditingState? state)
    {
        var previous = _editing;
        if (ReferenceEquals(previous, state)) return;
        _editing = state;
        _isComposing = state?.Composition is { Length: > 0 };
        _composingText = string.Empty;
        _actionChannel.SetOptions(state?.ReturnKey ?? TextInputReturnKey.Default, state?.UseSystemSoftKeyboard ?? true);
        EditingChanged?.Invoke(previous, state);
        if (previous?.UseSystemSoftKeyboard == false && state?.UseSystemSoftKeyboard == true && _caretBounds is not null)
            _notifyCursorUpdate?.Invoke(_caretBounds);
    }

    internal void Select(int start, int end)
    {
        if (_editing is { } state && IsBoundary(state.Text, start) && IsBoundary(state.Text, end))
            _select?.Invoke(start, end);
    }

    internal static bool IsBoundary(string text, int index) =>
        (uint)index <= (uint)text.Length && (index == 0 || index == text.Length || !char.IsSurrogatePair(text, index - 1));

    internal void SendKey(Key key, ModifierKeys modifiers = ModifierKeys.None)
    {
        if (!_enabled || _inputView is not { } view || key == Key.None) return;
        try { view.OnKeyDown(new KeyEventArgs(key, modifiers)); }
        finally { view.OnKeyUp(new KeyEventArgs(key, modifiers)); }
    }

    public void SetCaretBounds(Rect? bounds)
    {
        _caretBounds = bounds;
        _notifyCursorUpdate?.Invoke(bounds);
    }

    public IDisposable BindTextInputAction(Func<bool> action) => _actionChannel.Bind(action);

    public void SetTextInputKeyboardOptions(TextInputReturnKey returnKey, bool useSystemSoftKeyboard)
        => _actionChannel.SetOptions(returnKey, useSystemSoftKeyboard);

    public bool InvokeReturnKeyAction() => _actionChannel.Invoke();

    public void SetSemanticRoot(IDrawingContent? content)
    {
        if (ReferenceEquals(content, SemanticRoot)) return;
        Semantics ??= new OhosAccessibilityTree();
        if (content != null) AttachAccessibility?.Invoke(Semantics);
        Semantics.Bridge.SetRoot(content);
    }

    // ─── Raw XComponent pointer normalization ────────────────────────────────

    // XComponent owns the native contact stream. Track each press independently;
    // a delayed release from an old gesture must not release a reused pointer id.
    private sealed class Capture(OhosSurfaceInput owner, OhosRawPointerSample first)
    {
        internal OhosRawPointerSample Last = first;
        internal void Release()
        {
            var key = (MapToolType(Last.ToolType), Last.PointerId, Last.Button);
            if (owner._captures.TryGetValue(key, out var current) && ReferenceEquals(this, current))
                owner._captures.Remove(key);
        }
    }

    internal void ResetInput()
    {
        ClearKeys();
        ReleasePointer();
    }

    private void ClearKeys()
    {
        _focused = false;
        _pressed.Clear();
        Modifiers = ModifierKeys.None;
    }

    internal void NativeFocusChanged(bool focused)
    {
        if (focused)
        {
            // Reconcile Core focus when a sibling ArkUI node transiently steals logical focus
            // before the XComponent's EvFocus arrives.
            if (!_focused || _inputView?.IsFocused != true)
            {
                _focused = true;
                _inputView?.OnGotFocus(EventArgs.Empty);
            }
        }
        else
        {
            // Input can already be reset, for example when the window lost focus first.
            bool wasFocused = _focused || _inputView?.IsFocused == true;
            ResetInput();
            if (wasFocused) _inputView?.OnLostFocus(EventArgs.Empty);
        }
    }

    internal bool DispatchKey(int code, bool down, ModifierKeys? native = null, uint unicode = 0)
    {
        if (!_enabled || !_focusable || _inputView is null) return false;
        var key = OhosKeyMap.Translate(code);
        if (key == Key.None) return false;
        bool repeat = down && !_pressed.Add(key);
        if (!down) _pressed.Remove(key);
        if (down) UserInput?.Invoke(_caretBounds is { } caret ? new Point(caret.X, caret.Y + caret.Height) : null);
        Modifiers = native ?? ModifierKeys.None;
        foreach (var held in _pressed) Modifiers |= OhosKeyMap.Modifier(held);
        var editor = Editing;
        var args = new KeyEventArgs(key, Modifiers, repeat) { IsComposing = IsComposing };
        IView target = (_pointerTarget as IDrawingWindowContent)?.Window ?? _inputView;
        if (down) target.OnKeyDown(args);
        else target.OnKeyUp(args);
        if (!args.Handled && down && !args.IsComposing && !IsComposing &&
            editor is not null && Editing is { } current && ReferenceEquals(editor.EditorToken, current.EditorToken) &&
            (Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Cmd | ModifierKeys.Alt)) == 0 &&
            unicode is >= 32 and <= 0x10ffff and not (>= 0x7f and <= 0x9f) and not (>= 0xd800 and <= 0xdfff) &&
            _committed is { } commit)
        {
            var text = new TextInputEventArgs(char.ConvertFromUtf32((int)unicode));
            commit(text);
            return text.Handled;
        }
        return args.Handled;
    }

    public bool DispatchRawPointer(OhosRawPointerSample sample)
    {
        if (!_enabled || _pointerTarget is not { } target ||
            !double.IsFinite(sample.XPx) || !double.IsFinite(sample.YPx)) return false;
        var device = MapToolType(sample.ToolType);
        if (sample.EventType is OhosTouchEventType.Down or OhosTouchEventType.Up)
        {
            double scale = sample.Density > 0 && double.IsFinite(sample.Density) ? sample.Density : 1;
            UserInput?.Invoke(new Point(sample.XPx / scale, sample.YPx / scale));
        }
        var key = (device, sample.PointerId, sample.Button);
        _captures.TryGetValue(key, out var capture);
        if (device == PointerDeviceType.Mouse && sample.Button == MouseButton.None &&
            sample.EventType is OhosTouchEventType.Move or OhosTouchEventType.Up)
        {
            foreach (var pair in _captures)
                if (pair.Key.Device == device && pair.Key.Id == sample.PointerId)
                {
                    capture = pair.Value;
                    sample = sample with { Button = pair.Key.Button };
                    break;
                }
        }

        if (FindDragSource?.Invoke() is { } drag && TrackDrag(drag, sample, device)) return true;

        switch (sample.EventType)
        {
            case OhosTouchEventType.Down:
                if (_focusable && !_focused) RequestNativeFocus?.Invoke();
                capture = new Capture(this, sample);
                _captures[key] = capture;
                target.OnPointerPressed(CreateArgs(sample, PointerPhase.Pressed, capture.Release));
                break;
            case OhosTouchEventType.Move:
                if (capture is not null) capture.Last = sample;
                target.OnPointerMoved(CreateArgs(sample, PointerPhase.Moved, null));
                break;
            case OhosTouchEventType.Up:
                capture?.Release();
                var scene = target as IDrawingScene;
                var editor = scene?.FocusedElement;
                var releasedEditor = editor is not null && ReferenceEquals(editor, scene!.GetCapturedElement(sample.PointerId));
                target.OnPointerReleased(CreateArgs(sample, PointerPhase.Released, null));
                if (releasedEditor && ReferenceEquals(editor, scene!.FocusedElement) &&
                    _caretBounds is not null && _actionChannel.UseSystemSoftKeyboard)
                {
                    SoftKeyboardHidden = false;
                    _onFocusOrTapEditor?.Invoke();
                }
                break;
            case OhosTouchEventType.Cancel:
                capture?.Release();
                target.OnPointerCancelled(CreateArgs(sample, PointerPhase.Cancelled, null));
                break;
            case OhosTouchEventType.Enter:
                target.OnPointerEntered(CreateArgs(sample, PointerPhase.Entered, null));
                break;
            case OhosTouchEventType.Leave:
                target.OnPointerExited(CreateArgs(sample, PointerPhase.Exited, null));
                break;
            case OhosTouchEventType.Wheel:
                if (!double.IsFinite(sample.DeltaX) || !double.IsFinite(sample.DeltaY) ||
                    (sample.DeltaX == 0 && sample.DeltaY == 0)) return false;
                target.OnPointerWheelChanged(CreateArgs(sample, PointerPhase.WheelChanged, null));
                break;
            default:
                return false;
        }
        return true;
    }

    /// <summary>True when the system drag owns this sample instead of the scene.</summary>
    private bool TrackDrag(OhosDragSource drag, OhosRawPointerSample sample, PointerDeviceType device)
    {
        double scale = sample.Density > 0 && double.IsFinite(sample.Density) ? sample.Density : 1;
        var point = new Point(sample.XPx / scale, sample.YPx / scale);
        switch (sample.EventType)
        {
            case OhosTouchEventType.Down:
                drag.Started ??= () => CancelContacts(null);
                // A held selection handle is also a long press.
                if (_pointerTarget is not ITextTouchSelectionSource { IsTouchSelectionDragging: true })
                    drag.Pressed(device, sample.PointerId, point, sample.Button, sample.Modifiers);
                return false;
            case OhosTouchEventType.Move:
                return drag.IsActive || drag.Moved(device, sample.PointerId, point);
            case OhosTouchEventType.Up:
                drag.Released();
                return drag.IsActive;
            case OhosTouchEventType.Cancel:
                drag.Cancelled();
                return drag.IsActive;
            default:
                return drag.IsActive;
        }
    }

    private static PointerEventArgs CreateArgs(OhosRawPointerSample sample, PointerPhase phase, Action? release)
    {
        var device = MapToolType(sample.ToolType);
        double scale = sample.Density > 0 && double.IsFinite(sample.Density) ? sample.Density : 1;
        return new PointerEventArgs(phase, device)
        {
            X = sample.XPx / scale, Y = sample.YPx / scale,
            PointerId = sample.PointerId, Timestamp = sample.Timestamp,
            Button = sample.Button, Modifiers = sample.Modifiers, ReleaseNativeCapture = release,
            Pressure = device != PointerDeviceType.Mouse && float.IsFinite(sample.Pressure) ? Math.Clamp(sample.Pressure, 0, 1) : null,
            TiltX = device == PointerDeviceType.Pen && float.IsFinite(sample.TiltX) ? Math.Clamp(sample.TiltX, -90, 90) : null,
            TiltY = device == PointerDeviceType.Pen && float.IsFinite(sample.TiltY) ? Math.Clamp(sample.TiltY, -90, 90) : null,
            DeltaX = phase == PointerPhase.WheelChanged ? sample.DeltaX : null,
            DeltaY = phase == PointerPhase.WheelChanged ? sample.DeltaY : null
        };
    }

    public static PointerDeviceType MapToolType(OhosTouchToolType toolType) => toolType switch
    {
        OhosTouchToolType.Mouse => PointerDeviceType.Mouse,
        OhosTouchToolType.Pen or OhosTouchToolType.Pencil or OhosTouchToolType.Rubber or OhosTouchToolType.Brush or OhosTouchToolType.Airbrush => PointerDeviceType.Pen,
        _ => PointerDeviceType.Touch,
    };

    // ─── libohinputmethod.so TextEditorProxy callbacks ───────────────────────

    // HarmonyOS uses absolute UTF-16 replacement ranges. (-1,-1) replaces the
    // whole preedit, or the current selection when starting a composition.
    internal bool ReplacePreview(string text, int start, int end)
    {
        var state = Editing;
        if (state is { IsInputMethodEnabled: false }) return false;
        if (state is null || (start == -1 && end == -1))
        {
            ImeSetPreviewText(text);
            return true;
        }
        if (end < start || !IsBoundary(state.Text, start) || !IsBoundary(state.Text, end)) return false;
        if (state.Composition is { } range)
        {
            if (start < range.Start || end > range.End) return false;
            var preview = string.Concat(state.Text.AsSpan(range.Start, start - range.Start),
                text.AsSpan(), state.Text.AsSpan(end, range.End - end));
            ImeSetPreviewText(preview, start - range.Start + text.Length);
            return true;
        }
        if (text.Length == 0) return true;
        if (start != state.Selection.Start || end != state.Selection.End)
        {
            if (start == end)
            {
                if (_select is null) return false;
                _select(start, end);
            }
            else if (_markComposition?.Invoke(start, end) != true) return false;
        }
        ImeSetPreviewText(text);
        return true;
    }

    public void ImeSetPreviewText(string? previewText, int? caretOffset = null)
    {
        string text = previewText ?? string.Empty;
        if (text.Length == 0)
        {
            CancelComposition();
            return;
        }
        _isComposing = true;
        _composingText = text;
        _composing?.Invoke(new TextCompositionEventArgs(text, caretOffset));
    }

    public void ImeFinishTextPreview()
    {
        if (!_isComposing) return;
        var state = Editing;
        ImeInsertText(_composingText.Length == 0 && state?.Composition is { } span
            ? state.Text.Substring(span.Start, span.Length) : _composingText);
    }

    public void ImeInsertText(string? text)
    {
        if (string.IsNullOrEmpty(text)) { CancelComposition(); return; }
        bool wasComposing = _isComposing;
        _isComposing = false;
        _composingText = string.Empty;
        // Commit while the editor still owns its replacement range. Cancelling first
        // would insert at the old selection instead of replacing the marked text.
        _committed?.Invoke(new TextInputEventArgs(text));
        if (wasComposing && Editing is null)
            _composing?.Invoke(new TextCompositionEventArgs(string.Empty));
    }

    public void ImeDeleteBackward() => _committed?.Invoke(new TextInputEventArgs(TextInputAction.DeleteBackward));
    public void ImeDeleteForward() => _committed?.Invoke(new TextInputEventArgs(TextInputAction.DeleteForward));

    private void CancelComposition()
    {
        if (!_isComposing) return;
        _isComposing = false;
        _composingText = string.Empty;
        _composing?.Invoke(new TextCompositionEventArgs(string.Empty));
    }

    private sealed class Lease(Action onDispose) : IDisposable
    {
        private Action? _onDispose = onDispose;
        public void Dispose() => Interlocked.Exchange(ref _onDispose, null)?.Invoke();
    }
}
