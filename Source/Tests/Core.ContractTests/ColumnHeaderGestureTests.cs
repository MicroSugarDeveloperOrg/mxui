using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class ColumnHeaderGestureTests
{
    [TestMethod]
    public void FilterCanBeReboundDisabledTakenOverAndRestored()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" } }, 2);
        var grid = mounted.Grid;
        grid.CanUserFilterColumns = true;
        var header = DrawingChromeRegressionTests.Descendants(grid).OfType<DrawingDataGridColumnHeader>().First(h => h.Column == grid.Columns[0]);
        var command = DrawingDataGridColumnHeader.OpenFilterCommand;
        var calls = 0;
        var enabled = true;
        header.CommandBindings.Add(new(command, (_, _) => calls++, (_, e) => e.CanExecute = enabled));
        header.InputBindings.Clear();
        header.OnKeyDown(new(Key.Down, ModifierKeys.Alt));
        Assert.AreEqual(0, calls);
        Assert.IsFalse(header.LogicalChildren.OfType<DrawingFlyout>().Any());
        header.InputBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.K, GestureModifiers.Primary), Command = command });
        header.OnKeyDown(new(Key.K, ModifierKeys.Cmd));
        Assert.AreEqual(1, calls);
        enabled = false;
        header.OnKeyDown(new(Key.K, ModifierKeys.Ctrl));
        Assert.AreEqual(1, calls);
        Assert.IsFalse(header.LogicalChildren.OfType<DrawingFlyout>().Any());
        header.CommandBindings.Clear();
        header.InputBindings.ResetToDefaults();
        header.OnKeyDown(new(Key.Down, ModifierKeys.Alt | ModifierKeys.Cmd | ModifierKeys.Shift));
        Assert.IsTrue(header.LogicalChildren.OfType<DrawingFlyout>().Any());
    }

    [TestMethod]
    public void SortRequestCanSuppressOrAppendBeforeMutation()
    {
        using var mounted = new Mounted(new[] { new Row { Name = "A" } }, 2);
        var grid = mounted.Grid;
        DrawingDataGridColumnHeader Header(int i) => DrawingChromeRegressionTests.Descendants(grid)
            .OfType<DrawingDataGridColumnHeader>().First(h => h.Column == grid.Columns[i]);
        Header(0).OnClick();
        var second = Header(1);
        var calls = 0;
        second.SortRequested += (_, request) =>
        {
            Assert.AreSame(grid.Columns[1], request.Column);
            Assert.AreEqual(1, grid.SortDescriptions.Count);
            calls++;
            request.Cancel = calls == 1;
            request.Handled = calls == 2;
            request.Append = true;
        };
        second.OnClick();
        second.OnClick();
        second.OnClick();
        Assert.AreEqual(3, calls);
        Assert.AreEqual(2, grid.SortDescriptions.Count);
    }
}
