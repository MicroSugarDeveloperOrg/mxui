using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Code-set text, the drop-down button, MaxSuggestionCount and FilterMode.</summary>
[TestClass]
public class DrawingAutoCompleteBoxDropDownTests
{
    private static readonly string[] Cities = { "Amsterdam", "Berlin", "Athens", "Bern", "Ankara", "Brussels" };

    private sealed class Host : IDisposable
    {
        internal readonly DrawingScene Scene = new() { AnimationsEnabled = false };
        private readonly IDisposable _styles;
        internal readonly DrawingAutoCompleteBox Box;
        internal Host(Action<DrawingAutoCompleteBox>? configure = null)
        {
            _styles = AntDesignStyles.Attach(Scene);
            Box = new DrawingAutoCompleteBox { Width = 240, ItemsSource = Cities };
            configure?.Invoke(Box);
            Scene.Content = Box; Scene.Arrange(new Rect(0, 0, 800, 600)); Scene.OnLoaded(); Settle();
        }
        internal DrawingTextBox Editor => (DrawingTextBox)Box.EditorPart!;
        internal DrawingButton Button => Box.TemplateNameScope!.Get<DrawingButton>("PART_DropDownButton");
        internal void Settle() { Scene.UpdateLayout(); Scene.HitTest(new Point(1, 1)); }
        internal void Focus() { Scene.OnGotFocus(EventArgs.Empty); Editor.Focus(); }
        internal void Type(string text) { Editor.Text = text; Settle(); }
        internal void Click(Point p)
        {
            Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = p.X, Y = p.Y, PointerId = 1, Button = MouseButton.Left });
            Scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { X = p.X, Y = p.Y, PointerId = 1, Button = MouseButton.Left });
            Settle();
        }
        internal static Rect InScene(IDrawingElement element)
        {
            double x = 0, y = 0;
            for (var e = element; e is not null && e is not DrawingScene; e = e.VisualParent) { x += e.LayoutRect.X; y += e.LayoutRect.Y; }
            return new Rect(x, y, element.LayoutRect.Width, element.LayoutRect.Height);
        }
        internal Point ButtonCenter() { Settle(); var b = InScene(Button); return new(b.Left + b.Width / 2, b.Top + b.Height / 2); }
        public void Dispose() { Box.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }

    [TestMethod]
    public void CodeSetTextFiltersWithoutOpeningAndOpeningShowsTheMatches()
    {
        using var host = new Host();
        host.Focus();
        host.Box.Text = "Ber"; host.Settle();
        CollectionAssert.AreEqual(new object[] { "Berlin", "Bern" }, host.Box.Suggestions.ToArray());
        Assert.IsFalse(host.Box.IsDropDownOpen, "Code and bindings do not open the list, even while the editor has focus (Avalonia).");
        host.Box.IsDropDownOpen = true; host.Settle();
        Assert.IsTrue(host.Box.DropDownPopup.IsOpen);
        host.Box.Text = "Am"; host.Settle();
        Assert.IsTrue(host.Box.DropDownPopup.IsOpen, "An open list follows the new text.");
        CollectionAssert.AreEqual(new object[] { "Amsterdam" }, host.Box.Suggestions.ToArray());
    }

    [TestMethod]
    public void TextSetBeforeTheTemplateIsUsedWhenTheListOpens()
    {
        using var host = new Host(box => box.Text = "Br");
        Assert.AreEqual("Br", host.Editor.Text);
        host.Box.IsDropDownOpen = true; host.Settle();
        Assert.IsTrue(host.Box.DropDownPopup.IsOpen);
        CollectionAssert.AreEqual(new object[] { "Brussels" }, host.Box.Suggestions.ToArray());
    }

    [TestMethod]
    public void TypingStillOpensTheList()
    {
        using var host = new Host();
        host.Focus(); host.Type("A");
        Assert.IsTrue(host.Box.IsDropDownOpen && host.Box.DropDownPopup.IsOpen);
        CollectionAssert.AreEqual(new object[] { "Amsterdam", "Athens", "Ankara" }, host.Box.Suggestions.ToArray());
    }

    [TestMethod]
    public void TheDropDownButtonIsHiddenByDefaultAndKeepsTheLayout()
    {
        using var plain = new Host();
        Assert.IsFalse(plain.Button.IsVisible, "Default look unchanged.");
        Assert.IsFalse(plain.Button.Focusable);
        using var shown = new Host(box => box.ShowDropDownButton = true);
        Assert.IsTrue(shown.Button.IsVisible);
        Assert.AreEqual(plain.Editor.LayoutRect, shown.Editor.LayoutRect, "The button uses the reserved trailing slot.");
        Assert.AreEqual("Show all suggestions", shown.Button.AutomationName);
        var box = Host.InScene(shown.Box); var button = Host.InScene(shown.Button);
        Assert.IsTrue(button.Width > 0, $"{button}");
        Assert.IsTrue(button.Right <= box.Right && button.Left > box.Left + box.Width / 2, $"Trailing button {button} in {box}.");
    }

    [TestMethod]
    public void TheDropDownButtonListsEveryItemWithoutChangingTextOrSelection()
    {
        using var host = new Host(box => box.ShowDropDownButton = true);
        host.Focus(); host.Type("Ber");
        host.Box.IsDropDownOpen = false; host.Settle();
        host.Editor.Selection = new TextSelection(1, 2);
        host.Click(host.ButtonCenter());
        Assert.IsTrue(host.Box.DropDownPopup.IsOpen);
        CollectionAssert.AreEqual(Cities, host.Box.Suggestions.ToArray(), "Prefix length and filters do not apply.");
        Assert.AreEqual("Ber", host.Box.Text);
        Assert.AreEqual("Ber", host.Editor.Text);
        Assert.AreEqual(new TextSelection(1, 2), host.Editor.Selection);
        Assert.IsNull(host.Box.SelectedItem);
        Assert.IsTrue(host.Editor.IsFocused, "Keyboard focus stays in the text.");

        host.Click(host.ButtonCenter());
        Assert.IsFalse(host.Box.IsDropDownOpen, "A second press closes the list it opened.");
        CollectionAssert.AreEqual(new object[] { "Berlin", "Bern" }, host.Box.Suggestions.ToArray(), "Closing returns to the matches.");

        host.Click(host.ButtonCenter());
        host.Type("Br");
        CollectionAssert.AreEqual(new object[] { "Brussels" }, host.Box.Suggestions.ToArray(), "The next edit filters again.");
    }

    [TestMethod]
    public void ChoosingFromTheFullListCommitsTheSourceItem()
    {
        using var host = new Host(box => box.ShowDropDownButton = true);
        host.Focus(); host.Type("Ber"); host.Box.IsDropDownOpen = false;
        host.Box.ToggleAllSuggestions(); host.Settle();
        host.Editor.Focus();
        for (var i = 0; i < 3; i++) host.Scene.OnKeyDown(new KeyEventArgs(Key.Down));
        host.Scene.OnKeyDown(new KeyEventArgs(Key.Return)); host.Settle();
        Assert.IsTrue(host.Box.SelectedIndex >= 2, $"Moved past the first rows: {host.Box.SelectedIndex}.");
        Assert.AreEqual(Cities[host.Box.SelectedIndex], host.Box.Text, "Indexes refer to ItemsSource, not to the filtered matches.");
        Assert.IsFalse(host.Box.IsDropDownOpen);
    }

    [TestMethod]
    public void AnEmptySourceOpensNothing()
    {
        using var host = new Host(box => { box.ShowDropDownButton = true; box.ItemsSource = Array.Empty<string>(); });
        host.Focus();
        host.Box.ToggleAllSuggestions(); host.Settle();
        Assert.IsFalse(host.Box.IsDropDownOpen);
        Assert.IsFalse(host.Box.DropDownPopup.IsOpen);
    }

    [TestMethod]
    public void MaxSuggestionCountBoundsMatchesAndTheFullList()
    {
        using var host = new Host(box => box.MaxSuggestionCount = 2);
        host.Box.Text = "A";
        CollectionAssert.AreEqual(new object[] { "Amsterdam", "Athens" }, host.Box.Suggestions.ToArray(), "Source order, first matches.");
        host.Focus(); host.Box.ToggleAllSuggestions(); host.Settle();
        CollectionAssert.AreEqual(new object[] { "Amsterdam", "Berlin" }, host.Box.Suggestions.ToArray());
        host.Box.IsDropDownOpen = false;
        host.Box.MaxSuggestionCount = 3; host.Settle();
        CollectionAssert.AreEqual(new object[] { "Amsterdam", "Athens", "Ankara" }, host.Box.Suggestions.ToArray(), "Changing the bound refreshes.");
        Assert.AreEqual(int.MaxValue, new DrawingAutoCompleteBox().MaxSuggestionCount);
        host.Box.MaxSuggestionCount = 0;
        Assert.AreEqual(3, host.Box.MaxSuggestionCount, "Non-positive values are rejected.");
    }

    [TestMethod]
    public async Task MaxSuggestionCountBoundsProviderResults()
    {
        using var box = new DrawingAutoCompleteBox { MaxSuggestionCount = 2, AsyncPopulator = (_, _) => Task.FromResult<IEnumerable<object>>(new object[] { "x1", "x2", "x3" }) };
        box.Text = "x";
        for (var i = 0; i < 20 && box.IsSearching; i++) await Task.Delay(10);
        CollectionAssert.AreEqual(new object[] { "x1", "x2" }, box.Suggestions.ToArray());
    }

    [TestMethod]
    public void FilterModeIsTextSearchMode()
    {
        Assert.AreSame(DrawingComboBox.TextSearchModeProperty, DrawingAutoCompleteBox.FilterModeProperty);
        using var box = new DrawingAutoCompleteBox { ItemsSource = Cities, FilterMode = DrawingTextSearchMode.Contains };
        Assert.AreEqual(DrawingTextSearchMode.Contains, box.TextSearchMode);
        box.Text = "er";
        CollectionAssert.AreEqual(new object[] { "Amsterdam", "Berlin", "Bern" }, box.Suggestions.ToArray());
        box.TextSearchMode = DrawingTextSearchMode.StartsWith;
        Assert.AreEqual(DrawingTextSearchMode.StartsWith, box.FilterMode);
    }
}
