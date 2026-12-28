namespace MicroSugar.Mxui.ContractTests;

/// <summary>P5 TableView: converted into a read-only DrawingDataGrid (text / template columns).</summary>
[TestClass]
public class P5TableViewContractTests
{
    [TestMethod]
    public void ConvertedTableViewCompiles()
    {
        // Converter output for a TableView with two bound columns and a CellTemplate column (item type declared per column).
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingDataGrid xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" CanUserResizeColumns="True" IsReadOnly="True" CanUserSortColumns="False" CanUserReorderColumns="False">
              <DrawingDataGrid.Columns>
                <DrawingDataGridTextColumn x:DataType="DrawingTextBlock" Header="Name" Binding="{Binding Text}" Width="*" />
                <DrawingDataGridTextColumn x:DataType="DrawingTextBlock" Header="Size" Binding="{Binding FontSize}" Width="80" HorizontalContentAlignment="Right" />
                <DrawingDataGridTemplateColumn Header="Avatar">
                  <DrawingDataGridTemplateColumn.CellTemplate><DataTemplate><DrawingBorder /></DataTemplate></DrawingDataGridTemplateColumn.CellTemplate>
                </DrawingDataGridTemplateColumn>
              </DrawingDataGrid.Columns>
            </DrawingDataGrid>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }
}
