using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: AutoCompleteBox AsyncPopulator / ItemSelector.</summary>
[TestClass]
public class P4AutoCompletePopulatorContractTests
{
    [TestMethod]
    public void ItemSelectorDecidesTheCommittedText()
    {
        using var scene = new DrawingScene(); using var theme = new AntDesignTheme().Attach(scene);
        using var box = new DrawingAutoCompleteBox { ItemsSource = new[] { "Beta", "Alpha", "Alpine" } };
        box.ItemSelector = (typed, item) => typed + " -> " + item;
        scene.Children.Add(box); scene.Arrange(new(0, 0, 400, 300)); box.Arrange(new(0, 0, 220, 32));
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var editor = box.TemplateNameScope!.Get<DrawingTextBox>("PART_EditableTextBox"); editor.Focus(); editor.Text = "al";
        scene.OnKeyDown(new(Key.Down)); scene.OnKeyDown(new(Key.Return));
        Assert.AreEqual("Alpha", box.SelectedSuggestion);
        Assert.AreEqual("al -> Alpha", box.Text);
    }

    [TestMethod]
    public async Task AsyncPopulatorFeedsTheSuggestionsAndNeverReplacesAnExplicitProvider()
    {
        using var box = new DrawingAutoCompleteBox { ItemsSource = Array.Empty<string>() };
        var queries = new List<string?>();
        var populated = new TaskCompletionSource<IReadOnlyList<object?>>();
        box.Populated += (_, e) => populated.TrySetResult(e.Data);
        box.AsyncPopulator = (text, _) => { queries.Add(text); return Task.FromResult<IEnumerable<object>>(new object[] { text + "1", text + "2" }); };
        Assert.IsNotNull(box.SuggestionProvider);
        box.Text = "q";
        var data = await populated.Task.WaitAsync(TimeSpan.FromSeconds(5));
        CollectionAssert.AreEqual(new object[] { "q1", "q2" }, data.ToArray());
        CollectionAssert.AreEqual(new[] { "q" }, queries);
        box.AsyncPopulator = null;
        Assert.IsNull(box.SuggestionProvider);

        var explicitProvider = new FixedProvider();
        box.SuggestionProvider = explicitProvider;
        box.AsyncPopulator = (_, _) => Task.FromResult<IEnumerable<object>>([]);
        Assert.AreSame(explicitProvider, box.SuggestionProvider);
    }

    private sealed class FixedProvider : IDrawingSuggestionProvider
    {
        public Task<IReadOnlyList<object?>> SearchAsync(string text, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<object?>>([]);
    }
}
