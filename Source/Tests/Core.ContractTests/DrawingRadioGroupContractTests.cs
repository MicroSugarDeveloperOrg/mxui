using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingRadioGroupContractTests
{
    [TestMethod]
    public void PendingValuesAndTwoWaySelectionWorkWithoutAnyTheme()
    {
        var model = new ChoiceModel { Value = "b" }; var group = new DrawingRadioGroup();
        group.SetBinding(DrawingRadioGroup.SelectedValueProperty, new TypedBinding<ChoiceModel, object?>(model, m => m.Value,
            nameof(ChoiceModel.Value), BindingMode.TwoWay, (m, value) => m.Value = value));
        Assert.AreEqual(-1, group.SelectedIndex); Assert.AreEqual("b", group.SelectedValue);
        group.ItemsSource = new[] { "a", "b", "c" };
        Assert.AreEqual(1, group.SelectedIndex); group.Select(2); Assert.AreEqual("c", model.Value);
        model.Value = "a"; Assert.AreEqual(0, group.SelectedIndex); Assert.AreEqual("a", group.SelectedItem);
        group.ClearSelection(); Assert.IsNull(model.Value); Assert.AreEqual(-1, group.SelectedIndex);
        var empty = new DrawingRadioGroup { ItemsSource = new[] { "a", "b" } };
        Assert.AreEqual(-1, empty.SelectedIndex, "Radio groups do not implicitly select their first item.");
        group.SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle; Assert.AreEqual(SelectionMode.Single, group.SelectionMode);
    }

    [TestMethod]
    public void PlainModelsAndCollectionsKeepSelectedOccurrenceAndObserveValueAndEnabledChanges()
    {
        var first = new OptionModel("a"); var second = new OptionModel("b");
        var items = new ObservableCollection<OptionModel> { first, second };
        var group = new DrawingRadioGroup { ItemsSource = items, ItemValueSelector = static item => ((OptionModel)item!).Value,
            ItemEnabledSelector = static item => ((OptionModel)item!).Enabled, SelectedValue = "b" };
        items.Insert(0, new OptionModel("c")); Assert.AreEqual(2, group.SelectedIndex); Assert.AreSame(second, group.SelectedItem);
        items.Move(2, 0); Assert.AreEqual(0, group.SelectedIndex); Assert.AreSame(second, group.SelectedItem);
        second.Value = "updated"; Assert.AreEqual("updated", group.SelectedValue);
        first.Enabled = false; group.Select(2); Assert.AreSame(second, group.SelectedItem);
        items.Remove(second); Assert.AreEqual(-1, group.SelectedIndex); Assert.IsNull(group.SelectedValue);
        second.Value = "detached"; Assert.IsNull(group.SelectedValue);
        group.SelectedValue = "late"; items.Add(new OptionModel("late")); Assert.AreEqual(2, group.SelectedIndex);
    }

    [TestMethod]
    public void KeyboardWrapsSkipsDisabledAndMirrorsOnlyTheHorizontalDirection()
    {
        using var scene = new DrawingScene(null); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var group = new DrawingRadioGroup { ItemsSource = new[] { new DrawingRadioOption { Value = "a" },
            new DrawingRadioOption { Value = "b", IsEnabled = false }, new DrawingRadioOption { Value = "c" } } };
        scene.Content = group; group.Focus();
        group.OnKeyDown(new KeyEventArgs(Key.Right)); Assert.AreEqual("a", group.SelectedValue);
        group.OnKeyDown(new KeyEventArgs(Key.Right)); Assert.AreEqual("c", group.SelectedValue);
        group.OnKeyDown(new KeyEventArgs(Key.Right)); Assert.AreEqual("a", group.SelectedValue);
        group.FlowDirection = DrawingFlowDirection.RightToLeft;
        group.OnKeyDown(new KeyEventArgs(Key.Right)); Assert.AreEqual("c", group.SelectedValue);
        group.OnKeyDown(new KeyEventArgs(Key.Down)); Assert.AreEqual("a", group.SelectedValue);
        group.OnKeyDown(new KeyEventArgs(Key.End)); Assert.AreEqual("c", group.SelectedValue);
        group.OnKeyDown(new KeyEventArgs(Key.Home)); Assert.AreEqual("a", group.SelectedValue);
        group.IsEnabled = false; group.OnKeyDown(new KeyEventArgs(Key.End)); Assert.AreEqual("a", group.SelectedValue);
    }

    [TestMethod]
    public void CommandsRunOnceForChangedSelectionHonorCanExecuteAndAllowReentry()
    {
        var items = new ObservableCollection<string> { "a", "b", "c" };
        var calls = 0; object? received = null; var enabled = true;
        var group = new DrawingRadioGroup { ItemsSource = items };
        group.SelectionChangedCommand = new Command<object?>(value => { calls++; received = value; }, _ => enabled);
        group.Select(1); Assert.AreEqual(1, calls); Assert.AreEqual("b", received);
        group.Select(1); Assert.AreEqual(1, calls); items.Move(1, 0); Assert.AreEqual(1, calls);
        enabled = false; group.Select(2); Assert.AreEqual(1, calls); Assert.AreEqual("c", group.SelectedValue);
        enabled = true; group.SelectionChangedCommandParameter = "parameter"; group.Select(1); Assert.AreEqual(2, calls); Assert.AreEqual("parameter", received);
        group.SelectionChangedCommand = new Command(() => { if (group.SelectedIndex == 0) group.SelectedIndex = 2; });
        group.SelectedIndex = 0; Assert.AreEqual(2, group.SelectedIndex); Assert.AreEqual("c", group.SelectedValue);
    }

    [TestMethod]
    public void IndependentPresenterTemplateAndRetiredContextsPreserveTheBusinessSelection()
    {
        using var scene = new DrawingScene(null); DrawingRadioGroupPresenter? presenter = null;
        var group = new DrawingRadioGroup { ItemsSource = new[] { "a", "b" }, SelectedValue = "b",
            Template = new DrawingControlTemplate(_ => presenter = new DrawingRadioGroupPresenter(), context => context.RegisterName("PART_ItemsPresenter", context.Root)) };
        scene.Content = group; scene.OnLoaded(); scene.Arrange(new Rect(0, 0, 500, 300));
        Assert.AreEqual(2, presenter!.Containers.Count); Assert.IsTrue(presenter.Containers[1].IsSelected);
        Assert.AreEqual(DrawingSemanticRole.RadioButton, presenter.Containers[0].SemanticRole);
        Assert.IsTrue(presenter.Containers[0].SelectSemantic(true)); Assert.AreEqual("a", group.SelectedValue);
        var retired = presenter.Containers[0]; group.Template = null;
        Assert.IsTrue(retired.IsDisposed); Assert.IsFalse(retired.SelectSemantic(true)); Assert.AreEqual("a", group.SelectedValue);
        group.SelectedValue = "b"; Assert.AreEqual(1, group.SelectedIndex);
    }

    [TestMethod]
    public void BorrowedLongLivedModelsAndCollectionsDoNotRootAnAbandonedGroup()
    {
        var items = new ObservableCollection<OptionModel> { new("a"), new("b") };
        var model = new ChoiceModel { Value = "a" };
        var reference = AbandonGroup(items, model);
        for (var i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(reference.IsAlive, "Normal usage must not require Dispose for controls observing long-lived models.");
        items[0].Value = "updated"; items.Add(new("c")); model.Value = "b";
        GC.KeepAlive(items); GC.KeepAlive(model);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference AbandonGroup(ObservableCollection<OptionModel> items, ChoiceModel model)
    {
        var group = new DrawingRadioGroup { ItemsSource = items, ItemValueSelector = static item => ((OptionModel)item!).Value };
        group.SetBinding(DrawingRadioGroup.SelectedValueProperty, new TypedBinding<ChoiceModel, object?>(model, m => m.Value,
            nameof(ChoiceModel.Value), BindingMode.TwoWay, (m, value) => m.Value = value));
        return new WeakReference(group);
    }
    private sealed class ChoiceModel : INotifyPropertyChanged
    {
        private object? _value;
        public object? Value { get => _value; set { if (Equals(_value, value)) return; _value = value; PropertyChanged?.Invoke(this, new(nameof(Value))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
    private sealed class OptionModel(string value) : INotifyPropertyChanged
    {
        private string _value = value; private bool _enabled = true;
        public string Value { get => _value; set { _value = value; PropertyChanged?.Invoke(this, new(nameof(Value))); } }
        public bool Enabled { get => _enabled; set { _enabled = value; PropertyChanged?.Invoke(this, new(nameof(Enabled))); } }
        public override string ToString() => Value;
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
