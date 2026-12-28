using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class SelectionRequestTests
{
    [TestMethod, DataRow(ModifierKeys.Ctrl), DataRow(ModifierKeys.Cmd)]
    public void UserActionPrecedesMutationAndRetainsPhysicalModifier(ModifierKeys primary)
    {
        using var scene = new DrawingScene(null);
        using var list = new DrawingListBox { ItemsSource = new[] { "A", "B", "C", "D" }, SelectionMode = SelectionMode.Multiple };
        scene.Content = list;
        scene.OnLoaded();
        scene.Arrange(new Rect(0, 0, 320, 200));
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(list.Focus());
        var actions = new List<DrawingSelectionAction>();
        var mode = "";
        list.SelectionRequested += (_, request) =>
        {
            actions.Add(request.Action);
            if (request.Modifiers.HasPrimary()) Assert.AreEqual(primary, request.Modifiers & ~ModifierKeys.Shift);
            if (mode == "cancel") request.Cancel = true;
            if (mode == "take") { list.Select(3); request.Handled = true; }
            if (mode == "replace") request.Action = DrawingSelectionAction.Replace;
            if (mode == "reenter") list.ItemsSource = Array.Empty<string>();
        };
        void Press(Key key, ModifierKeys modifiers = ModifierKeys.None)
        {
            var args = new KeyEventArgs(key, modifiers);
            scene.OnKeyDown(args);
            Assert.IsTrue(args.Handled);
        }
        list.Select(0);
        Assert.AreEqual(0, actions.Count);
        Press(Key.Down, primary);
        Press(Key.Space, primary);
        Press(Key.Down, primary | ModifierKeys.Shift);
        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, list.SelectedIndexes.ToArray());
        Press(Key.Down, ModifierKeys.Shift);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, list.SelectedIndexes.ToArray());
        Press(Key.Home);
        CollectionAssert.AreEqual(new[] { 0 }, list.SelectedIndexes.ToArray());
        Press(Key.A, primary);
        Assert.AreEqual(4, list.SelectedIndexes.Count);
        CollectionAssert.AreEqual(new[] { DrawingSelectionAction.MoveCurrent, DrawingSelectionAction.Toggle,
            DrawingSelectionAction.AppendRange, DrawingSelectionAction.Extend, DrawingSelectionAction.Replace,
            DrawingSelectionAction.SelectAll }, actions);
        mode = "cancel";
        Press(Key.End);
        Assert.AreEqual(4, list.SelectedIndexes.Count);
        mode = "replace";
        Press(Key.Space, primary);
        Assert.AreEqual(1, list.SelectedIndexes.Count);
        mode = "take";
        Press(Key.Home);
        Assert.AreEqual(3, list.SelectedIndex);
        mode = "reenter";
        Press(Key.Home);
        Assert.AreEqual(-1, list.SelectedIndex);
    }

    [TestMethod]
    public void CellSelectionCanRejectOrRedirectSelectAll()
    {
        using var mounted = new DrawingDataGridContractTests.Mounted(new[] { new DrawingDataGridContractTests.Row(),
            new DrawingDataGridContractTests.Row() }, 2);
        var grid = mounted.Grid;
        grid.SelectCells(0, 0, 0, 0);
        Assert.IsTrue(grid.Focus());
        var calls = 0;
        grid.SelectionRequested += (_, request) =>
        {
            calls++;
            Assert.AreEqual(0, request.ColumnIndex);
            Assert.AreEqual(DrawingSelectionAction.SelectAll, request.Action);
            request.Cancel = calls == 1;
            if (calls == 2) request.Action = DrawingSelectionAction.Replace;
        };
        foreach (var expected in new[] { 1L, 1L, 4L })
        {
            mounted.Scene.OnKeyDown(new(Key.A, ModifierKeys.Cmd));
            Assert.AreEqual(expected, grid.CellSelection.CellCount);
        }
        Assert.AreEqual(3, calls);
    }

    [TestMethod]
    public void TabShortcutOffersTargetBeforeMovingSelection()
    {
        using var scene = new DrawingScene(null);
        using var tabs = new DrawingTabControl { ItemsSource = new[] { "one", "two" } };
        scene.Content = tabs;
        scene.OnLoaded();
        scene.Arrange(new Rect(0, 0, 360, 260));
        scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(tabs.Focus());
        var calls = 0;
        tabs.SelectionRequested += (_, request) =>
        {
            calls++;
            Assert.AreEqual("two", request.Item);
            Assert.AreEqual(ModifierKeys.Cmd, request.Modifiers);
            request.Cancel = calls == 1;
        };
        scene.OnKeyDown(new(Key.Tab, ModifierKeys.Cmd));
        Assert.AreEqual(0, tabs.SelectedIndex);
        scene.OnKeyDown(new(Key.Tab, ModifierKeys.Cmd));
        Assert.AreEqual(1, tabs.SelectedIndex);
        Assert.AreEqual(2, calls);
    }
}
