using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Multiple value selection and optional new tags. DrawingComboBox retains its single-selection contract.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_SelectionPresenter", typeof(IDrawingMultiSelectPresenter), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_EditableTextBox", typeof(IDrawingTextEditorPart), DrawingTemplatePartRequirement.Conditional, RequiredWhen = "IsSearchEnabled")]
[DrawingPseudoClasses("dropdown-open")]
public partial class DrawingMultiSelect : DrawingTemplatedControl, IDrawingSemanticExpandCollapseElement
{
    protected override bool DrawOwnBackground => false;
    public static readonly RoutedCommand DismissCommand = new("Dismiss", typeof(DrawingMultiSelect));
    public static readonly RoutedCommand TogglePopupCommand = new("TogglePopup", typeof(DrawingMultiSelect));
    public static readonly RoutedCommand OpenPopupCommand = new("OpenPopup", typeof(DrawingMultiSelect));
    public static readonly RoutedCommand RemoveLastCommand = new("RemoveLast", typeof(DrawingMultiSelect));
    public event EventHandler<DrawingSelectionRequestedEventArgs>? SelectionRequested;
    static DrawingMultiSelect()
    {
        SelectionKeyBindings.Register<DrawingMultiSelect>(new SelectionKeyBindings.Entry[]
        {
            new(Key.F4, TogglePopupCommand, SelectionKeyBindings.Any),
            new(Key.Down, OpenPopupCommand, GestureModifiers.None, GestureModifiers.Alt),
            new(Key.Escape, DismissCommand, SelectionKeyBindings.Any),
            new(Key.Down, DrawingListBox.MoveDownCommand, GestureModifiers.None),
            new(Key.Up, DrawingListBox.MoveUpCommand, GestureModifiers.None),
            new(Key.Return, DrawingListBox.AcceptCommand, GestureModifiers.None),
            new(Key.Space, DrawingListBox.SelectCurrentCommand, GestureModifiers.None),
            new(Key.Back, RemoveLastCommand, GestureModifiers.None)
        }, static (control, key, _) => control.HandleKey(key),
            static (control, target, _, _) => ReferenceEquals(control, target));
        FocusableProperty.OverrideMetadata<DrawingMultiSelect, bool>(true);
        ClipToBoundsProperty.OverrideMetadata<DrawingMultiSelect, bool>(false);
    }
    public static readonly BindableProperty<DrawingMultiSelect, IEnumerable?> ItemsSourceProperty = BindableProperty<DrawingMultiSelect, IEnumerable?>.Create(nameof(ItemsSource), null, propertyChanged: static (c, _, _) => c.ChangeSource());
    public static readonly BindableProperty<DrawingMultiSelect, IReadOnlyList<object?>> SelectedValuesProperty = BindableProperty<DrawingMultiSelect, IReadOnlyList<object?>>.Create(nameof(SelectedValues), Array.Empty<object?>(),
        validateValue: static (_, value) => value is not null, propertyChanged: static (c, _, _) => c.ReadValues(), defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingMultiSelect, Func<object?, object?>?> ItemValueSelectorProperty = BindableProperty<DrawingMultiSelect, Func<object?, object?>?>.Create(nameof(ItemValueSelector), null, propertyChanged: static (c, _, _) => c.RebuildOptions());
    public static readonly BindableProperty<DrawingMultiSelect, Func<object?, string>?> TextSelectorProperty = BindableProperty<DrawingMultiSelect, Func<object?, string>?>.Create(nameof(TextSelector), null, propertyChanged: static (c, _, _) => c.RebuildOptions());
    public static readonly BindableProperty<DrawingMultiSelect, Func<object?, bool>?> ItemEnabledSelectorProperty = BindableProperty<DrawingMultiSelect, Func<object?, bool>?>.Create(nameof(ItemEnabledSelector), null, propertyChanged: static (c, _, _) => c.RebuildOptions());
    public static readonly BindableProperty<DrawingMultiSelect, IDrawingDataTemplate?> ItemTemplateProperty = BindableProperty<DrawingMultiSelect, IDrawingDataTemplate?>.Create(nameof(ItemTemplate), null, propertyChanged: static (c, _, _) => c.RefreshTemplates());
    public static readonly BindableProperty<DrawingMultiSelect, IDrawingDataTemplate?> SelectionItemTemplateProperty = BindableProperty<DrawingMultiSelect, IDrawingDataTemplate?>.Create(nameof(SelectionItemTemplate), null, propertyChanged: static (c, _, _) => c.RefreshSelection());
    /// <summary>Optional complete candidate-row template. Its data is DrawingMultiSelectOption, whose Item is application data.</summary>
    public static readonly BindableProperty<DrawingMultiSelect, IDrawingDataTemplate?> OptionTemplateProperty = BindableProperty<DrawingMultiSelect, IDrawingDataTemplate?>.Create(nameof(OptionTemplate), null, propertyChanged: static (c, _, _) => c.RefreshTemplates());
    public static readonly BindableProperty<DrawingMultiSelect, string> SearchTextProperty = BindableProperty<DrawingMultiSelect, string>.Create(nameof(SearchText), "", validateValue: static (_, value) => value is not null,
        propertyChanged: static (c, _, _) => c.QueryChanged(), defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingMultiSelect, bool> IsSearchEnabledProperty = BindableProperty<DrawingMultiSelect, bool>.Create(nameof(IsSearchEnabled), true,
        coerceValue: static (c, value) => value || c.Mode == DrawingMultiSelectMode.Tags, propertyChanged: static (c, _, _) => { c.RefreshCandidates(); c.RefreshSelection(); }, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingMultiSelect, DrawingMultiSelectMode> ModeProperty = BindableProperty<DrawingMultiSelect, DrawingMultiSelectMode>.Create(nameof(Mode), DrawingMultiSelectMode.Multiple,
        validateValue: static (_, value) => value is DrawingMultiSelectMode.Multiple or DrawingMultiSelectMode.Tags,
        propertyChanged: static (c, _, _) => { c.ReCoerceValue(IsSearchEnabledProperty); c.RefreshCandidates(); });
    public static readonly BindableProperty<DrawingMultiSelect, Func<object?, string, bool>?> OptionFilterProperty = BindableProperty<DrawingMultiSelect, Func<object?, string, bool>?>.Create(nameof(OptionFilter), null, propertyChanged: static (c, _, _) => c.RefreshCandidates());
    public static readonly BindableProperty<DrawingMultiSelect, Func<string, object?>?> TagValueFactoryProperty = BindableProperty<DrawingMultiSelect, Func<string, object?>?>.Create(nameof(TagValueFactory), null, propertyChanged: static (c, _, _) => c.RefreshCandidates());
    public static readonly BindableProperty<DrawingMultiSelect, IReadOnlyList<string>> TokenSeparatorsProperty = BindableProperty<DrawingMultiSelect, IReadOnlyList<string>>.Create(nameof(TokenSeparators), Array.Empty<string>(), validateValue: static (_, value) => value is not null);
    public static readonly BindableProperty<DrawingMultiSelect, bool> AutoClearSearchValueProperty = BindableProperty<DrawingMultiSelect, bool>.Create(nameof(AutoClearSearchValue), true);
    public static readonly BindableProperty<DrawingMultiSelect, int> MaxSelectionCountProperty = BindableProperty<DrawingMultiSelect, int>.Create(nameof(MaxSelectionCount), int.MaxValue, validateValue: static (_, value) => value >= 0, propertyChanged: static (c, _, _) => c.RefreshSelection());
    public static readonly BindableProperty<DrawingMultiSelect, int> MaxTagCountProperty = BindableProperty<DrawingMultiSelect, int>.Create(nameof(MaxTagCount), int.MaxValue, validateValue: static (_, value) => value >= 0, propertyChanged: static (c, _, _) => c.NotifyPresentation(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingMultiSelect, bool> IsResponsiveTagCountProperty = BindableProperty<DrawingMultiSelect, bool>.Create(nameof(IsResponsiveTagCount), false, propertyChanged: static (c, _, _) => c.NotifyPresentation(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingMultiSelect, int> MaxTagTextLengthProperty = BindableProperty<DrawingMultiSelect, int>.Create(nameof(MaxTagTextLength), 0, validateValue: static (_, value) => value >= 0, propertyChanged: static (c, _, _) => c.NotifyPresentation(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingMultiSelect, bool> HideSelectedOptionsProperty = BindableProperty<DrawingMultiSelect, bool>.Create(nameof(HideSelectedOptions), false, propertyChanged: static (c, _, _) => c.RefreshCandidates());
    public static readonly BindableProperty<DrawingMultiSelect, bool> IsDropDownOpenProperty = BindableProperty<DrawingMultiSelect, bool>.Create(nameof(IsDropDownOpen), false, propertyChanged: static (c, _, _) => c.SynchronizePopup(), defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingMultiSelect, string?> PlaceholderTextProperty = BindableProperty<DrawingMultiSelect, string?>.Create(nameof(PlaceholderText), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingMultiSelect, object?> EmptyContentProperty = BindableProperty<DrawingMultiSelect, object?>.Create(nameof(EmptyContent), "暂无数据", propertyChanged: static (c, _, _) => c.SynchronizePopup());
    [Data.XamlKeywords(Unlimited = Data.XamlKeywordValue.Unset)]
    public static readonly BindableProperty<DrawingMultiSelect, double> MaxDropDownHeightProperty = BindableProperty<DrawingMultiSelect, double>.Create(nameof(MaxDropDownHeight), 256d, validateValue: static (_, value) => DrawingRangeBase.Positive(value), propertyChanged: static (c, _, _) => c.SynchronizePopup());
    public static readonly BindableProperty<DrawingMultiSelect, double> ItemExtentProperty = BindableProperty<DrawingMultiSelect, double>.Create(nameof(ItemExtent), 32d, validateValue: static (_, value) => DrawingRangeBase.Positive(value), propertyChanged: static (c, _, _) => c.SynchronizePopup());
    public static readonly BindableProperty<DrawingMultiSelect, SelectPopupPlacement> DropDownPlacementProperty = BindableProperty<DrawingMultiSelect, SelectPopupPlacement>.Create(nameof(DropDownPlacement), SelectPopupPlacement.BottomStart, propertyChanged: static (c, _, _) => c._popup?.InvalidateArrange());
    public static readonly BindableProperty<DrawingMultiSelect, string?> AutomationNameProperty = BindableProperty<DrawingMultiSelect, string?>.Create(nameof(AutomationName), null);
    public static readonly BindableProperty<DrawingMultiSelect, ICommand?> SelectionChangedCommandProperty = BindableProperty<DrawingMultiSelect, ICommand?>.Create(nameof(SelectionChangedCommand), null);
    public static readonly BindableProperty<DrawingMultiSelect, object?> SelectionChangedCommandParameterProperty = BindableProperty<DrawingMultiSelect, object?>.Create(nameof(SelectionChangedCommandParameter), null);
    public IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public IReadOnlyList<object?> SelectedValues { get => GetValue(SelectedValuesProperty); set => SetValue(SelectedValuesProperty, value); }
    public Func<object?, object?>? ItemValueSelector { get => GetValue(ItemValueSelectorProperty); set => SetValue(ItemValueSelectorProperty, value); }
    public Func<object?, string>? TextSelector { get => GetValue(TextSelectorProperty); set => SetValue(TextSelectorProperty, value); }
    public Func<object?, bool>? ItemEnabledSelector { get => GetValue(ItemEnabledSelectorProperty); set => SetValue(ItemEnabledSelectorProperty, value); }
    public IDrawingDataTemplate? ItemTemplate { get => GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public IDrawingDataTemplate? SelectionItemTemplate { get => GetValue(SelectionItemTemplateProperty); set => SetValue(SelectionItemTemplateProperty, value); }
    public IDrawingDataTemplate? OptionTemplate { get => GetValue(OptionTemplateProperty); set => SetValue(OptionTemplateProperty, value); }
    public string SearchText { get => GetValue(SearchTextProperty); set => SetValue(SearchTextProperty, value); }
    public bool IsSearchEnabled { get => GetValue(IsSearchEnabledProperty); set => SetValue(IsSearchEnabledProperty, value); }
    public DrawingMultiSelectMode Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public Func<object?, string, bool>? OptionFilter { get => GetValue(OptionFilterProperty); set => SetValue(OptionFilterProperty, value); }
    public Func<string, object?>? TagValueFactory { get => GetValue(TagValueFactoryProperty); set => SetValue(TagValueFactoryProperty, value); }
    public IReadOnlyList<string> TokenSeparators { get => GetValue(TokenSeparatorsProperty); set => SetValue(TokenSeparatorsProperty, value); }
    public bool AutoClearSearchValue { get => GetValue(AutoClearSearchValueProperty); set => SetValue(AutoClearSearchValueProperty, value); }
    public int MaxSelectionCount { get => GetValue(MaxSelectionCountProperty); set => SetValue(MaxSelectionCountProperty, value); }
    public int MaxTagCount { get => GetValue(MaxTagCountProperty); set => SetValue(MaxTagCountProperty, value); }
    public bool IsResponsiveTagCount { get => GetValue(IsResponsiveTagCountProperty); set => SetValue(IsResponsiveTagCountProperty, value); }
    public int MaxTagTextLength { get => GetValue(MaxTagTextLengthProperty); set => SetValue(MaxTagTextLengthProperty, value); }
    public bool HideSelectedOptions { get => GetValue(HideSelectedOptionsProperty); set => SetValue(HideSelectedOptionsProperty, value); }
    public bool IsDropDownOpen { get => GetValue(IsDropDownOpenProperty); set => SetValue(IsDropDownOpenProperty, value); }
    public string? PlaceholderText { get => GetValue(PlaceholderTextProperty); set => SetValue(PlaceholderTextProperty, value); }
    public object? EmptyContent { get => GetValue(EmptyContentProperty); set => SetValue(EmptyContentProperty, value); }
    public double MaxDropDownHeight { get => GetValue(MaxDropDownHeightProperty); set => SetValue(MaxDropDownHeightProperty, value); }
    public double ItemExtent { get => GetValue(ItemExtentProperty); set => SetValue(ItemExtentProperty, value); }
    public SelectPopupPlacement DropDownPlacement { get => GetValue(DropDownPlacementProperty); set => SetValue(DropDownPlacementProperty, value); }
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public ICommand? SelectionChangedCommand { get => GetValue(SelectionChangedCommandProperty); set => SetValue(SelectionChangedCommandProperty, value); }
    public object? SelectionChangedCommandParameter { get => GetValue(SelectionChangedCommandParameterProperty); set => SetValue(SelectionChangedCommandParameterProperty, value); }
    public IReadOnlyList<object?> SelectedItems { get; private set; } = Array.Empty<object?>();
    public IReadOnlyList<DrawingMultiSelectEntry> Selection { get; private set; } = Array.Empty<DrawingMultiSelectEntry>();
    public IReadOnlyList<DrawingMultiSelectOption> Candidates => _candidates;
    public int SelectionCount => _values.Count;
    public bool HasSelection => _values.Count > 0;
    public bool IsPlaceholderVisible => !HasSelection && SearchText.Length == 0;
    public bool CanClear => IsInputEnabled && HasSelection;
    public DrawingPopup DropDownPopup => _popup;
    public DrawingListBox DropDownList => _list;
    public IDrawingTextEditorPart? EditorPart => _editorSession is { IsActive: true } session ? session.Editor : null;
    public event EventHandler? SelectionChanged;
    private readonly List<object?> _values = new();
    private DrawingMultiSelectOption[] _options = Array.Empty<DrawingMultiSelectOption>(), _candidates = Array.Empty<DrawingMultiSelectOption>();
    private readonly Dictionary<INotifyPropertyChanged, IDisposable> _models = new(ReferenceComparer.Instance);
    private readonly DrawingPopup _popup;
    private readonly DrawingListBox _list;
    private readonly DrawingGrid _body;
    private readonly DrawingContentControl _empty;
    private readonly IDrawingDataTemplate _defaultTemplate;
    private IDisposable? _sourceSubscription, _valuesSubscription;
    private readonly IDisposable _press, _release, _keys, _candidateKeys;
    private DrawingTextEditorSession? _editorSession;
    private IDrawingMultiSelectPresenter? _presenter;
    private DrawingPresenterAttachment? _presentation;
    private PresentationContext? _context;
    private bool _publishing, _syncing, _changingEditor, _pendingCommand, _pendingClose;
    private string? _pendingQuery;
    private Command? _clearAction, _toggleAction;
    public ICommand ClearCommand => _clearAction ??= new Command(() => { if (Clear()) FocusEditor(); }, () => CanClear);
    public ICommand ToggleDropDownCommand => _toggleAction ??= new Command(() => { IsDropDownOpen = !IsDropDownOpen; FocusEditor(); }, () => IsInputEnabled);

    public DrawingMultiSelect()
    {
        _list = new MultiSelectList(this) { ItemEnabledSelector = static item => item is DrawingMultiSelectOption { IsSelectable: true },
            SemanticItemNameSelector = static item => (item as DrawingMultiSelectOption)?.Text };
        _empty = new DrawingContentControl(); _body = new DrawingGrid(); _body.Children.Add(_list); _body.Children.Add(_empty);
        _popup = new MultiPopup(this) { PlacementTarget = this }; LogicalOnlyChildren.Add(_popup);
        _defaultTemplate = new DrawingDataTemplate(item => item is DrawingMultiSelectOption option && ItemTemplate is { } template ?
            new DrawingDataContentPresenter { Content = option.Item, ContentTemplate = template } : new DrawingTextBlock { Text = (item as DrawingMultiSelectOption)?.Text });
        _popup.Opened += (_, _) => { if (IsSearchEnabled) FocusEditor(); else _list.Focus(); };
        _popup.Closing += (_, _) => { IsDropDownOpen = false; _pendingClose = IsDropDownOpen; };
        _popup.Closed += (_, _) => { if (!_popup.IsOpen) { IsDropDownOpen = false; _pendingClose = IsDropDownOpen; } };
        _press = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, Pressed);
        _release = DrawingTree.AddHandler(_list, DrawingInputRoutedEvents.PointerReleased, CandidateReleased);
        _keys = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.KeyDown, RoutedKeys, handledEventsToo: true);
        _candidateKeys = DrawingTree.AddHandler(_list, DrawingInputRoutedEvents.KeyDown, RoutedKeys, handledEventsToo: true);
        RegisterControlText(EmptyContentProperty, "MultiSelect.Empty");
        RefreshTemplates();
    }
    private void RefreshTemplates() { if (_list is null) return; _list.ItemTemplate = OptionTemplate ?? _defaultTemplate; _list.RefreshItems(); NotifyPresentation(); }
    private void NotifyPresentation() { if (!IsDisposed) _presenter?.Synchronize(); }
    protected override Size MeasureOverride(Size constraint)
    {
        // Responsive token layout needs the input's usable width during measure.
        // Otherwise a wide parent expands every token, then the explicit input
        // width collapses them in arrange, invalidating its parent indefinitely.
        var width = IsExplicitLayoutLength(Width) ? Math.Min(constraint.Width, Width) : constraint.Width;
        if (IsExplicitLayoutLength(MaxWidth)) width = Math.Min(width, MaxWidth);
        return base.MeasureOverride(new Size(width, constraint.Height));
    }
    protected override void OnEffectiveInputStateChanged()
    { base.OnEffectiveInputStateChanged(); if (!IsInputEnabled) IsDropDownOpen = false; _clearAction?.RaiseCanExecuteChanged(); RefreshAffordances(); _toggleAction?.RaiseCanExecuteChanged(); NotifyPresentation(); }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (IsDropDownOpen) yield return "dropdown-open"; }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.ComboBox;
    public string? SemanticName => AutomationName ?? PlaceholderText;
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() { if (!IsInputEnabled || !IsVisible || IsDisposed) return false; IsDropDownOpen = true; FocusEditor(); return true; }
    public DrawingSemanticExpansionState SemanticExpansionState => IsDropDownOpen ? DrawingSemanticExpansionState.Expanded : DrawingSemanticExpansionState.Collapsed;
    public bool SetSemanticExpanded(bool expanded) { if (!IsInputEnabled || IsDisposed || !IsVisible) return false; IsDropDownOpen = expanded; return IsDropDownOpen == expanded; }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); if (e.NewRoot is null) { _popup?.CloseImmediately(); IsDropDownOpen = false; } }
    protected override void OnDispose()
    {
        _press.Dispose(); _release.Dispose(); _keys.Dispose(); _candidateKeys.Dispose(); _sourceSubscription?.Dispose(); _valuesSubscription?.Dispose();
        foreach (var lease in _models.Values) lease.Dispose(); _models.Clear(); DetachParts();
        _popup.Dispose(); _list.Dispose(); _empty.Dispose(); _body.Dispose(); _values.Clear(); SelectionChanged = null; base.OnDispose();
    }
    private sealed class ReferenceComparer : IEqualityComparer<INotifyPropertyChanged>
    {
        public static readonly ReferenceComparer Instance = new();
        public bool Equals(INotifyPropertyChanged? a, INotifyPropertyChanged? b) => ReferenceEquals(a, b);
        public int GetHashCode(INotifyPropertyChanged value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }
}

/// <summary>Stable, template-facing candidate data; business objects are never reflected over.</summary>
public sealed class DrawingMultiSelectOption : BindableObject
{
    internal DrawingMultiSelectOption(object? item, object? value, string text, bool enabled, bool custom = false)
    { Item = item; Value = value; Text = text; IsEnabled = enabled; IsCustom = custom; }
    public object? Item { get; }
    public object? Value { get; }
    public string Text { get; }
    public bool IsEnabled { get; }
    public bool IsCustom { get; }
    public static readonly BindableProperty<DrawingMultiSelectOption, bool> IsSelectedProperty = BindableProperty<DrawingMultiSelectOption, bool>.Create(nameof(IsSelected), false);
    public static readonly BindableProperty<DrawingMultiSelectOption, bool> IsSelectableProperty = BindableProperty<DrawingMultiSelectOption, bool>.Create(nameof(IsSelectable), true);
    public bool IsSelected { get => GetValue(IsSelectedProperty); internal set => SetValue(IsSelectedProperty, value); }
    public bool IsSelectable { get => GetValue(IsSelectableProperty); internal set => SetValue(IsSelectableProperty, value); }
    public override string ToString() => Text;
}
