using System.Collections.ObjectModel;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

public enum AutoColumnStatus { Open, Closed }

[DrawingDataGridColumns]
public class AutoColumnBase
{
    public int Id { get; set; }
}

[DrawingDataGridColumns]
public sealed class AutoColumnRow : AutoColumnBase
{
    [Display(Name = "Full name", Order = -1)] public string Name { get; set; } = "";
    public decimal? Price { get; set; }
    public bool Active { get; set; }
    public AutoColumnStatus Status { get; set; }
    public DateTime Created { get; init; }
    [Browsable(false)] public string Secret { get; set; } = "";
    [Display(AutoGenerateField = false)] public int Hidden { get; set; }
    public object? Payload { get; set; }
}

[TestClass]
public sealed class DataGridAutoColumnsContractTests
{
    [TestMethod]
    public void GeneratedColumnsFollowPropertiesOrderAndAnnotationsWithoutReflection()
    {
        Assert.IsTrue(DrawingDataGridColumnRegistry.TryCreate(typeof(AutoColumnRow), out var columns));
        CollectionAssert.AreEqual(new[] { "Full name", "Id", "Price", "Active", "Status", "Created" }, columns.Select(c => c.Header).ToArray(),
            "Display order first, then base before derived in declaration order; hidden and unsupported properties are skipped.");
        Assert.IsInstanceOfType<DrawingDataGridCheckBoxColumn>(columns[3]);
        var row = new AutoColumnRow { Name = "A", Price = 2.5m, Status = AutoColumnStatus.Closed };
        Assert.AreEqual("A", columns[0].Binding!.Read(row));
        Assert.IsTrue(columns[2].Binding!.CanWrite, "Writable properties with a parser are editable.");
        Assert.IsFalse(columns[4].Binding!.CanWrite, "Enums display and sort but have no text parser.");
        Assert.IsFalse(columns[5].Binding!.CanWrite, "Init-only properties are read-only.");
        Assert.IsTrue(DrawingDataGridColumnRegistry.TryCreate(typeof(AutoColumnBase), out var baseColumns));
        Assert.AreEqual(1, baseColumns.Count);
    }

    [TestMethod]
    public void AutoGenerateColumnsAddsAfterDeclaredColumnsAndFollowsTheSource()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var grid = new DrawingDataGrid { Width = 600, Height = 300 };
        grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Declared" });
        var skipped = new List<string?>();
        grid.AutoGeneratingColumn += (_, e) => { if (e.PropertyName == "Created") { e.Cancel = true; skipped.Add(e.PropertyName); } };
        grid.ItemsSource = new ObservableCollection<AutoColumnRow>();
        Assert.AreEqual(1, grid.Columns.Count, "Off by default.");
        grid.AutoGenerateColumns = true;
        Assert.AreEqual(6, grid.Columns.Count, "Declared column plus five generated (one cancelled), even for an empty source.");
        Assert.AreEqual("Declared", grid.Columns[0].Header);
        CollectionAssert.AreEqual(new[] { "Created" }, skipped);
        grid.ItemsSource = new[] { new AutoColumnBase() };
        CollectionAssert.AreEqual(new[] { "Declared", "Id" }, grid.Columns.Select(c => c.Header).ToArray(), "A new item type replaces the generated columns.");
        grid.AutoGenerateColumns = false;
        Assert.AreEqual(1, grid.Columns.Count);
        scene.Children.Add(grid); grid.Dispose();
    }
}
