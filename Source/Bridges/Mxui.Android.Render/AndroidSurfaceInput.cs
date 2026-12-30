using global::Android.OS;
using global::Android.Views;
using global::Android.Views.InputMethods;
using global::Android.Text;
using global::Android.Content;
using global::Android.Graphics;
using global::Android.App;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using AView = global::Android.Views.View;

namespace MicroSugar.Mxui.Android.Rendering;

/// <summary>
/// SurfaceView 宿主的输入特性（<see cref="IRenderSurfaceInputFeature"/> /
/// <see cref="IRenderSurfaceDirectInputFeature"/>）。
///
/// <para>
/// 宿主的 NativeView 是 private sealed 类、拿不到继承权，所以触摸 / 悬停 / 焦点
/// 全部走 AView 的监听器接口挂载（SetOnTouchListener / SetOnHoverListener /
/// SetOnFocusChangeListener）。监听器本体是一个 Java.Lang.Object 子类，由
/// Binding 持有字段留根（与 DisplayProvider.Listener / SystemBarInsetListener 同一套规矩），
/// 解绑时把监听器槽位清成 null 放开 JNI 引用。
/// </para>
///
/// <para>
/// 指针事件的字段换算与主桥 PanelHandler 的 MakeArgs 完全同源（GetToolType 设备映射、
/// pressure / 接触面、tilt / orientation 分解、ButtonState → MouseButton、MetaState → Modifiers）；修改时两处要一起看。
/// 滚轮不转发：主桥同样没有 GenericMotion 入口，如实降级。
/// </para>
/// </summary>
internal sealed partial class AndroidSurfaceInput : IRenderSurfaceInputFeature, IRenderSurfaceDirectInputFeature, IKeyboardCompositionSource,
    IRenderSurfaceTextInputFeature, IRenderSurfaceTextEditingFeature, IDisposable, ISoftKeyboardController
{
    public bool IsComposing => !_disposed && _textBinding?.IsComposing == true;
    private readonly AView _view;
    private Binding? _binding;
    private TextBinding? _textBinding;
    private Action<int, int>? _select;
    private Func<int, int, bool>? _markComposition;
    private bool _enabled = true;
    private bool _surfaceFocusable;
    private bool _disposed;
    // 启动焦点的防重标志：handler 装配期间 SetInputEnabled 会被反复调用。
    private bool _initialFocusPending = true;

    internal AndroidSurfaceInput(AView view) => _view = view;
    internal bool HasTextCaret => _textBinding?.CaretBounds is not null;
    internal IInputConnection? CreateInputConnection(EditorInfo? editor)
        => _textBinding?.CreateConnection(editor);

    // Activity key routing and the IME get the original event first. These
    // view callbacks only see keys that neither of them consumed.
    internal bool CommitFallbackKey(KeyEvent? key) => _textBinding?.CommitFallbackKey(key) == true;
    internal bool CommitFallbackCharacters(KeyEvent? key) => _textBinding?.CommitFallbackCharacters(key) == true;
    internal void ResetFallbackKeys() => _textBinding?.ResetFallbackKeys();

    private void Check()
    {
        if (Looper.MyLooper() != Looper.MainLooper)
            throw new InvalidOperationException("Input requires the Android main thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(AndroidSurfaceInput));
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
        _enabled = enabled;
        _surfaceFocusable = enabled && focusable;
        if (!enabled) _textBinding?.SetCaretBounds(null);
        // API 1 就有的布尔属性；setFocusable(int) 是 API 26+，本桥 SupportedOSPlatformVersion=24 用不得。
        _view.Focusable = enabled && focusable;
        _view.FocusableInTouchMode = enabled && focusable;
        // 对齐 WinForms（TabStop）/GTK（CanFocus）的平台默认启动焦点：窗口显示时原生焦点
        // 落在第一个可聚焦控件上，场景收到 GOTFOCUS 后自动聚焦首个可聚焦元素（首个按钮的
        // 焦点线随之出现）。Android 触屏模式不自动给焦，且 handler 装配早于首次焦点遍历
        // （FocusableInTouchMode 生效错过了那次分配），故在首次可聚焦时补一次。挂窗前、
        // 或挂窗但窗口尚未获焦时 RequestFocus 都可能失败 —— 只有返回 true（焦点回调已同步
        // 发出）才消耗防重标志，挂窗与窗口获焦时由宿主 NativeView 回调重试。
        if (enabled && focusable) RetryInitialFocus();
    }

    /// <summary>补取启动焦点：宿主 NativeView 的挂窗 / 窗口获焦回调与 SetInputEnabled 都会
    /// 进入。RequestFocus 成功才消耗防重标志，失败保持挂起等下一次机会。</summary>
    internal void RetryInitialFocus()
    {
        if (_disposed || !_initialFocusPending || !_enabled || !_surfaceFocusable) return;
        if (_view.IsAttachedToWindow && _view.RequestFocus()) _initialFocusPending = false;
    }

    private bool _softKeyboardHidden;
    public SoftKeyboardCapabilities SoftKeyboardCapabilities => SoftKeyboardCapabilities.Show | SoftKeyboardCapabilities.HideKeepingFocus;
    public SoftKeyboardResult SetSoftKeyboardVisible(bool visible)
    {
        Check(); if (_textBinding?.CaretBounds is null) return SoftKeyboardResult.NoFocusedEditor;
        var result = AndroidSoftKeyboard.Request(_view, visible);
        if (result is SoftKeyboardResult.Submitted or SoftKeyboardResult.Rejected) _softKeyboardHidden = !visible;
        return result;
    }
    public void ResetSoftKeyboardPolicy() => _softKeyboardHidden = false;
    public bool RequestFocus()
    {
        Check();
        var focused = _view.RequestFocus();
        if (focused) _textBinding?.ShowKeyboard();
        return focused;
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
        _textBinding?.SetCaretBounds(bounds);
    }

    public IDisposable BindSelection(Action<int, int> select)
    {
        Check();
        ArgumentNullException.ThrowIfNull(select);
        if (_select is not null) throw new InvalidOperationException("Selection already bound.");
        _select = select;
        return new SelectionLease(this, select);
    }

    public IDisposable BindCompositionRegion(Func<int, int, bool> mark)
    {
        Check();
        ArgumentNullException.ThrowIfNull(mark);
        if (_markComposition is not null) throw new InvalidOperationException("Composition region already bound.");
        _markComposition = mark;
        return new CompositionLease(this, mark);
    }

    public void SetEditingState(TextEditingState? state)
    {
        Check();
        _textBinding?.SetEditingState(state);
    }

    private sealed class SelectionLease(AndroidSurfaceInput owner, Action<int, int> select) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (ReferenceEquals(owner._select, select)) owner._select = null;
        }
    }

    private sealed class CompositionLease(AndroidSurfaceInput owner, Func<int, int, bool> mark) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (ReferenceEquals(owner._markComposition, mark)) owner._markComposition = null;
        }
    }

    public void ReleasePointer()
    {
        Check();
        _binding?.Cancel();
    }

    public void Dispose()
    {
        if (_disposed) return;
        Check();
        try { try { _textBinding?.Dispose(); } finally { _binding?.Dispose(); } }
        finally { _select = null; _markComposition = null; _disposed = true; }
    }

    private sealed class TextBinding : IDisposable
    {
        private readonly AndroidSurfaceInput _owner;
        private readonly Action<TextInputEventArgs> _committed;
        private readonly Action<TextCompositionEventArgs> _composing;
        private bool _disposed;
        private int? _extractedTextMonitorToken;
        private int _connectionVersion;
        private int _deadAccent;
        internal Rect? CaretBounds { get; private set; }
        internal TextEditingState? EditingState { get; private set; }
        internal bool IsComposing { get; private set; }

        internal TextBinding(AndroidSurfaceInput owner, Action<TextInputEventArgs> committed,
            Action<TextCompositionEventArgs> composing)
        {
            _owner = owner;
            _committed = args => { ResetFallbackKeys(); IsComposing = false; committed(args); };
            _composing = args => { ResetFallbackKeys(); IsComposing = args.Text.Length != 0; composing(args); };
        }

        internal void ResetFallbackKeys() => _deadAccent = 0;

        private bool CanCommitFallback(KeyEvent? key) =>
            !_disposed && CaretBounds is not null && EditingState is not null && !IsComposing &&
            key is { IsCtrlPressed: false, IsMetaPressed: false };

        internal bool CommitFallbackKey(KeyEvent? key)
        {
            if (key is null || !CanCommitFallback(key)) return false;
            var scalar = key.UnicodeChar;
            if (scalar == 0) return false;
            if ((scalar & KeyCharacterMap.CombiningAccent) != 0)
            {
                var next = scalar & KeyCharacterMap.CombiningAccentMask;
                if (!IsPrintableScalar(next)) return false;
                var editor = EditingState?.EditorToken;
                if (_deadAccent != 0) _committed(new TextInputEventArgs(char.ConvertFromUtf32(_deadAccent)));
                if (ReferenceEquals(EditingState?.EditorToken, editor)) _deadAccent = next;
                return true;
            }
            if (!IsPrintableScalar(scalar)) return false;
            var combined = _deadAccent == 0 ? 0 : KeyCharacterMap.GetDeadChar(_deadAccent, scalar);
            var text = combined != 0 ? char.ConvertFromUtf32(combined) : char.ConvertFromUtf32(scalar);
            if (combined == 0 && _deadAccent != 0) text = char.ConvertFromUtf32(_deadAccent) + text;
            _committed(new TextInputEventArgs(text));
            return true;
        }

        internal bool CommitFallbackCharacters(KeyEvent? key)
        {
            if (!CanCommitFallback(key)) return false;
            // ACTION_MULTIPLE is deprecated but older IMEs and injected character
            // sequences can still deliver it. It has no down/up pair.
#pragma warning disable CA1422
            var text = key?.Characters;
#pragma warning restore CA1422
            if (text is not { Length: > 0 } || text.Any(char.IsControl)) return false;
            _committed(new TextInputEventArgs(text));
            return true;
        }

        private static bool IsPrintableScalar(int value) =>
            System.Text.Rune.TryCreate(value, out var rune) && !System.Text.Rune.IsControl(rune);

        internal IInputConnection? CreateConnection(EditorInfo? editor)
        {
            if (_disposed || CaretBounds is null || editor is null) return null;
            editor.InputType = AndroidTextInputContent.For(_owner._contentType, EditingState?.IsPassword == true, EditingState?.AcceptsReturn == true);
            var action = _owner._textActions.ReturnKey switch { TextInputReturnKey.Next => ImeAction.Next, TextInputReturnKey.Previous => ImeAction.Previous, TextInputReturnKey.Search => ImeAction.Search, TextInputReturnKey.Go => ImeAction.Go, TextInputReturnKey.Send => ImeAction.Send, TextInputReturnKey.Done => ImeAction.Done, TextInputReturnKey.Return => ImeAction.None, _ => EditingState?.AcceptsReturn == true ? ImeAction.None : ImeAction.Done };
            editor.ImeOptions = (ImeFlags)action | ImeFlags.NoExtractUi | (_owner._inputMethodEnabled ? 0 : ImeFlags.ForceAscii); // standard IsInputMethodEnabled
            _owner._keyboardOptionsPending = false;
            editor.InitialSelStart = EditingState?.Selection.Start ?? 0;
            editor.InitialSelEnd = EditingState?.Selection.End ?? 0;
            _extractedTextMonitorToken = null;
            // Android can request multiple connections for the same editor and
            // keep serving an earlier one during an IME switch. Advance the
            // generation on editor/options changes or caret loss, not requests.
            return new Connection(_owner._view, this, _connectionVersion);
        }

        internal static ExtractedText Extract(TextEditingState state) => new()
        {
            Text = new Java.Lang.String(state.Text),
            StartOffset = 0,
            PartialStartOffset = -1,
            PartialEndOffset = -1,
            SelectionStart = state.Selection.Start,
            SelectionEnd = state.Selection.End,
            Flags = state.AcceptsReturn ? 0 : ExtractedTextFlags.SingleLine,
        };

        internal void SetEditingState(TextEditingState? state)
        {
            var previous = EditingState;
            if (previous is not null && state is not null &&
                previous.Text == state.Text && previous.Selection == state.Selection &&
                previous.Composition == state.Composition && previous.Caret == state.Caret && previous.AcceptsReturn == state.AcceptsReturn && previous.IsPassword == state.IsPassword && previous.ReturnKey == state.ReturnKey && previous.UseSystemSoftKeyboard == state.UseSystemSoftKeyboard &&
                ReferenceEquals(previous.EditorToken, state.EditorToken)) return;
            EditingState = state;
            if (state is null || !ReferenceEquals(previous?.EditorToken, state.EditorToken))
            {
                IsComposing = false;
                ResetFallbackKeys();
            }
            if (previous is not null && state is not null &&
                (!ReferenceEquals(previous.EditorToken, state.EditorToken) || previous.AcceptsReturn != state.AcceptsReturn || previous.IsPassword != state.IsPassword) &&
                CaretBounds is not null && _owner._view.IsAttachedToWindow)
            {
                _connectionVersion++;
                InputManager()?.RestartInput(_owner._view);
            }
            if (CaretBounds is null || !_owner._view.IsAttachedToWindow || state is null) return;
            var composition = state.Composition;
            var manager = InputManager();
            if (previous is null || previous.Text != state.Text || previous.Selection != state.Selection ||
                previous.Caret != state.Caret || !Nullable.Equals(previous.Composition, state.Composition) || !ReferenceEquals(previous.EditorToken, state.EditorToken))
                manager?.UpdateSelection(_owner._view, state.Selection.Start, state.Selection.End,
                    composition?.Start ?? -1, composition?.End ?? -1);
            if (_extractedTextMonitorToken is int token && manager is not null)
            {
                using var extracted = Extract(state);
                manager.UpdateExtractedText(_owner._view, token, extracted);
            }
        }

        internal void SetCaretBounds(Rect? bounds)
        {
            if (bounds is Rect rect && (!double.IsFinite(rect.X) || !double.IsFinite(rect.Y) ||
                !double.IsFinite(rect.Width) || !double.IsFinite(rect.Height) ||
                rect.Width < 0 || rect.Height < 0))
                throw new ArgumentOutOfRangeException(nameof(bounds));
            if (CaretBounds == bounds)
            {
                // A host move or density change requires a new screen-space matrix
                // even when the scene-local caret has not moved. Keep the input
                // connection, composition and explicit keyboard policy intact.
                if (bounds is { } unchanged) UpdateCursorAnchor(unchanged);
                return;
            }
            var wasActive = CaretBounds is not null;
            CaretBounds = bounds;
            if (wasActive != (bounds is not null) && _owner._view.IsAttachedToWindow)
                InputManager()?.RestartInput(_owner._view);
            if (bounds is null)
            {
                IsComposing = false;
                _connectionVersion++;
                _extractedTextMonitorToken = null;
                if (wasActive) _composing(new TextCompositionEventArgs(string.Empty));
                if (_owner._view.WindowToken is { } token)
                    InputManager()?.HideSoftInputFromWindow(token, HideSoftInputFlags.None);
                return;
            }
            UpdateCursorAnchor(bounds.Value);
            ShowKeyboard();
        }

        private InputMethodManager? InputManager()
            => _owner._view.Context?.GetSystemService(Context.InputMethodService) as InputMethodManager;
        internal void RestartKeyboardOptions() { _connectionVersion++; InputManager()?.RestartInput(_owner._view); }

        internal void ShowKeyboard()
        {
            if (!_owner._textActions.UseSystemSoftKeyboard || _owner._softKeyboardHidden || CaretBounds is null || !_owner._view.HasFocus || !_owner._view.IsAttachedToWindow) return;
            InputManager()?.ShowSoftInput(_owner._view, ShowFlags.Implicit);
        }

        private void UpdateCursorAnchor(Rect bounds)
        {
            if (!_owner._view.IsAttachedToWindow) return;
            var density = Dpi.Of(_owner._view);
            var origin = new int[2];
            _owner._view.GetLocationOnScreen(origin);
            using var matrix = new Matrix();
            matrix.SetTranslate(origin[0], origin[1]);
            using var builder = new CursorAnchorInfo.Builder();
            builder.SetMatrix(matrix);
            builder.SetInsertionMarkerLocation((float)(bounds.X * density),
                (float)(bounds.Y * density), (float)(bounds.Y * density),
                (float)(bounds.Bottom * density), CursorAnchorFlags.HasVisibleRegion);
            using var anchor = builder.Build();
            InputManager()?.UpdateCursorAnchorInfo(_owner._view, anchor);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _owner.Check();
            SetCaretBounds(null);
            EditingState = null;
            _extractedTextMonitorToken = null;
            _disposed = true;
            _owner._textBinding = null;
        }

        private sealed class Connection : BaseInputConnection
        {
            private readonly TextBinding _binding;
            private readonly int _version;
            internal Connection(AView view, TextBinding binding, int version) : base(view, true)
            { _binding = binding; _version = version; }
            private bool Valid => !_binding._disposed && _binding.CaretBounds is not null &&
                _binding._connectionVersion == _version;
            public override bool SendKeyEvent(KeyEvent? e) => Valid && base.SendKeyEvent(e);
            public override bool PerformEditorAction(ImeAction actionCode)
            {
                if (!Valid) return false;
                if (_binding.EditingState?.Composition is not null) return true;
                return _binding._owner._textActions.Invoke() || base.PerformEditorAction(actionCode);
            }
            public override ExtractedText? GetExtractedText(ExtractedTextRequest? request, GetTextFlags flags)
            {
                var state = _binding.EditingState;
                if (!Valid || state is null) return null;
                _binding._extractedTextMonitorToken = request is not null && ((int)flags & 1) != 0
                    ? request.Token : null;
                return Extract(state);
            }
            public override Java.Lang.ICharSequence? GetTextBeforeCursorFormatted(int n, GetTextFlags flags)
            {
                var state = _binding.EditingState;
                if (!Valid || state is null || n < 0) return null;
                var end = state.Selection.Start;
                return new Java.Lang.String(state.Text.Substring(Math.Max(0, end - n), Math.Min(n, end)));
            }
            public override Java.Lang.ICharSequence? GetTextAfterCursorFormatted(int n, GetTextFlags flags)
            {
                var state = _binding.EditingState;
                if (!Valid || state is null || n < 0) return null;
                var start = state.Selection.End;
                return new Java.Lang.String(state.Text.Substring(start, Math.Min(n, state.Text.Length - start)));
            }
            public override Java.Lang.ICharSequence? GetSelectedTextFormatted(GetTextFlags flags)
            {
                var state = _binding.EditingState;
                if (!Valid || state is null || state.Selection.Length == 0)
                    return null;
                return new Java.Lang.String(state.Text.Substring(state.Selection.Start, state.Selection.Length));
            }
            public override bool SetSelection(int start, int end)
            {
                var state = _binding.EditingState;
                if (!Valid || state is null ||
                    start < 0 || end < 0 || start > state.Text.Length || end > state.Text.Length ||
                    _binding._owner._select is null) return false;
                _binding._owner._select(start, end);
                return true;
            }
            public override bool CommitText(Java.Lang.ICharSequence? text, int newCursorPosition)
            {
                if (!Valid) return false;
                var before = _binding.EditingState;
                var insertionStart = before?.Composition?.Start ?? before?.Selection.Start ?? 0;
                var value = text?.ToString() ?? string.Empty;
                _binding._committed(value.Length == 0 ? new TextInputEventArgs(TextInputAction.DeleteSelection) :
                    new TextInputEventArgs(value));
                _binding._composing(new TextCompositionEventArgs(string.Empty));
                MoveAfterInsertion(insertionStart, value.Length, newCursorPosition);
                return true;
            }
            public override bool SetComposingText(Java.Lang.ICharSequence? text, int newCursorPosition)
            {
                if (!Valid) return false;
                var before = _binding.EditingState;
                var insertionStart = before?.Composition?.Start ?? before?.Selection.Start ?? 0;
                var value = text?.ToString() ?? string.Empty;
                if (value.Length == 0)
                {
                    _binding._committed(new TextInputEventArgs(TextInputAction.DeleteSelection));
                    _binding._composing(new TextCompositionEventArgs(string.Empty));
                    MoveAfterInsertion(insertionStart, 0, newCursorPosition);
                }
                else
                {
                    var offset = newCursorPosition > 0 ? (long)value.Length + newCursorPosition - 1 :
                        newCursorPosition;
                    _binding._composing(new TextCompositionEventArgs(value,
                        (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, offset))));
                }
                return true;
            }
            public override bool FinishComposingText()
            {
                if (!Valid) return false;
                var before = _binding.EditingState;
                if (before?.Composition is { } composition)
                {
                    var value = before.Text.Substring(composition.Start, composition.Length);
                    var caret = before.Caret;
                    _binding._committed(value.Length == 0 ? new TextInputEventArgs(TextInputAction.DeleteSelection) :
                        new TextInputEventArgs(value));
                    _binding._composing(new TextCompositionEventArgs(string.Empty));
                    var after = _binding.EditingState;
                    if (after is not null)
                    {
                        var start = Math.Min(before.Selection.Start, after.Text.Length);
                        var end = Math.Min(before.Selection.End, after.Text.Length);
                        if (before.Selection.Length == 0)
                            _binding._owner._select?.Invoke(Math.Min(caret, after.Text.Length),
                                Math.Min(caret, after.Text.Length));
                        else if (before.Caret == before.Selection.Start)
                            _binding._owner._select?.Invoke(end, start);
                        else
                            _binding._owner._select?.Invoke(start, end);
                    }
                    return true;
                }
                _binding._composing(new TextCompositionEventArgs(string.Empty));
                return true;
            }
            public override bool SetComposingRegion(int start, int end)
            {
                if (!Valid || _binding._owner._markComposition is null) return false;
                if (_binding.EditingState?.Composition is not null && !FinishComposingText()) return false;
                var state = _binding.EditingState;
                if (state is null) return false;
                var low = Math.Max(0, Math.Min(state.Text.Length, Math.Min(start, end)));
                var high = Math.Max(0, Math.Min(state.Text.Length, Math.Max(start, end)));
                var accepted = low == high || _binding._owner._markComposition(low, high);
                if (accepted) _binding.IsComposing = low != high;
                return accepted;
            }
            private void MoveAfterInsertion(int start, int length, int newCursorPosition)
            {
                var state = _binding.EditingState;
                if (state is null) return;
                var offset = newCursorPosition > 0 ? (long)length + newCursorPosition - 1 :
                    newCursorPosition;
                var caret = (int)Math.Max(0, Math.Min(state.Text.Length, (long)start + offset));
                _binding._owner._select?.Invoke(caret, caret);
            }
            public override bool DeleteSurroundingText(int beforeLength, int afterLength)
            {
                if (!Valid || beforeLength < 0 || afterLength < 0) return false;
                if (beforeLength != 0 || afterLength != 0)
                    _binding._committed(new TextInputEventArgs(beforeLength, afterLength, false));
                return true;
            }
            public override bool DeleteSurroundingTextInCodePoints(int beforeLength, int afterLength)
            {
                if (!Valid || beforeLength < 0 || afterLength < 0) return false;
                if (beforeLength != 0 || afterLength != 0)
                    _binding._committed(new TextInputEventArgs(beforeLength, afterLength, true));
                return true;
            }
        }
    }

    private sealed class Binding : IDisposable
    {
        private readonly AndroidSurfaceInput _owner;
        private readonly IPointerTarget _target;
        private readonly Action<EventArgs> _gotFocus, _lostFocus;
        private readonly Listener _listener;
        private readonly GestureDetector _textEditGestures;
        private AlertDialog? _textEditDialog;
        private readonly Dictionary<int, PointerEventArgs> _activePointers = new();
        private readonly AndroidPointerButtonState _buttons = new();
        private int? _primaryPointerId;
        private bool _primaryCancelSuppressed;

        internal Binding(AndroidSurfaceInput owner, IPointerTarget target,
            Action<EventArgs> gotFocus, Action<EventArgs> lostFocus)
        {
            _owner = owner;
            _target = target;
            _gotFocus = gotFocus;
            _lostFocus = lostFocus;
            _listener = new Listener(this);
            var view = owner._view;
            _textEditGestures = new GestureDetector(view.Context, new TextEditGestureListener(this));
            view.SetOnTouchListener(_listener);
            view.SetOnHoverListener(_listener);
            view.SetOnGenericMotionListener(_listener);
            // Mono.Android 把 setOnFocusChangeListener 绑成属性（不是 SetXxx 方法）。
            view.OnFocusChangeListener = _listener;
        }

        internal bool Enabled => _owner._enabled;
        internal void TrackGesture(MotionEvent e) => _textEditGestures.OnTouchEvent(e);

        private sealed class TextEditGestureListener : GestureDetector.SimpleOnGestureListener
        {
            private readonly Binding _binding;
            public TextEditGestureListener(Binding binding) => _binding = binding;
            public override bool OnDown(MotionEvent e) => true;
            public override void OnLongPress(MotionEvent e) => _binding.ShowTextEditMenu(e);
        }

        private void ShowTextEditMenu(MotionEvent e)
        {
            if (!Enabled || !ReferenceEquals(_owner._binding, this)) return;
            var dragDensity = Dpi.Of(_owner._view);
            if (AndroidDragGestures.TryStartDrag(_owner._view, new Point(e.GetX() / dragDensity, e.GetY() / dragDensity))) { Cancel(); return; }
            if (_target is ITextTouchSelectionSource { IsTouchSelectionDragging: true }) return;
            var density = Dpi.Of(_owner._view);
            if (_target is IContextMenuSource context && context.TryOpenContextMenu(new Point(e.GetX() / density, e.GetY() / density)))
            { Cancel(); return; }
            if (_target is ITextTouchSelectionSource touch && touch.TryBeginTouchSelection(new Point(e.GetX() / density, e.GetY() / density)))
            { _primaryCancelSuppressed = true; return; }
            if (
                _target is not ITextEditMenuSource source || _textEditDialog is not null ||
                _owner._view.Context is not Activity activity || activity.IsFinishing) return;
            if (!AndroidTextEditMenu.TryBegin(source, new Point(e.GetX() / density, e.GetY() / density), Cancel, out var menu)) return;
            var actions = menu.Actions.ToArray();
            var builder = new AlertDialog.Builder(activity);
            builder.SetItems(actions.Select(TextEditActionLabel).ToArray(), (sender, args) =>
            {
                if (args.Which >= 0 && args.Which < actions.Length)
                    _ = menu.ExecuteAsync(actions[args.Which]);
            });
            var dialog = builder.Create();
            if (dialog is null) return;
            _textEditDialog = dialog;
            dialog.DismissEvent += (_, _) =>
            {
                if (!ReferenceEquals(_textEditDialog, dialog)) return;
                _textEditDialog = null;
                if (ReferenceEquals(_owner._binding, this) && !_owner._view.HasFocus)
                    _lostFocus(EventArgs.Empty);
            };
            try { dialog.Show(); }
            catch { _textEditDialog = null; dialog.Dispose(); }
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

        private void Dispatch(PointerEventArgs args)
        {
            // 与主桥同序：先更新全局指针状态，再投递给目标。
            MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
            switch (args.Phase)
            {
                case PointerPhase.Pressed: _target.OnPointerPressed(args); break;
                case PointerPhase.Moved: _target.OnPointerMoved(args); break;
                case PointerPhase.Released: _target.OnPointerReleased(args); break;
                case PointerPhase.Cancelled: _target.OnPointerCancelled(args); break;
                case PointerPhase.Entered: _target.OnPointerEntered(args); break;
                case PointerPhase.Exited: _target.OnPointerExited(args); break;
                case PointerPhase.WheelChanged: _target.OnPointerWheelChanged(args); break;
            }
        }

        internal void Pressed(MotionEvent e, bool primary)
        {
            if (primary) Cancel();
            var index = e.ActionIndex;
            var args = MakeArgs(e, PointerPhase.Pressed, index);
            var id = e.GetPointerId(index);
            if (primary) _primaryPointerId = id;
            _activePointers[id] = args;
            Dispatch(args);
        }

        internal void Moved(MotionEvent e)
        {
            for (var index = 0; index < e.PointerCount; index++)
            {
                var id = e.GetPointerId(index);
                if (!_activePointers.ContainsKey(id)) continue;
                var args = MakeArgs(e, PointerPhase.Moved, index);
                _activePointers[id] = args;
                Dispatch(args);
            }
        }

        internal void Released(MotionEvent e)
        {
            var index = e.ActionIndex;
            var id = e.GetPointerId(index);
            if (!_activePointers.Remove(id)) return;
            if (id == _primaryPointerId)
            {
                _primaryPointerId = null;
                _primaryCancelSuppressed = false;
            }
            Dispatch(MakeArgs(e, PointerPhase.Released, index));
        }

        internal void Cancelled(MotionEvent e) => Cancel(e);
        internal bool Wheel(MotionEvent e)
        {
            var args = MakeArgs(e, PointerPhase.WheelChanged, 0, isHover: true);
            Dispatch(args);
            return args.Handled;
        }

        internal void Entered(MotionEvent e) => Dispatch(MakeArgs(e, PointerPhase.Entered, 0, isHover: true));
        internal void HoverMoved(MotionEvent e) => Dispatch(MakeArgs(e, PointerPhase.Moved, 0, isHover: true));
        internal void Exited(MotionEvent e) => Dispatch(MakeArgs(e, PointerPhase.Exited, 0, isHover: true));

        internal void Cancel() => Cancel(null);

        private void Cancel(MotionEvent? e)
        {
            // Text selection can own the primary contact after a long press.
            // Preserve that ownership on synthetic cancellation; Android ACTION_CANCEL still ends every contact.
            var suppressedId = e is null && _primaryCancelSuppressed ? _primaryPointerId : null;
            _primaryPointerId = null;
            _primaryCancelSuppressed = false;
            _buttons.Reset();
            if (_activePointers.Count == 0) return;

            // Clear state before calling application code, which can release capture again.
            var active = _activePointers.ToArray();
            _activePointers.Clear();
            foreach (var (id, last) in active)
            {
                if (id == suppressedId) continue;
                var index = e?.FindPointerIndex(id) ?? -1;
                Dispatch(e is not null && index >= 0
                    ? MakeArgs(e, PointerPhase.Cancelled, index)
                    : new PointerEventArgs(PointerPhase.Cancelled, last.Device)
                    {
                        PointerId = id,
                        X = last.X,
                        Y = last.Y,
                    });
            }
        }

        internal void GotFocus() => _gotFocus(EventArgs.Empty);

        internal void LostFocus()
        { if (_textEditDialog is null) _lostFocus(EventArgs.Empty); }

        PointerEventArgs MakeArgs(MotionEvent e, PointerPhase phase, int index, bool isHover = false)
        {
            var view = _owner._view;
            var density = Dpi.Of(view);
            var isPressedReleased = phase is PointerPhase.Pressed or PointerPhase.Released;

            var device = AndroidPointerDevice.Resolve(e, index, isHover);

            // 物理字段在 PointerEventArgs 上是 init-only，只能在对象初始化器之前算好；
            // 缺省 null = "平台说不清"（见 PointerEventArgs 字段注释）。
            double? pressure = null, contactWidth = null, contactHeight = null;
            double? tiltX = null, tiltY = null, twist = null;
            switch (device)
            {
                case PointerDeviceType.Touch:
                    pressure = e.GetPressure(index);
                    // Android GetSize 是 0~1 归一值（接触直径 / 屏幕物理尺寸）；
                    // 换成 DIP：size * Xdpi -> px，/ 160 -> dp，* 2（半径 -> 直径）。Xdpi/160 就是密度。
                    var contact = e.GetSize(index) * (view.Resources?.DisplayMetrics?.Xdpi ?? 160.0) / 160.0 * 2;
                    contactWidth = contact;
                    contactHeight = contact;
                    break;
                case PointerDeviceType.Pen:
                    pressure = e.GetPressure(index);
                    // Android 没有 XTilt/YTilt 轴 —— 只有标量 AXIS_TILT（弧度，离竖直的总倾角）
                    // 和 AXIS_ORIENTATION（倾倒方位角，弧度）。按 PointerEventArgs 契约分解成逐轴角度：
                    //   TiltX = tiltDeg * sin(orientation)   TiltY = tiltDeg * cos(orientation)
                    // orientation 兼任手写笔绕自身轴的扭转（twist），一并从弧度转成角度。
                    var tilt = e.GetAxisValue(Axis.Tilt, index);
                    var orientation = e.GetAxisValue(Axis.Orientation, index);
                    var tiltDeg = tilt * 180.0 / Math.PI;
                    tiltX = tiltDeg * Math.Sin(orientation);
                    tiltY = tiltDeg * Math.Cos(orientation);
                    twist = orientation * 180.0 / Math.PI;
                    break;
            }

            // ButtonState is event-wide. It describes buttons on the mouse or pen, not finger contacts.
            var held = isPressedReleased && device != PointerDeviceType.Touch ? MapButton(e.ButtonState) : MouseButton.None;
            var id = e.GetPointerId(index);
            return new PointerEventArgs(phase, device)
            {
                X = e.GetX(index) / density,
                Y = e.GetY(index) / density,
                DeltaX = phase == PointerPhase.WheelChanged ? -120d * e.GetAxisValue(Axis.Hscroll) : null,
                DeltaY = phase == PointerPhase.WheelChanged ? 120d * e.GetAxisValue(Axis.Vscroll) : null,
                Button = _buttons.Observe(phase, id, held),
                Modifiers = AndroidKeyMap.ToModifiers(e.MetaState),
                PointerId = id,
                Timestamp = e.EventTime,
                Pressure = pressure,
                ContactWidth = contactWidth,
                ContactHeight = contactHeight,
                TiltX = tiltX,
                TiltY = tiltY,
                Twist = twist,
            };
        }

        static MouseButton MapButton(MotionEventButtonState buttons)
        {
            if ((buttons & MotionEventButtonState.Primary) != 0) return MouseButton.Left;
            if ((buttons & MotionEventButtonState.Secondary) != 0) return MouseButton.Right;
            if ((buttons & MotionEventButtonState.Tertiary) != 0) return MouseButton.Middle;
            if ((buttons & MotionEventButtonState.Back) != 0) return MouseButton.X1;
            if ((buttons & MotionEventButtonState.Forward) != 0) return MouseButton.X2;
            return MouseButton.None;
        }

        public void Dispose()
        {
            if (_owner._disposed) return;
            _owner.Check();
            var view = _owner._view;
            view.SetOnTouchListener(null);
            view.SetOnHoverListener(null);
            view.SetOnGenericMotionListener(null);
            view.OnFocusChangeListener = null;
            _owner._binding = null;
            try { Cancel(); }
            finally { _textEditDialog?.Dismiss(); _textEditDialog = null;
                _textEditGestures.Dispose(); _lostFocus(EventArgs.Empty); }
        }
    }

    private sealed class Listener : Java.Lang.Object, AView.IOnTouchListener, AView.IOnHoverListener, AView.IOnGenericMotionListener, AView.IOnFocusChangeListener
    {
        private readonly Binding _binding;

        public Listener(Binding binding) => _binding = binding;

        // 返回 true = 消费：Android 会把整个手势流（Move/Up/Cancel）继续投给本视图。
        // 输入被 SetInputEnabled(false) 关闭时不消费也不转发 —— 事件落回父级，等价于
        // Wasm 侧 pointer-events:none、WinUI 侧 IsHitTestVisible=false 的语义。
        // （这三个接口签名里事件参数是可空的 —— 与 SystemBarInsetListener 那个非空接口不同。）
        public bool OnTouch(AView? v, MotionEvent? e)
        {
            if (e is null || !_binding.Enabled) return false;
            _binding.TrackGesture(e);
            switch (e.ActionMasked)
            {
                case MotionEventActions.Down: _binding.Pressed(e, primary: true); return true;
                case MotionEventActions.PointerDown: _binding.Pressed(e, primary: false); return true;
                case MotionEventActions.Move: _binding.Moved(e); return true;
                case MotionEventActions.Up:
                case MotionEventActions.PointerUp: _binding.Released(e); return true;
                case MotionEventActions.Cancel: _binding.Cancelled(e); return true;
                default: return false;
            }
        }

        public bool OnGenericMotion(AView? v, MotionEvent? e)
            => e?.ActionMasked == MotionEventActions.Scroll && _binding.Enabled && _binding.Wheel(e);

        public bool OnHover(AView? v, MotionEvent? e)
        {
            if (e is null || !_binding.Enabled) return false;
            switch (e.ActionMasked)
            {
                case MotionEventActions.HoverEnter: _binding.Entered(e); return true;
                case MotionEventActions.HoverMove: _binding.HoverMoved(e); return true;
                case MotionEventActions.HoverExit: _binding.Exited(e); return true;
                default: return false;
            }
        }

        public void OnFocusChange(AView? v, bool hasFocus)
        {
            if (hasFocus) { _binding.GotFocus(); return; }
            // 丢失焦点时手势必然中断（触摸流不会再投给失焦视图），随取消一并上报。
            _binding.Cancel();
            _binding.LostFocus();
        }
    }
}
