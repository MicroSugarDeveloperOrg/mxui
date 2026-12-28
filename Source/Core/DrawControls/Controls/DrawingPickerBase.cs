using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Common editor/dropdown behavior. Popup and content stay in the same scene and are retained.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_TextBox", typeof(IDrawingTextEditorPart), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_DropDownButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("dropdown-open", "error", "flyout-open", "pressed")]
public abstract partial class DrawingPickerBase : DrawingTemplatedControl, IDrawingPicker, IDrawingSemanticExpandCollapseElement
{
    public static readonly RoutedCommand TogglePopupCommand = new("TogglePopup", typeof(DrawingPickerBase));
    public static readonly RoutedCommand ConfirmInputCommand = new("ConfirmInput", typeof(DrawingPickerBase));
    public static readonly RoutedCommand CancelInputCommand = new("CancelInput", typeof(DrawingPickerBase));

    static DrawingPickerBase()
    {
        IsTabStopProperty.OverrideMetadata<DrawingPickerBase, bool>(false);
        ControlKeyMap.RegisterWithBindings<DrawingPickerBase>(
            static (owner, input, target, action) =>
            {
                if (ReferenceEquals(owner, target) || owner.OwnsEditor(target) ||
                    owner._toggle is not null && DrawingInputOwnership.BelongsTo(target, owner._toggle))
                    owner.HandleKey(input, action);
            },
            GestureModifiers.None,
            static () => new[] { new KeyBinding { Gesture = new KeyGesture(Key.Down, GestureModifiers.Alt),
                Command = TogglePopupCommand, AllowRepeat = true } },
            (Key.F4, TogglePopupCommand),
            (Key.Return, ConfirmInputCommand),
            (Key.Escape, CancelInputCommand));
    }

    /// <summary>The currently registered editor, borrowed from the active template.</summary>
    public IDrawingTextEditorPart? EditorPart => _editor;
    protected virtual IDrawingTextEditorPart? FocusEditorPart => _editor;
    protected virtual bool OwnsEditor(IDrawingElement? source) => _editor is not null && DrawingInputOwnership.BelongsTo(source, _editor);
    /// <summary>The retained functional popup body. Ownership remains with the picker.</summary>
    public DrawingElement? DropDownContent => _body;
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.ComboBox;
    public string? SemanticName => Text.Length > 0 ? Text : PlaceholderText;
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() => SetSemanticExpanded(!IsDropDownOpen);
    public DrawingSemanticExpansionState SemanticExpansionState => IsDropDownOpen ? DrawingSemanticExpansionState.Expanded : DrawingSemanticExpansionState.Collapsed;
    public bool SetSemanticExpanded(bool expanded) { if (IsDisposed || !IsVisible || !IsInputEnabled || IsReadOnly) return false; IsDropDownOpen = expanded; return !IsDisposed && IsDropDownOpen == expanded; }
    public static readonly BindableProperty<DrawingPickerBase, string> TextProperty =
        BindableProperty<DrawingPickerBase, string>.Create(nameof(Text), "", validateValue: static (_, v) => v is not null,
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.TextChanged());
    public static readonly BindableProperty<DrawingPickerBase, string?> PlaceholderTextProperty =
        BindableProperty<DrawingPickerBase, string?>.Create(nameof(PlaceholderText), null);
    public static readonly BindableProperty<DrawingPickerBase, bool> IsReadOnlyProperty =
        BindableProperty<DrawingPickerBase, bool>.Create(nameof(IsReadOnly), false, propertyChanged: static (p, _, _) => p.UpdateParts());
    public static readonly BindableProperty<DrawingPickerBase, bool> IsDropDownOpenProperty =
        BindableProperty<DrawingPickerBase, bool>.Create(nameof(IsDropDownOpen), false, defaultBindingMode: BindingMode.TwoWay,
            propertyChanged: static (p, _, open) => { p.SynchronizePopup(); (open ? p.DropDownOpened : p.DropDownClosed)?.Invoke(p, EventArgs.Empty); });
    public static readonly BindableProperty<DrawingPickerBase, string> CultureNameProperty =
        BindableProperty<DrawingPickerBase, string>.Create(nameof(CultureName), "", validateValue: static (_, v) => ValidCulture(v), propertyChanged: static (p, old, _) => p.CultureChanged(old));
    private static readonly BindablePropertyKey<DrawingPickerBase, bool> InvalidKey =
        BindableProperty<DrawingPickerBase, bool>.CreateReadOnly(nameof(HasInvalidText), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingPickerBase, bool> HasInvalidTextProperty = InvalidKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingPickerBase, bool> CanOpenDropDownKey =
        BindableProperty<DrawingPickerBase, bool>.CreateReadOnly(nameof(CanOpenDropDown), true);
    public static readonly BindableProperty<DrawingPickerBase, bool> CanOpenDropDownProperty = CanOpenDropDownKey.BindableProperty;
    public bool CanOpenDropDown => GetValue(CanOpenDropDownProperty);
    public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string? PlaceholderText { get => GetValue(PlaceholderTextProperty); set => SetValue(PlaceholderTextProperty, value); }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    public bool IsDropDownOpen
    {
        get => GetValue(IsDropDownOpenProperty);
        set
        {
            if (!value && _syncingPopup) { _pendingClose = true; Popup.Close(); }
            SetValue(IsDropDownOpenProperty, value);
        }
    }
    public string CultureName { get => GetValue(CultureNameProperty); set => SetValue(CultureNameProperty, value); }
    public bool HasInvalidText => GetValue(HasInvalidTextProperty);
    private CultureInfo? _draftCulture;
    protected virtual CultureInfo Culture => _draftCulture ?? (CultureName.Length == 0 ? CultureInfo.CurrentCulture : CultureInfo.GetCultureInfo(CultureName));
    internal static bool ValidCulture(string value)
    { if (value is null) return false; try { CultureInfo.GetCultureInfo(value); return true; } catch (CultureNotFoundException) { return false; } }
    protected DrawingPopup Popup { get; }
    private readonly DrawingPressTracker _pressState;
    private DrawingElement? _body; private DrawingButton? _toggle;
    private DrawingTextEditorSession? _editorSession;
    private IDrawingTextEditorPart? _editor => _editorSession is { IsActive: true } session ? session.Editor : null;
    private bool _updating, _syncingPopup, _pendingClose;
    private readonly IDisposable _keys, _popupKeys;
    protected DrawingPickerBase()
    {
        Popup = new PickerPopup(this) { MatchTargetWidth = false, MaxPopupHeight = 420 };
        RegisterControlCulture(CultureNameProperty);
        _pickerPress = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, e) =>
        { if (!e.Handled && IsInputEnabled && !IsReadOnly && (e.Pointer.Device != PointerDeviceType.Mouse || e.Pointer.Button == MouseButton.Left) && OwnsEditor(e.OriginalSource)) IsDropDownOpen = true; });
        _pressState = new DrawingPressTracker(this, source => DrawingInputOwnership.BelongsTo(source, Popup));
        Focusable = true; LogicalOnlyChildren.Add(Popup); Popup.Closed += PopupClosed; Popup.Opened += PopupOpened;
        Popup.PropertyChanged += PopupStateChanged;
        _keys = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.KeyDown, (_, e) =>
        {
            if (!e.Handled && e.Key.IsTextInputReserved && (OwnsEditor(e.OriginalSource) ||
                _toggle is not null && DrawingInputOwnership.BelongsTo(e.OriginalSource, _toggle))) e.Handled |= TryInvokeInputBinding(e.Key, true, this);
            e.Handled |= e.Key.Handled;
        });
        _popupKeys = DrawingTree.AddHandler(Popup, DrawingInputRoutedEvents.KeyDown, (_, e) =>
        {
            // Alt+Down opens from the editor only. Inside the popup it belongs to its content.
            e.Handled |= ControlKeyMap.Forward(this, e.Key, TogglePopupCommand,
                static binding => !binding.IsDefault || binding is KeyBinding { Gesture.Key: Key.F4 });
        });
    }
    protected void SetPopupContent(DrawingElement body)
    {
        if (_body is not null) throw new InvalidOperationException("A picker owns one retained popup content root.");
        _body = body; // Defer logical attachment/theme creation until the first open.
    }
    protected abstract string FormatValue();
    protected abstract bool TryCommitValue(string text);
    protected virtual void PreparePopup() { }
    protected virtual void FocusPopupContent() { }
    private void PopupOpened(object? sender, EventArgs e) { if (!IsDisposed) FocusPopupContent(); }
    private void CultureChanged(string previousName)
    {
        if(IsDisposed)return;
        var previous=_draftCulture??(previousName.Length==0?CultureInfo.CurrentCulture:CultureInfo.GetCultureInfo(previousName));
        var retained=_draftCulture;string formatted;
        try{_draftCulture=previous;formatted=FormatValue();}finally{_draftCulture=retained;}
        if(retained is not null||Text!=formatted||FocusEditorPart?.EditingState?.Composition is not null){_draftCulture=previous;return;}
        RefreshText();
    }
    protected void RefreshText() { if (!IsDisposed) { _draftCulture=null;Text = FormatValue(); } }
    private void TextChanged() { SetValue(InvalidKey, false); UpdateEditor(); RefreshPickerCommands(); }
    protected virtual void UpdateEditor()
    { if (_updating || _editor is not { IsDisposed: false } editor) return; _updating = true; try { editor.Text = Text; } finally { _updating = false; } }
    protected virtual void OnEditorTextChanged(object? sender, EventArgs e) { if (!_updating && !IsDisposed && IsInputEnabled && !IsReadOnly && _editor is { } editor) Text = editor.Text; }
    protected virtual void OnEditorTextLostFocus(object? sender, EventArgs e) { if (!IsDisposed && !IsDropDownOpen) CommitText(); }
    public bool CommitText()
    {
        if (IsDisposed || !IsInputEnabled || IsReadOnly) return false;
        var valid = TryCommitValue(Text);
        if (!IsDisposed) { SetValue(InvalidKey, !valid); if (valid) RefreshText(); }
        if (!valid && !IsDisposed && !string.IsNullOrWhiteSpace(Text)) OnTextCommitFailed(Text);
        return valid;
    }
    private void UpdateParts()
    {
        RefreshPickerCommands();
        if (IsDisposed) return;
        SetValue(CanOpenDropDownKey, !IsReadOnly);
        if (IsDisposed) return;
        if (IsReadOnly) { Popup.Close(false); IsDropDownOpen = false; }
    }
    private void ToggleClick(object? sender, ClickEventArgs e) { if (IsInputEnabled && !IsReadOnly) IsDropDownOpen = !IsDropDownOpen; }
    private void PopupClosed(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        if (_syncingPopup) { _pendingClose = true; return; }
        IsDropDownOpen = false;
        _pendingClose = IsDropDownOpen;
    }
    private void PopupStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // The requested state closes immediately; the visual may remain mounted
        // for its exit transition. MVVM and subsequent keys must see it closed.
        if (e.PropertyName == nameof(DrawingPopup.IsOpen) && !Popup.IsOpen) PopupClosed(sender, EventArgs.Empty);
    }
    private void SynchronizePopup()
    {
        if (_syncingPopup || IsDisposed) return;
        using var update = DrawingUpdates.Begin(this);
        using var timing = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Begin("Picker.Synchronize", GetType().Name);
        RefreshPickerCommands();
        _syncingPopup = true;
        try
        {
            Popup.PlacementTarget = this;
            if (IsDropDownOpen && IsInputEnabled && !IsReadOnly)
            {
                using var styles = DrawingStyles.BeginUpdate();
                using (MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Begin("Picker.Prepare", GetType().Name)) PreparePopup();
                if (!IsDisposed) { if (!ReferenceEquals(Popup.Content, _body)) Popup.Content = _body; Popup.IsOpen = true; }
            }
            else { Popup.Close(!IsDropDownOpen); if (IsDropDownOpen) _pendingClose = true; }
        }
        finally { _syncingPopup = false; }
    }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        if (!IsDisposed && property == IsDropDownOpenProperty && _pendingClose) { _pendingClose = false; IsDropDownOpen = false; }
    }
    private void HandleKey(KeyEventArgs e, Key action)
    {
        if (!IsInputEnabled || e.IsComposing || FocusEditorPart?.EditingState?.Composition is not null || IsReadOnly) return;
        if (action == Key.F4)
        { if (!e.IsRepeat) IsDropDownOpen = !IsDropDownOpen; e.Handled = true; }
        else if (action == Key.Return) { CommitText(); e.Handled = true; }
        else if (action == Key.Escape) { if (IsDropDownOpen) Popup.Close(); else if (HasInvalidText) RefreshText(); else return; e.Handled = true; }
    }
    protected bool ReservesEditorKey(KeyEventArgs e) => IsInputEnabled && !IsReadOnly &&
        (ControlKeyMap.Matches(this, e, TogglePopupCommand) || ControlKeyMap.Matches(this, e, ConfirmInputCommand) ||
            (IsDropDownOpen || HasInvalidText) && ControlKeyMap.Matches(this, e, CancelInputCommand));
    public override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (IsFocused && IsInputEnabled) FocusEditorPart?.Focus();
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { base.OnVisualRootChanged(e); if (!IsDisposed) { if (e.NewRoot is null) { Popup.Close(false); IsDropDownOpen = false; } else SynchronizePopup(); } }
    protected override void OnEffectiveInputStateChanged()
    { _pressState?.InputStateChanged(); RefreshPickerCommands(); if (!IsInputEnabled) { Popup.Close(false); if (!IsDisposed) IsDropDownOpen = false; } base.OnEffectiveInputStateChanged(); }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<IDrawingTextEditorPart>("PART_TextBox") is { } editor)
        {
            var session = DrawingTextEditorSession.Attach(this, e, editor, ReservesEditorKey, OnEditorTextChanged, OnEditorTextLostFocus);
            if (!session.IsActive) return;
            _editorSession = session;
            session.Initialize(UpdateEditor);
            if (!session.IsActive) return;
            if (UseFloatingPlaceholder) ForwardFloatingPlaceholder();
        }
        _toggle = e.NameScope.Find<DrawingButton>("PART_DropDownButton");
        if (_toggle is not null) _toggle.Click += ToggleClick;
        if (ReferenceEquals(TemplateNameScope, e.NameScope)) UpdateParts();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        var session = _editorSession; var toggle = _toggle;
        _editorSession = null; _toggle = null;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Dispose(session);
        if (toggle is not null) cleanup.Run(() => toggle.Click -= ToggleClick);
        cleanup.Run(() => Popup.Close());
        // An unmounted popup does not emit Closed. Retiring the template still
        // has to clear the requested open state, otherwise the new tree may reopen it.
        cleanup.Run(() => IsDropDownOpen = false);
        cleanup.Run(() => base.OnTemplateRemoving(e));
        cleanup.ThrowIfAny();
    }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var s in base.GetStyleStates()) yield return s; if (HasInvalidText) yield return "error"; if (IsDropDownOpen) { yield return "dropdown-open"; yield return "flyout-open"; } if (_pressState?.IsPressed == true) yield return "pressed"; }
    protected override void OnDispose()
    {
        _pressState?.Dispose();         _pickerPress?.Dispose(); _keys.Dispose(); _popupKeys.Dispose(); Popup.Closed -= PopupClosed; Popup.Opened -= PopupOpened; Popup.PropertyChanged -= PopupStateChanged;
        var cleanup = new DrawingNotificationBatch(); cleanup.Run(base.OnDispose); cleanup.Run(Popup.Dispose);
        if (_body is not null) cleanup.Run(_body.Dispose); cleanup.ThrowIfAny();
    }
}
