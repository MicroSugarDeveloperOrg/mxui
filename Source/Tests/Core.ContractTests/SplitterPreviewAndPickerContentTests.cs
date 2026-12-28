using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class SplitterPreviewAndPickerContentTests
{
    private static (DrawingScene Scene, DrawingGrid Grid, DrawingGridSplitter Splitter) Columns()
    {
        var scene = new DrawingScene(null); AntDesignStyles.Attach(scene);
        var grid = new DrawingGrid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Pixels(6) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1) });
        var splitter = new DrawingGridSplitter { Width = 6, ShowsPreview = true };
        DrawingGrid.SetColumn(splitter, 1); grid.Children.Add(new DrawingBorder()); grid.Children.Add(splitter);
        scene.Children.Add(grid); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.Measure(400, 200); scene.Arrange(new Rect(0, 0, 400, 200));
        grid.Arrange(new Rect(0, 0, 306, 100)); scene.UpdateLayout();
        return (scene, grid, splitter);
    }
    private static double Width(DrawingGrid grid, int column) => grid.GetArrangedTracks(Orientation.Horizontal)[column].Width;
    private static void Pointer(DrawingElement target, DrawingRoutedEvent<DrawingRoutedPointerEventArgs> routed, PointerPhase phase, double x)
        => DrawingInputRoutedEvents.RaisePointer(target, routed, new PointerEventArgs(phase, PointerDeviceType.Mouse) { X = x, Y = 10, PointerId = 1, Button = MouseButton.Left });

    [TestMethod]
    public void ShowsPreviewMovesOnlyThePreviewUntilRelease()
    {
        var (scene, grid, splitter) = Columns(); using var _ = scene;
        var preview = DrawingTemplatedControl.EnumerateGeneratedTree(splitter).OfType<DrawingGridSplitterPreview>().Single();
        Pointer(splitter, DrawingInputRoutedEvents.PointerPressed, PointerPhase.Pressed, 3);
        Pointer(splitter, DrawingInputRoutedEvents.PointerMoved, PointerPhase.Moved, 43); grid.UpdateLayout();
        Assert.IsTrue(splitter.IsPreviewing); CollectionAssert.Contains(splitter.StyleStates.ToArray(), "previewing");
        Assert.AreEqual(40d, splitter.PreviewOffset, 0.5);
        Assert.AreEqual(150d, Width(grid, 0), 0.5, "The tracks do not move while previewing.");
        Assert.IsTrue(preview.IsVisible, "The theme shows the preview.");
        Assert.AreEqual(40d, DrawingRendering(preview), 0.5, "The preview follows PreviewOffset.");
        Pointer(splitter, DrawingInputRoutedEvents.PointerReleased, PointerPhase.Released, 43); grid.UpdateLayout();
        Assert.AreEqual(190d, Width(grid, 0), 0.5, "Release applies the previewed size.");
        Assert.IsFalse(splitter.IsPreviewing); Assert.AreEqual(0d, splitter.PreviewOffset);
    }

    [TestMethod]
    public void CancelledPreviewLeavesTheTracks()
    {
        var (scene, grid, splitter) = Columns(); using var _ = scene;
        Pointer(splitter, DrawingInputRoutedEvents.PointerPressed, PointerPhase.Pressed, 3);
        Pointer(splitter, DrawingInputRoutedEvents.PointerMoved, PointerPhase.Moved, 43);
        splitter.CancelDrag(); grid.UpdateLayout();
        Assert.AreEqual(150d, Width(grid, 0), 0.5); Assert.IsFalse(splitter.IsPreviewing);
    }

    private static double DrawingRendering(DrawingElement element) => DrawingPresentation.GetTransform(element).OffsetX;

    [TestMethod]
    public void ColorPickerContentReplacesTheDefaultPreview()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        var picker = new DrawingColorPicker(); scene.Children.Add(picker); scene.OnLoaded(); scene.Measure(400, 200); scene.Arrange(new Rect(0, 0, 400, 200)); scene.UpdateLayout();
        var custom = picker.TemplateNameScope!.Get<DrawingContentPresenter>("PART_CustomContent");
        var defaults = picker.TemplateNameScope!.Get<DrawingStack>("PART_DefaultContent");
        Assert.IsFalse(custom.IsVisible); Assert.IsTrue(defaults.IsVisible);
        var label = new DrawingTextBlock { Text = "Brand" };
        picker.Content = label; scene.UpdateLayout();
        CollectionAssert.Contains(picker.StyleStates.ToArray(), "has-content");
        Assert.IsTrue(custom.IsVisible); Assert.IsFalse(defaults.IsVisible);
        Assert.AreSame(picker, label.LogicalParent, "Element content is owned by the picker.");
        picker.Content = null; scene.UpdateLayout();
        Assert.IsTrue(defaults.IsVisible); Assert.IsNull(label.LogicalParent);
    }
}
