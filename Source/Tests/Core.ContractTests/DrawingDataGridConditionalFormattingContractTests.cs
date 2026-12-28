using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// Data-conditional formatting with existing capabilities: rows and cells use the row item as DataContext, so a style
/// setter bound to the item (with a converter) formats rows/cells per data, follows item changes and recycling.
/// </summary>
[TestClass]
public class DrawingDataGridConditionalFormattingContractTests
{
    public TestContext TestContext { get; set; } = null!;
    private static readonly SolidColorBrush Negative = new(Color.FromArgb(255, 255, 0, 0));
    private static readonly SolidColorBrush Positive = new(Color.FromArgb(255, 0, 128, 0));

    [TestMethod]
    public void RowStyleBoundToTheItemFormatsPerRowAndFollowsChangesAndRecycling()
    {
        var rows = new ObservableCollection<Row>(Enumerable.Range(0, 200).Select(i => new Row { Name = "R" + i, Amount = i }));
        using var mounted = new Mounted(rows, columns: 2); var grid = mounted.Grid;
        var options = new DrawingBindingValueOptions(false, null, false, null,
            new DrawingBindingValueConverter(value => value is int amount && amount % 3 == 0 ? Negative : Positive), false, null, null, BindingMode.OneWay);
        var amount = DrawingStyleBinding.DataContext(options, new DrawingBindingPathSegment(typeof(Row), item => ((Row)item).Amount, nameof(Row.Amount)));
        using var style = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.OfType(typeof(DrawingDataGridRow)),
            [new DrawingStyleSetter(DrawingControl.BackgroundProperty, amount)])]).AttachScope(grid); // like <DataGrid.Styles>: applies to the generated rows
        grid.UpdateLayout();

        void Check()
        {
            foreach (var row in mounted.Part.RealizedRows)
            {
                var item = (Row)row.Item!;
                Assert.AreSame(item.Amount % 3 == 0 ? Negative : Positive, row.Background, $"Row {item.Name} ({item.Amount}).");
            }
        }
        Check();
        rows[1].Amount = 6; grid.UpdateLayout();
        Assert.AreSame(Negative, mounted.Part.RealizedRows.Single(row => ReferenceEquals(row.Item, rows[1])).Background, "Item changes restyle the row.");
        grid.ScrollIntoView(150, 0); grid.UpdateLayout();
        Check(); // recycled rows pick up their new item's format
    }

    [TestMethod]
    public void XamlRowStyleWithItemBindingCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <StyleSheet xmlns="urn:mxui:drawing-style" xmlns:d="using:MicroSugar.Mxui.DrawControls" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <Style Selector="d|DrawingDataGridRow" x:DataType="d:DrawingDataGridTextColumn">
                <Setter Property="AutomationName" Value="{Binding Header}" />
              </Style>
            </StyleSheet>
            """);
        TestContext.WriteLine(result.Code == 0 ? result.Generated : result.Errors);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "DrawingStyleBinding.DataContext(");
    }
}
