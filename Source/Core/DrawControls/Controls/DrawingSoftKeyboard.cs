using System.Collections.Specialized;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

[DrawingTemplateContract]
[DrawingTemplatePart("PART_KeyboardPresenter", typeof(IDrawingSoftKeyboardPresenter), DrawingTemplatePartRequirement.Required)]
public sealed partial class DrawingSoftKeyboard : DrawingTemplatedControl
{
    public static readonly BindableProperty<DrawingSoftKeyboard, ITextInputTarget?> TargetProperty = BindableProperty<DrawingSoftKeyboard, ITextInputTarget?>.Create(nameof(Target), null,
        propertyChanged: static (control, _, _) => control.ResetSession());
    public static readonly BindableProperty<DrawingSoftKeyboard, ISoftKeyboardInputMethod?> InputMethodProperty = BindableProperty<DrawingSoftKeyboard, ISoftKeyboardInputMethod?>.Create(nameof(InputMethod), null,
        propertyChanged: static (control, _, _) => { control.ResetSession(); control.RebuildRows(); });
    public static readonly BindableProperty<DrawingSoftKeyboard, SoftKeyboardMode> ModeProperty = BindableProperty<DrawingSoftKeyboard, SoftKeyboardMode>.Create(nameof(Mode), SoftKeyboardMode.Latin,
        validateValue: static (_, value) => value is >= SoftKeyboardMode.Latin and <= SoftKeyboardMode.Pinyin,
        propertyChanged: static (control, _, _) => { control.ResetSession(); control.RebuildRows(); });
    public static readonly BindableProperty<DrawingSoftKeyboard, bool> IsShiftedProperty = BindableProperty<DrawingSoftKeyboard, bool>.Create(nameof(IsShifted), false,
        propertyChanged: static (control, _, _) => control.RebuildRows());
    public static readonly BindableProperty<DrawingSoftKeyboard, bool> IsOpenProperty = BindableProperty<DrawingSoftKeyboard, bool>.Create(nameof(IsOpen), true,
        defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (control, _, open) => { if (!open) control.ResetSession(); control.KeyboardOpenChanged(); control.Notify(SoftKeyboardChange.State); });
    public static readonly BindableProperty<DrawingSoftKeyboard, IEnumerable<SoftKeyboardRow>?> ItemsSourceProperty = BindableProperty<DrawingSoftKeyboard, IEnumerable<SoftKeyboardRow>?>.Create(nameof(ItemsSource), null,
        propertyChanged: static (control, old, value) => control.ChangeRows(old, value));
    /// <summary>Fixed input target. Null follows native text focus in this window, or text focus in this drawing scene.</summary>
    public ITextInputTarget? Target { get => GetValue(TargetProperty); set => SetValue(TargetProperty, value); }
    public ISoftKeyboardInputMethod? InputMethod { get => GetValue(InputMethodProperty); set => SetValue(InputMethodProperty, value); }
    public SoftKeyboardMode Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public bool IsShifted { get => GetValue(IsShiftedProperty); set => SetValue(IsShiftedProperty, value); }
    public bool IsOpen { get => GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }
    public IEnumerable<SoftKeyboardRow>? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public string Preedit => _preedit;
    public bool IsBusy { get; private set; }
    public string? InputError { get; private set; }
    public IReadOnlyList<SoftKeyboardCandidate> Candidates => _candidates;
    public IReadOnlyList<SoftKeyboardRow> Rows => _rows;
    public ICommand PressKeyCommand { get; }
    public ICommand SelectCandidateCommand { get; }
    public ICommand NextCandidatesCommand { get; }
    public ICommand PreviousCandidatesCommand { get; }
    private IReadOnlyList<SoftKeyboardRow> _rows = Array.Empty<SoftKeyboardRow>();
    private IReadOnlyList<SoftKeyboardCandidate> _candidates = Array.Empty<SoftKeyboardCandidate>();
    private DrawingScene? _scene;
    private ITextInputTarget? _session;
    private string _preedit = string.Empty;
    private int _queryVersion, _page;
    private bool _checking, _hasMore;
    private CancellationTokenSource? _query;
    private IDisposable? _rowSubscription;
    private IDisposable? _targetSubscription;
    private IDisposable? _returnCommandSubscription;
    private ICommand? _observedReturnCommand;
    private event EventHandler<SoftKeyboardChangedEventArgs>? PresentationChanged;
    public DrawingSoftKeyboard()
    {
        Focusable = false;
        PressKeyCommand = new Command<SoftKeyboardKey>(Press, CanPress);
        SelectCandidateCommand = new Command<SoftKeyboardCandidate>(SelectCandidate, candidate => IsOpen && IsInputEnabled && !IsBusy && _candidates.Contains(candidate));
        NextCandidatesCommand = new Command(() => { _page++; QueryCandidates(); }, () => IsOpen && !IsBusy && _hasMore);
        PreviousCandidatesCommand = new Command(() => { _page--; QueryCandidates(); }, () => IsOpen && !IsBusy && _page > 0);
        Loaded += (_, _) => { BindEscapeRouting(); BindFocusWindow(); UpdateAutomaticRegistration(); FocusTargetChanged(); if (_preedit.Length != 0) QueryCandidates(); };
        Unloaded += (_, _) => { CancelFocusLoss(); _hadEditableFocus = false; UpdateAutomaticRegistration(); ClearEscapeRouting(); ClearEscapeWindow(); ClearFocusWindow(); ResetSession(); };
        RebuildRows();
    }
    private WindowTextInputFocus? _nativeFocus;
    private IDisposable? _nativeFocusSubscription;
    private void ClearFocusWindow() { _nativeFocusSubscription?.Dispose(); _nativeFocusSubscription = null; _nativeFocus = null; }
    private void BindFocusWindow()
    {
        var window = IsPresentationLoaded ? _scene?.Window : null;
        BindEscapeWindow(window);
        var next = window is not null ? WindowTextInputFocus.For(window) : null;
        if (ReferenceEquals(next, _nativeFocus)) return;
        ClearFocusWindow(); _nativeFocus = next;
        if (next is not null) _nativeFocusSubscription = new WeakEventSubscription<WindowTextInputFocus, DrawingSoftKeyboard>(next, this,
            static (source, handler) => source.Changed += handler, static (source, handler) => source.Changed -= handler,
            static (owner, _, _) => owner.FocusTargetChanged());
    }
    private void FocusWindowChanged(object? sender, EventArgs args) { BindFocusWindow(); FocusTargetChanged(); }
    private ITextInputTarget? ResolveTarget()
    {
        var target = Target ?? (_nativeFocus is { IsNativeScope: true } native
            ? native.Target : _scene?.FocusedElement as ITextInputTarget);
        if (target is null || IsPresentationSuspended || !HasOpenPopupAncestry(this) ||
            target is IDrawingElement drawing && !HasOpenPopupAncestry(drawing)) return null;
        // Explicit Target chooses an editor, but cannot bypass a modal input boundary.
        var targetElement = target as IDrawingElement;
        if (_scene is { } scene && (!HasInputScope || !scene.AllowsSoftKeyboardInput(targetElement))) return null;
        if (targetElement is not null && DrawingTree.GetVisualRoot(targetElement) is DrawingScene targetScene && !ReferenceEquals(targetScene, _scene) &&
            (!targetScene.AllowsSoftKeyboardInput(this) || !targetScene.AllowsSoftKeyboardInput(targetElement))) return null;
        return target;
    }
    private static bool HasOpenPopupAncestry(IDrawingElement element)
    {
        for (var node = element; node is not null; node = node.VisualParent)
            if (node is IDrawingPopupPresentation { IsOpen: false }) return false;
        return true;
    }
    private void CheckTarget()
    {
        if (_checking) return;
        _checking = true;
        try
        {
            var next = ResolveTarget();
            if (!ReferenceEquals(_session, next))
            {
                FollowContentType(next); // before the session: a page change resets it
                ResetSession(); _session = next;
                if (next is System.ComponentModel.INotifyPropertyChanged model) _targetSubscription = new DrawingWeakPropertySubscription<DrawingSoftKeyboard>(model, this,
                    static (owner, sender, args, _) => owner.TargetChanged(args.PropertyName));
                Notify(SoftKeyboardChange.State);
            }
            ObserveReturnCommand();
        }
        finally { _checking = false; }
    }
    private void SceneChanged(object? sender, EventArgs args) => CheckTarget();
    private void TargetChanged(string? property)
    {
        if (property is "ContentType") { FollowContentType(ResolveTarget()); CheckTarget(); }
        if (property is null or "IsReadOnly" or "IsPassword")
        {
            if (_preedit.Length != 0 && ResolveTarget() is DrawingTextBox { IsReadOnly: true } or DrawingTextBox { IsPassword: true } or ITextBox { IsReadOnly: true } or ITextBox { IsPassword: true })
            { ResetSession(); CheckTarget(); }
        }
        if (property is null or "ReturnCommand") ObserveReturnCommand();
        if (property is null or "IsReadOnly" or "IsPassword" or "ReturnKey" or "ReturnCommand" or "IsEnabled") Notify(SoftKeyboardChange.State);
    }
    // Standard TextInputContentType: a digits/PIN/number editor opens the numeric page; leaving it returns to letters only when
    // the page was switched automatically (a page the user picked stays).
    private bool _numericForContent;
    private void FollowContentType(ITextInputTarget? target)
    {
        var numeric = (target as ITextInputContentOptions)?.ContentType is TextInputContentType.Digits or TextInputContentType.Pin or TextInputContentType.Number;
        if (numeric && Mode != SoftKeyboardMode.Numeric) { Mode = SoftKeyboardMode.Numeric; _numericForContent = true; }
        else if (!numeric && _numericForContent) { _numericForContent = false; if (Mode == SoftKeyboardMode.Numeric) Mode = SoftKeyboardMode.Latin; }
    }
    private void ObserveReturnCommand()
    {
        var command = (ResolveTarget() as ITextInputReturnCommandSource)?.ReturnCommand;
        if (ReferenceEquals(command, _observedReturnCommand)) return;
        _returnCommandSubscription?.Dispose(); _returnCommandSubscription = null; _observedReturnCommand = command;
        if (command is not null) _returnCommandSubscription = new WeakEventSubscription<ICommand, DrawingSoftKeyboard>(command, this,
            static (source, handler) => source.CanExecuteChanged += handler, static (source, handler) => source.CanExecuteChanged -= handler,
            static (owner, _, _) => owner.Notify(SoftKeyboardChange.State));
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs args)
    {
        if (_scene is not null) { _scene.Invalidated -= SceneChanged; _scene.WindowChanged -= FocusWindowChanged; _scene.InputFocusChanged -= InputFocusChanged; _scene.GotFocus -= InputFocusChanged; _scene.LostFocus -= InputFocusChanged; }
        CancelFocusLoss(); _hadEditableFocus = false;
        ClearEscapeRouting(); ClearEscapeWindow(); ClearFocusWindow();
        ResetSession(); base.OnVisualRootChanged(args); _scene = VisualRoot as DrawingScene;
        if (_scene is not null) { _scene.Invalidated += SceneChanged; _scene.WindowChanged += FocusWindowChanged; _scene.InputFocusChanged += InputFocusChanged; _scene.GotFocus += InputFocusChanged; _scene.LostFocus += InputFocusChanged; }
        UpdateAutomaticRegistration();
        BindEscapeRouting(); BindFocusWindow();
        CheckTarget();
    }
    private bool Password => ResolveTarget() is DrawingTextBox { IsPassword: true } or ITextBox { IsPassword: true };
    private bool CanPress(SoftKeyboardKey key)
    {
        if (key is null || !key.IsEnabled || !IsOpen || !IsInputEnabled || IsDisposed) return false;
        if (key.Kind is SoftKeyboardKeyKind.Shift or SoftKeyboardKeyKind.Mode or SoftKeyboardKeyKind.Close) return true;
        if (key.Kind is SoftKeyboardKeyKind.CancelComposition or SoftKeyboardKeyKind.CommitRaw) return _preedit.Length != 0;
        var target = ResolveTarget();
        if (target is null or IDrawingElement { IsDisposed: true } or IDrawingElement { IsInputEnabled: false } or MxObject { IsDisposed: true } or IVirtualView { Handler: IKeyboardCompositionSource { IsComposing: true } }) return false;
        if (key.Kind == SoftKeyboardKeyKind.Action)
            return _preedit.Length != 0 ? !IsBusy && _candidates.Count != 0 : target is not ITextInputReturnCommandSource { ReturnCommand: { } command } source || command.CanExecute(source.ReturnCommandParameter);
        if (target is DrawingTextBox { IsReadOnly: true } or ITextBox { IsReadOnly: true }) return false;
        return key.Kind != SoftKeyboardKeyKind.Text || key.Text.Length != 0;
    }
    private ITextInputTarget? AcquireTarget(bool edit = true)
    {
        CheckTarget(); var target = _session;
        if (target is IVirtualView { Handler: IKeyboardCompositionSource { IsComposing: true } }) return null;
        if (target is IDrawingElement element && (element.IsDisposed || !element.IsInputEnabled || !element.IsVisible || edit && element is DrawingTextBox { IsReadOnly: true })) return null;
        if (edit && target is ITextBox { IsReadOnly: true } || target is MxObject { IsDisposed: true }) return null;
        if (target is IDrawingElement drawing && !drawing.IsFocused && !drawing.Focus()) return null;
        if (target is IView view && (view is not View native || !native.IsFocused) && !view.Focus()) return null;
        return ReferenceEquals(target, ResolveTarget()) ? target : null;
    }
    private void Press(SoftKeyboardKey key)
    {
        if (!CanPress(key)) return;
        using var update = DrawingUpdates.Begin(this);
        if (key.Kind == SoftKeyboardKeyKind.Close) { IsOpen = false; return; }
        if (key.Kind == SoftKeyboardKeyKind.Shift) { if (Mode == SoftKeyboardMode.Pinyin) { ResetSession(); CheckTarget(); } IsShifted = !IsShifted; return; }
        if (key.Kind == SoftKeyboardKeyKind.Mode) { Mode = Mode == SoftKeyboardMode.Latin ? SoftKeyboardMode.Numeric : Mode == SoftKeyboardMode.Numeric ? SoftKeyboardMode.Symbols : Mode == SoftKeyboardMode.Symbols && InputMethod is not null ? SoftKeyboardMode.Pinyin : SoftKeyboardMode.Latin; return; }
        if (key.Kind == SoftKeyboardKeyKind.CancelComposition) { ResetSession(); CheckTarget(); return; }
        var target = AcquireTarget(key.Kind != SoftKeyboardKeyKind.Action); if (target is null) return;
        if (Password && _preedit.Length != 0) { ResetSession(); _session = target; }
        if (key.Kind == SoftKeyboardKeyKind.CommitRaw)
        {
            if (_preedit.Length == 0) return;
            var version = _queryVersion; var input = new TextInputEventArgs(_preedit); TextCompositionKeys.SendText(target, input);
            if (input.Handled && version == _queryVersion && ReferenceEquals(target, ResolveTarget())) SetPreedit(string.Empty);
            return;
        }
        if (key.Kind == SoftKeyboardKeyKind.Backspace)
        {
            if (_preedit.Length != 0) SetPreedit(_preedit.Substring(0, _preedit.Length - 1));
            else TextCompositionKeys.SendText(target, new TextInputEventArgs(TextInputAction.DeleteBackward));
            return;
        }
        if (key.Kind is SoftKeyboardKeyKind.Space or SoftKeyboardKeyKind.Action)
        {
            if (_preedit.Length != 0) { if (!IsBusy && _candidates.Count != 0) SelectCandidate(CurrentCandidate); return; }
            if (key.Kind == SoftKeyboardKeyKind.Space) TextCompositionKeys.SendText(target, new TextInputEventArgs(" "));
            else
            {
                var action = (target as ITextInputKeyboardOptions)?.ReturnKey ?? TextInputReturnKey.Default;
                if (action == TextInputReturnKey.Default && target is DrawingTextBox { AcceptsReturn: true }) action = TextInputReturnKey.Return;
                if (action == TextInputReturnKey.Return) TextCompositionKeys.SendText(target, new TextInputEventArgs("\n"));
                else if (target is ITextInputActionTarget actions && actions.PerformTextInputAction(action == TextInputReturnKey.Default ? TextInputReturnKey.Done : action) && action is TextInputReturnKey.Done or TextInputReturnKey.Default) IsOpen = false;
            }
            return;
        }
        var text = key.Text;
        if (Mode == SoftKeyboardMode.Pinyin && !IsShifted && InputMethod is not null && !Password && text.Length == 1 && (text[0] is >= 'a' and <= 'z' or >= 'A' and <= 'Z' || text == "'" && _preedit.Length != 0))
        { if (_preedit.Length < 64) SetPreedit(_preedit + text.ToLowerInvariant()); return; }
        if (_preedit.Length != 0) return; // Confirm or cancel the preedit before inserting punctuation.
        TextCompositionKeys.SendText(target, new TextInputEventArgs(IsShifted && Mode is SoftKeyboardMode.Latin or SoftKeyboardMode.Pinyin ? text.ToUpperInvariant() : text));
    }
    private void SetPreedit(string text)
    {
        if (text.Length == 0) ReleaseCompositionKeys();
        else if (_compositionKeys is null && _session is not null)
        {
            var targetScene = _session is IDrawingElement element ? DrawingTree.GetVisualRoot(element) as DrawingScene : null;
            var scope = TextCompositionKeys.NativeScope(_session) ?? (object?)targetScene?.Window ?? targetScene ?? (object?)_scene?.Window ?? _scene;
            _compositionKeys = TextCompositionKeys.Register(_session, this, scope);
        }
        _preedit = text; _page = 0; if (_session is { } target) TextCompositionKeys.SendComposition(target, new TextCompositionEventArgs(text));
        QueryCandidates();
    }
    private void ResetSession()
    {
        ReleaseCompositionKeys();
        CancelAnnouncement();
        _queryVersion++; var query = _query; _query = null; query?.Cancel(); query?.Dispose();
        _targetSubscription?.Dispose(); _targetSubscription = null;
        _returnCommandSubscription?.Dispose(); _returnCommandSubscription = null; _observedReturnCommand = null;
        var old = _session; _session = null;
        if (_preedit.Length != 0 && old is not null and not IDrawingElement { IsDisposed: true } and not MxObject { IsDisposed: true }) TextCompositionKeys.SendComposition(old, new TextCompositionEventArgs(string.Empty));
        _preedit = string.Empty; _page = 0; _hasMore = false; _candidates = Array.Empty<SoftKeyboardCandidate>(); IsBusy = false; InputError = null;
        SelectedCandidateIndex = -1;
        Notify(SoftKeyboardChange.Candidates | SoftKeyboardChange.State);
    }
    private void SelectCandidate(SoftKeyboardCandidate candidate)
    {
        if (!SelectCandidateCommand.CanExecute(candidate) || candidate.ConsumedLength > _preedit.Length) return;
        var target = AcquireTarget(); if (target is null || Password) return;
        var remaining = _preedit.Substring(candidate.ConsumedLength); var version = _queryVersion;
        var input = new TextInputEventArgs(candidate.Text); TextCompositionKeys.SendText(target, input);
        if (!input.Handled || version != _queryVersion || !ReferenceEquals(target, ResolveTarget())) return;
        _session = target; SetPreedit(remaining);
    }
    private void QueryCandidates()
    {
        CancelAnnouncement();
        _queryVersion++; var version = _queryVersion; _query?.Cancel(); _query?.Dispose(); _query = null;
        InputError = null; _candidates = Array.Empty<SoftKeyboardCandidate>(); _hasMore = false;
        SelectedCandidateIndex = -1;
        if (_preedit.Length == 0 || InputMethod is null) { IsBusy = false; Notify(SoftKeyboardChange.Candidates | SoftKeyboardChange.State); return; }
        var cancellation = _query = new(); IsBusy = true; Notify(SoftKeyboardChange.Candidates | SoftKeyboardChange.State);
        Task<SoftKeyboardCandidatePage> task;
        try { task = InputMethod.GetCandidatesAsync(_preedit, _page, 8, cancellation.Token); }
        catch (Exception error) { Publish(version, null, error); return; }
        if (task.IsCompleted) { FinishCompleted(task, version); return; }
        var dispatcher = _scene?.Application?.Dispatcher ?? (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Dispatcher : null);
        _ = AwaitCandidates(new(this), task, version, dispatcher);
    }
    private void FinishCompleted(Task<SoftKeyboardCandidatePage> task, int version)
    { try { Publish(version, task.GetAwaiter().GetResult(), null); } catch (OperationCanceledException) { Publish(version, SoftKeyboardCandidatePage.Empty, null); } catch (Exception error) { Publish(version, null, error); } }
    private static async Task AwaitCandidates(WeakReference<DrawingSoftKeyboard> owner, Task<SoftKeyboardCandidatePage> task, int version, IMxuiDispatcher? dispatcher)
    {
        SoftKeyboardCandidatePage? values = null; Exception? error = null;
        try { values = await task.ConfigureAwait(false); } catch (OperationCanceledException) { values = SoftKeyboardCandidatePage.Empty; } catch (Exception failure) { error = failure; }
        if (dispatcher is null) return; // Detached controls query again on ordinary loading.
        try { await dispatcher.InvokeAsync(() => { if (owner.TryGetTarget(out var control)) control.Publish(version, values, error); }).ConfigureAwait(false); } catch (ObjectDisposedException) { }
    }
    private void Publish(int version, SoftKeyboardCandidatePage? values, Exception? error)
    {
        if (IsDisposed || !IsOpen || version != _queryVersion || !ReferenceEquals(_session, ResolveTarget()) || Password) return;
        IsBusy = false; InputError = error?.Message;
        var valid = values?.Candidates.Where(candidate => candidate is not null && candidate.ConsumedLength > 0 && candidate.ConsumedLength <= _preedit.Length).ToArray() ?? Array.Empty<SoftKeyboardCandidate>();
        _hasMore = values?.HasMore == true; _candidates = valid.Take(8).ToArray(); Notify(SoftKeyboardChange.Candidates | SoftKeyboardChange.State);
        SelectedCandidateIndex = _candidates.Count == 0 ? -1 : 0;
        ScheduleAnnouncement();
    }
    private void ChangeRows(IEnumerable<SoftKeyboardRow>? old, IEnumerable<SoftKeyboardRow>? value)
    {
        _rowSubscription?.Dispose(); _rowSubscription = null;
        if (value is INotifyCollectionChanged next) _rowSubscription = new DrawingWeakCollectionSubscription<DrawingSoftKeyboard>(next, this, static (owner, sender, args) => owner.RowsChanged(sender, args));
        RebuildRows();
    }
    private void RowsChanged(object? sender, NotifyCollectionChangedEventArgs args) => RebuildRows();
    private void Notify(SoftKeyboardChange change)
    {
        if (IsDisposed) return;
        PresentationChanged?.Invoke(this, new(change));
        if ((change & SoftKeyboardChange.Layout) != 0) RaisePropertyChanged(nameof(Rows));
        ((Command<SoftKeyboardKey>)PressKeyCommand)?.RaiseCanExecuteChanged(); ((Command<SoftKeyboardCandidate>)SelectCandidateCommand)?.RaiseCanExecuteChanged();
        ((Command)NextCandidatesCommand)?.RaiseCanExecuteChanged(); ((Command)PreviousCandidatesCommand)?.RaiseCanExecuteChanged();
        RaisePropertyChanged(nameof(Preedit)); RaisePropertyChanged(nameof(Candidates)); RaisePropertyChanged(nameof(IsBusy)); RaisePropertyChanged(nameof(InputError));
    }
    protected override void OnDispose()
    {
        if (_scene is not null) { _scene.Invalidated -= SceneChanged; _scene.WindowChanged -= FocusWindowChanged; _scene.InputFocusChanged -= InputFocusChanged; _scene.GotFocus -= InputFocusChanged; _scene.LostFocus -= InputFocusChanged; }
        CancelFocusLoss(); UpdateAutomaticRegistration();
        ClearEscapeRouting(); ClearEscapeWindow(); ClearFocusWindow();
        _rowSubscription?.Dispose(); _rowSubscription = null;
        ResetSession(); _scene = null; base.OnDispose();
    }
}
