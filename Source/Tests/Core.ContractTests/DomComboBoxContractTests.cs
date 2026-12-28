using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomComboBoxContractTests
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
        internal void Layout() { Scene.Measure(1280, 840); Scene.Arrange(new Rect(0, 0, 1280, 840)); Scene.UpdateLayout(); }
        internal void Key(Key key, ModifierKeys modifiers = ModifierKeys.None)
        { Scene.OnKeyDown(new KeyEventArgs(key, modifiers)); Scene.OnKeyUp(new KeyEventArgs(key, modifiers)); Layout(); }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    private static DrawingComboBox Box(Model model) => new()
    {
        Width = 320, ItemsSource = model.Items, TextSelector = static item => ((City)item!).Name,
        ItemEnabledSelector = static item => ((City)item!).Enabled
    };
    private static void Bind(DrawingComboBox box, Model model)
    {
        box.SetBinding(DrawingListBox.SelectedItemProperty, new TypedBinding<Model, object?>(model,
            static m => m.Selected, nameof(Model.Selected), BindingMode.TwoWay, static (m, value) => m.Selected = value as City));
        box.SetBinding(DrawingComboBox.IsDropDownOpenProperty, new TypedBinding<Model, bool>(model,
            static m => m.Open, nameof(Model.Open), BindingMode.TwoWay, static (m, value) => m.Open = value));
        box.SetBinding(DrawingComboBox.SearchTextProperty, new TypedBinding<Model, string>(model,
            static m => m.Query, nameof(Model.Query), BindingMode.TwoWay, static (m, value) => m.Query = value));
    }

    [TestMethod, DataRow(0), DataRow(1), DataRow(2)]
    public void StandardSelectEditableAndSearchMapWithUniquePopupIdentitiesAndDisabledGuards(int mode)
    {
        var model = new Model(); var box = Box(model); box.IsEditable = mode == 1; box.IsSearchEnabled = mode == 2;
        var other = Box(model); using var f = new Fixture(box, other);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(box)); Assert.IsTrue(DomNativeControlPolicy.IsSupported(other));
        Assert.AreNotEqual(DomNativeControlPolicy.ComboPopupId(box), DomNativeControlPolicy.ComboPopupId(other));
        box.IsDropDownOpen = true; f.Layout();
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(box.DropDownList));
        Assert.AreEqual(DomNativeControlPolicy.ComboPopupId(box), DomNativeControlPolicy.ComboPopupId(box.DropDownList));
        box.IsEnabled = false; f.Layout(); Assert.IsFalse(box.IsDropDownOpen);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(box)); Assert.IsFalse(box.SetSemanticExpanded(true));
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(box.DropDownList));
        using var custom = new CustomCombo(); using var auto = new DrawingAutoCompleteBox();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(custom)); // AutoComplete has its own standard-template mapping checks.
    }

    [TestMethod]
    public void InteractiveLayoutAcceptsStandardSelectorsAndCommandBarsAndRejectsCustomSelectors()
    {
        var combo = Box(new Model());
        var bar = new DrawingCommandBar();
        bar.PrimaryCommands.Add(new DrawingButton { Content = "Reset" });
        bar.SecondaryCommands.Add(new DrawingCommandBarButton { Label = "More" });
        var commands = new DrawingStack { Children = { bar } };
        var root = new DrawingGrid { Children = { combo, commands } };
        using var fixture = new Fixture(root);

        Assert.IsTrue(DomNativeControlPolicy.InteractiveTemplateBranch(root, out var interactive));
        Assert.IsTrue(interactive);
        using var custom = new CustomCombo();
        commands.Children.Add(custom);
        fixture.Layout();
        Assert.IsFalse(DomNativeControlPolicy.InteractiveTemplateBranch(root, out _));
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void RetiringTheAnchorRowReturnsPopupFocusToTheSelector(bool hierarchical)
    {
        DrawingComboBox? first = null;
        IDrawingElement CreateCell(object? item)
        {
            var combo = new DrawingComboBox { ItemsSource = new[] { "Normal", "High" }, Height = 30 };
            if (item is 0) first = combo;
            return combo;
        }

        var rows = Enumerable.Range(0, 200).ToArray();
        DrawingControl selector = hierarchical
            ? new DrawingTreeView { ItemsSource = rows, Height = 180, ItemExtent = 40,
                ItemTemplate = new DrawingTreeDataTemplate(CreateCell, _ => null) }
            : new DrawingListBox { ItemsSource = rows, Height = 180, ItemExtent = 40,
                ItemTemplate = new DrawingDataTemplate(CreateCell) };
        using var fixture = new Fixture(selector);
        var scroll = selector is DrawingTreeView tree
            ? DomNativeControlPolicy.NativeTreePresenter(tree)?.Scroll as DrawingScrollViewer
            : ((DrawingListBox)selector).Scroll as DrawingScrollViewer;
        Assert.IsNotNull(scroll);
        Assert.IsNotNull(first);
        Assert.IsTrue(first.Focus());
        first.IsDropDownOpen = true;
        fixture.Layout();
        Assert.IsTrue(DrawingInputOwnership.IsWithinPopup(fixture.Scene.FocusedElement, first.DropDownPopup));

        scroll.ScrollTo(2000);
        fixture.Layout();
        Assert.AreSame(selector, fixture.Scene.FocusedElement);
        Assert.IsGreaterThan(1000d, scroll.VerticalOffset);
        Assert.IsTrue(first.DropDownPopup.IsDisposed || !first.DropDownPopup.IsOpen);
    }

    [TestMethod]
    public void ClearButtonRemainsAnIndependentActionAndForeignInteractiveAdornersKeepTheirFallback()
    {
        var model = new Model(); var box = Box(model); SelectAssist.SetAllowClear(box, true);
        using var f = new Fixture(box); box.SelectedIndex = 0; box.Focus(); f.Layout();
        var clear = box.TemplateNameScope!.Get<DrawingButton>("PART_ClearButton");
        Assert.IsTrue(clear.IsVisible); Assert.IsTrue(DomNativeControlPolicy.IsSupported(clear));
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(box));
        clear.OnClick(); Assert.AreEqual(-1, box.SelectedIndex); Assert.IsFalse(box.IsDropDownOpen);
        SelectAssist.SetPrefix(box, new DrawingTextBox { Text = "Independent" }); f.Layout();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(box));
    }

    [TestMethod]
    public void TwoWaySelectionSkipsDisabledCandidatesAndPopupCloseRestoresTheOwner()
    {
        var model = new Model(); var box = Box(model); Bind(box, model); using var f = new Fixture(box);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(box)); box.Focus(); f.Key(Key.Down);
        Assert.IsTrue(model.Open); f.Key(Key.Down); f.Key(Key.Down); f.Key(Key.Enter);
        Assert.AreSame(model.Items[2], model.Selected); Assert.IsFalse(model.Open); Assert.AreSame(box, f.Scene.FocusedElement);
        model.Selected = model.Items[0]; f.Layout(); Assert.AreEqual(0, box.SelectedIndex);
        box.Focus(); f.Key(Key.F4); Assert.IsTrue(model.Open); f.Key(Key.Escape);
        Assert.IsFalse(model.Open); Assert.AreSame(model.Items[0], model.Selected);
        Assert.AreSame(box, f.Scene.FocusedElement);
        model.Items.Add(new City("Delta")); f.Layout(); Assert.AreEqual(4, box.SemanticItemCount);
        box.IsEnabled = false; Assert.IsFalse(box.Clear()); Assert.IsFalse(box.SetSemanticExpanded(true));
    }

    [TestMethod]
    public void OrdinaryModelLabelsReachRealAndVirtualCandidatesAndUpdateWithoutReflection()
    {
        var model = new Model(); var box = Box(model); using var f = new Fixture(box);
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(box)); box.IsDropDownOpen = true; f.Layout();
        Assert.IsTrue(box.TryGetSemanticVirtualItem(0, out var virtualItem)); Assert.AreEqual("Alpha", virtualItem.Name);
        var list = box.DropDownList; var listId = f.Semantics.GetElementId(list);
        Assert.IsGreaterThan(0, listId);
        var candidate = f.Semantics.GetSelectionItem(listId, 0);
        Assert.IsTrue(f.Semantics.TryGetNode(candidate, out var node)); Assert.AreEqual("Alpha", node.Name);
        model.Items[0].Name = "Renamed"; f.Layout();
        Assert.IsTrue(f.Semantics.TryGetNode(candidate, out node)); Assert.AreEqual("Renamed", node.Name);
        Assert.IsTrue(box.TryGetSemanticVirtualItem(0, out virtualItem)); Assert.AreEqual("Renamed", virtualItem.Name);
    }

    [TestMethod]
    public void SearchEditorKeepsFocusWhileFilteringAndCommittingThroughTheSharedKeyboardSession()
    {
        var model = new Model(); var box = Box(model); box.IsSearchEnabled = true; Bind(box, model);
        using var f = new Fixture(box); var editor = box.EditorPart!; editor.Focus(); editor.Text = "Gam"; f.Layout();
        Assert.AreEqual("Gam", model.Query); Assert.IsTrue(model.Open); Assert.AreEqual(1, box.Suggestions.Count);
        Assert.AreSame(editor, f.Scene.FocusedElement); f.Key(Key.Down); f.Key(Key.Enter);
        Assert.AreSame(model.Items[2], model.Selected); Assert.IsFalse(model.Open); Assert.AreEqual("", model.Query);
        Assert.AreSame(editor, f.Scene.FocusedElement);
        editor.Text = "missing"; f.Layout(); Assert.IsTrue(model.Open); Assert.IsEmpty(box.Suggestions);
        f.Key(Key.Escape); Assert.IsFalse(model.Open); Assert.AreSame(model.Items[2], model.Selected);
        Assert.AreEqual("Gamma", editor.Text); Assert.AreSame(editor, f.Scene.FocusedElement);
        var retiredId = f.Semantics.GetElementId(editor);
        box.Template = new DrawingControlTemplate(_ => new DrawingTextBox { IsPassword = true }, c => c.RegisterName("PART_EditableTextBox", c.Root));
        f.Layout(); Assert.IsTrue(editor.IsDisposed); Assert.IsFalse(DomNativeControlPolicy.IsSupported(box));
        Assert.IsFalse(f.Semantics.TryGetTextState(retiredId, out _));
    }

    [TestMethod]
    public void EditableTextBindingAcceptsFreeTextAndViewModelUpdatesWithoutInventingASelection()
    {
        var model = new Model(); var box = Box(model); box.IsEditable = true;
        box.SetBinding(DrawingComboBox.TextProperty, new TypedBinding<Model, string>(model,
            static m => m.Query, nameof(Model.Query), BindingMode.TwoWay, static (m, value) => m.Query = value));
        using var f = new Fixture(box); Assert.IsTrue(DomNativeControlPolicy.IsSupported(box));
        var editor = box.EditorPart!; editor.Focus(); editor.Text = "Free text"; f.Layout();
        Assert.AreEqual("Free text", model.Query); Assert.AreEqual(-1, box.SelectedIndex);
        f.Key(Key.Enter); Assert.IsFalse(box.IsDropDownOpen); Assert.AreEqual("Free text", editor.Text);
        model.Query = "Gamma"; f.Layout(); Assert.AreEqual("Gamma", editor.Text); Assert.AreEqual(-1, box.SelectedIndex);
        f.Key(Key.Down); f.Key(Key.Enter); Assert.AreSame(model.Items[2], box.SelectedItem);
        Assert.AreEqual("Gamma", model.Query); Assert.AreSame(editor, f.Scene.FocusedElement);
    }

    [TestMethod]
    public void PointerCandidateSelectionCommitsTheModelAndClosesTheSharedPopup()
    {
        var model = new Model(); var box = Box(model); Bind(box, model); using var f = new Fixture(box);
        box.Focus(); f.Key(Key.Down); var listId = f.Semantics.GetElementId(box.DropDownList);
        var row = f.Semantics.Snapshot().Single(node => node.SelectionOwnerId == listId && node.ItemIndex == 2);
        var point = new Point(row.Bounds.X + row.Bounds.Width / 2, row.Bounds.Y + row.Bounds.Height / 2);
        var hit = f.Scene.HitTest(point); var trace = new List<string>();
        for (var node = hit; node is not null; node = node.VisualParent) trace.Add(node.GetType().Name);
        Console.WriteLine("Candidate pointer hit: " + string.Join(" > ", trace));
        f.Scene.OnPointerMoved(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = point.X, Y = point.Y, PointerId = 17 });
        f.Scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = point.X, Y = point.Y, PointerId = 17, Button = MouseButton.Left });
        f.Scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = point.X, Y = point.Y, PointerId = 17, Button = MouseButton.Left });
        Assert.AreSame(model.Items[2], model.Selected, string.Join(" > ", trace));
        Assert.IsFalse(model.Open); Assert.AreSame(box, f.Scene.FocusedElement);
    }

    private sealed class CustomCombo : DrawingComboBox { }
    private sealed class City(string name, bool enabled = true) : BindableObject
    {
        private string _name = name;
        public string Name { get => _name; set => SetProperty(ref _name, value); }
        public bool Enabled { get; } = enabled;
    }
    private sealed class Model : BindableObject
    {
        internal readonly ObservableCollection<City> Items = new() { new("Alpha"), new("Disabled", false), new("Gamma") };
        private City? _selected; private bool _open; private string _query = "";
        public City? Selected { get => _selected; set => SetProperty(ref _selected, value); }
        public bool Open { get => _open; set => SetProperty(ref _open, value); }
        public string Query { get => _query; set => SetProperty(ref _query, value); }
    }
}
