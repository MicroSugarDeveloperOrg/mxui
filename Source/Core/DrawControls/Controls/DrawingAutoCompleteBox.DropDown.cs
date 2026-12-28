using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

// FilterMode as Avalonia's name for TextSearchMode, an optional drop-down
// button that lists every local item, and an upper bound on the published suggestions. Defaults keep the preview look.
[DrawingTemplatePart("PART_DropDownButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingAutoCompleteBox
{
    /// <summary>Avalonia's <c>FilterMode</c>: the same property as <see cref="DrawingComboBox.TextSearchMode"/>.</summary>
    public static readonly BindableProperty<DrawingComboBox, DrawingTextSearchMode> FilterModeProperty = TextSearchModeProperty;
    public static readonly BindableProperty<DrawingAutoCompleteBox, bool> ShowDropDownButtonProperty =
        BindableProperty<DrawingAutoCompleteBox, bool>.Create(nameof(ShowDropDownButton), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingAutoCompleteBox, int> MaxSuggestionCountProperty =
        BindableProperty<DrawingAutoCompleteBox, int>.Create(nameof(MaxSuggestionCount), int.MaxValue,
            validateValue: static (_, value) => value > 0, propertyChanged: static (box, _, _) => box.Repopulate(false));

    /// <summary>How the text matches items (Avalonia <c>FilterMode</c>); the same value as <see cref="DrawingComboBox.TextSearchMode"/>.</summary>
    public DrawingTextSearchMode FilterMode { get => TextSearchMode; set => TextSearchMode = value; }
    /// <summary>Shows a trailing button that lists every item of the local ItemsSource (still bounded by
    /// <see cref="MaxSuggestionCount"/>). It changes neither Text, the text selection nor SelectedItem; the next edit filters again.</summary>
    public bool ShowDropDownButton { get => GetValue(ShowDropDownButtonProperty); set => SetValue(ShowDropDownButtonProperty, value); }
    /// <summary>The most suggestions shown, in source order: local matches, provider results and the drop-down button list.</summary>
    public int MaxSuggestionCount { get => GetValue(MaxSuggestionCountProperty); set => SetValue(MaxSuggestionCountProperty, value); }

    private protected override int SuggestionLimit => MaxSuggestionCount;
    private protected override bool IsPartButtonPress(IDrawingElement? source)
        => _dropDownButton is { IsVisible: true } button && DrawingInputOwnership.BelongsTo(source, button);

    private DrawingButton? _dropDownButton;
    private ICommand? _dropDownCommand;
    internal ICommand DropDownButtonCommand => _dropDownCommand ??= new Command(ToggleAllSuggestions, () => IsInputEnabled && !IsDisposed);

    /// <summary>The drop-down button: lists every item, or closes the list it opened.</summary>
    internal void ToggleAllSuggestions()
    {
        if (IsDropDownOpen && IsListingAllSuggestions) { IsDropDownOpen = false; return; }
        ShowAllSuggestions();
    }

    private void AttachDropDownButton(DrawingTemplateAppliedEventArgs args)
    {
        if (!ReferenceEquals(TemplateNameScope, args.NameScope)) return;
        var previous = _dropDownButton;
        _dropDownButton = args.NameScope.Find<DrawingButton>("PART_DropDownButton");
        // A press on the button must reach its command instead of light-dismissing the list first,
        // so a second press closes the list it opened. An application's own pass-through element is kept.
        var popup = DropDownPopup;
        if (popup.OverlayInputPassThroughElement is null || ReferenceEquals(popup.OverlayInputPassThroughElement, previous))
            popup.OverlayInputPassThroughElement = _dropDownButton;
        if (_dropDownButton is null) return;
        _dropDownButton.Command = DropDownButtonCommand;
    }
}
