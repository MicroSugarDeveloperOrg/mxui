namespace MicroSugar.Mxui.DrawControls;

/// <summary>How typed text filters items (standard AutoCompleteFilterMode). Without a suffix the comparison uses the
/// current culture and ignores case; CaseSensitive keeps case; Ordinal compares code units. None keeps every item;
/// Custom uses the control's item/text filter (every item when there is none).</summary>
public enum DrawingTextSearchMode
{
    StartsWith, Contains, None, StartsWithCaseSensitive, StartsWithOrdinal, StartsWithOrdinalCaseSensitive,
    ContainsCaseSensitive, ContainsOrdinal, ContainsOrdinalCaseSensitive,
#pragma warning disable CA1707
    Equals, EqualsCaseSensitive, EqualsOrdinal, EqualsOrdinalCaseSensitive, Custom
#pragma warning restore CA1707
}

/// <summary>The item match of a <see cref="DrawingTextSearchMode"/>.</summary>
public static class DrawingTextSearch
{
    public static bool Matches(DrawingTextSearchMode mode, string candidate, string query)
    {
        if (candidate is null) throw new ArgumentNullException(nameof(candidate));
        if (query is null) throw new ArgumentNullException(nameof(query));
        var compare = System.Globalization.CultureInfo.CurrentCulture.CompareInfo;
        const System.Globalization.CompareOptions IgnoreCase = System.Globalization.CompareOptions.IgnoreCase;
        const System.Globalization.CompareOptions KeepCase = System.Globalization.CompareOptions.None;
        return mode switch
        {
            DrawingTextSearchMode.None or DrawingTextSearchMode.Custom => true,
            DrawingTextSearchMode.StartsWith => compare.IsPrefix(candidate, query, IgnoreCase),
            DrawingTextSearchMode.StartsWithCaseSensitive => compare.IsPrefix(candidate, query, KeepCase),
            DrawingTextSearchMode.StartsWithOrdinal => candidate.StartsWith(query, StringComparison.OrdinalIgnoreCase),
            DrawingTextSearchMode.StartsWithOrdinalCaseSensitive => candidate.StartsWith(query, StringComparison.Ordinal),
            DrawingTextSearchMode.Contains => compare.IndexOf(candidate, query, IgnoreCase) >= 0,
            DrawingTextSearchMode.ContainsCaseSensitive => compare.IndexOf(candidate, query, KeepCase) >= 0,
            DrawingTextSearchMode.ContainsOrdinal => candidate.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0,
            DrawingTextSearchMode.ContainsOrdinalCaseSensitive => candidate.IndexOf(query, StringComparison.Ordinal) >= 0,
            DrawingTextSearchMode.Equals => compare.Compare(candidate, query, IgnoreCase) == 0,
            DrawingTextSearchMode.EqualsCaseSensitive => compare.Compare(candidate, query, KeepCase) == 0,
            DrawingTextSearchMode.EqualsOrdinal => string.Equals(candidate, query, StringComparison.OrdinalIgnoreCase),
            DrawingTextSearchMode.EqualsOrdinalCaseSensitive => string.Equals(candidate, query, StringComparison.Ordinal),
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }
}
/// <summary>Borrowed, reflection-free provider. Cancellation is advisory; controls reject obsolete results independently.</summary>
public interface IDrawingSuggestionProvider
{
    Task<IReadOnlyList<object?>> SearchAsync(string text, CancellationToken cancellationToken);
}
public interface IDrawingEditableComboBox : IDrawingComboBox
{
    bool IsEditable { get; set; }
    string Text { get; set; }
    bool IsTextSearchEnabled { get; set; }
    DrawingTextSearchMode TextSearchMode { get; set; }
    int MinimumPrefixLength { get; set; }
    int SearchDelay { get; set; }
    IDrawingSuggestionProvider? SuggestionProvider { get; set; }
    Func<object?, string>? TextSelector { get; set; }
    bool IsSearching { get; }
    string? SearchError { get; }
    object? SelectedSuggestion { get; }
    event EventHandler? TextChanged;
    event EventHandler? SuggestionChosen;
}
