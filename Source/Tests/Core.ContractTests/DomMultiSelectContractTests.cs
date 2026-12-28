using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomMultiSelectContractTests
{
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingSemanticBridge Semantics = new(() => { });
        private readonly IDisposable _styles;
        internal Fixture(DrawingMultiSelect select)
        {
            Scene.Content = select; _styles = AntDesignStyles.Attach(Scene); Scene.OnLoaded();
            Scene.OnGotFocus(EventArgs.Empty); Semantics.SetRoot(Scene); Layout();
        }
        internal void Layout() { Scene.Measure(1280, 840); Scene.Arrange(new Rect(0, 0, 1280, 840)); Scene.UpdateLayout(); }
        internal void Key(Key key) { Scene.OnKeyDown(new KeyEventArgs(key)); Scene.OnKeyUp(new KeyEventArgs(key)); Layout(); }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    private static DrawingMultiSelect Select() => new() { Width = 520, ItemsSource = new[] { "Alpha", "Disabled", "Gamma" },
        ItemEnabledSelector = static item => !Equals(item, "Disabled"), SelectedValues = new object?[] { "Alpha" } };

    [TestMethod, DataRow(true), DataRow(false)]
    public void StandardMultiSelectMapsItsTokensAndLivePopupWithoutClaimingForeignLists(bool search)
    {
        var select = Select(); select.IsSearchEnabled = search; using var f = new Fixture(select);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(select));
        var presenter = (DrawingMultiSelectPresenter)select.TemplateNameScope!.Get<IDrawingMultiSelectPresenter>("PART_SelectionPresenter");
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(presenter.Tags[0]));
        select.IsDropDownOpen = true; f.Layout();
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(select.DropDownList));
        Assert.AreEqual(DomNativeControlPolicy.ComboPopupId(select), DomNativeControlPolicy.ComboPopupId(select.DropDownList));
        Assert.IsTrue(DomNativeControlPolicy.IsSupported((DrawingListBoxItem)select.DropDownList.GetSemanticItem(0)!));
        select.IsDropDownOpen = false; f.Layout(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(select.DropDownList));
        using var foreign = new DrawingListBox(); Assert.AreEqual(0, DomNativeControlPolicy.ComboPopupId(foreign));
    }

    [TestMethod]
    public void SemanticFocusMovesTheCursorWithoutChangingTheCommittedMultipleSelection()
    {
        var select = Select(); using var f = new Fixture(select); select.IsDropDownOpen = true; f.Layout();
        var list = select.DropDownList; var id = f.Semantics.GetElementId(list); var gamma = f.Semantics.GetSelectionItem(id, 2);
        Assert.IsTrue(list.SemanticCanSelectMultiple); Assert.IsFalse(list.TryGetSemanticVirtualItem(2, out var item) && item.IsSelected);
        Assert.IsTrue(f.Semantics.Focus(gamma)); f.Layout(); Assert.AreEqual(2, list.SelectedIndex);
        CollectionAssert.AreEqual(new object?[] { "Alpha" }, select.SelectedValues.ToArray());
        Assert.IsTrue(f.Semantics.Invoke(gamma)); f.Layout();
        CollectionAssert.AreEqual(new object?[] { "Alpha", "Gamma" }, select.SelectedValues.ToArray());
        Assert.AreSame(select.EditorPart, f.Scene.FocusedElement); Assert.IsTrue(select.IsDropDownOpen);
        Assert.IsTrue(list.TryGetSemanticVirtualItem(2, out item)); Assert.IsTrue(item.IsSelected); Assert.AreEqual("Gamma", item.Name);
        Assert.IsTrue(f.Semantics.Invoke(gamma)); Assert.IsFalse(select.SelectedValues.Contains("Gamma"));
        Assert.IsFalse(f.Semantics.Invoke(f.Semantics.GetSelectionItem(id, 1)));
        select.IsDropDownOpen = false; Assert.IsFalse(f.Semantics.Invoke(gamma));
    }

    [TestMethod]
    public void ExplicitSelectReplacesWhileAddPreservesValuesAndHonorsCapacityAndDisabledState()
    {
        var select = Select(); select.MaxSelectionCount = 1; using var f = new Fixture(select); select.IsDropDownOpen = true; f.Layout();
        var list = select.DropDownList;
        Assert.IsFalse(list.SelectSemanticVirtualItem(2, true, true)); Assert.IsFalse(list.SetSemanticSelectionAll(true));
        Assert.IsFalse(list.SelectSemanticVirtualItem(2, true, false));
        select.MaxSelectionCount = 2; Assert.IsTrue(list.SelectSemanticVirtualItem(2, true, false));
        CollectionAssert.AreEqual(new object?[] { "Gamma" }, select.SelectedValues.ToArray());
        Assert.IsTrue(list.SelectSemanticVirtualItem(0, true, true));
        CollectionAssert.AreEqual(new object?[] { "Gamma", "Alpha" }, select.SelectedValues.ToArray());
        select.IsEnabled = false; Assert.IsFalse(select.IsDropDownOpen); Assert.IsFalse(list.SelectSemanticVirtualItem(2, false, false));
        Assert.IsFalse(list.SetSemanticSelectionAll(false)); Assert.IsFalse(select.ClearCommand.CanExecute(null));
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(select));
    }

    [TestMethod]
    public void KeyboardAndTokenCloseReturnToTheEditorAndKeepThePopupOpen()
    {
        var select = Select(); using var f = new Fixture(select); select.EditorPart!.Focus();
        f.Key(Key.Down); f.Key(Key.Down); Assert.AreEqual(2, select.DropDownList.SelectedIndex); f.Key(Key.Enter);
        Assert.IsTrue(select.SelectedValues.Contains("Gamma")); Assert.IsTrue(select.IsDropDownOpen);
        var presenter = (DrawingMultiSelectPresenter)select.TemplateNameScope!.Get<IDrawingMultiSelectPresenter>("PART_SelectionPresenter");
        var tag = presenter.Tags.Single(tag => Equals(tag.Content, "Gamma"));
        tag.TemplateNameScope!.Get<DrawingButton>("PART_CloseButton").OnClick(); f.Layout();
        Assert.IsFalse(select.SelectedValues.Contains("Gamma")); Assert.AreSame(select.EditorPart, f.Scene.FocusedElement);
        Assert.IsTrue(select.IsDropDownOpen); f.Key(Key.Back); Assert.IsEmpty(select.SelectedValues);
        f.Key(Key.Escape); Assert.IsFalse(select.IsDropDownOpen);
        select.AddSelection("Alpha"); select.ClearCommand.Execute(null); Assert.IsEmpty(select.SelectedValues);
        Assert.AreSame(select.EditorPart, f.Scene.FocusedElement);
    }

    [TestMethod]
    [DataRow(false), DataRow(true)]
    public void TokenizationNormalizesTheLiveEditorAfterItsOwnTextNotification(bool semanticInput)
    {
        var select = new DrawingMultiSelect { Width = 520, Mode = DrawingMultiSelectMode.Tags,
            ItemsSource = new[] { "One", "Two" }, TokenSeparators = new[] { ",", ";" } };
        using var f = new Fixture(select); var editor = (DrawingTextBox)select.EditorPart!; editor.Focus();
        void Input(string text) { if (semanticInput) Assert.IsTrue(editor.SetSemanticText(text)); else editor.Text = text; f.Layout(); }
        Input("One,Two;tail");
        CollectionAssert.AreEqual(new object?[] { "One", "Two" }, select.SelectedValues.ToArray());
        Assert.AreEqual("tail", select.SearchText); Assert.AreEqual("tail", editor.Text); Assert.AreEqual(4, editor.Selection.Start);
        Input("中文;AOT,");
        CollectionAssert.AreEqual(new object?[] { "One", "Two", "中文", "AOT" }, select.SelectedValues.ToArray());
        Assert.AreEqual("", select.SearchText); Assert.AreEqual("", editor.Text); Assert.AreEqual(0, editor.Selection.Start);
        Assert.AreSame(editor, f.Scene.FocusedElement);
    }

    [TestMethod]
    public void EscapeDoesNotRestorePreviousFocusWhileTheAnchorEditorIsFocused()
    {
        var select = Select();
        using var f = new Fixture(select);
        var other = new DrawingButton { Content = "Previous action" };
        f.Scene.Children.Add(other);
        f.Layout();
        Assert.IsTrue(other.Focus());
        select.IsDropDownOpen = true;
        f.Layout();
        Assert.AreSame(other, select.DropDownPopup.PreviousFocus);
        Assert.AreSame(select.EditorPart, f.Scene.FocusedElement);
        f.Key(Key.Escape);
        Assert.IsFalse(select.IsDropDownOpen);
        Assert.AreSame(select.EditorPart, f.Scene.FocusedElement);
    }

    [TestMethod]
    public void CollectionMutationAndTwoWayReplacementUpdateTokensWithoutLosingTheBinding()
    {
        var values = new ObservableCollection<object?> { "Alpha" }; var model = new Model { Values = values }; var select = Select();
        select.SetBinding(DrawingMultiSelect.SelectedValuesProperty, new TypedBinding<Model, IReadOnlyList<object?>>(model,
            static m => m.Values, nameof(Model.Values), BindingMode.TwoWay, static (m, value) => m.Values = value));
        using var f = new Fixture(select); values.Add("Gamma"); f.Layout(); Assert.AreEqual(2, select.SelectionCount);
        values.Remove("Alpha"); f.Layout(); Assert.AreEqual("Gamma", select.Selection[0].Text);
        select.RemoveSelection("Gamma"); Assert.IsEmpty(model.Values);
        model.Values = new object?[] { "Alpha" }; f.Layout(); Assert.AreEqual("Alpha", select.Selection[0].Text);
    }

    [TestMethod]
    public void InteractiveSelectionTemplatesAndRetiredTokensKeepTheirDrawingFallback()
    {
        var select = Select(); using var f = new Fixture(select);
        var presenter = (DrawingMultiSelectPresenter)select.TemplateNameScope!.Get<IDrawingMultiSelectPresenter>("PART_SelectionPresenter");
        var retired = presenter.Tags[0];
        select.SelectionItemTemplate = new DrawingDataTemplate(item => new DrawingTextBox { Text = item?.ToString() ?? string.Empty }); f.Layout();
        Assert.IsTrue(retired.IsDisposed); Assert.IsFalse(DomNativeControlPolicy.IsSupported(retired));
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(select));
        select.SelectionItemTemplate = null; f.Layout(); Assert.IsTrue(DomNativeControlPolicy.IsSupported(select));
    }

    [TestMethod]
    public void LargePopupRealizesABoundedRangeAndRetiresOccurrenceIdsAfterFiltering()
    {
        var select = new DrawingMultiSelect { Width = 520, ItemsSource = Enumerable.Range(1, 5000).Select(i => "Item " + i).ToArray(),
            SelectedValues = new object?[] { "Item 2", "Item 4000" } };
        using var f = new Fixture(select); Assert.IsTrue(DomNativeControlPolicy.IsSupported(select)); select.IsDropDownOpen = true; f.Layout();
        var list = select.DropDownList; var id = f.Semantics.GetElementId(list); var last = f.Semantics.GetSelectionItem(id, 4999);
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.IsTrue(f.Semantics.Focus(last)); f.Layout();
        var realized = f.Semantics.Snapshot().Count(node => node.SelectionOwnerId == id);
        Assert.IsLessThan(80, realized);
        CollectionAssert.AreEqual(new object?[] { "Item 2", "Item 4000" }, select.SelectedValues.ToArray());
        select.SearchText = "Item 5000"; f.Layout(); Assert.IsFalse(f.Semantics.Invoke(last));
        Assert.AreEqual(1, select.Candidates.Count);
        Console.WriteLine($"MultiSelect 5,000 candidates: focus last + layout + filter {clock.Elapsed.TotalMilliseconds:F2} ms, " +
            $"{GC.GetAllocatedBytesForCurrentThread() - allocated} allocated bytes; {realized} realized peers before filter. Managed fixture, not browser timings.");
    }
    private sealed class Model : BindableObject
    {
        private IReadOnlyList<object?> _values = Array.Empty<object?>();
        public IReadOnlyList<object?> Values { get => _values; set => SetProperty(ref _values, value); }
    }
}
