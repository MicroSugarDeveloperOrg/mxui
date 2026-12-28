using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDataGridColumnDropTemplateContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private static DrawingDataGridColumnDropIndicator Ink(Mounted m) => m.Part.Children.OfType<DrawingDataGridColumnDropIndicator>().Single();
    private static DrawingDataGridColumnHeader Header(Mounted m, int index = 0) =>
        DrawingTemplatedControl.EnumerateGeneratedTree(m.Part).OfType<DrawingDataGridColumnHeader>().First(h => h.SemanticColumnIndex == index);
    private static void Preview(Mounted m, double x = 350, int index = 0) =>
        m.Part.PreviewColumnDrop(m.Grid.Columns[index], Header(m, index), new Point(x, 12), presenterCoordinates: true);
    private static IDrawingTemplate Skin(double width, bool nested = false) => new DrawingControlTemplate(_ =>
    {
        var root = new DrawingBorder { Width = width, Background = Brushes.Red };
        if (nested) root.Child = new DrawingButton { Content = "cap", Focusable = true };
        return root;
    }, context => context.Bind((DrawingBorder)context.Root, DrawingElement.IsVisibleProperty, DrawingDataGridColumnDropIndicator.IsActiveProperty));

    [TestMethod]
    public void DefaultThemeOwnsInkAndTracksGridForegroundWithoutAffectingViewport()
    {
        using var m = new Mounted(new[] { new Row() }, 3); var ink = Ink(m);
        Assert.IsFalse(ink.IsActive); Assert.AreSame(m.Grid, ink.OwnerGrid);
        m.Grid.Foreground = Brushes.Blue; Preview(m);
        var root = (DrawingBorder)ink.TemplateRoot!;
        Assert.IsTrue(root.IsVisible); Assert.AreEqual(2d, root.LayoutRect.Width);
        Assert.AreEqual(Brushes.Blue, root.Background); Assert.AreEqual(Size.Zero, ink.DesiredSize);
        Assert.AreEqual(2, ink.TargetColumnIndex);
        m.Grid.Foreground = Brushes.Green; Assert.AreEqual(Brushes.Green, root.Background);
        root.Width = 9; root.Background = Brushes.Yellow; Preview(m, 999);
        Assert.AreEqual(9d, root.LayoutRect.Width); Assert.AreEqual(Brushes.Yellow, root.Background);
        Assert.IsTrue(root.LayoutRect.Right <= ink.LayoutRect.Width);
        m.Part.CancelColumnDrop(); Assert.IsFalse(ink.IsActive); Assert.IsFalse(root.IsVisible);
        Assert.AreEqual(-1, ink.TargetColumnIndex); Assert.AreEqual(9d, root.Width);
    }

    [TestMethod]
    public void HotReplacementRetiresOldChromeAndMissingTemplateStillReorders()
    {
        using var m = new Mounted(new[] { new Row() }, 3); var ink = Ink(m); var column = m.Grid.Columns[0];
        ink.Template = Skin(7); Preview(m); var retired = ink.TemplateRoot!;
        ink.Template = Skin(13, nested: true); Preview(m);
        Assert.IsTrue(retired.IsDisposed); Assert.IsTrue(ink.IsActive);
        Assert.AreEqual(13d, ink.TemplateRoot!.LayoutRect.Width);
        Assert.IsInstanceOfType<DrawingButton>(((DrawingBorder)ink.TemplateRoot).Child);
        ink.Template = null; Preview(m);
        Assert.IsNull(ink.TemplateRoot); Assert.IsTrue(ink.IsActive);
        m.Part.CompleteColumnDrop(column);
        Assert.AreSame(column, m.Grid.Columns[2]); Assert.IsFalse(ink.IsActive);
        Assert.AreEqual(0, m.Grid.SortDescriptions.Count);
    }

    [TestMethod]
    public void DecorativeTemplateCannotInterceptHeaderDragOrTakeFocus()
    {
        using var m = new Mounted(new[] { new Row() }, 3); var ink = Ink(m);
        ink.Template = Skin(20, nested: true); ink.IsHitTestVisible = true; ink.Focusable = true;
        Assert.IsFalse(ink.IsHitTestVisible); Assert.IsFalse(ink.Focusable);
        var header = Header(m); var column = m.Grid.Columns[0];
        var bounds = DrawingSemanticTree.GetBounds(m.Scene, header)!.Value;
        var start = new Point(bounds.X + 20, bounds.Y + 12);
        m.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = start.X, Y = start.Y, PointerId = 86, Button = MouseButton.Left });
        m.Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = start.X + 330, Y = start.Y, PointerId = 86, Button = MouseButton.Left });
        Assert.IsTrue(header.IsPointerDragging); Assert.IsTrue(ink.IsActive);
        m.Scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse) { X = start.X + 330, Y = start.Y, PointerId = 86, Button = MouseButton.Left });
        Assert.AreSame(column, m.Grid.Columns[2]); Assert.AreEqual(0, m.Scene.CaptureCount);
        Assert.IsFalse(ink.IsActive); Assert.IsFalse(header.IsPointerDragging);
        Assert.IsFalse(ReferenceEquals(m.Scene.FocusedElement, ((DrawingBorder)ink.TemplateRoot!).Child));
        Assert.AreEqual(0, m.Grid.SortDescriptions.Count);
    }

    [TestMethod]
    public void FrozenAndScrolledInsertionGeometryUsesSkinThicknessInBothDirections()
    {
        foreach (var rtl in new[] { false, true })
        {
            using var m = new Mounted(new[] { new Row() }, 12);
            m.Grid.FlowDirection = rtl ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight;
            m.Grid.FrozenColumnCount = 2; m.Grid.UpdateLayout(); m.Part.ScrollTo(180, 0);
            var ink = Ink(m); ink.Template = Skin(11);
            foreach (var logicalX in new[] { 40d, 230d, 280d, 410d })
            {
                Preview(m, rtl ? m.Part.LayoutRect.Width - logicalX : logicalX);
                var root = ink.TemplateRoot!;
                Assert.AreEqual(11d, root.LayoutRect.Width);
                Assert.IsTrue(root.LayoutRect.X >= 0 && root.LayoutRect.Right <= ink.LayoutRect.Width);
                var logicalLeft = Math.Clamp(ink.Position, 0, ink.LayoutRect.Width - 11);
                Assert.AreEqual(rtl ? ink.LayoutRect.Width - 11 - logicalLeft : logicalLeft, root.LayoutRect.X, .001);
                Assert.IsTrue(ink.TargetColumnIndex >= 0 && ink.TargetColumnIndex < m.Grid.Columns.Count);
            }
            m.Part.CancelColumnDrop(); Assert.IsFalse(ink.IsActive);
        }
    }

    [TestMethod]
    public void DetachingPresenterClearsBorrowedOwnerAndActiveStateBeforeReuse()
    {
        using var m = new Mounted(new[] { new Row() }, 3); var ink = Ink(m);
        Preview(m); m.Part.Detach();
        Assert.IsFalse(ink.IsActive); Assert.IsNull(ink.OwnerGrid);
        using var next = new DrawingDataGrid(); m.Part.Attach(next);
        Assert.AreSame(next, ink.OwnerGrid); Assert.IsFalse(ink.IsActive);
        m.Part.Dispose(); Assert.IsTrue(ink.IsDisposed); Assert.IsNull(ink.OwnerGrid);
    }

    [TestMethod]
    [DataRow(nameof(DrawingDataGridColumnDropIndicator.TargetColumnIndex))]
    [DataRow(nameof(DrawingDataGridColumnDropIndicator.Position))]
    [DataRow(nameof(DrawingDataGridColumnDropIndicator.IsActive))]
    public void StateObserversCanCancelWithoutResurrectingThePreview(string property)
    {
        using var m = new Mounted(new[] { new Row() }, 3); var ink = Ink(m);
        ink.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == property && ink.TargetColumnIndex >= 0) m.Part.CancelColumnDrop();
        };
        Preview(m);
        Assert.IsFalse(ink.IsActive); Assert.AreEqual(-1, ink.TargetColumnIndex); Assert.AreEqual(0d, ink.Position);
        var column = m.Grid.Columns[0]; m.Part.CompleteColumnDrop(column); Assert.AreSame(column, m.Grid.Columns[0]);
    }

    [TestMethod]
    public void LostFocusCancelsPointerDragAndDecorativeDescendantsCannotReceiveSceneFocus()
    {
        using var m = new Mounted(new[] { new Row() }, 3); var ink = Ink(m); ink.Template = Skin(15, nested: true);
        var header = Header(m); var column = m.Grid.Columns[0];
        var bounds = DrawingSemanticTree.GetBounds(m.Scene, header)!.Value;
        m.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = bounds.X + 20, Y = bounds.Y + 12, PointerId = 87, Button = MouseButton.Left });
        m.Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = bounds.X + 350, Y = bounds.Y + 12, PointerId = 87, Button = MouseButton.Left });
        Assert.IsTrue(ink.IsActive);
        var child = (DrawingButton)((DrawingBorder)ink.TemplateRoot!).Child!;
        child.Focus(); Assert.AreNotSame(child, m.Scene.FocusedElement);
        m.Scene.OnLostFocus(EventArgs.Empty);
        Assert.IsFalse(ink.IsActive); Assert.IsFalse(header.IsPointerDragging); Assert.AreEqual(0, m.Scene.CaptureCount);
        Assert.AreSame(column, m.Grid.Columns[0]);
    }

    [TestCategory("Performance")]
    [TestMethod]
    public void RepeatedPreviewsAndTemplateChangesRemainViewportBounded()
    {
        using var m = new Mounted(Enumerable.Range(0, 10_000).Select(_ => new Row()).ToArray(), 20);
        m.Grid.Width = 1000; m.Grid.Height = 600; m.Grid.Measure(1000, 600); m.Grid.Arrange(new Rect(0, 0, 1000, 600));
        var ink = Ink(m); var header = Header(m); var column = m.Grid.Columns[0];
        var rows = m.Grid.RealizedRowCount; var cells = m.Grid.RealizedCellCount;
        var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        for (var i = 0; i < 1000; i++)
        {
            if (i % 20 == 0) ink.Template = Skin(3 + i % 17, nested: i % 40 == 0);
            m.Part.PreviewColumnDrop(column, header, new Point(300 + i % 200, 12), presenterCoordinates: true);
        }
        m.Part.CancelColumnDrop(); watch.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        TestContext.WriteLine($"10,000 rows/20 columns; 1000 previews, 50 template replacements; 1000x600 DIP: {watch.Elapsed.TotalMilliseconds:F2} ms, {allocated} B; realized {rows} rows/{cells} cells.");
        Assert.IsTrue(watch.Elapsed.TotalSeconds < 5); Assert.IsTrue(allocated < 64 * 1024 * 1024);
        Assert.AreEqual(rows, m.Grid.RealizedRowCount); Assert.AreEqual(cells, m.Grid.RealizedCellCount);
        Assert.IsTrue(rows < 30 && cells < 300); Assert.IsFalse(ink.IsActive);
    }
}
