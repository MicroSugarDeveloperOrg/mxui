using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingSoftKeyboard : ITextCompositionKeySession
{
    public static readonly RoutedCommand DismissCommand = new("Dismiss", typeof(DrawingSoftKeyboard));
    static DrawingSoftKeyboard()
    {
        InputDefaults.Register(typeof(DrawingSoftKeyboard), static () => new InputBinding[]
        {
            new KeyBinding { Gesture = new KeyGesture(Key.Escape), Command = DismissCommand, AllowRepeat = true }
        });
        CommandManager.RegisterClassCommandBinding(typeof(DrawingSoftKeyboard),
            new CommandBinding(DismissCommand, static (_, e) =>
                e.Handled = ((DrawingSoftKeyboard)e.Source).TryDismiss(e.Key?.IsRepeat == true)));
    }

    public static readonly BindableProperty<DrawingSoftKeyboard, int> SelectedCandidateIndexProperty =
        BindableProperty<DrawingSoftKeyboard, int>.Create(nameof(SelectedCandidateIndex), -1,
            validateValue: static (_, value) => value >= -1,
            coerceValue: static (owner, value) => Math.Min(value, owner.Candidates.Count - 1),
            defaultBindingMode: BindingMode.TwoWay,
            propertyChanged: static (owner, _, _) => owner.Notify(SoftKeyboardChange.Selection));
    public int SelectedCandidateIndex { get => GetValue(SelectedCandidateIndexProperty); set => SetValue(SelectedCandidateIndexProperty, value); }
    private IDisposable? _compositionKeys;
    private IDisposable? _escapeRouting;
    private IWindow? _escapeWindow;
    private IDisposable? _escapeWindowDown, _escapeWindowUp, _escapeWindowDeactivate;
    private Key _nativeDismissKey;
    private void ClearEscapeWindow()
    {
        var down = _escapeWindowDown; var up = _escapeWindowUp; var deactivate = _escapeWindowDeactivate;
        _escapeWindowDown = _escapeWindowUp = _escapeWindowDeactivate = null; _escapeWindow = null; _nativeDismissKey = Key.None;
        var cleanup = new DrawingNotificationBatch(); cleanup.Dispose(down); cleanup.Dispose(up); cleanup.Dispose(deactivate); cleanup.ThrowIfAny();
    }
    private void BindEscapeWindow(IWindow? window)
    {
        if (ReferenceEquals(window, _escapeWindow)) return;
        ClearEscapeWindow(); if (window is null) return;
        _escapeWindow = window;
        try
        {
            _escapeWindowDown = new WeakEventSubscription<IWindow, DrawingSoftKeyboard, KeyEventArgs>(window, this,
                static (source, handler) => source.KeyDown += handler, static (source, handler) => source.KeyDown -= handler,
                static (owner, _, args) => owner.NativeEscapeDown(args));
            _escapeWindowUp = new WeakEventSubscription<IWindow, DrawingSoftKeyboard, KeyEventArgs>(window, this,
                static (source, handler) => source.KeyUp += handler, static (source, handler) => source.KeyUp -= handler,
                static (owner, _, args) => owner.NativeEscapeUp(args));
            _escapeWindowDeactivate = new WeakEventSubscription<IWindow, DrawingSoftKeyboard>(window, this,
                static (source, handler) => source.Deactivated += handler, static (source, handler) => source.Deactivated -= handler,
                static (owner, _, _) => { owner._nativeDismissKey = Key.None; owner.HideForWindowDeactivation(); });
        }
        catch { ClearEscapeWindow(); throw; }
    }
    private void NativeEscapeDown(KeyEventArgs args)
    {
        if (args.Handled || args.IsComposing) return;
        if (_nativeDismissKey != Key.None && args.Key == _nativeDismissKey) { args.Handled = true; return; }
        if (TryInvokeInputBinding(args, args.Key == Key.Escape, this)) _nativeDismissKey = args.Key;
    }
    private void NativeEscapeUp(KeyEventArgs args)
    {
        if (_nativeDismissKey == Key.None || args.Key != _nativeDismissKey) return;
        _nativeDismissKey = Key.None;
        if (!args.IsComposing) args.Handled = true;
    }
    private void ClearEscapeRouting() { _escapeRouting?.Dispose(); _escapeRouting = null; }
    private void BindEscapeRouting()
    {
        ClearEscapeRouting();
        if (!IsPresentationLoaded || _scene is null) return;
        _escapeRouting = DrawingTree.AddHandler(_scene, DrawingInputRoutedEvents.KeyDown, (_, args) =>
        {
            if (TryInvokeInputBinding(args.Key, args.Key.Key == Key.Escape, this)) args.Handled = true;
        });
    }
    private bool TryDismiss(bool repeated)
    {
        if (IsDisposed || !IsPresentationLoaded || IsPresentationSuspended || !IsVisible || !HasOpenPopupAncestry(this) ||
            !HasInputScope) return false;
        var key = new SoftKeyboardKey("Escape", kind: _preedit.Length == 0 ? SoftKeyboardKeyKind.Close : SoftKeyboardKeyKind.CancelComposition);
        if (!PressKeyCommand.CanExecute(key)) return false;
        if (!repeated) PressKeyCommand.Execute(key);
        return true;
    }
    private void ReleaseCompositionKeys() { var lease = _compositionKeys; _compositionKeys = null; lease?.Dispose(); }
    void ITextCompositionKeySession.CancelCompositionKeys() { ResetSession(); CheckTarget(); }
    bool ITextCompositionKeySession.HandleCompositionText(TextInputEventArgs args, Func<bool>? prepare)
    {
        CheckTarget();
        if (IsDisposed || !IsOpen || !IsInputEnabled || _preedit.Length == 0 || Password || !ReferenceEquals(_session, ResolveTarget())) return false;
        if (args.Action != TextInputAction.Insert || _session is DrawingTextBox { IsReadOnly: true } or ITextBox { IsReadOnly: true } ||
            args.Text.Any(c => c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or '\'')))
        { ResetSession(); CheckTarget(); return false; }
        var target = _session; var version = _queryVersion;
        if (prepare is not null && !prepare()) { ResetSession(); CheckTarget(); return false; }
        if (version != _queryVersion || !ReferenceEquals(target, ResolveTarget())) { args.Handled = true; return true; }
        if (_preedit.Length + args.Text.Length > 64) { args.Handled = true; return true; }
        using var update = DrawingUpdates.Begin(this);
        SetPreedit(_preedit + args.Text.ToLowerInvariant()); args.Handled = true; return true;
    }
    bool ITextCompositionKeySession.HandleCompositionKey(KeyEventArgs args, bool repeated)
    {
        CheckTarget();
        if (IsDisposed || !IsOpen || !IsInputEnabled || _preedit.Length == 0 || Password ||
            !ReferenceEquals(_session, ResolveTarget()) ||
            _session is IDrawingElement { IsInputEnabled: false } or DrawingTextBox { IsReadOnly: true } or ITextBox { IsReadOnly: true }) return false;
        using var update = DrawingUpdates.Begin(this);
        switch (args.Key)
        {
            case Key.Escape:
                if (!repeated) { ResetSession(); CheckTarget(); }
                return true;
            case Key.Return:
            case Key.Space:
                if (!repeated && !IsBusy && _candidates.Count != 0) SelectCandidate(CurrentCandidate);
                return true; // Pending/empty candidates cannot fall through to a business action.
            case Key.Backspace:
                SetPreedit(args.Modifiers == ModifierKeys.None ? _preedit.Substring(0, _preedit.Length - 1) : string.Empty); return true;
            case Key.Delete:
                return true; // The append-only preedit caret is at its end; protect the committed selection.
            case Key.Left: MoveCandidate(-1); return true;
            case Key.Right: MoveCandidate(1); return true;
            case Key.Up: MoveCandidate(-4); return true;
            case Key.Down: MoveCandidate(4); return true;
            case Key.Home:
            case Key.End:
                if (!IsBusy && _candidates.Count != 0) SelectedCandidateIndex = args.Key == Key.Home ? 0 : _candidates.Count - 1;
                return true;
            case Key.PageUp:
                if (!repeated && PreviousCandidatesCommand.CanExecute(null)) PreviousCandidatesCommand.Execute(null); return true;
            case Key.PageDown:
                if (!repeated && NextCandidatesCommand.CanExecute(null)) NextCandidatesCommand.Execute(null); return true;
            default: return false;
        }
    }
    private SoftKeyboardCandidate CurrentCandidate => _candidates[SelectedCandidateIndex >= 0 && SelectedCandidateIndex < _candidates.Count ? SelectedCandidateIndex : 0];
    private void MoveCandidate(int step)
    {
        if (IsBusy || _candidates.Count == 0) return;
        var current = SelectedCandidateIndex < 0 ? 0 : SelectedCandidateIndex;
        SelectedCandidateIndex = (current + step % _candidates.Count + _candidates.Count) % _candidates.Count;
    }
}
