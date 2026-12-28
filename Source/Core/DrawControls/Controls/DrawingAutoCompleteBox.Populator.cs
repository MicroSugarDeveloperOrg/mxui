using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard AutoCompleteBox.AsyncPopulator and ItemSelector.
// AsyncPopulator is the standard delegate form of SuggestionProvider: setting it installs an adapter provider, so it shares
// the existing asynchronous search pipeline (SearchDelay, cancellation of superseded queries, IsSearching / SearchError).
// An explicitly set SuggestionProvider is never replaced. ItemSelector (typed text, chosen item) -> text decides what a
// chosen suggestion writes into the box; without it the item's text (TextSelector) is used as before.
public partial class DrawingAutoCompleteBox
{
    public static readonly BindableProperty<DrawingAutoCompleteBox, Func<string?, CancellationToken, Task<IEnumerable<object>>>?> AsyncPopulatorProperty =
        BindableProperty<DrawingAutoCompleteBox, Func<string?, CancellationToken, Task<IEnumerable<object>>>?>.Create(nameof(AsyncPopulator), null,
            propertyChanged: static (box, _, populator) => box.InstallPopulator(populator));
    public static readonly BindableProperty<DrawingAutoCompleteBox, Func<string?, object?, string>?> ItemSelectorProperty =
        BindableProperty<DrawingAutoCompleteBox, Func<string?, object?, string>?>.Create(nameof(ItemSelector), null);
    /// <summary>Computes suggestions asynchronously for the typed text (superseded queries are canceled).</summary>
    public Func<string?, CancellationToken, Task<IEnumerable<object>>>? AsyncPopulator { get => GetValue(AsyncPopulatorProperty); set => SetValue(AsyncPopulatorProperty, value); }
    /// <summary>The text a chosen suggestion writes into the box: (typed text, item) -> text.</summary>
    public Func<string?, object?, string>? ItemSelector { get => GetValue(ItemSelectorProperty); set => SetValue(ItemSelectorProperty, value); }

    private void InstallPopulator(Func<string?, CancellationToken, Task<IEnumerable<object>>>? populator)
    {
        if (SuggestionProvider is not (null or PopulatorProvider)) return;
        SuggestionProvider = populator is null ? null : new PopulatorProvider(populator);
    }

    private protected override string CommittedText(object? item, string query)
        => ItemSelector is { } selector ? selector(query, item) ?? "" : base.CommittedText(item, query);

    private sealed class PopulatorProvider(Func<string?, CancellationToken, Task<IEnumerable<object>>> populator) : IDrawingSuggestionProvider
    {
        public async Task<IReadOnlyList<object?>> SearchAsync(string text, CancellationToken cancellationToken)
        {
            var items = await populator(text, cancellationToken).ConfigureAwait(false);
            return items is null ? [] : items.Cast<object?>().ToArray();
        }
    }
}
