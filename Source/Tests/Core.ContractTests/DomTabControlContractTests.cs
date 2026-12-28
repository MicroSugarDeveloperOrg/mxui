using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomTabControlContractTests
{
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingSemanticBridge Semantics = new(() => { });
        internal readonly DrawingTabControl Tabs;
        private readonly IDisposable _styles;
        internal Fixture(Model model, DrawingTabControl? tabs = null, bool bindIndex = false)
        {
            Tabs = tabs ?? new DrawingTabControl(); Tabs.Width = 900; Tabs.Height = 220;
            Tabs.ItemsSource = model.Pages; Tabs.IsTabCloseEnabled = true;
            Tabs.SemanticItemNameSelector = static item => ((Page)item!).Title;
            Tabs.ItemEnabledSelector = static item => ((Page)item!).Enabled;
            Tabs.HeaderTemplate = new DrawingDataTemplate(item =>
            {
                var label = new DrawingTextBlock(); label.SetBinding(DrawingTextBlock.TextProperty,
                    new TypedBinding<Page, string>((Page)item!, p => p.Title, nameof(Page.Title))); return label;
            });
            Tabs.ContentTemplate = new DrawingDataTemplate(item =>
            {
                var editor = new DrawingTextBox { Placeholder = "Page content" }; editor.SetBinding(DrawingTextBox.TextProperty,
                    new TypedBinding<Page, string>((Page)item!, p => p.Text, nameof(Page.Text), BindingMode.TwoWay, (p, value) => p.Text = value)); return editor;
            });
            if (bindIndex) Tabs.SetBinding(DrawingListBox.SelectedIndexProperty, new TypedBinding<Model, int>(model,
                m => m.Index, nameof(Model.Index), BindingMode.TwoWay, (m, value) => m.Index = value));
            else Tabs.SetBinding(DrawingListBox.SelectedItemProperty, new TypedBinding<Model, object?>(model,
                m => m.Selected, nameof(Model.Selected), BindingMode.TwoWay, (m, value) => m.Selected = value as Page));
            Scene.Content = Tabs; _styles = AntDesignStyles.Attach(Scene);
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Semantics.SetRoot(Scene); Layout();
        }
        internal DrawingTabStripPresenter Strip => Tabs.TemplateNameScope!.Get<DrawingTabStripPresenter>("PART_TabStrip");
        internal DrawingTabHeader Header(int index) => (DrawingTabHeader)Tabs.GetSemanticItem(index)!;
        internal DrawingTextBox Editor
        {
            get
            {
                var content = Tabs.TemplateNameScope!.Get<DrawingContentPresenter>("PART_SelectedContentHost").PresentedContent;
                Assert.IsInstanceOfType<DrawingTextBox>(content, $"Selected content: {Tabs.SelectedContent}; template: {Tabs.SelectedContentTemplate}; actual: {content?.GetType().Name}");
                return (DrawingTextBox)content;
            }
        }
        internal void Layout() { Scene.Measure(1280, 840); Scene.Arrange(new Rect(0, 0, 1280, 840)); Scene.UpdateLayout(); }
        internal void Key(Key key, ModifierKeys modifiers = ModifierKeys.None)
        { Scene.OnKeyDown(new KeyEventArgs(key, modifiers)); Scene.OnKeyUp(new KeyEventArgs(key, modifiers)); Layout(); }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }

    [TestMethod]
    public void OnlyTheRegisteredStripHeadersAndPanelMapAndTemplateReplacementRetiresThem()
    {
        using var f = new Fixture(new Model()); var strip = f.Strip; var header = f.Header(0);
        var panel = f.Tabs.TemplateNameScope!.Get<DrawingContentPresenter>("PART_SelectedContentHost");
        Assert.AreSame(f.Tabs, DomNativeControlPolicy.NativeTabStripOwner(strip));
        Assert.AreSame(f.Tabs, DomNativeControlPolicy.NativeTabPanelOwner(panel));
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(header)); Assert.IsFalse(DomNativeControlPolicy.IsSupported(f.Tabs));
        var close = header.TemplateNameScope!.Get<DrawingButton>("PART_CloseButton");
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(close));
        Assert.AreEqual("×", close.Content);
        Assert.AreEqual(new CornerRadius(14), close.CornerRadius);
        Assert.AreEqual(Thickness.Zero, close.BorderThickness);
        using var foreign = new DrawingTabStripPresenter(); using var unowned = new DrawingTabHeader();
        Assert.IsNull(DomNativeControlPolicy.NativeTabStripOwner(foreign)); Assert.IsFalse(DomNativeControlPolicy.IsSupported(unowned));
        f.Tabs.Template = new DrawingControlTemplate(_ => new CustomStrip(), scope => scope.RegisterName("PART_TabStrip", scope.Root));
        f.Layout(); Assert.IsNull(DomNativeControlPolicy.NativeTabStripOwner(strip)); Assert.IsNull(DomNativeControlPolicy.NativeTabPanelOwner(panel));
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(header)); Assert.IsNull(DomNativeControlPolicy.NativeTabStripOwner(f.Strip));
        using var custom = new Fixture(new Model(), new CustomTabs { Template = new DrawingControlTemplate(_ => new DrawingTabStripPresenter(), scope => scope.RegisterName("PART_TabStrip", scope.Root)) });
        Assert.IsNull(DomNativeControlPolicy.NativeTabStripOwner(custom.Strip));
    }

    [TestMethod]
    public void OrdinaryModelNamesMatchVirtualItemsAndUpdateWithoutReplacingHeaders()
    {
        var model = new Model(); using var f = new Fixture(model); var header = f.Header(0); var root = header.TemplateRoot;
        var id = f.Semantics.GetElementId(header); Assert.IsTrue(f.Semantics.TryGetNode(id, out var node)); Assert.AreEqual("Overview", node.Name);
        model.Pages[0].Title = "Renamed"; f.Layout();
        Assert.AreSame(header, f.Header(0)); Assert.AreSame(root, header.TemplateRoot);
        Assert.IsTrue(f.Semantics.TryGetNode(id, out node)); Assert.AreEqual("Renamed", node.Name);
        Assert.IsTrue(f.Tabs.TryGetSemanticVirtualItem(0, out var item)); Assert.AreEqual(node.Name, item.Name);
    }

    [TestMethod, DataRow(Dock.Top), DataRow(Dock.Bottom), DataRow(Dock.Left), DataRow(Dock.Right)]
    public void ArrowNavigationUsesPlacementAndSkipsDisabledTabs(Dock placement)
    {
        var model = new Model(); using var f = new Fixture(model); f.Tabs.TabStripPlacement = placement; f.Layout(); f.Header(0).Focus();
        f.Key(placement is Dock.Top or Dock.Bottom ? Key.Right : Key.Down);
        Assert.AreSame(model.Pages[2], model.Selected); Assert.AreSame(f.Header(2), f.Scene.FocusedElement);
        f.Key(Key.Home); Assert.AreEqual(0, f.Tabs.SelectedIndex); f.Key(Key.End); Assert.AreEqual(2, f.Tabs.SelectedIndex);
        f.Tabs.IsEnabled = false; f.Layout(); Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.Header(0)));
        Assert.IsFalse(f.Header(0).InvokeSemantic()); Assert.IsFalse(f.Header(0).IsSemanticEnabled);
        f.Key(Key.Home); Assert.AreEqual(2, f.Tabs.SelectedIndex);
    }

    [TestMethod]
    public void SelectedItemAndIndexBindingsRoundTripAndDisabledCandidatesRefuseSelection()
    {
        var model = new Model(); using (var f = new Fixture(model))
        {
            f.Header(2).OnClick(); Assert.AreSame(model.Pages[2], model.Selected);
            model.Selected = model.Pages[0]; f.Layout(); Assert.AreEqual(0, f.Tabs.SelectedIndex);
            Assert.IsFalse(f.Header(1).SelectSemantic(true)); Assert.AreSame(model.Pages[0], model.Selected);
            model.Pages[1].Enabled = true; f.Layout(); Assert.IsTrue(f.Header(1).InvokeSemantic()); Assert.AreSame(model.Pages[1], model.Selected);
        }
        model = new Model(); using var indexed = new Fixture(model, bindIndex: true);
        indexed.Header(2).OnClick(); Assert.AreEqual(2, model.Index); model.Index = 0; indexed.Layout(); Assert.AreEqual(0, indexed.Tabs.SelectedIndex);
    }

    [TestMethod]
    public void DynamicMoveReplaceRemoveAndResetKeepOnlyLiveOccurrencesAndSelection()
    {
        var model = new Model(); using var f = new Fixture(model); var first = f.Header(0); var last = f.Header(2);
        model.Pages.Insert(0, new Page("Added")); f.Layout(); Assert.AreSame(first, f.Header(1));
        model.Pages.Move(3, 0); f.Layout(); Assert.AreSame(last, f.Header(0)); Assert.AreSame(first, f.Header(2));
        model.Pages[0] = new Page("Replacement"); f.Layout(); Assert.IsTrue(last.IsDisposed); Assert.IsFalse(DomNativeControlPolicy.IsSupported(last));
        f.Header(0).OnClick(); Assert.IsTrue(f.Tabs.CloseTab(0)); f.Layout(); Assert.IsNotNull(model.Selected);
        var retired = f.Strip.Children.OfType<DrawingTabHeader>().ToArray(); model.Pages.Clear(); f.Layout();
        Assert.AreEqual(-1, f.Tabs.SelectedIndex); Assert.IsNull(model.Selected); Assert.IsEmpty(f.Strip.Children); Assert.IsTrue(retired.All(h => h.IsDisposed));
        model.Pages.Add(new Page("Restart")); f.Layout(); Assert.AreEqual(0, f.Tabs.SelectedIndex); Assert.AreSame(model.Pages[0], model.Selected);
    }

    [TestMethod]
    public void ContentEditorHandsFocusBackOnKeyboardVmRemovalAndCloseWhileRetainingBusinessText()
    {
        var model = new Model(); using var f = new Fixture(model); f.Header(0).Focus(); f.Key(Key.Tab);
        var editor = f.Editor; Assert.AreSame(editor, f.Scene.FocusedElement); editor.Text = "Draft";
        var retiredId = f.Semantics.GetElementId(editor); f.Key(Key.Tab, ModifierKeys.Ctrl);
        Assert.AreSame(f.Header(2), f.Scene.FocusedElement); Assert.IsTrue(editor.IsDisposed); Assert.AreEqual("Draft", model.Pages[0].Text);
        Assert.IsFalse(f.Semantics.TryGetTextState(retiredId, out _)); f.Key(Key.Tab); Assert.AreSame(f.Editor, f.Scene.FocusedElement);
        model.Selected = model.Pages[0]; f.Layout(); Assert.AreSame(f.Header(0), f.Scene.FocusedElement);
        f.Key(Key.Tab); Assert.AreEqual("Draft", f.Editor.Text); model.Pages.RemoveAt(0); f.Layout();
        Assert.AreSame(f.Header(f.Tabs.SelectedIndex), f.Scene.FocusedElement); f.Key(Key.Tab); f.Key(Key.W, ModifierKeys.Ctrl);
        Assert.HasCount(1, model.Pages); Assert.IsFalse(f.Header(0).IsSemanticEnabled);
        Assert.IsFalse(f.Scene.FocusedElement?.IsDisposed == true, "Focus must leave the retired editor even when only a disabled page remains.");
    }

    [TestMethod]
    public void InteractiveHeaderContentKeepsItsFallback()
    {
        using var f = new Fixture(new Model()); f.Tabs.HeaderTemplate = new DrawingDataTemplate(_ => new DrawingCheckBox { Content = "Independent" }); f.Layout();
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(f.Header(0)));
    }

    [TestMethod]
    public void DistinctContentTemplatesNeverReceiveThePreviousPageAndEmptyCollectionsStayEmpty()
    {
        var calls = new List<string>();
        using var first = new DrawingTabItem { Header = "Model", Content = new Page("Model content"),
            ContentTemplate = new DrawingDataTemplate(item => { var title = ((Page)item!).Title; calls.Add(title); return new DrawingTextBlock { Text = title }; }) };
        using var second = new DrawingTabItem { Header = "Scalar", Content = "Scalar content",
            ContentTemplate = new DrawingDataTemplate(item => { var text = (string)item!; Assert.IsNotNull(text); calls.Add(text); return new DrawingTextBlock { Text = text }; }) };
        var items = new ObservableCollection<DrawingTabItem> { first, second };
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        var tabs = new DrawingTabControl { ItemsSource = items, Width = 900, Height = 220 }; scene.Content = tabs;
        scene.OnLoaded(); scene.Measure(1280, 840); scene.Arrange(new Rect(0, 0, 1280, 840)); scene.UpdateLayout();
        var panel = tabs.TemplateNameScope!.Get<DrawingContentPresenter>("PART_SelectedContentHost");
        calls.Clear(); tabs.SelectedIndex = 1; Assert.AreEqual("Scalar content", ((DrawingTextBlock)panel.PresentedContent!).Text);
        CollectionAssert.AreEqual(new[] { "Scalar content" }, calls);
        items.Clear(); Assert.IsNull(panel.PresentedContent); Assert.IsNull(tabs.SelectedContentTemplate);
        items.Add(first); Assert.AreEqual("Model content", ((DrawingTextBlock)panel.PresentedContent!).Text);
        Assert.IsFalse(first.IsDisposed); Assert.AreEqual("Model content", calls[^1]);
    }

    private sealed class CustomTabs : DrawingTabControl { }
    private sealed class CustomStrip : DrawingTabStripPresenter { }
    private sealed class Page(string title, bool enabled = true) : BindableObject
    {
        private string _title = title, _text = ""; private bool _enabled = enabled;
        public string Title { get => _title; set => SetProperty(ref _title, value); }
        public string Text { get => _text; set => SetProperty(ref _text, value); }
        public bool Enabled { get => _enabled; set => SetProperty(ref _enabled, value); }
    }
    private sealed class Model : BindableObject
    {
        internal readonly ObservableCollection<Page> Pages = new() { new("Overview"), new("Disabled", false), new("Projects") };
        private Page? _selected; private int _index;
        public Model() => _selected = Pages[0];
        public Page? Selected { get => _selected; set => SetProperty(ref _selected, value); }
        public int Index { get => _index; set => SetProperty(ref _index, value); }
    }
}
