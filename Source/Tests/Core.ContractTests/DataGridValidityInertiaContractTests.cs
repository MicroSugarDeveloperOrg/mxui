using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DataGridValidityInertiaContractTests
{
    [TestMethod]
    public void InvalidEditMarksGridRowAndCellInvalidUntilCancelled()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A", Amount = 1 } }, 2); var grid = mounted.Grid;
        Assert.IsTrue(grid.IsValid);
        grid.SelectedIndex = 0; grid.CurrentColumnIndex = 1; Assert.IsTrue(grid.BeginEdit());
        var cell = (DrawingDataGridCell)mounted.Part.FindCell(0, 1)!; ((DrawingTextBox)cell.Content!).Text = "not a number";
        var row = mounted.Part.RealizedRows.First(r => r.ItemIndex == 0);
        Assert.IsFalse(grid.CommitEdit(), "A parse failure keeps the edit open.");
        Assert.IsFalse(grid.IsValid, "grid"); Assert.IsFalse(cell.IsValid, "cell"); Assert.IsFalse(row.IsValid, "row");
        grid.CancelEdit();
        Assert.IsTrue(grid.IsValid); Assert.IsTrue(cell.IsValid); Assert.IsTrue(row.IsValid);
    }

    [TestMethod]
    public void TouchFlingContinuesWithInertiaUnlessDisabled()
    {
        foreach (var enabled in new[] { true, false })
        {
            using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
            using var grid = new DrawingDataGrid { Height = 360, IsScrollInertiaEnabled = enabled };
            grid.Columns.Add(new DrawingDataGridTextColumn { Header = "ID", Width = GridLength.Pixels(140), Binding = new DrawingDataGridValueAccessor<int, string>(value => value.ToString()) });
            grid.ItemsSource = Enumerable.Range(0, 20000).ToArray();
            scene.Content = grid; scene.OnLoaded();
            scene.Measure(400, 700); scene.Arrange(new Rect(0, 0, 400, 700)); scene.UpdateLayout(); scene.OnGotFocus(EventArgs.Empty);
            var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
            const double x = 60, y = 300;
            scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = x, Y = y, PointerId = 1, Timestamp = 1000 });
            for (var i = 1; i <= 5; i++) scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Touch) { X = x, Y = y - i * 20, PointerId = 1, Timestamp = 1000 + i * 16 });
            scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Touch) { X = x, Y = y - 100, PointerId = 1, Timestamp = 1000 + 5 * 16 + 4 });
            var released = part.VerticalOffset;
            Assert.IsTrue(released > 0);
            Assert.AreEqual(enabled, part.IsTouchInertiaActive);
            scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(100));
            if (enabled) Assert.IsTrue(part.VerticalOffset > released, $"Inertia keeps scrolling: {released} -> {part.VerticalOffset}.");
            else Assert.AreEqual(released, part.VerticalOffset);
            scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = x, Y = y, PointerId = 2, Timestamp = 2000 });
            Assert.IsFalse(part.IsTouchInertiaActive, "A new press stops the fling.");
        }
    }
}
