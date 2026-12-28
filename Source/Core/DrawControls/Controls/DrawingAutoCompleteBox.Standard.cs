using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Raised before an AutoCompleteBox computes suggestions; Cancel defers them until PopulateComplete.</summary>
public sealed class PopulatingEventArgs(string parameter) : CancelEventArgs
{
    /// <summary>The text being completed.</summary>
    public string Parameter { get; } = parameter;
}
/// <summary>Raised after an AutoCompleteBox published its suggestions.</summary>
public sealed class PopulatedEventArgs(IReadOnlyList<object?> data) : EventArgs
{
    public IReadOnlyList<object?> Data { get; } = data;
}

// Standard AutoCompleteBox members over the shared editable ComboBox pipeline: ItemFilter / TextFilter (applied after
// OptionFilter), Populating (cancelable; PopulateComplete resumes) / Populated, cancelable DropDownOpening /
// DropDownClosing, and IsTextCompletionEnabled (the first suggestion that starts with the typed text completes it inline,
// with the completed part selected).
public partial class DrawingAutoCompleteBox
{
    public static readonly BindableProperty<DrawingAutoCompleteBox, Func<string?, object?, bool>?> ItemFilterProperty =
        BindableProperty<DrawingAutoCompleteBox, Func<string?, object?, bool>?>.Create(nameof(ItemFilter), null);
    public static readonly BindableProperty<DrawingAutoCompleteBox, Func<string?, string?, bool>?> TextFilterProperty =
        BindableProperty<DrawingAutoCompleteBox, Func<string?, string?, bool>?>.Create(nameof(TextFilter), null);
    public static readonly BindableProperty<DrawingAutoCompleteBox, bool> IsTextCompletionEnabledProperty =
        BindableProperty<DrawingAutoCompleteBox, bool>.Create(nameof(IsTextCompletionEnabled), false);
    /// <summary>Item filter (search text, item); used when OptionFilter is not set.</summary>
    public Func<string?, object?, bool>? ItemFilter { get => GetValue(ItemFilterProperty); set => SetValue(ItemFilterProperty, value); }
    /// <summary>Text filter (search text, item text); used when neither OptionFilter nor ItemFilter is set.</summary>
    public Func<string?, string?, bool>? TextFilter { get => GetValue(TextFilterProperty); set => SetValue(TextFilterProperty, value); }
    /// <summary>Complete the typed text inline with the first matching suggestion.</summary>
    public bool IsTextCompletionEnabled { get => GetValue(IsTextCompletionEnabledProperty); set => SetValue(IsTextCompletionEnabledProperty, value); }

    public event EventHandler<PopulatingEventArgs>? Populating;
    public event EventHandler<PopulatedEventArgs>? Populated;
    public event EventHandler<CancelEventArgs>? DropDownOpening;
    public event EventHandler<CancelEventArgs>? DropDownClosing;

    private int _lastQueryLength;
    private protected override void OnSuggestionsSuppressed(string query) => _lastQueryLength = query.Length;

    /// <summary>After a canceled Populating, computes and shows the suggestions for the current text.</summary>
    public void PopulateComplete() => Repopulate(IsEditorFocused || IsDropDownOpen);

    private protected override bool? FilterSuggestion(object? item, string itemText, string query)
        => ItemFilter?.Invoke(query, item) ?? TextFilter?.Invoke(query, itemText);

    private string? _populatingQuery;
    private protected override bool OnPopulating(string query)
    {
        // Raised once per search text: item changes (including those made by the handler) refresh without asking again.
        if (Populating is not { } handler || query == _populatingQuery) return true;
        _populatingQuery = query;
        var args = new PopulatingEventArgs(query);
        handler(this, args);
        return !args.Cancel;
    }

    private protected override void OnPopulated(IReadOnlyList<object?> suggestions, string query)
    {
        Populated?.Invoke(this, new PopulatedEventArgs(suggestions));
        var grew = query.Length > _lastQueryLength;
        _lastQueryLength = query.Length;
        if (!IsTextCompletionEnabled || !grew || query.Length == 0 || !IsEditorFocused) return;
        foreach (var suggestion in suggestions)
        {
            var text = SuggestionText(suggestion);
            if (text.Length > query.Length && text.StartsWith(query, StringComparison.CurrentCultureIgnoreCase))
            { CompleteText(query + text.Substring(query.Length), query.Length); return; }
        }
    }

    private protected override bool AllowDropDownChange(bool open)
    {
        var handler = open ? DropDownOpening : DropDownClosing;
        if (handler is null) return true;
        var args = new CancelEventArgs();
        handler(this, args);
        return !args.Cancel;
    }
}
