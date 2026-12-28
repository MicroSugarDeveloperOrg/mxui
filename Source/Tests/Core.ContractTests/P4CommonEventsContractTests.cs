using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 batch 5: element tree / DataContext events, DataGrid row / sort / current-cell events, Calendar display events.</summary>
[TestClass]
public class P4CommonEventsContractTests
{
    [TestMethod]
    public void TreeAttachmentAndDataContextEvents()
    {
        using var scene = new DrawingScene();
        var parent = new DrawingStack(); var child = new DrawingBorder(); parent.Children.Add(child);
        scene.OnLoaded();
        var log = new List<string>();
        child.AttachedToVisualTree += (_, _) => log.Add("attached");
        child.DetachedFromVisualTree += (_, _) => log.Add("detached");
        child.DataContextChanged += (_, _) => log.Add("dc");
        scene.Children.Add(parent);
        parent.DataContext = "model";
        Assert.AreEqual("model", child.DataContext);
        scene.Children.Remove(parent);
        CollectionAssert.AreEqual(new[] { "attached", "dc", "detached" }, log, "Inherited DataContext changes raise DataContextChanged.");
        parent.Dispose();
    }

    private sealed class Person(string name) { public string Name { get; } = name; }

    [TestMethod]
    public void DataGridRowsSortingAndCurrentCell()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var grid = new DrawingDataGrid { Width = 300, Height = 200, ItemsSource = new[] { new Person("b"), new Person("a") } };
        grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Name", Binding = new DrawingDataGridValueAccessor<Person, string>(p => p.Name) });
        grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Again", Binding = new DrawingDataGridValueAccessor<Person, string>(p => p.Name) });
        var loaded = new List<int>(); grid.LoadingRow += (_, e) => loaded.Add(e.Index);
        var cells = 0; grid.CurrentCellChanged += (_, _) => cells++;
        scene.Children.Add(grid); grid.Arrange(new Rect(0, 0, 300, 200)); grid.UpdateLayout();
        CollectionAssert.AreEquivalent(new[] { 0, 1 }, loaded, "Each realized row raises LoadingRow.");

        grid.CurrentColumnIndex = 1;
        Assert.IsTrue(cells >= 1, "Moving the current column raises CurrentCellChanged.");

        var sorts = 0; grid.Sorting += (_, e) => { sorts++; e.Cancel = ReferenceEquals(e.Column, grid.Columns[0]); };
        Assert.IsTrue(grid.CancelSorting(grid.Columns[0]), "A handler can cancel a header sort.");
        Assert.IsFalse(grid.CancelSorting(grid.Columns[1]));
        Assert.AreEqual(2, sorts);
    }

    [TestMethod]
    public void CalendarDisplayEvents()
    {
        using var calendar = new DrawingCalendar { DisplayDate = new DateTime(2026, 1, 15) };
        var log = new List<string>();
        calendar.DisplayDateChanged += (_, e) => log.Add($"date {e.RemovedDate:MM}->{e.AddedDate:MM}");
        calendar.DisplayModeChanged += (_, e) => log.Add($"mode {e.OldMode}->{e.NewMode}");
        calendar.DisplayDate = new DateTime(2026, 3, 1);
        calendar.DisplayMode = CalendarMode.Year;
        CollectionAssert.AreEqual(new[] { "date 01->03", "mode Month->Year" }, log);
    }
}
