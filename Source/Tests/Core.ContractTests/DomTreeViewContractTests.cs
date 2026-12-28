using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomTreeViewContractTests
{
    private sealed class Node(string label) : BindableObject
    {
        private bool _enabled = true;
        public string Label { get; } = label;
        public bool Enabled { get => _enabled; set => SetProperty(ref _enabled, value); }
        public ObservableCollection<Node> Children { get; } = new();
    }
    private sealed class Model : BindableObject
    {
        private object? _selected;
        public object? Selected { get => _selected; set => SetProperty(ref _selected, value); }
    }
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingTreeView Tree;
        internal readonly Node Root = new("Root");
        internal readonly DrawingSemanticBridge Semantics = new(() => { });
        private readonly IDisposable _styles;
        internal Fixture(DrawingTreeView? tree = null, int itemCount = 2000)
        {
            Root.Children.Add(new("Disabled") { Enabled = false });
            for (var i = 1; i <= itemCount; i++) Root.Children.Add(new("Item " + i));
            Tree = tree ?? new(); Tree.Height = 240; Tree.ItemExtent = 32;
            if (Tree.GetType() != typeof(DrawingTreeView)) Tree.Template = StandardTreeTemplate();
            Tree.ItemsSource = new[] { Root }; Tree.SemanticItemNameSelector = static item => ((Node)item!).Label;
            Tree.ItemEnabledSelector = static item => ((Node)item!).Enabled;
            Tree.ItemTemplate = Headers(); Tree.SetIsExpanded(Root, true);
            Scene.Content = Tree; _styles = AntDesignStyles.Attach(Scene);
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Semantics.SetRoot(Scene); Layout();
        }
        internal static DrawingTreeDataTemplate Headers(bool editor = false) => new(
            item => editor ? new DrawingTextBox() : new DrawingTextBlock { Text = ((Node)item!).Label },
            static item => ((Node)item!).Children, typeof(Node), [nameof(Node.Children)]);
        internal DrawingTreeViewPresenter Presenter => (DrawingTreeViewPresenter)Tree.TemplateNameScope!.Find<IDrawingTreeViewPresenter>("PART_ItemsPresenter")!;
        internal DrawingScrollViewer Scroll => (DrawingScrollViewer)Presenter.Scroll!;
        internal DrawingScrollContentPresenter Part => Scroll.TemplateNameScope!.Get<DrawingScrollContentPresenter>("PART_ContentPresenter");
        internal DrawingTreeViewRow[] Rows => Visuals(Tree).OfType<DrawingTreeViewRow>().ToArray();
        private static IEnumerable<IDrawingElement> Visuals(IDrawingElement element)
        {
            yield return element;
            if (element is IDrawingContainer container)
                foreach (var child in container.Children)
                    if (!child.IsDisposed && ReferenceEquals(child.VisualParent, element))
                        foreach (var descendant in Visuals(child)) yield return descendant;
        }
        internal void Layout() { Scene.Measure(600, 500); Scene.Arrange(new Rect(0, 0, 600, 500)); Scene.UpdateLayout(); }
        internal void Key(Key key) { Scene.OnKeyDown(new(key)); Scene.OnKeyUp(new(key)); Layout(); }
        public void Dispose() { Semantics.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }
    [TestMethod]
    public void CompactTreeRowsAndDisclosureUseTheWholeTouchTarget()
    {
        using var f = new Fixture(itemCount: 8);
        f.Tree.ClearValue(DrawingTreeView.ItemExtentProperty);
        Adaptive.SetViewportWidth(f.Scene, 390);
        f.Layout();

        var root = f.Rows.First(row => row.SemanticItemIndex == 0);
        var disclosure = root.TemplateNameScope!.Get<DrawingToggleButton>("PART_Expand");
        Assert.AreEqual(48d, root.LayoutRect.Height, .001);
        Assert.AreEqual(48d, disclosure.LayoutRect.Height, .001);
        Assert.AreEqual(48d, disclosure.LayoutRect.Width, .001);
        Assert.IsTrue(f.Rows.All(row => Math.Abs(row.LayoutRect.Height - 48d) < .001));
    }

    private static DrawingControlTemplate StandardTreeTemplate() => new(
        _ => new DrawingTreeViewPresenter { Template = MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingListBoxResources.Create(), typeof(DrawingListBox)) },
        context => context.RegisterName("PART_ItemsPresenter", context.Root));

    [TestMethod]
    public void StandardTreeMapsOneOwnerAndPassiveRowsWithAnIncompleteNativeVirtualViewport()
    {
        using var f = new Fixture();
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.Tree));
        Assert.IsFalse(DomNativeControlPolicy.IsSupported(f.Presenter));
        Assert.IsNull(DomNativeControlPolicy.NativeListBoxOwner(f.Scroll));
        Assert.AreSame(f.Tree, DomNativeControlPolicy.NativeTreeScrollOwner(f.Scroll));
        Assert.AreSame(f.Scroll, DomNativeControlPolicy.NativeScrollOwner(f.Part));
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(f.Part, out var complete)); Assert.IsFalse(complete);
        Assert.IsTrue(f.Rows.Length is > 0 and < 25);
        Assert.IsTrue(f.Rows.All(DomNativeControlPolicy.IsSupported));
        var snapshot = f.Semantics.Snapshot(); var treeId = f.Semantics.GetElementId(f.Tree);
        Assert.AreEqual(1, snapshot.Count(node => node.Role == DrawingSemanticRole.Tree));
        Assert.AreEqual(0, snapshot.Count(node => node.Role == DrawingSemanticRole.List));
        Assert.IsTrue(snapshot.Where(node => node.Role == DrawingSemanticRole.TreeItem).All(node => node.SelectionOwnerId == treeId));
        Assert.IsTrue(f.Scroll.SetSemanticScrollPercent(-1, 75)); f.Layout();
        Assert.IsGreaterThan(1400, f.Scroll.Items!.RealizationStart);
        Assert.IsTrue(f.Rows.Length < 25); Assert.IsTrue(f.Rows.All(DomNativeControlPolicy.IsSupported));
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(f.Part, out complete)); Assert.IsFalse(complete);
    }

    [TestMethod]
    public void LongTreeStackTracksExpansionSelectionAndReplacement()
    {
        using var f = new Fixture(itemCount: 34_000);
        var items = f.Scroll.Items!;
        Assert.AreSame(items, DomNativeControlPolicy.NativeStackScrollItems(f.Part, out var presenter, out var tree));
        Assert.AreSame(f.Presenter, presenter);
        Assert.AreSame(f.Tree, tree);
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(f.Part));
        var expandedRevision = f.Tree.SemanticItemsVersion;
        f.Scroll.ScrollTo(1_060_000.25);
        f.Layout();
        Assert.IsTrue(items.TryGetStackScrollState(false, out var state));
        Assert.AreEqual(1_060_000.25, state.Offset);
        Assert.IsGreaterThan(33_000, items.RealizationStart);
        Assert.IsTrue(f.Rows.Length is > 0 and < 25);

        f.Tree.IsReorderEnabled = true;
        Assert.IsNull(DomNativeControlPolicy.NativeStackScrollItems(f.Part, out _, out _));
        f.Tree.IsReorderEnabled = false;
        f.Tree.Focus();
        f.Key(Key.End);
        var last = f.Root.Children[^1];
        Assert.AreSame(last, f.Tree.SelectedItem);
        Assert.AreEqual(f.Scroll.ScrollableExtent, f.Scroll.VerticalOffset);
        Assert.IsTrue(f.Rows.Any(row => ReferenceEquals(row.Row?.Item, last) && row.SemanticIsSelected));

        f.Tree.SetIsExpanded(f.Root, false);
        f.Layout();
        Assert.IsGreaterThan(expandedRevision, f.Tree.SemanticItemsVersion);
        Assert.IsNull(DomNativeControlPolicy.NativeStackScrollItems(f.Part, out _, out _));
        Assert.AreEqual(0, f.Scroll.VerticalOffset);
        Assert.AreSame(last, f.Tree.SelectedItem);
        Assert.AreEqual(1, f.Tree.VisibleItemCount);

        f.Tree.SetIsExpanded(f.Root, true);
        f.Layout();
        f.Tree.SelectedItem = f.Root.Children[^2];
        f.Layout();
        Assert.IsTrue(f.Scroll.VerticalOffset > 1_000_000);
        Assert.AreSame(items, DomNativeControlPolicy.NativeStackScrollItems(f.Part, out _, out _));

        var replacement = new Node("Replacement");
        for (var i = 0; i < 30; i++) replacement.Children.Add(new("Short " + i));
        f.Tree.SetIsExpanded(replacement, true);
        f.Tree.ItemsSource = new[] { replacement };
        f.Layout();
        Assert.IsNull(DomNativeControlPolicy.NativeStackScrollItems(f.Part, out _, out _));
        Assert.AreSame(f.Scroll, DomNativeControlPolicy.NativeScrollOwner(f.Part));
        Assert.AreEqual(31, f.Tree.VisibleItemCount);
        Assert.IsNull(f.Tree.SelectedItem);
    }

    [TestMethod]
    public void BindingAndTreeKeysSkipDisabledNodesPreserveCollapsedSelectionAndRevealVirtualRows()
    {
        using var f = new Fixture(); var model = new Model { Selected = f.Root };
        f.Tree.SetBinding(DrawingTreeView.SelectedItemProperty, new TypedBinding<Model, object?>(model,
            static m => m.Selected, nameof(Model.Selected), BindingMode.TwoWay, static (m, item) => m.Selected = item));
        f.Tree.Focus(); f.Key(Key.Right); Assert.AreSame(f.Root.Children[1], model.Selected);
        f.Key(Key.Down); Assert.AreSame(f.Root.Children[2], model.Selected);
        f.Key(Key.Left); Assert.AreSame(f.Root, model.Selected);
        f.Key(Key.Left); Assert.IsFalse(f.Tree.GetIsExpanded(f.Root));
        model.Selected = f.Root.Children[^1];
        Assert.IsTrue(f.Tree.IsItemSelected(model.Selected)); Assert.AreEqual(1, f.Tree.SemanticSelectedIndexes.Count);
        f.Tree.SetIsExpanded(f.Root, true); f.Layout();
        Assert.AreSame(model.Selected, f.Tree.SelectedItem);
        model.Selected = f.Root.Children[^2]; f.Layout();
        Assert.IsGreaterThan(1900, f.Scroll.Items!.RealizationStart); Assert.IsTrue(f.Rows.Length < 25);
        f.Key(Key.Home); Assert.AreSame(f.Root, model.Selected);
        f.Key(Key.End); Assert.AreSame(f.Root.Children[^1], model.Selected);
    }

    [TestMethod]
    public void DisabledAncestorAndModelNotificationsGuardPointerAndSemanticSelectionAndExpansion()
    {
        using var f = new Fixture();
        var first = f.Rows.First(row => row.SemanticItemIndex == 1);
        Assert.IsFalse(first.IsInputEnabled); Assert.IsFalse(first.InvokeSemantic());
        Assert.AreEqual(.35, first.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter").Opacity, .001);
        f.Tree.SelectedItem = f.Root;
        f.Root.Enabled = false; f.Layout();
        Assert.IsTrue(f.Rows.All(row => !row.IsInputEnabled && !row.IsSemanticEnabled));
        Assert.IsTrue(f.Rows.All(row => !row.SelectSemantic(true) && !row.SetSemanticExpanded(true)));
        f.Root.Enabled = true; f.Layout(); f.Tree.Focus(); f.Key(Key.Right);
        Assert.AreSame(f.Root.Children[1], f.Tree.SelectedItem);
        Assert.AreEqual(1d, f.Rows.First(row => ReferenceEquals(row.Row?.Item, f.Root.Children[1]))
            .TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter").Opacity, .001);
        f.Root.Children[1].Enabled = false; f.Layout(); f.Tree.Focus(); f.Key(Key.Down);
        Assert.AreSame(f.Root.Children[2], f.Tree.SelectedItem);
        f.Tree.IsEnabled = false; Assert.IsFalse(f.Tree.InvokeSemantic());
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.Tree)); Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(f.Part));
    }

    [TestMethod]
    public void InteractiveHeadersHaveNativePeersWhileUnknownOwnersAndReorderingKeepTheirScrollContract()
    {
        using var f = new Fixture();
        f.Tree.IsReorderEnabled = true; Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(f.Part));
        f.Tree.IsReorderEnabled = false; f.Tree.ItemTemplate = Fixture.Headers(editor: true); f.Layout();
        Assert.IsTrue(f.Rows.All(DomNativeControlPolicy.IsSupported));
        foreach (var row in f.Rows)
        {
            Assert.AreSame(f.Tree, DomNativeControlPolicy.NativeStandaloneSelectionRow(row, out var interactive));
            Assert.IsTrue(interactive);
        }
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(f.Part));
        using var custom = new Fixture(new CustomTree()); Assert.IsFalse(DomNativeControlPolicy.IsSupported(custom.Tree));
        Assert.IsNull(DomNativeControlPolicy.NativeTreeScrollOwner(custom.Scroll));
    }

    [TestMethod]
    public void TemplateAndSourceReplacementRetireOldRowsViewportsAndLogicalProviderIds()
    {
        using var f = new Fixture(); var old = f.Rows.First(); var oldPart = f.Part;
        var oldId = f.Semantics.GetElementId(old);
        f.Tree.Template = StandardTreeTemplate(); f.Layout();
        Assert.IsTrue(old.IsDisposed); Assert.IsFalse(DomNativeControlPolicy.IsSupported(old));
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(oldPart));
        Assert.IsTrue(f.Rows.All(DomNativeControlPolicy.IsSupported));
        f.Tree.ItemsSource = Array.Empty<Node>(); f.Layout();
        Assert.IsFalse(f.Semantics.Invoke(oldId)); Assert.AreEqual(0, f.Tree.SemanticItemCount); Assert.AreEqual(0, f.Rows.Length);
    }
    private sealed class CustomTree : DrawingTreeView { }
}
