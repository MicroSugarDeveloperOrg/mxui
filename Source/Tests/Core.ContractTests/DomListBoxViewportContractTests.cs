using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Wasm.Rendering.Dom;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DomListBoxViewportContractTests
{
    private sealed class Fixture : IDisposable
    {
        internal readonly DrawingScene Scene = new(null);
        internal readonly DrawingListBox List;
        private readonly IDisposable _styles;
        internal Fixture(bool twoPart = false, DrawingListBox? list = null)
        {
            List = list ?? new DrawingListBox();
            List.ItemsSource = Enumerable.Range(0, 2000).Select(i => "Item " + i).ToArray();
            List.Height = 160; List.ItemExtent = 32;
            if (twoPart) List.Template = TwoPart();
            Scene.Children.Add(List); _styles = AntDesignStyles.Attach(Scene); Layout();
            Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty);
        }
        internal DrawingScrollViewer Viewport => (DrawingScrollViewer)List.Scroll!;
        internal DrawingScrollContentPresenter Part => Viewport.TemplateNameScope!.Get<DrawingScrollContentPresenter>("PART_ContentPresenter");
        internal void Layout()
        { Scene.Measure(300, 400); Scene.Arrange(new Rect(0, 0, 300, 400)); List.Measure(300, 160); List.Arrange(new Rect(0, 0, 300, 160)); Scene.UpdateLayout(); }
        public void Dispose() { _styles.Dispose(); Scene.Dispose(); }
    }
    private static DrawingControlTemplate TwoPart() => new(_ => new DrawingScrollViewer { Content = new DrawingItemsPresenter() }, c =>
    {
        c.RegisterName("PART_ScrollViewer", c.Root);
        c.RegisterName("PART_ItemsPresenter", ((DrawingScrollViewer)c.Root).Content!);
    });

    [TestMethod, DataRow(false), DataRow(true)]
    public void StandardTemplateShapesOwnARealVerticalViewportWithoutClaimingCompleteVirtualContent(bool twoPart)
    {
        using var f = new Fixture(twoPart);
        Assert.AreSame(f.List, DomNativeControlPolicy.NativeListBoxOwner(f.Viewport),
            "Viewport=" + f.Viewport.GetType().Name + " template=" + f.Viewport.TemplatedParent?.GetType().Name +
            " visual=" + f.Viewport.VisualParent?.GetType().Name + " logical=" + f.Viewport.LogicalParent?.GetType().Name +
            " enabled=" + f.List.IsInputEnabled + " visible=" + f.List.IsVisible + " disposed=" + f.List.IsDisposed +
            " items=" + f.Viewport.Items?.GetType().Name + " scrollsame=" + ReferenceEquals(f.List.Scroll, f.Viewport));
        Assert.AreSame(f.Viewport, DomNativeControlPolicy.NativeScrollOwner(f.Part));
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(f.Part, out var complete), Describe(f.Part, f.List));
        Assert.IsFalse(complete);
        Assert.IsTrue(f.Viewport.Items!.ItemContainers.Count is > 0 and <= 12);
        Assert.IsTrue(f.Viewport.SetSemanticScrollPercent(-1, 50)); f.Layout();
        Assert.IsGreaterThan(990, f.Viewport.Items.RealizationStart);
        Assert.IsLessThan(12, f.Viewport.Items.ItemContainers.Count);
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(f.Part, out complete)); Assert.IsFalse(complete);
    }

    [TestMethod]
    public void ListViewportCanNestInsideDrawingContentWithoutPromotingTheOuterInputRoute()
    {
        using var f = new Fixture(); f.Scene.Children.Remove(f.List);
        var content = new UnknownPage { Height = 1000 }; content.Children.Add(f.List);
        using var outer = new DrawingScrollViewer { Content = content };
        f.Scene.Children.Add(outer); f.Scene.Measure(300, 400); f.Scene.Arrange(new Rect(0, 0, 300, 400));
        var outerPart = outer.TemplateNameScope!.Get<DrawingScrollContentPresenter>("PART_ContentPresenter");
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(outerPart));
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(f.Part, out var complete)); Assert.IsFalse(complete);
        outer.IsHitTestVisible = false; Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(f.Part));
    }

    [TestMethod]
    public void BrowserScrollThenSharedPointerSelectionUsesTheNewRealizationAndWritesBackTheViewModel()
    {
        using var f = new Fixture(); var model = new SelectionModel();
        f.List.SetBinding(DrawingListBox.SelectedIndexProperty, new TypedBinding<SelectionModel, int>(model,
            static m => m.Selected, nameof(SelectionModel.Selected), BindingMode.TwoWay, static (m, v) => m.Selected = v));
        Assert.IsTrue(f.Viewport.SetSemanticScrollPercent(-1, 50)); f.Layout();
        var visible = f.Viewport.Items!.ItemContainers.OfType<DrawingListBoxItem>()
            .Select(row => (Row: row, Bounds: DrawingVisualGeometry.GetBounds(f.Scene, row)))
            .First(value => value.Bounds is { Width: > 20, Height: > 10 });
        var row = visible.Row; var bounds = visible.Bounds!.Value;
        var offsetBeforePolicy = f.Viewport.VerticalOffset;
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(f.List));
        Assert.IsTrue(DomNativeControlPolicy.IsSupported(row));
        Assert.AreEqual(offsetBeforePolicy, f.Viewport.VerticalOffset);
        var hitIndex = row.ItemIndex;
        var point = new Point(bounds.X + 20, bounds.Y + bounds.Height / 2);
        f.Scene.OnPointerPressed(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse)
            { X = point.X, Y = point.Y, PointerId = 1, Button = MouseButton.Left });
        f.Scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse)
            { X = point.X, Y = point.Y, PointerId = 1, Button = MouseButton.Left });
        Assert.AreEqual(hitIndex, f.List.SelectedIndex); Assert.AreEqual(hitIndex, model.Selected);
        Assert.AreSame(f.List, f.Scene.FocusedElement);
        model.Selected = 1999; f.List.ScrollIntoView(1999); f.Layout();
        Assert.AreEqual(1999, f.List.SelectedIndex);
        Assert.IsTrue(f.Viewport.Items.ItemContainers.OfType<DrawingListBoxItem>().Any(r => r.ItemIndex == 1999 && r.IsSelected));
        Assert.IsLessThan(12, f.Viewport.Items.ItemContainers.Count);
    }

    [TestMethod]
    public void KeyboardSelectionModifiersDisabledRowsAndRevealShareTheExistingSelector()
    {
        using var f = new Fixture(); f.List.SelectionMode = SelectionMode.Multiple;
        f.List.ItemEnabledSelector = value => value as string != "Item 2";
        Assert.IsTrue(f.List.Focus());
        void KeyDown(Key key, ModifierKeys modifiers = ModifierKeys.None)
        { var e = new KeyEventArgs(key, modifiers); f.Scene.OnKeyDown(e); Assert.IsTrue(e.Handled); }
        KeyDown(Key.Home); KeyDown(Key.Down); KeyDown(Key.Down); Assert.AreEqual(3, f.List.SelectedIndex);
        KeyDown(Key.Down, ModifierKeys.Shift); CollectionAssert.AreEqual(new[] { 3, 4 }, f.List.SelectedIndexes.ToArray());
        KeyDown(Key.Down, ModifierKeys.Ctrl); CollectionAssert.AreEqual(new[] { 3, 4 }, f.List.SelectedIndexes.ToArray());
        KeyDown(Key.Space, ModifierKeys.Ctrl); CollectionAssert.AreEqual(new[] { 3, 4, 5 }, f.List.SelectedIndexes.ToArray());
        KeyDown(Key.End); Assert.AreEqual(1999, f.List.SelectedIndex); f.Layout();
        Assert.AreEqual(f.Viewport.ScrollableExtent, f.Viewport.VerticalOffset, .001);
        Assert.IsTrue(f.Viewport.Items!.ItemContainers.OfType<DrawingListBoxItem>().Any(r => r.ItemIndex == 1999));
        KeyDown(Key.PageUp); Assert.IsLessThan(1999, f.List.SelectedIndex);
        KeyDown(Key.Home); Assert.AreEqual(0, f.List.SelectedIndex); Assert.AreEqual(0d, f.Viewport.VerticalOffset);
        Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(f.Part));
    }

    [TestMethod]
    public void SourceMutationTemplateReplacementAndRetirementNeverKeepAnOldScrollLease()
    {
        using var f = new Fixture(); var source = new ObservableCollection<string>(Enumerable.Range(0, 2000).Select(i => "Row " + i));
        f.List.ItemsSource = source; f.List.SelectedIndex = 1000; f.List.ScrollIntoView(1000); f.Layout();
        source.Insert(0, "Inserted"); Assert.AreEqual(1001, f.List.SelectedIndex); f.Layout();
        var oldViewport = f.Viewport; var oldPart = f.Part;
        using var semantics = new DrawingSemanticBridge(() => { }); semantics.SetRoot(f.Scene);
        var oldId = semantics.GetElementId(oldViewport); Assert.IsGreaterThan(0, oldId);
        f.List.Template = TwoPart(); f.Layout(); f.List.ScrollIntoView(1001); f.Layout();
        Assert.IsTrue(oldViewport.IsDisposed); Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(oldPart));
        Assert.IsFalse(semantics.SetScrollPercent(oldId, -1, 100));
        Assert.AreEqual(1001, f.List.SelectedIndex); Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(f.Part));
        source.Clear(); f.Layout(); Assert.AreEqual(-1, f.List.SelectedIndex);
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(f.Part));
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void VirtualEditorRetirementRestoresTheListAndKeepsTheSelection(bool twoPart)
    {
        using var f = new Fixture(twoPart);
        f.List.ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBox());
        f.List.SelectedIndex = 0;
        f.Layout();
        var row = (DrawingListBoxItem)f.List.GetSemanticItem(0)!;
        var presenter = row.TemplateNameScope!.Get<DrawingContentPresenter>("PART_ContentPresenter");
        var editor = (DrawingTextBox)presenter.Children[0];
        Assert.AreSame(f.List, DomNativeControlPolicy.NativeStandaloneSelectionRow(row, out var interactive));
        Assert.IsTrue(interactive);
        Assert.IsTrue(editor.Focus());
        Assert.AreSame(editor, f.Scene.FocusedElement);

        f.List.ScrollIntoView(1000);
        f.Layout();
        Assert.AreSame(f.List, f.Scene.FocusedElement);
        Assert.AreEqual(0, f.List.SelectedIndex);
        Assert.IsFalse(ReferenceEquals(editor.VisualRoot, f.Scene));
        Assert.IsTrue(f.Viewport.VerticalOffset > 10000);
    }

    [TestMethod]
    public void EditorsInteractiveRowsCustomSelectorsAndUnsupportedGeometryRetainDrawingInput()
    {
        using var f = new Fixture();
        f.List.ItemTemplate = new DrawingDataTemplate(_ => new DrawingTextBox()); f.Layout();
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(f.Part));
        f.List.ItemTemplate = new DrawingDataTemplate(_ => new DrawingSlider()); f.Layout();
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(f.Part));
        f.List.ItemTemplate = null; f.Layout(); Assert.IsTrue(DomNativeControlPolicy.NativeScrollOwnsInput(f.Part));
        f.List.IsEnabled = false; Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(f.Part));
        f.List.IsEnabled = true; f.Viewport.VerticalSnapPointsType = SnapPointsType.Mandatory;
        Assert.AreSame(f.Viewport, DomNativeControlPolicy.NativeScrollOwner(f.Part));
        Assert.IsFalse(DomNativeControlPolicy.NativeScrollOwnsInput(f.Part));
        f.Viewport.VerticalSnapPointsType = SnapPointsType.None;
        f.List.ItemsSource = Enumerable.Range(0, 40000).ToArray(); f.Layout();
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(f.Part));
        using var custom = new Fixture(list: new CustomList { Template = MicroSugar.Mxui.Tests.ThemeParts.Template(DrawingListBoxResources.Create(), typeof(DrawingListBox)) });
        Assert.IsNull(DomNativeControlPolicy.NativeScrollOwner(custom.Part));
    }

    private sealed class UnknownPage : DrawingStack { }
    private static string Describe(IDrawingElement element, DrawingListBox list)
    {
        var state = element.GetType().Name + " parent=" + element.TemplatedParent?.GetType().Name +
            " role=" + (element as IDrawingSemanticElement)?.SemanticRole +
            " selection=" + ReferenceEquals((element as IDrawingSemanticSelectionItemElement)?.SemanticSelectionOwner, list);
        return state + (element is IDrawingContainer c ? "\n" + string.Join("\n", c.Children.Where(e => e.IsVisible && !e.IsDisposed).Select(e => Describe(e, list))) : "");
    }
    private sealed class CustomList : DrawingListBox { }
    private sealed class SelectionModel : BindableObject
    { private int _selected = -1; public int Selected { get => _selected; set => SetProperty(ref _selected, value); } }
}
