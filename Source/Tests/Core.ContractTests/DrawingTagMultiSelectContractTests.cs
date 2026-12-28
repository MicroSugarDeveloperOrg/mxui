using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingTagMultiSelectContractTests
{
    [TestMethod]
    public void TagCloseCanCancelGuardAndRestoreWithoutChangingCheckState()
    {
        var allow = false; var calls = 0; var tag = new DrawingTag { Content = "Tag", IsClosable = true, CloseCommand = new Command(() => calls++, () => allow) };
        Assert.IsFalse(tag.Close()); allow = true;
        EventHandler<DrawingTagClosingEventArgs> cancel = (_, args) => args.Cancel = true;
        tag.Closing += cancel; Assert.IsFalse(tag.Close()); tag.Closing -= cancel;
        Assert.IsTrue(tag.Close()); Assert.IsTrue(tag.IsClosed); Assert.AreEqual(1, calls); Assert.IsFalse(tag.Close());
        tag.IsClosed = false; tag.IsCheckable = true; tag.OnClick(); Assert.IsTrue(tag.IsChecked); tag.OnClick(); Assert.IsFalse(tag.IsChecked);
        tag.IsCheckable = false; tag.OnClick(); Assert.IsFalse(tag.IsChecked);
    }
    [TestMethod]
    public void ValuesModelsSearchAndDisabledCandidatesRemainIndependent()
    {
        var a = new Model("a"); var b = new Model("b") { Enabled = false }; var source = new ObservableCollection<Model> { a, b };
        var select = new DrawingMultiSelect { ItemsSource = source, ItemValueSelector = item => ((Model)item!).Name, TextSelector = item => ((Model)item!).Name, ItemEnabledSelector = item => ((Model)item!).Enabled };
        Assert.IsTrue(select.AddSelection("a")); Assert.IsFalse(select.AddSelection("b"));
        select.SearchText = "b"; Assert.AreEqual(1, select.Candidates.Count); Assert.AreEqual("a", select.SelectedValues[0]); Assert.IsFalse(select.CommitText());
        b.Enabled = true; Assert.IsTrue(select.AddSelection("b")); Assert.AreEqual(2, select.SelectionCount);
        source.Remove(a); Assert.AreEqual("a", select.Selection[0].Value); Assert.IsTrue(select.RemoveSelection("a"));
        var values = new ObservableCollection<object?> { "b" }; select.SelectedValues = values; values.Add("late"); Assert.AreEqual(2, select.SelectionCount);
        source.Add(new("late")); Assert.IsInstanceOfType<Model>(select.SelectedItems[1]);
        select.SelectedValues = new object?[] { "b", "b" }; Assert.AreEqual(1, select.SelectedValues.Count);
        Assert.AreEqual(SelectionMode.Single, new DrawingComboBox { SelectionMode = SelectionMode.Multiple }.SelectionMode);
    }
    [TestMethod]
    public void TagsTokenizationDeduplicatesAndPreservesUncommittedTextAtCapacity()
    {
        var select = new DrawingMultiSelect { Mode = DrawingMultiSelectMode.Tags, ItemsSource = new[] { "One", "Two" }, TokenSeparators = new[] { ",", ";" }, MaxSelectionCount = 2 };
        select.SearchText = "One,Two;尾巴";
        CollectionAssert.AreEqual(new object?[] { "One", "Two" }, select.SelectedValues.ToArray()); Assert.AreEqual("尾巴", select.SearchText); Assert.IsFalse(select.CommitText());
        select.SearchText = "One,Three,"; Assert.AreEqual("Three,", select.SearchText); Assert.AreEqual(2, select.SelectionCount);
        select.RemoveSelection("Two"); select.SearchText = "Three"; Assert.IsTrue(select.CommitText()); Assert.AreEqual("", select.SearchText);
        Assert.AreEqual("Three", select.SelectedValues[1]); select.IsEnabled = false; Assert.IsFalse(select.RemoveSelection("One"));
    }
    [TestMethod]
    public void TwoWayValuesAndSelectionCommandsSettleBeforeReentry()
    {
        var model = new ValueModel(); var select = new DrawingMultiSelect { ItemsSource = new[] { "a", "b" } };
        select.SetBinding(DrawingMultiSelect.SelectedValuesProperty, new TypedBinding<ValueModel, IReadOnlyList<object?>>(model, m => m.Values, nameof(ValueModel.Values), BindingMode.TwoWay, (m, value) => m.Values = value));
        select.AddSelection("a"); Assert.AreEqual("a", model.Values[0]); model.Values = new object?[] { "b" }; Assert.AreEqual("b", select.Selection[0].Value);
        var calls = 0; select.SelectionChangedCommand = new Command(() => { calls++; if (select.SelectedValues.Contains("a")) select.SelectedValues = new object?[] { "b" }; });
        select.SelectedValues = new object?[] { "a" }; Assert.AreEqual("b", select.SelectedValues[0]); Assert.AreEqual(2, calls);
        select.SelectedValues = new object?[] { "b" }; Assert.AreEqual(2, calls);
    }
    [TestMethod]
    public void IndependentTemplateRetiresGeneratedTagsAndOldFunctionalContexts()
    {
        using var scene = new DrawingScene(null); DrawingMultiSelectPresenter? presenter = null;
        var select = new DrawingMultiSelect { IsSearchEnabled = false, ItemsSource = new[] { "a", "b" }, SelectedValues = new object?[] { "a" },
            Template = new DrawingControlTemplate(_ => presenter = new DrawingMultiSelectPresenter(), context => context.RegisterName("PART_SelectionPresenter", context.Root)) };
        scene.Content = select; scene.OnLoaded(); var tag = presenter!.Tags[0]; Assert.IsTrue(tag.Close()); Assert.AreEqual(0, select.SelectionCount);
        select.AddSelection("b"); tag = presenter.Tags[0]; select.Template = null; Assert.IsTrue(tag.IsDisposed); Assert.IsTrue(presenter.IsDisposed);
        Assert.IsTrue(select.RemoveSelection("b"));
    }
    [TestMethod]
    public void LongLivedModelsAndCollectionsDoNotRootAbandonedControls()
    {
        var source = new ObservableCollection<Model> { new("a") }; var values = new ValueModel(); var reference = Abandon(source, values);
        for (var i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(reference.IsAlive); source[0].Enabled = false; values.Values = new object?[] { "a" }; GC.KeepAlive(source); GC.KeepAlive(values);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Abandon(ObservableCollection<Model> source, ValueModel values)
    {
        var select = new DrawingMultiSelect { ItemsSource = source, ItemValueSelector = item => ((Model)item!).Name };
        select.SetBinding(DrawingMultiSelect.SelectedValuesProperty, new TypedBinding<ValueModel, IReadOnlyList<object?>>(values, m => m.Values, nameof(ValueModel.Values), BindingMode.TwoWay, (m, value) => m.Values = value)); return new(select);
    }
    private sealed class Model(string name) : INotifyPropertyChanged
    {
        public string Name { get; } = name; private bool _enabled = true;
        public bool Enabled { get => _enabled; set { _enabled = value; PropertyChanged?.Invoke(this, new(nameof(Enabled))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
    private sealed class ValueModel : INotifyPropertyChanged
    {
        private IReadOnlyList<object?> _values = Array.Empty<object?>();
        public IReadOnlyList<object?> Values { get => _values; set { _values = value; PropertyChanged?.Invoke(this, new(nameof(Values))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
