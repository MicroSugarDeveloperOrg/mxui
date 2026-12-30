using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinUI.Rendering;

// Opt-in single-view binding. Keyboard events already route via the window handler.
// WinUI 的 XAML 坐标本身就是逻辑 DIP，无需任何 DPI 换算（与桌面桥的"物理→逻辑"换算形成对比）。
// 指针与焦点都挂在这层填充的 Border 包装上：SwapChainPanel 是合成内容，XAML 命中测试视其为
// 透明（且直接给它赋 Background 会 fail-fast），所以宿主侧用透明填充的 Border 包装面板。
internal sealed partial class WinUISurfaceInput : IRenderSurfaceInputFeature, IRenderSurfaceDirectInputFeature,
    IRenderSurfaceTextInputFeature, IDisposable, IKeyboardCompositionSource, ISoftKeyboardController
{
    internal static double ProxyLeft(double drawn, double nativeOffset) => drawn - nativeOffset;

    internal static double CompositionTop(double top, double previousY, double currentY)
        => top + (currentY - previousY);

    private nint KeyboardWindow => _disposed ? 0 : WinUISoftKeyboard.WindowFor(_inputRoot.XamlRoot);
    public SoftKeyboardCapabilities SoftKeyboardCapabilities => Platform.WindowsInputPane.Capabilities(KeyboardWindow);
    public SoftKeyboardResult SetSoftKeyboardVisible(bool visible)
    { Check(); return _textBinding is { CaretActive: true, IsFocused: true } ? Platform.WindowsInputPane.Request(KeyboardWindow, visible) : SoftKeyboardResult.NoFocusedEditor; }
    public void ResetSoftKeyboardPolicy() { }
    public bool IsComposing => _textBinding?.IsComposing == true;
    private readonly Border _inputRoot;
    private Binding? _binding;
    private TextBinding? _textBinding;
    private bool _disposed;
    // 最近一次 RequestFocus 成功后为 true。指针释放时 XAML 会丢弃"指针按下期间获取的
    // 焦点"，Binding.LostFocus 据此把这种框架性丢弃回捞成"焦点从未离开"。
    private bool _pointerFocus;
    private bool _pointerInside;
    private bool _transferringTextFocus;
    // 启动焦点的防重标志：handler 装配期间 SetInputEnabled 会被反复调用。
    private bool _initialFocusPending = true;

    internal WinUISurfaceInput(Border inputRoot) => _inputRoot = inputRoot;

    private bool TryGetFocusedElement(out object? focused)
    {
        focused = null;
        try
        {
            if (_inputRoot.XamlRoot is not { } root) return false;
            focused = FocusManager.GetFocusedElement(root);
            return true;
        }
        catch { return false; }
    }

    private bool OwnsFocus(object? focused)
    {
        for (var node = focused as DependencyObject; node is not null;
            node = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, _inputRoot)) return true;
        return false;
    }

    private bool FocusInputRoot()
    {
        if (_inputRoot.FocusState != FocusState.Unfocused)
        { _transferringTextFocus = false; return true; }
        _transferringTextFocus = true;
        var focused = _inputRoot.Focus(FocusState.Programmatic);
        if (!focused) _transferringTextFocus = false;
        return focused;
    }

    private void Check()
    {
        if (!_inputRoot.DispatcherQueue.HasThreadAccess)
            throw new InvalidOperationException("Input requires the WinUI UI thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(WinUISurfaceInput));
    }

    internal IView? BoundView => _binding?.View;

    public IDisposable BindInput(IView view, IPointerTarget target)
    {
        ArgumentNullException.ThrowIfNull(view);
        return BindInput(target, view.OnGotFocus, view.OnLostFocus, view);
    }

    public IDisposable BindInput(IPointerTarget target, Action<EventArgs> gotFocus, Action<EventArgs> lostFocus)
        => BindInput(target, gotFocus, lostFocus, null);

    private IDisposable BindInput(IPointerTarget target, Action<EventArgs> gotFocus, Action<EventArgs> lostFocus, IView? view)
    {
        Check();
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(gotFocus);
        ArgumentNullException.ThrowIfNull(lostFocus);
        if (_binding is not null) throw new InvalidOperationException("Input already bound.");
        return _binding = new Binding(this, target, gotFocus, lostFocus, view);
    }

    public void SetInputEnabled(bool enabled, bool focusable)
    {
        Check();
        if (!enabled) ReleasePointer();
        _inputRoot.IsHitTestVisible = enabled;
        _inputRoot.IsTabStop = enabled && focusable;
        // 对齐 WinForms（TabStop）/GTK（CanFocus）的平台默认启动焦点：窗口显示时原生焦点
        // 落在第一个可聚焦控件上，场景收到 GOTFOCUS 后自动聚焦首个可聚焦元素（首个按钮的
        // 焦点线随之出现）。XAML 窗口激活的那次焦点分配不经过本表面（IsTabStop 生效晚于
        // 它），故在首次可聚焦时补一次；元素尚未加载时 Focus 返回 false，等 Loaded 重试。
        if (enabled && focusable && _initialFocusPending)
        {
            _initialFocusPending = false;
            if (!RequestFocus()) _inputRoot.Loaded += OnLoadedForInitialFocus;
        }
        // A popup can acquire native focus before its first drawable allocation.
        // Reconcile that existing fact after readiness; do not request new focus.
        if (enabled && focusable && _inputRoot.FocusState != FocusState.Unfocused &&
            TryGetFocusedElement(out var focused) && OwnsFocus(focused))
            _binding?.ConfirmNativeFocus();
    }

    private void OnLoadedForInitialFocus(object sender, RoutedEventArgs e)
    {
        _inputRoot.Loaded -= OnLoadedForInitialFocus;
        RequestFocus();
    }

    public bool RequestFocus()
    {
        Check();
        // 指针按下的事件处理期间请求的焦点会被 XAML 记为 Pointer 焦点（无论传入哪种
        // FocusState），并在指针释放时被框架整体丢弃——由 LostFocus 的回捞逻辑兜底。
        var result = _textBinding?.CaretActive == true
            ? _textBinding.Focus() : FocusInputRoot();
        _pointerFocus = result && _textBinding?.CaretActive != true;
        if (!result && !_inputRoot.IsLoaded)
        { _inputRoot.Loaded -= OnLoadedForRequestedFocus; _inputRoot.Loaded += OnLoadedForRequestedFocus; }
        return result;
    }

    private void OnLoadedForRequestedFocus(object sender, RoutedEventArgs e)
    { _inputRoot.Loaded -= OnLoadedForRequestedFocus; if (!_disposed) RequestFocus(); }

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
        _textBinding = new TextBinding(this, committed, composing); _textBinding.ApplyInputScope();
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
        _inputRoot.Loaded -= OnLoadedForInitialFocus;
        _inputRoot.Loaded -= OnLoadedForRequestedFocus;
        try { try { _textBinding?.Dispose(); } finally { _binding?.Dispose(); } }
        finally { _disposed = true; }
    }

    private sealed class TextBinding : IDisposable
    {
        private readonly WinUISurfaceInput _owner;
        private readonly TextBox _editor;
        private readonly Action<TextInputEventArgs> _committed;
        private readonly Action<TextCompositionEventArgs> _composing;
        private bool _disposed, _composingNow, _awaitingCompositionCommit, _suppress, _caretActive;
        private string _lastProxyText = string.Empty;
        private int _inputEpoch;
        private Rect _caret;
        private bool _alignQueued, _compositionLayoutQueued;

        internal bool CaretActive => _caretActive;
        internal bool IsComposing => !_disposed && _composingNow;
        internal bool IsFocused => _editor.FocusState != FocusState.Unfocused;
        internal void SetKeyboardOptions(TextInputReturnKey key, bool automatic, bool changed)
        {
            _editor.PreventKeyboardDisplayOnProgrammaticFocus = !automatic;
            if (!changed) return;
            ApplyInputScope();
            if (!automatic && IsFocused) _owner.SetSoftKeyboardVisible(false);
        }
        internal void ApplyInputScope() => _editor.InputScope = MicroSugar.Mxui.WinUI.WinUITextInputContent.Scope(TextInputMethod.DirectInput(_owner._contentType, _owner._inputMethodEnabled), _owner._textActions.ReturnKey);
        internal TextBinding(WinUISurfaceInput owner, Action<TextInputEventArgs> committed,
            Action<TextCompositionEventArgs> composing)
        {
            _owner = owner; _committed = committed; _composing = composing;
            _editor = new TextBox
            {
                Width = 1, Height = 1, Opacity = 0, IsHitTestVisible = false,
                // WinUI refuses programmatic focus when IsTabStop is false. Keep the
                // invisible IME proxy focusable, but place it after normal controls.
                IsTabStop = true, TabIndex = int.MaxValue,
                HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left,
                VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Top
            };
            ((Grid)owner._inputRoot.Child).Children.Add(_editor);
            _editor.SelectionChanged += SelectionChanged;
            _editor.Loaded += Loaded;
            _editor.TextChanging += TextChanging;
            _editor.TextCompositionStarted += CompositionStarted;
            _editor.TextCompositionChanged += CompositionChanged;
            _editor.TextCompositionEnded += CompositionEnded;
            _editor.GotFocus += GotFocus;
            _editor.LostFocus += LostFocus;
        }

        internal bool Focus()
        {
            if (IsFocused) { _owner._transferringTextFocus = false; return true; }
            _owner._transferringTextFocus = true;
            var focused = _editor.Focus(FocusState.Programmatic);
            if (focused) _owner._pointerFocus = false;
            else _owner._transferringTextFocus = false;
            // WinUI dispatches GotFocus/LostFocus asynchronously. Keep the transfer guard
            // until the destination reports focus, or Border.LostFocus can clear the scene.
            return focused;
        }
        private void Loaded(object sender, RoutedEventArgs e)
        {
            QueueAlignment();
            if (_caretActive && _owner._inputRoot.FocusState != FocusState.Unfocused)
                Focus();
        }
        private void GotFocus(object sender, RoutedEventArgs e)
        { _owner._transferringTextFocus = false; }
        private void LostFocus(object sender, RoutedEventArgs e)
        {
            _composingNow = false;
            _awaitingCompositionCommit = false;
            _inputEpoch++;
            _lastProxyText = string.Empty;
            _suppress = true;
            try { _editor.Text = string.Empty; }
            finally { _suppress = false; }
            _composing(new TextCompositionEventArgs(string.Empty));
            // Logical scene focus is reconciled by the correlated FocusManager events,
            // not this routed notification (which can arrive after another focus move).
        }
        private void TextChanging(TextBox sender, TextBoxTextChangingEventArgs e)
        {
            if (_suppress || !e.IsContentChanging || _composingNow) return;
            if (_awaitingCompositionCommit) _awaitingCompositionCommit = false;
            // Keep the native text intact. Clearing it on every key resets the IME,
            // turning the first phonetic letters into ordinary committed input.
            var inserted = InsertedText(_lastProxyText, sender.Text);
            _lastProxyText = sender.Text;
            QueueAlignment();
            if (inserted.Length == 0) return;
            var epoch = _inputEpoch;
            _editor.DispatcherQueue.TryEnqueue(() =>
            {
                if (!_disposed && epoch == _inputEpoch)
                    _committed(new TextInputEventArgs(inserted));
            });
        }
        private void CompositionStarted(TextBox sender, TextCompositionStartedEventArgs e)
        {
            _composingNow = true;
            _composing(new TextCompositionEventArgs(string.Empty));
            _awaitingCompositionCommit = false;
            _inputEpoch++;
        }
        private void CompositionChanged(TextBox sender, TextCompositionChangedEventArgs e)
            => _composing(new TextCompositionEventArgs(ComposedText(sender.Text, e.StartIndex, e.Length)));
        private void CompositionEnded(TextBox sender, TextCompositionEndedEventArgs e)
        {
            _composingNow = false;
            _awaitingCompositionCommit = true;
            QueueAlignment();
            _composing(new TextCompositionEventArgs(string.Empty));
        }
        private static string InsertedText(string previous, string current)
        {
            var prefix = 0;
            while (prefix < previous.Length && prefix < current.Length &&
                previous[prefix] == current[prefix]) prefix++;
            if (prefix > 0 && prefix < current.Length && char.IsLowSurrogate(current[prefix]) &&
                char.IsHighSurrogate(current[prefix - 1])) prefix--;
            var suffix = 0;
            while (suffix < previous.Length - prefix && suffix < current.Length - prefix &&
                previous[previous.Length - suffix - 1] == current[current.Length - suffix - 1]) suffix++;
            return current.Substring(prefix, current.Length - prefix - suffix);
        }
        private static string ComposedText(string value, int start, int length)
            => start >= 0 && length > 0 && start <= value.Length && length <= value.Length - start
                ? value.Substring(start, length) : string.Empty;

        private void SelectionChanged(object sender, RoutedEventArgs e) => QueueAlignment();

        // Text and selection notifications can precede the native caret update.
        // Coalesce them and read the final position after the input callback.
        private void QueueAlignment()
        {
            if (_disposed || !_caretActive || _composingNow || _alignQueued) return;
            _alignQueued = _editor.DispatcherQueue.TryEnqueue(() =>
            {
                _alignQueued = false;
                if (!_disposed && _caretActive && !_composingNow) AlignCaret();
            });
        }

        private void NotifyCompositionLayout()
        {
            _compositionLayoutQueued = false;
            if (_disposed || !_composingNow || !_caretActive || !IsFocused) return;
            _editor.UpdateLayout();
            if (!_disposed && _composingNow && _caretActive && IsFocused)
                WinUIImeLayout.NotifyLayoutChanged();
        }

        private void AlignCaret()
        {
            var x = _editor.Padding.Left + _editor.BorderThickness.Left;
            var y = _editor.Padding.Top + _editor.BorderThickness.Top;
            var index = _editor.SelectionStart;
            if (_editor.IsLoaded && index > 0 && index <= _editor.Text.Length)
            {
                var local = _editor.GetRectFromCharacterIndex(index - 1, true);
                // The native character rectangle is relative to the text content.
                x += local.X;
                y += local.Y;
            }
            _editor.Margin = new Microsoft.UI.Xaml.Thickness(ProxyLeft(_caret.X, x), _caret.Y - y, 0, 0);
            _editor.Height = Math.Max(1, _caret.Height);
        }

        internal void SetCaretBounds(Rect? bounds)
        {
            if (bounds is Rect rect && (!double.IsFinite(rect.X) || !double.IsFinite(rect.Y) ||
                !double.IsFinite(rect.Width) || !double.IsFinite(rect.Height) ||
                rect.Width < 0 || rect.Height < 0))
                throw new ArgumentOutOfRangeException(nameof(bounds));
            _caretActive = bounds is not null;
            if (bounds is Rect caret)
            {
                var previous = _caret;
                _caret = caret;
                if (!_composingNow) AlignCaret();
                else if (caret.Y != previous.Y)
                {
                    // Follow the line while preserving the IME's horizontal composition anchor.
                    var margin = _editor.Margin;
                    margin.Top = CompositionTop(margin.Top, previous.Y, caret.Y);
                    _editor.Margin = margin;
                    if (!_compositionLayoutQueued)
                    {
                        _compositionLayoutQueued = _editor.DispatcherQueue.TryEnqueue(NotifyCompositionLayout);
                    }
                }
                if (_owner._inputRoot.FocusState != FocusState.Unfocused) Focus();
            }
            else if (_editor.FocusState != FocusState.Unfocused)
            {
                _owner._pointerFocus = _owner.FocusInputRoot();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _editor.TextChanging -= TextChanging;
            _editor.TextCompositionStarted -= CompositionStarted;
            _editor.TextCompositionChanged -= CompositionChanged;
            _editor.TextCompositionEnded -= CompositionEnded;
            _editor.SelectionChanged -= SelectionChanged;
            _editor.Loaded -= Loaded;
            _editor.GotFocus -= GotFocus;
            _editor.LostFocus -= LostFocus;
            ((Grid)_owner._inputRoot.Child).Children.Remove(_editor);
            _owner._textBinding = null;
        }
    }

    // The focus events belong to the process. Held directly, they would keep a removed surface that nobody disposes.
    private sealed class FocusWatch : IDisposable
    {
        private readonly WeakReference<Binding> _binding;

        internal FocusWatch(Binding binding)
        {
            _binding = new(binding);
            FocusManager.GotFocus += GotFocus;
            FocusManager.LostFocus += LostFocus;
            FocusManager.GettingFocus += GettingFocus;
        }

        private void GotFocus(object? sender, FocusManagerGotFocusEventArgs e)
        { if (_binding.TryGetTarget(out var binding)) binding.GotFocus(e); else Dispose(); }
        private void LostFocus(object? sender, FocusManagerLostFocusEventArgs e)
        { if (_binding.TryGetTarget(out var binding)) binding.LostFocus(e); else Dispose(); }
        private void GettingFocus(object? sender, GettingFocusEventArgs e)
        { if (_binding.TryGetTarget(out var binding)) binding.GettingFocus(e); else Dispose(); }

        public void Dispose()
        {
            FocusManager.GotFocus -= GotFocus;
            FocusManager.LostFocus -= LostFocus;
            FocusManager.GettingFocus -= GettingFocus;
        }
    }

    private sealed class Binding : IDisposable
    {
        private readonly WinUISurfaceInput _owner;
        private readonly IPointerTarget _target;
        private readonly Action<EventArgs> _gotFocus, _lostFocus;
        private readonly MicroSugar.Mxui.WinUI.WinUIPointerInput _pointers;
        private bool _focused;
        private readonly WinUISurfaceFocusState _focusState = new();
        private readonly FocusWatch _focusWatch;

        internal IView? View { get; }

        internal Binding(WinUISurfaceInput owner, IPointerTarget target,
            Action<EventArgs> gotFocus, Action<EventArgs> lostFocus, IView? view)
        {
            View = view;
            _owner = owner;
            _target = target;
            _gotFocus = gotFocus;
            _lostFocus = lostFocus;
            var root = owner._inputRoot;
            _pointers = new(root, ReportPointer, consume: true);
            _focusWatch = new(this);
        }

        private Border Input => _owner._inputRoot;

        private void ReportPointer(PointerEventArgs args)
        {
            if (args.Phase is PointerPhase.Entered or PointerPhase.Pressed) _owner._pointerInside = true;
            else if (args.Phase == PointerPhase.Exited) _owner._pointerInside = false;
            switch (args.Phase)
            {
                case PointerPhase.Pressed: _target.OnPointerPressed(args); break;
                case PointerPhase.Moved: _target.OnPointerMoved(args); break;
                case PointerPhase.Released: _target.OnPointerReleased(args); break;
                case PointerPhase.Entered: _target.OnPointerEntered(args); break;
                case PointerPhase.Exited: _target.OnPointerExited(args); break;
                case PointerPhase.WheelChanged: _target.OnPointerWheelChanged(args); break;
                case PointerPhase.Cancelled: _target.OnPointerCancelled(args); break;
            }
        }
        internal void GotTextFocus()
        {
            if (_focused) return;
            _focused = true;
            _gotFocus(EventArgs.Empty);
        }
        internal void ConfirmNativeFocus()
        { _focused=true; _owner._transferringTextFocus=false; _gotFocus(EventArgs.Empty); }
        internal void GettingFocus(GettingFocusEventArgs e)
        {
            if (_owner._disposed || !ReferenceEquals(_owner._binding, this)) return;
            if (_owner.OwnsFocus(e.OldFocusedElement) || _owner.OwnsFocus(e.NewFocusedElement))
            {
                _focusState.Changing(e.CorrelationId);
                TraceFocus("Getting", e.CorrelationId, e.NewFocusedElement);
            }
        }

        internal void GotFocus(FocusManagerGotFocusEventArgs e)
        {
            if (_owner._disposed || !ReferenceEquals(_owner._binding, this)) return;
            var inside = _owner.OwnsFocus(e.NewFocusedElement);
            if (inside || _focused) TraceFocus("Got", e.CorrelationId, e.NewFocusedElement);
            if (!_focusState.IsCurrent(e.CorrelationId)) return;
            var decision = _focusState.Got(e.CorrelationId, inside);
            if (inside)
            { _owner._transferringTextFocus = false; GotTextFocus(); }
            else if (decision == WinUISurfaceFocusDecision.VerifyLoss)
            { _owner._transferringTextFocus = _owner._pointerFocus = false; LoseFocus(); }
        }

        internal void LostFocus(FocusManagerLostFocusEventArgs e)
        {
            if (_owner._disposed || !ReferenceEquals(_owner._binding, this) || !_owner.OwnsFocus(e.OldFocusedElement)) return;
            TraceFocus("Lost", e.CorrelationId, e.OldFocusedElement);
            var ticket = _focusState.Lost(e.CorrelationId);
            if (!_focusState.IsPending(ticket)) return;
            // The matching GotFocus either keeps the same logical scope or confirms
            // an external destination. Only an unmatched loss needs snapshot recovery.
            if (Input.DispatcherQueue.TryEnqueue(() =>
            {
                if (!_owner._disposed && ReferenceEquals(_owner._binding, this) && _focusState.IsPending(ticket))
                { _focusState.Reset(); ReconcileFocus(); }
            })) return;
            _focusState.Reset(); ReconcileFocus();
        }

        private void ReconcileFocus()
        {
            var textBinding = _owner._textBinding;
            var known = _owner.TryGetFocusedElement(out var focused);
            TraceFocus("Recover", Guid.Empty, focused);
            var location = !known ? WinUISurfaceFocusLocation.Unknown : focused is null
                ? WinUISurfaceFocusLocation.None : _owner.OwnsFocus(focused)
                ? WinUISurfaceFocusLocation.Surface : WinUISurfaceFocusLocation.Outside;
            var decision = WinUISurfaceFocusPolicy.Evaluate(location,
                Input.FocusState != FocusState.Unfocused || textBinding?.IsFocused == true,
                _owner._transferringTextFocus, settled: true);
            if (decision == WinUISurfaceFocusDecision.Keep)
            { _owner._transferringTextFocus = false; return; }
            _owner._transferringTextFocus = false;
            // Preserve the existing pointer-release recovery, but only after XAML's
            // focus transfer has settled and only when no native element owns focus.
            var wanted = _owner._pointerFocus && _owner._pointerInside;
            _owner._pointerFocus = false;
            if (wanted || (textBinding?.CaretActive == true && _owner._pointerInside))
            {
                if (known && focused is null && (textBinding?.CaretActive == true
                    ? textBinding.Focus() : _owner.FocusInputRoot())) return;
            }
            LoseFocus();
        }

        private void LoseFocus()
        {
            if (!_focused) return;
            TraceFocus("SceneLost", Guid.Empty, null);
            _focused = false;
            try { Cancel(); }
            finally { _lostFocus(EventArgs.Empty); }
        }

        // Event payload types only, never editor text. Calls are removed in Release.
        [System.Diagnostics.Conditional("DEBUG")]
        private void TraceFocus(string phase, Guid correlation, object? nativeElement)
            => System.Diagnostics.Debug.WriteLine($"[Mxui.WinUI.Focus] surface={Input.GetHashCode():x} {phase} id={correlation} " +
                $"current={_focusState.IsCurrent(correlation)} native={nativeElement?.GetType().Name ?? "null"} " +
                $"inside={_owner.OwnsFocus(nativeElement)} logical={_focused} transferring={_owner._transferringTextFocus}");

        internal void Cancel() => _pointers.Cancel();

        public void Dispose()
        {
            if (_owner._disposed) return;
            _owner.Check();
            var root = Input;
            _owner._pointerInside = false;
            _focusWatch.Dispose();
            _focusState.Reset();
            _owner._binding = null;
            try { _pointers.Dispose(); } finally { _lostFocus(EventArgs.Empty); }
        }
    }
}
