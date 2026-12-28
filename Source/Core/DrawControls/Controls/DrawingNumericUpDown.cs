using System.Globalization;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Decimal editor with nullable TwoWay value and explicit text commit/validation.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_TextBox", typeof(IDrawingTextEditorPart), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_IncreaseButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_DecreaseButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("error", "readonly")]
public partial class DrawingNumericUpDown : DrawingTemplatedControl, IDrawingNumericUpDown
{
    protected override bool DrawOwnBackground => false;
    public static readonly RoutedCommand CommitInputCommand = new("CommitInput", typeof(DrawingNumericUpDown));
    public static readonly RoutedCommand CancelInputCommand = new("CancelInput", typeof(DrawingNumericUpDown));
    static DrawingNumericUpDown()
    {
        InputDefaults.Register(typeof(DrawingNumericUpDown), static () =>
            DrawingButtonSpinner.SpinBindings().Concat(new InputBinding[]
            {
                new KeyBinding { Gesture = new KeyGesture(Key.Enter), Command = CommitInputCommand, AllowRepeat = true },
                new KeyBinding { Gesture = new KeyGesture(Key.Escape), Command = CancelInputCommand, AllowRepeat = true }
            }));
        Register(DrawingButtonSpinner.SpinUpCommand, Key.Up);
        Register(DrawingButtonSpinner.SpinDownCommand, Key.Down);
        Register(CommitInputCommand, Key.Enter);
        Register(CancelInputCommand, Key.Escape);
        static void Register(RoutedCommand action, Key key) =>
            CommandManager.RegisterClassCommandBinding(typeof(DrawingNumericUpDown),
                new CommandBinding(action, (_, e) =>
                {
                    var control = (DrawingNumericUpDown)e.Source;
                    var input = e.Key ?? new KeyEventArgs(default);
                    if (ReferenceEquals(e.Target, control)) control.HandleKey(input, key);
                    e.Handled = input.Handled;
                }));
        CommandManager.RegisterClassCommandBinding(typeof(DrawingNumericUpDown),
            new CommandBinding(DrawingButtonSpinner.SpinWheelCommand, static (_, e) =>
            {
                var control = (DrawingNumericUpDown)e.Source;
                e.Handled = e.Target is IDrawingElement target && control.TrySpinWheel(target, e.Pointer);
            }));
        FocusableProperty.OverrideMetadata<DrawingNumericUpDown, bool>(true);
        IsTabStopProperty.OverrideMetadata<DrawingNumericUpDown, bool>(false);
    }
    public static readonly BindableProperty<DrawingNumericUpDown, decimal> MinimumProperty =
        BindableProperty<DrawingNumericUpDown, decimal>.Create(nameof(Minimum), decimal.MinValue, propertyChanged: static (n, _, _) => n.Normalize());
    public static readonly BindableProperty<DrawingNumericUpDown, decimal> MaximumProperty =
        BindableProperty<DrawingNumericUpDown, decimal>.Create(nameof(Maximum), decimal.MaxValue,
            coerceValue: static (n, v) => Math.Max(n.Minimum, v), propertyChanged: static (n, _, _) => n.Normalize());
    public static readonly BindableProperty<DrawingNumericUpDown, decimal?> ValueProperty =
        BindableProperty<DrawingNumericUpDown, decimal?>.Create(nameof(Value), null,
            coerceValue: static (n, v) => v is decimal value ? n.CoerceNumber(value) : null,
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (n, _, _) => { n.RefreshText(); n.ValueChanged?.Invoke(n, EventArgs.Empty); });
    public static readonly BindableProperty<DrawingNumericUpDown, decimal> IncrementProperty =
        BindableProperty<DrawingNumericUpDown, decimal>.Create(nameof(Increment), 1m, validateValue: static (_, v) => v > 0);
    public static readonly BindableProperty<DrawingNumericUpDown, int?> PrecisionProperty =
        BindableProperty<DrawingNumericUpDown, int?>.Create(nameof(Precision), null,
            validateValue: static (_, v) => v is null || v >= 0 && v <= 28,
            propertyChanged: static (n, _, _) => { n.Normalize(); n.RefreshText(); });
    public static readonly BindableProperty<DrawingNumericUpDown, bool> IsKeyboardEnabledProperty =
        BindableProperty<DrawingNumericUpDown, bool>.Create(nameof(IsKeyboardEnabled), true);
    public static readonly BindableProperty<DrawingNumericUpDown, bool> IsWheelEnabledProperty =
        BindableProperty<DrawingNumericUpDown, bool>.Create(nameof(IsWheelEnabled), false);
    public static readonly BindableProperty<DrawingNumericUpDown, string?> PlaceholderProperty =
        BindableProperty<DrawingNumericUpDown, string?>.Create(nameof(Placeholder), null);
    public static readonly BindableProperty<DrawingNumericUpDown, bool> IsReadOnlyProperty =
        BindableProperty<DrawingNumericUpDown, bool>.Create(nameof(IsReadOnly), false, propertyChanged: static (n, _, _) => n.UpdateParts());
    public static readonly BindableProperty<DrawingNumericUpDown, string> TextProperty =
        BindableProperty<DrawingNumericUpDown, string>.Create(nameof(Text), "", validateValue: static (_, v) => v is not null,
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (n, _, _) => n.TextChanged());
    public static readonly BindableProperty<DrawingNumericUpDown, string> FormatStringProperty =
        BindableProperty<DrawingNumericUpDown, string>.Create(nameof(FormatString), "G",
            validateValue: static (_, v) => ValidFormat(v), propertyChanged: static (n, _, _) => n.RefreshText());
    public static readonly BindableProperty<DrawingNumericUpDown, string> CultureNameProperty =
        BindableProperty<DrawingNumericUpDown, string>.Create(nameof(CultureName), "", validateValue: static (_, v) => ValidCulture(v), propertyChanged: static (n, old, _) => n.CultureChanged(old));
    private static readonly BindablePropertyKey<DrawingNumericUpDown, bool> InvalidKey =
        BindableProperty<DrawingNumericUpDown, bool>.CreateReadOnly(nameof(HasInvalidText), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingNumericUpDown, bool> HasInvalidTextProperty = InvalidKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingNumericUpDown, bool> CanIncreaseKey =
        BindableProperty<DrawingNumericUpDown, bool>.CreateReadOnly(nameof(CanIncrease), true);
    private static readonly BindablePropertyKey<DrawingNumericUpDown, bool> CanDecreaseKey =
        BindableProperty<DrawingNumericUpDown, bool>.CreateReadOnly(nameof(CanDecrease), true);
    public static readonly BindableProperty<DrawingNumericUpDown, bool> CanIncreaseProperty = CanIncreaseKey.BindableProperty;
    public static readonly BindableProperty<DrawingNumericUpDown, bool> CanDecreaseProperty = CanDecreaseKey.BindableProperty;
    public bool CanIncrease => GetValue(CanIncreaseProperty);
    public bool CanDecrease => GetValue(CanDecreaseProperty);
    public decimal Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public decimal Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public decimal? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public decimal Increment { get => GetValue(IncrementProperty); set => SetValue(IncrementProperty, value); }
    public int? Precision { get => GetValue(PrecisionProperty); set => SetValue(PrecisionProperty, value); }
    public bool IsKeyboardEnabled { get => GetValue(IsKeyboardEnabledProperty); set => SetValue(IsKeyboardEnabledProperty, value); }
    public bool IsWheelEnabled { get => GetValue(IsWheelEnabledProperty); set => SetValue(IsWheelEnabledProperty, value); }
    public string? Placeholder { get => GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string FormatString { get => GetValue(FormatStringProperty); set => SetValue(FormatStringProperty, value); }
    public string CultureName { get => GetValue(CultureNameProperty); set => SetValue(CultureNameProperty, value); }
    public bool HasInvalidText => GetValue(HasInvalidTextProperty);
    public event EventHandler? ValueChanged;
    private DrawingTextEditorSession? _editorSession;
    private IDrawingTextEditorPart? _editor => _editorSession is { IsActive: true } session ? session.Editor : null;
    /// <summary>The active functional editor, or null before template activation/after retirement.</summary>
    public IDrawingTextEditorPart? EditorPart => _editor;
    private DrawingButton? _up, _down;
    private bool _updating, _normalizing;
    private readonly IDisposable _keys;
    private Command? _increaseCommand, _decreaseCommand, _commitCommand, _cancelCommand;
    public ICommand IncreaseCommand => _increaseCommand ??= new Command(() => Spin(1), () => CanIncrease && CanEdit);
    public ICommand DecreaseCommand => _decreaseCommand ??= new Command(() => Spin(-1), () => CanDecrease && CanEdit);
    public ICommand CommitCommand => _commitCommand ??= new Command(() => CommitText(), () => CanEdit);
    public ICommand CancelCommand => _cancelCommand ??= new Command(CancelEdit, () => CanEdit && HasDraft);
    private bool CanEdit => !IsDisposed && IsInputEnabled && !IsReadOnly && _editor?.EditingState?.Composition is null;
    private CultureInfo? _draftCulture;
    private CultureInfo Culture => _draftCulture ?? (CultureName.Length == 0 ? CultureInfo.CurrentCulture : CultureInfo.GetCultureInfo(CultureName));
    private static bool ValidCulture(string value) { if (value is null) return false; try { CultureInfo.GetCultureInfo(value); return true; } catch (CultureNotFoundException) { return false; } }
    private static bool ValidFormat(string value) { if (value is null) return false; try { _ = 1m.ToString(value, CultureInfo.InvariantCulture); return true; } catch (FormatException) { return false; } }
    public DrawingNumericUpDown()
    {
        RegisterControlCulture(CultureNameProperty);
        _keys = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.KeyDown, (_, e) =>
        {
            // The registered editor reserves navigation keys; only that editor
            // participates in spin/commit. Other template inputs stay independent.
            if (!ReferenceEquals(e.OriginalSource, this) && _editor is not null &&
                DrawingInputOwnership.BelongsTo(e.OriginalSource, _editor) && _editor.EditingState?.Composition is null) TryInvokeInputBinding(e.Key, true, this);
            if (e.Key.Handled) e.Handled = true;
        }, handledEventsToo: true);
    }
    private DrawingWheelSteps _wheel;
    private bool TrySpinWheel(IDrawingElement source, PointerEventArgs? pointer)
    {
        if (!IsWheelEnabled || !DrawingFocus.IsFocusWithin(this) || !CanEdit ||
            !DrawingInputOwnership.BelongsTo(source, (IDrawingElement?)_editor ?? this) ||
            pointer?.DeltaY is not double delta || delta == 0 || double.IsNaN(delta) || double.IsInfinity(delta)) return false;
        if (delta > 0 ? !CanIncrease : !CanDecrease) return false;
        var steps = _wheel.Add(pointer);
        for (var i = Math.Abs(steps); i > 0 && (steps > 0 ? CanIncrease : CanDecrease); i--) Spin(Math.Sign(steps));
        return true;
    }
    private decimal CoerceNumber(decimal value)
    {
        if (Precision is int precision) value = decimal.Round(value, precision, MidpointRounding.AwayFromZero);
        return Math.Max(Minimum, Math.Min(Maximum, value));
    }
    private string EffectiveFormat => FormatString == "G" && Precision is int precision ? "F" + precision.ToString(CultureInfo.InvariantCulture) : FormatString;
    private bool HasDraft => HasInvalidText || Text != FormatText(Value);
    private void Normalize()
    {
        if (_normalizing || IsDisposed) return;
        _normalizing = true;
        try { ReCoerceValue(MaximumProperty); ReCoerceValue(ValueProperty); }
        finally { _normalizing = false; }
        UpdateParts();
    }
    private void CultureChanged(string previousName)
    {
        if(IsDisposed)return;
        var previous=_draftCulture??(previousName.Length==0?CultureInfo.CurrentCulture:CultureInfo.GetCultureInfo(previousName));
        var formatted=Value?.ToString(EffectiveFormat,previous)??"";
        if(_draftCulture is not null||Text!=formatted||_editor?.EditingState?.Composition is not null){_draftCulture=previous;return;}
        RefreshText();
    }
    private void RefreshText() { if (IsDisposed) return; _draftCulture=null;Text = FormatText(Value); UpdateParts(); }
    private void TextChanged() { SetValue(InvalidKey, false); UpdateEditor(); UpdateParts(); }
    private void UpdateEditor()
    { if (_updating || _editor is not { IsDisposed: false } editor) return; _updating = true; try { editor.Text = Text; } finally { _updating = false; } }
    private void EditorChanged(object? sender, EventArgs e) { if (!_updating && !IsDisposed && IsInputEnabled && !IsReadOnly && _editor is { } editor) Text = editor.Text; }
    private void EditorLostFocus(object? sender, EventArgs e) { if (!IsDisposed) CommitText(); }
    private void UpClick(object? sender, ClickEventArgs e) => Spin(1);
    private void DownClick(object? sender, ClickEventArgs e) => Spin(-1);
    private void UpdateParts()
    {
        if (IsDisposed) return;
        UpdateSpinnerVisibility();
        var enabled = IsInputEnabled && !IsReadOnly && AllowSpin;
        var candidate = TryParseText(Text, out var draft) ? draft : Value;
        SetValue(CanIncreaseKey, enabled && (candidate is null || candidate < Maximum));
        if (!IsDisposed) SetValue(CanDecreaseKey, enabled && (candidate is null || candidate > Minimum));
        SynchronizeSpinner();
        _increaseCommand?.RaiseCanExecuteChanged(); _decreaseCommand?.RaiseCanExecuteChanged();
        _commitCommand?.RaiseCanExecuteChanged(); _cancelCommand?.RaiseCanExecuteChanged();
    }
    public void CancelEdit() { if (CanEdit) { SetValue(InvalidKey, false); RefreshText(); } }
    public bool CommitText()
    {
        if (!CanEdit) return false;
        using var update = DrawingUpdates.Begin(this);
        if (string.IsNullOrWhiteSpace(Text)) { Value = null; SetValue(InvalidKey, false); RefreshText(); return true; }
        if (!TryParseText(Text, out var value) ||
            !ClipValueToMinMax && (value < Minimum || value > Maximum))
        { SetValue(InvalidKey, true); return false; }
        Value = value; if (!IsDisposed) { SetValue(InvalidKey, false); RefreshText(); } return true;
    }
    public void Spin(int direction)
    {
        if (IsDisposed || direction == 0 || !IsInputEnabled || IsReadOnly || !AllowSpin) return;
        using var update = DrawingUpdates.Begin(this);
        if (!CommitText() || IsDisposed || !IsInputEnabled || IsReadOnly) return;
        decimal value;
        try { value = (Value ?? Math.Max(Minimum, Math.Min(Maximum, 0m))) + (direction > 0 ? Increment : -Increment); }
        catch (OverflowException) { value = direction > 0 ? Maximum : Minimum; }
        Value = value;
        if (!IsDisposed) RaiseSpinned(direction);
    }
    private void HandleKey(KeyEventArgs e, Key action)
    {
        if (!IsKeyboardEnabled || !CanEdit || e.IsComposing) return;
        if (action == Key.Up) { Spin(1); e.Handled = true; }
        else if (action == Key.Down) { Spin(-1); e.Handled = true; }
        else if (action == Key.Enter) { CommitText(); e.Handled = true; }
        else if (action == Key.Escape && HasDraft) { CancelEdit(); e.Handled = true; }
    }
    private bool ReservesEditorKey(KeyEventArgs e) => IsKeyboardEnabled && CanEdit &&
        e.Modifiers == ModifierKeys.None && (e.Key is Key.Up or Key.Down or Key.Enter || e.Key == Key.Escape && HasDraft);
    public override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (IsFocused && _editor is { Focusable: true } editor) editor.Focus();
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<IDrawingTextEditorPart>("PART_TextBox") is { } editor)
        {
            var session = DrawingTextEditorSession.Attach(this, e, editor, ReservesEditorKey, EditorChanged, EditorLostFocus);
            if (!session.IsActive) return;
            _editorSession = session;
            session.Initialize(UpdateEditor);
            if (!session.IsActive) return;
        }
        _up = e.NameScope.Find<DrawingButton>("PART_IncreaseButton"); _down = e.NameScope.Find<DrawingButton>("PART_DecreaseButton");
        AttachSpinner(e.NameScope.Find<DrawingButtonSpinner>("PART_Spinner"));
        if (_up is not null) _up.Click += UpClick; if (_down is not null) _down.Click += DownClick;
        if (ReferenceEquals(TemplateNameScope, e.NameScope)) UpdateParts();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        var session = _editorSession; var up = _up; var down = _down;
        _editorSession = null; _up = _down = null; DetachSpinner();
        var cleanup = new DrawingNotificationBatch();
        cleanup.Dispose(session);
        if (up is not null) cleanup.Run(() => up.Click -= UpClick);
        if (down is not null) cleanup.Run(() => down.Click -= DownClick);
        cleanup.Run(() => base.OnTemplateRemoving(e)); cleanup.ThrowIfAny();
    }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var s in base.GetStyleStates()) yield return s; if (HasInvalidText) yield return "error"; if (IsReadOnly) yield return "readonly"; }
    protected override void OnEffectiveInputStateChanged() { base.OnEffectiveInputStateChanged(); UpdateParts(); }
    protected override void OnDispose() { _keys.Dispose(); base.OnDispose(); }
}
