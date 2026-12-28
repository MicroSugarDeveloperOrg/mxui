using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomAutoCompleteContractTests
{
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingSemanticBridge Semantics = new(() => { });
        private readonly IDisposable _styles;
        internal Fixture(DrawingAutoCompleteBox box)
        { Scene.Content = box; _styles = AntDesignStyles.Attach(Scene); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Semantics.SetRoot(Scene); Layout(); }
        internal void Layout() { Scene.Measure(1280, 840); Scene.Arrange(new Rect(0, 0, 1280, 840)); Scene.UpdateLayout(); }
        internal void Key(Key key) { Scene.OnKeyDown(new(key)); Scene.OnKeyUp(new(key)); Layout(); }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    private sealed record City(string Name, bool Enabled = true);
    private sealed class Model : BindableObject
    {
        private string _text = ""; private object? _choice, _sourceChoice;
        public string Text { get => _text; set => SetProperty(ref _text, value); }
        public object? Choice { get => _choice; set => SetProperty(ref _choice, value); }
        public object? SourceChoice { get => _sourceChoice; set => SetProperty(ref _sourceChoice, value); }
    }
    private static void Bind(DrawingAutoCompleteBox box, Model model)
    {
        box.SetBinding(DrawingComboBox.TextProperty, new TypedBinding<Model, string>(model, static m => m.Text, nameof(Model.Text), BindingMode.TwoWay, static (m, v) => m.Text = v));
        box.SetBinding(DrawingComboBox.SelectedSuggestionProperty, new TypedBinding<Model, object?>(model, static m => m.Choice, nameof(Model.Choice), BindingMode.TwoWay, static (m, v) => m.Choice = v));
    }
    private static DrawingAutoCompleteBox Box() => new() { Width = 420, ItemsSource = new[] { new City("Alpha"), new City("Albatross", false), new City("Alpine"), new City("Beta") },
        TextSelector = static item => ((City)item!).Name, ItemEnabledSelector = static item => item is not City { Enabled: false } };

    [TestMethod]
    public void VisibleMappingUsesOnlyRegisteredEditorListAndPassiveCurrentRows()
    {
        var box = Box(); using var f = new Fixture(box); Assert.IsTrue(DomNativeControlPolicy.IsSupported(box));
        box.EditorPart!.Focus(); box.EditorPart.Text = "Al"; f.Layout();
        Assert.IsTrue(box.IsDropDownOpen); Assert.IsTrue(DomNativeControlPolicy.IsSupported(box.DropDownList));
        Assert.AreEqual(DomNativeControlPolicy.ComboPopupId(box), DomNativeControlPolicy.ComboPopupId(box.DropDownList));
        var row = (DrawingListBoxItem)box.DropDownList.GetSemanticItem(0)!;
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(row)); Assert.AreSame(box, DomNativeControlPolicy.NativeAutoCompleteOptionOwner(row));
        box.ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBox { Text = "Interactive" }); f.Layout();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(row));
        box.IsDropDownOpen = false; Assert.IsFalse(DomNativeControlPolicy.IsSupported(box.DropDownList));
        box.Template = new DrawingControlTemplate(_ => new DrawingTextBox { IsPassword = true }, c => c.RegisterName("PART_EditableTextBox", c.Root)); f.Layout();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(box));
    }

    [TestMethod]
    public void LocalTextAndSourceItemBindingsRoundTripWithoutCommittingKeyboardHighlight()
    {
        var model = new Model(); var box = Box(); Bind(box, model);
        box.SetBinding(DrawingListBox.SelectedItemProperty, new TypedBinding<Model, object?>(model, static m => m.SourceChoice, nameof(Model.SourceChoice), BindingMode.TwoWay, static (m, v) => m.SourceChoice = v));
        using var f = new Fixture(box); var editor = box.EditorPart!; editor.Focus(); editor.Text = "Al"; f.Layout();
        Assert.AreEqual("Al", model.Text); Assert.IsNull(model.Choice); f.Key(Key.Down); f.Key(Key.Down); // Alpha -> Alpine, skipping the disabled row.
        Assert.AreEqual(2, box.DropDownList.SelectedIndex); Assert.IsNull(model.SourceChoice); f.Key(Key.Return);
        Assert.AreSame(box.SelectedItem, model.SourceChoice); Assert.AreSame(model.SourceChoice, model.Choice);
        Assert.AreEqual("Alpine", model.Text); Assert.IsFalse(box.IsDropDownOpen); Assert.AreSame(editor, f.Scene.FocusedElement);
        model.SourceChoice = ((City[])box.ItemsSource!)[0]; f.Layout(); Assert.AreEqual("Alpha", editor.Text); Assert.AreSame(model.SourceChoice, model.Choice);
        model.SourceChoice = null; f.Layout(); Assert.AreEqual("", editor.Text); Assert.AreEqual("", model.Text); Assert.IsNull(model.Choice);
        model.Text = "free text"; f.Layout(); Assert.IsNull(model.SourceChoice); Assert.IsNull(model.Choice); f.Key(Key.Return);
        Assert.AreEqual("free text", model.Text); Assert.IsFalse(box.IsDropDownOpen);
        box.IsEnabled = false; Assert.IsFalse(box.SetSemanticExpanded(true)); Assert.IsFalse(((DrawingTextBox)editor).SetSemanticText("blocked"));
        model.Choice = new City("VM while disabled"); f.Layout(); Assert.AreEqual("VM while disabled", editor.Text);
    }

    [TestMethod]
    public Task DropdownExitCompletionDoesNotCancelANewerQuery() => DrawingUiThreadTest.Run(async _ =>
    {
        var later = new TaskCompletionSource<IEnumerable<object>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var box = Box();
        CancellationToken laterToken = default;
        box.AsyncPopulator = (query, token) =>
        {
            if (query == "first") return Task.FromResult<IEnumerable<object>>([new City("First result")]);
            if (query != "later") return Task.FromResult<IEnumerable<object>>([]);
            laterToken = token;
            return later.Task;
        };
        using var f = new Fixture(box);
        f.Scene.AnimationsEnabled = false;
        var editor = box.EditorPart!;
        Assert.IsTrue(editor.Focus());
        editor.Text = "first";
        f.Layout();
        Assert.IsTrue(box.IsDropDownOpen);

        IDisposable? deferral = null;
        box.DropDownPopup.Closing += (_, args) => deferral = args.GetDeferral();
        editor.Text = "";
        Assert.IsTrue(box.DropDownPopup.IsClosing);
        using var exit = deferral ?? throw new InvalidOperationException("Expected a closing deferral.");
        editor.Text = "later";
        Assert.IsTrue(box.IsSearching);
        exit.Dispose();
        Assert.IsTrue(box.IsSearching);
        Assert.IsFalse(laterToken.IsCancellationRequested);
        var published = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        box.Populated += (_, _) => published.TrySetResult();
        later.SetResult([new City("Later result")]);
        await published.Task.WaitAsync(TimeSpan.FromSeconds(5));
        f.Layout();
        Assert.IsTrue(box.IsDropDownOpen);
        Assert.AreEqual("Later result", ((City)box.Suggestions.Single()!).Name);
        Assert.AreSame(editor, f.Scene.FocusedElement);
    });

    [TestMethod, DataRow(false), DataRow(true)]
    public Task ProviderResultsOutsideTheSourceSupportTwoWaySelectionAndRejectLateQueries(bool androidSelect) => DrawingUiThreadTest.Run(async _ =>
    {
        var old = new TaskCompletionSource<IEnumerable<object>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = new TaskCompletionSource<IEnumerable<object>>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken oldToken = default;
        var model = new Model(); var box = Box(); box.ItemsSource = Array.Empty<City>(); Bind(box, model);
        box.AsyncPopulator = (query, token) => { if (query == "old") { oldToken = token; return old.Task; } return current.Task; };
        using var f = new Fixture(box); var editor = box.EditorPart!; editor.Focus(); editor.Text = "old";
        Assert.IsTrue(box.IsSearching); editor.Text = "new"; Assert.IsTrue(oldToken.IsCancellationRequested);
        var populated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); box.Populated += (_, _) => populated.TrySetResult();
        var chosen = new City("New remote"); current.SetResult(new object[] { new City("New other"), chosen });
        await populated.Task.WaitAsync(TimeSpan.FromSeconds(5)); f.Layout();
        Assert.IsFalse(box.IsSearching); Assert.IsTrue(box.IsDropDownOpen);
        var listId = f.Semantics.GetElementId(box.DropDownList); var id = f.Semantics.GetSelectionItem(listId, 1);
        Assert.IsTrue(f.Semantics.Focus(id)); Assert.IsNull(model.Choice); Assert.AreEqual("new", model.Text);
        Assert.IsTrue(androidSelect ? f.Semantics.SelectItem(id, true, true) : f.Semantics.Invoke(id)); f.Layout(); Assert.AreSame(chosen, model.Choice);
        Assert.IsNull(box.SelectedItem); Assert.AreEqual(-1, box.SelectedIndex); Assert.AreEqual("New remote", model.Text);
        Assert.IsFalse(box.IsDropDownOpen); Assert.AreSame(editor, f.Scene.FocusedElement);
        old.SetResult(new object[] { new City("Old stale") }); await Task.Delay(30); f.Layout();
        Assert.AreSame(chosen, model.Choice); Assert.AreEqual("New remote", editor.Text);
        model.Choice = new City("VM remote"); f.Layout(); Assert.AreEqual("VM remote", editor.Text);
        Assert.AreEqual(BindingMode.TwoWay, DrawingComboBox.SelectedSuggestionProperty.DefaultBindingMode);
    });

    [TestMethod, DataRow("disable"), DataRow("detach"), DataRow("escape")]
    public Task PendingSearchIsCanceledAndCannotReopenThePopup(string action) => DrawingUiThreadTest.Run(async _ =>
    {
        var pending = new TaskCompletionSource<IEnumerable<object>>(TaskCreationOptions.RunContinuationsAsynchronously); CancellationToken request = default;
        var box = Box(); box.AsyncPopulator = (_, token) => { request = token; return pending.Task; };
        using var f = new Fixture(box); box.EditorPart!.Focus(); box.EditorPart.Text = "pending"; Assert.IsTrue(box.IsSearching);
        if (action == "detach") f.Scene.Content = null;
        else if (action == "escape") { Assert.IsFalse(box.IsDropDownOpen); f.Key(Key.Escape); }
        else box.IsEnabled = false;
        Assert.IsTrue(request.IsCancellationRequested); Assert.IsFalse(box.IsSearching);
        pending.SetResult(new object[] { new City("Late") }); await Task.Delay(30);
        Assert.IsFalse(box.IsDropDownOpen); Assert.IsEmpty(box.Suggestions);
    });

    [TestMethod]
    public void InlineCompletionKeepsTheNativeEditorSelectionAndLargeSuggestionListsStayBounded()
    {
        var box = new DrawingAutoCompleteBox { Width = 420, ItemsSource = Enumerable.Range(1, 5000).Select(i => "Item " + i).ToArray() };
        using var f = new Fixture(box); box.EditorPart!.Focus(); box.EditorPart.Text = "Item "; f.Layout();
        var list = box.DropDownList; var listId = f.Semantics.GetElementId(list); var last = f.Semantics.GetSelectionItem(listId, 4999);
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.IsTrue(f.Semantics.Focus(last)); f.Layout(); var count = f.Semantics.Snapshot().Count(n => n.SelectionOwnerId == listId);
        Assert.IsLessThan(80, count); Assert.IsNull(box.SelectedSuggestion);
        box.EditorPart.Text = "Item 5000"; f.Layout(); Assert.AreEqual(1, box.Suggestions.Count); Assert.IsFalse(f.Semantics.Invoke(last));
        Console.WriteLine($"AutoComplete 5,000: focus last + layout + filter {watch.Elapsed.TotalMilliseconds:F2} ms / {GC.GetAllocatedBytesForCurrentThread() - allocated} B; {count} realized peers. Managed fixture, not browser/P95.");
        box.ItemsSource = new[] { "Alpine", "Alpha" }; box.IsTextCompletionEnabled = true; box.EditorPart.Text = ""; f.Layout(); box.EditorPart.Focus(); box.EditorPart.Text = "Alp"; f.Layout();
        Assert.AreEqual("Alpine", box.EditorPart.Text); Assert.AreEqual(new TextSelection(3, 3), box.EditorPart.Selection);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(box));
    }
}
