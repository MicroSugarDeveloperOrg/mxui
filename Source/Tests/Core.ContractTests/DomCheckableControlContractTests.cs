using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomCheckableControlContractTests
{
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingStack Content = new() { Spacing = 8 };
        internal readonly DrawingSemanticBridge Semantics = new(() => { });
        private readonly IDisposable _styles;
        internal Fixture(params DrawingElement[] controls)
        {
            foreach (var control in controls) Content.Children.Add(control);
            Scene.Content = Content; _styles = AntDesignStyles.Attach(Scene);
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Semantics.SetRoot(Scene); Layout();
        }
        internal void Layout() { Scene.Measure(600, 600); Scene.Arrange(new Rect(0, 0, 600, 600)); Scene.UpdateLayout(); }
        internal void Key(Key key) { Scene.OnKeyDown(new KeyEventArgs(key)); Scene.OnKeyUp(new KeyEventArgs(key)); Layout(); }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    private static DrawingRadioGroupPresenter Presenter(DrawingRadioGroup group)
        => group.TemplateNameScope!.Get<DrawingRadioGroupPresenter>("PART_ItemsPresenter");
    private static void Bind(DrawingRadioGroup group, Model model)
        => group.SetBinding(DrawingRadioGroup.SelectedValueProperty, new TypedBinding<Model, object?>(model,
            static m => m.Choice, nameof(Model.Choice), BindingMode.TwoWay, static (m, value) => m.Choice = value));

    [TestMethod, DataRow(false), DataRow(true)]
    public void StandardCheckableThemesMapWithoutPromotingNestedInputOrUnknownSubclasses(bool radio)
    {
        DrawingToggleButton control = radio ? new DrawingRadioButton { Content = "Choice" } : new DrawingCheckBox { Content = "Choice" };
        using var f = new Fixture(control);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(control));
        control.IsEnabled = false; Assert.IsTrue(DomNativeControlPolicy.IsSupported(control));
        Assert.IsFalse(control.IsSemanticEnabled); control.IsEnabled = true;
        control.Content = new DrawingTextBox { Text = "Interactive content" }; f.Layout();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(control));
        control.Content = "Choice"; f.Layout(); Assert.IsTrue(DomNativeControlPolicy.IsSupported(control));
        f.Content.IsHitTestVisible = false; Assert.IsFalse(DomNativeControlPolicy.IsSupported(control));
        using var custom = new CustomCheck(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(custom));
        using var customRadio = new CustomRadio(); Assert.IsFalse(DomNativeControlPolicy.IsSupported(customRadio));
        using var toggle = new DrawingToggleButton(); Assert.IsTrue(DomNativeControlPolicy.IsSupported(toggle));
    }

    [TestMethod]
    public void CheckBoxSemanticAndKeyboardActivationWriteBackTwoWayStateAndRunOneGuardedCommand()
    {
        var model = new Model(); var calls = 0; var commandEnabled = true;
        var check = new DrawingCheckBox { Content = "Check", Command = new Command(() => calls++, () => commandEnabled) };
        check.SetBinding(DrawingToggleButton.IsCheckedProperty, new TypedBinding<Model, bool?>(model,
            static m => m.Checked, nameof(Model.Checked), BindingMode.TwoWay, static (m, value) => m.Checked = value));
        using var f = new Fixture(check); var id = f.Semantics.GetElementId(check);
        Assert.IsTrue(f.Semantics.Invoke(id)); Assert.AreEqual(true, model.Checked); Assert.AreEqual(1, calls);
        check.Focus(); f.Key(Key.Space); Assert.AreEqual(false, model.Checked); Assert.AreEqual(2, calls);
        check.IsThreeState = true; model.Checked = null; f.Layout();
        Assert.IsTrue(f.Semantics.TryGetNode(id, out var mixed)); Assert.IsNull(mixed.IsChecked);
        foreach (var state in new bool?[] { false, true, null })
        { Assert.IsTrue(f.Semantics.Invoke(id)); Assert.AreEqual(state, model.Checked); }
        Assert.AreEqual(5, calls);
        check.IsEnabled = false; Assert.IsFalse(f.Semantics.Invoke(id)); Assert.AreEqual(5, calls);
        check.IsEnabled = true; commandEnabled = false;
        Assert.IsFalse(f.Semantics.Invoke(id)); Assert.IsNull(model.Checked); Assert.AreEqual(5, calls);
        f.Content.Children.Remove(check); Assert.IsFalse(f.Semantics.Invoke(id));
    }

    [TestMethod]
    public void StandaloneRadioGroupUsesSharedMutualExclusionAndKeyboardSkipsDisabledMembers()
    {
        var first = new DrawingRadioButton { Content = "A", GroupName = "group" };
        var disabled = new DrawingRadioButton { Content = "B", GroupName = "group", IsEnabled = false };
        var last = new DrawingRadioButton { Content = "C", GroupName = "group" };
        var other = new DrawingRadioButton { Content = "Other", GroupName = "other", IsChecked = true };
        using var f = new Fixture(first, disabled, last, other);
        Assert.IsTrue(f.Semantics.Invoke(f.Semantics.GetElementId(first))); Assert.IsTrue(first.IsChecked);
        first.Focus(); f.Key(Key.Right); Assert.IsTrue(last.IsChecked); Assert.IsFalse(first.IsChecked);
        Assert.IsFalse(disabled.IsChecked); Assert.IsTrue(other.IsChecked);
        f.Key(Key.Left); Assert.IsTrue(first.IsChecked); Assert.IsFalse(last.IsChecked);
        Assert.IsTrue(f.Semantics.TryGetNode(f.Semantics.GetElementId(first), out var a));
        Assert.IsTrue(f.Semantics.TryGetNode(f.Semantics.GetElementId(last), out var c));
        Assert.IsGreaterThan(0, a.SelectionGroupId); Assert.AreEqual(a.SelectionGroupId, c.SelectionGroupId);
        Assert.IsTrue(a.IsChecked); Assert.IsFalse(c.IsChecked);
    }

    [TestMethod]
    public void RadioGroupPeersAndVirtualQueriesReflectTwoWaySelectionAndIndependentGroupIdentities()
    {
        var model = new Model { Choice = "a" };
        var options = new[] { new DrawingRadioOption { Value = "a", Label = "A" },
            new DrawingRadioOption { Value = "b", Label = "B", IsEnabled = false }, new DrawingRadioOption { Value = "c", Label = "C" } };
        var first = new DrawingRadioGroup { ItemsSource = options };
        var second = new DrawingRadioGroup { ItemsSource = new[] { "a", "b", "c" } };
        Bind(first, model); Bind(second, model); using var f = new Fixture(first, second);
        var rows = Presenter(first).Containers;
        Assert.IsTrue(rows.All(DomNativeControlPolicy.IsSupported));
        Assert.IsTrue(f.Semantics.TryGetNode(f.Semantics.GetElementId(rows[0]), out var a));
        Assert.IsTrue(a.IsChecked); Assert.IsGreaterThan(0, a.SelectionGroupId);
        var virtualId = f.Semantics.GetVirtualSelectionItem(f.Semantics.GetElementId(first), 0);
        Assert.IsTrue(f.Semantics.TryGetNode(virtualId, out var virtualA));
        Assert.IsTrue(virtualA.IsChecked); Assert.AreEqual(a.SelectionGroupId, virtualA.SelectionGroupId);
        first.Focus(); f.Key(Key.Right); Assert.AreEqual("c", model.Choice); Assert.AreEqual("c", second.SelectedValue);
        Assert.IsTrue(f.Semantics.TryGetNode(f.Semantics.GetElementId(rows[0]), out a)); Assert.IsFalse(a.IsChecked);
        Assert.IsTrue(f.Semantics.TryGetNode(virtualId, out virtualA)); Assert.IsFalse(virtualA.IsChecked);
        Assert.IsTrue(f.Semantics.TryGetNode(f.Semantics.GetElementId(rows[2]), out var c)); Assert.IsTrue(c.IsChecked);
        Assert.IsTrue(f.Semantics.TryGetNode(f.Semantics.GetElementId(Presenter(second).Containers[2]), out var other));
        Assert.IsTrue(other.IsChecked); Assert.AreNotEqual(c.SelectionGroupId, other.SelectionGroupId);
        Assert.IsFalse(f.Semantics.Invoke(f.Semantics.GetElementId(rows[1]))); Assert.AreEqual("c", model.Choice);
        model.Choice = "a"; f.Layout(); Assert.IsTrue(rows[0].IsSelected); Assert.IsFalse(rows[2].IsSelected);
    }

    [TestMethod]
    public void KeyboardSelectionPublishesSettledSceneAcrossBoundRadioGroups()
    {
        var model = new Model { Choice = "a" };
        var first = new DrawingRadioGroup { ItemsSource = new[] { "a", "b", "c" } };
        var second = new DrawingRadioGroup { ItemsSource = new[] { "a", "b", "c" } };
        Bind(first, model); Bind(second, model); using var f = new Fixture(first, second); first.Focus();
        f.Scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 500, Y = 500 });
        var published = new List<(object?, object?)>();
        f.Scene.Invalidated += (_, _) => published.Add((first.SelectedValue, second.SelectedValue));
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreEqual("b", model.Choice); Assert.IsGreaterThan(0, published.Count);
        Assert.IsLessThanOrEqualTo(2, published.Count, "One key must not publish every intermediate item/style mutation.");
        Assert.IsTrue(published.All(value => Equals(value.Item1, "b") && Equals(value.Item2, "b")));
    }

    [TestMethod]
    public void CheckBoxKeyUpCommandPublishesSettledStateAndReleasesItsSceneUpdate()
    {
        var first = new DrawingCheckBox { Content = "First" };
        var second = new DrawingCheckBox { Content = "Second" };
        first.Command = new Command(() => { second.IsChecked = true; second.IsEnabled = false; });
        using var f = new Fixture(first, second); first.Focus();
        f.Scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 500, Y = 500 });
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Space));
        var published = new List<(bool?, bool?, bool)>();
        f.Scene.Invalidated += (_, _) => published.Add((first.IsChecked, second.IsChecked, second.IsEnabled));
        f.Scene.OnKeyUp(new KeyEventArgs(Key.Space));
        Assert.IsGreaterThan(0, published.Count); Assert.IsLessThanOrEqualTo(2, published.Count);
        Assert.IsTrue(published.All(value => value == (true, true, false)));
        var prior = published.Count; second.IsEnabled = true;
        Assert.IsGreaterThan(prior, published.Count, "The keyboard update must be released before the next ordinary write.");
    }

    [TestMethod]
    public void RadioTemplateReplacementKeepsLogicalIdentityButRetiresOldContainersAndRemovedItems()
    {
        var source = new ObservableCollection<string> { "a", "b" };
        var group = new DrawingRadioGroup { ItemsSource = source, SelectedValue = "b" };
        using var f = new Fixture(group); var old = Presenter(group).Containers[0]; var id = f.Semantics.GetElementId(old);
        group.Template = new DrawingControlTemplate(_ => new DrawingRadioGroupPresenter(), c => c.RegisterName("PART_ItemsPresenter", c.Root));
        f.Layout(); Assert.IsTrue(old.IsDisposed); Assert.IsFalse(DomNativeControlPolicy.IsSupported(old));
        Assert.IsFalse(old.InvokeSemantic()); Assert.AreEqual("b", group.SelectedValue);
        // Selection IDs describe logical occurrences and can route to the new container.
        Assert.IsTrue(f.Semantics.Invoke(id)); Assert.AreEqual("a", group.SelectedValue);
        group.SelectedValue = "b";
        Assert.IsTrue(Presenter(group).Containers.All(DomNativeControlPolicy.IsSupported));
        source.Insert(0, "new"); f.Layout(); Assert.AreEqual("b", group.SelectedValue); Assert.AreEqual(2, group.SelectedIndex);
        var current = Presenter(group).Containers[2]; var currentId = f.Semantics.GetElementId(current);
        source.Clear(); f.Layout(); Assert.IsFalse(f.Semantics.Invoke(currentId)); Assert.IsFalse(DomNativeControlPolicy.IsSupported(current));
        Assert.IsNull(group.SelectedValue);
    }
    private sealed class CustomCheck : DrawingCheckBox { }
    private sealed class CustomRadio : DrawingRadioButton { }
    private sealed class Model : BindableObject
    {
        private bool? _checked = false; private object? _choice;
        public bool? Checked { get => _checked; set => SetProperty(ref _checked, value); }
        public object? Choice { get => _choice; set => SetProperty(ref _choice, value); }
    }
}
