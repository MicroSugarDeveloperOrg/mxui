using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: AutoCompleteBox ItemFilter / TextFilter, Populating / Populated, DropDownOpening / Closing, text completion.</summary>
[TestClass]
public class P4AutoCompleteBoxContractTests
{
    [TestMethod]
    public void ItemAndTextFiltersSelectSuggestions()
    {
        using var box = new DrawingAutoCompleteBox { ItemsSource = new[] { "Alpha", "Beta", "Gamma" } };
        box.TextFilter = (search, text) => text!.EndsWith(search!, StringComparison.OrdinalIgnoreCase);
        box.Text = "a";
        CollectionAssert.AreEqual(new object[] { "Alpha", "Beta", "Gamma" }, box.Suggestions.ToArray());
        box.ItemFilter = (search, item) => ((string)item!).Contains("mm") && search == "a";
        box.Text = "b"; box.Text = "a";
        CollectionAssert.AreEqual(new object[] { "Gamma" }, box.Suggestions.ToArray(), "ItemFilter takes precedence over TextFilter.");
    }

    [TestMethod]
    public void CanceledPopulatingWaitsForPopulateComplete()
    {
        var source = new ObservableCollection<string> { "x1", "x2" };
        using var box = new DrawingAutoCompleteBox { ItemsSource = source };
        var populated = new List<int>(); var requests = new List<string>();
        box.Populating += (_, e) => { e.Cancel = true; requests.Add(e.Parameter); };
        box.Populated += (_, e) => populated.Add(e.Data.Count);
        box.Text = "x";
        Assert.AreEqual(0, box.Suggestions.Count, "Canceled: suggestions wait for PopulateComplete.");
        CollectionAssert.AreEqual(new[] { "x" }, requests);
        box.PopulateComplete();
        CollectionAssert.AreEqual(new object[] { "x1", "x2" }, box.Suggestions.ToArray());
        CollectionAssert.AreEqual(new[] { 2 }, populated);
    }

    [TestMethod]
    public void DropDownOpeningAndClosingCanBeCanceled()
    {
        using var box = new DrawingAutoCompleteBox { ItemsSource = new[] { "Alpha" } };
        var cancelOpen = true; var cancelClose = true;
        box.DropDownOpening += (_, e) => e.Cancel = cancelOpen;
        box.DropDownClosing += (_, e) => e.Cancel = cancelClose;
        box.IsDropDownOpen = true; Assert.IsFalse(box.IsDropDownOpen);
        cancelOpen = false; box.IsDropDownOpen = true; Assert.IsTrue(box.IsDropDownOpen);
        box.IsDropDownOpen = false; Assert.IsTrue(box.IsDropDownOpen);
        cancelClose = false; box.IsDropDownOpen = false; Assert.IsFalse(box.IsDropDownOpen);
    }

    [TestMethod]
    public void TextCompletionCompletesInlineAndSelectsTheAddedPart()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var box = new DrawingAutoCompleteBox { ItemsSource = new[] { "Alpine", "Alpha" }, IsTextCompletionEnabled = true, Width = 240 };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 300, 200)); box.Arrange(new Rect(0, 0, 240, 32)); scene.OnLoaded(); scene.UpdateLayout();
        var editor = (DrawingTextBox)box.EditorPart!; scene.OnGotFocus(EventArgs.Empty); editor.Focus();
        editor.Text = "Alp";
        Assert.AreEqual("Alpine", box.Text);
        Assert.AreEqual("Alpine", editor.Text);
        Assert.AreEqual(new TextSelection(3, 3), editor.Selection);
        CollectionAssert.Contains(box.Suggestions.ToArray(), "Alpine", "The completing suggestion is listed.");
        editor.Text = "Al"; // deleting does not complete again
        Assert.AreEqual("Al", box.Text);
    }
}
