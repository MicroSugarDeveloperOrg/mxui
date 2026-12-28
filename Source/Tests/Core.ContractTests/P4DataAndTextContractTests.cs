using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 batch 3: DataGrid grid-wide members, ContentPresenter text settings, popup Opening, converter output.</summary>
[TestClass]
public class P4DataAndTextContractTests
{
    [TestMethod]
    public void ConvertedPageCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingGrid xmlns="urn:mxui:drawing" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <DrawingBorder Padding="8,4" Margin="2" Background="Yellow" DrawingGrid.Row="1"><DrawingTextBlock x:Name="Title" Text="Hello" FontSize="14" /></DrawingBorder>
              <DrawingDataGrid ColumnWidth="*" MinColumnWidth="40" MaxColumnWidth="400" ClipboardCopyMode="IncludeHeader" RowDetailsVisibilityMode="VisibleWhenSelected">
                <DrawingDataGrid.Columns><DrawingDataGridTextColumn Header="Name" Tag="n" /></DrawingDataGrid.Columns>
              </DrawingDataGrid>
              <DrawingPopup><DrawingPopup.Content><DrawingBorder /></DrawingPopup.Content></DrawingPopup>
              <DrawingContentPresenter Content="text" Wrapping="Wrap" Trimming="CharacterEllipsis" MaxLines="2" />
            </DrawingGrid>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
    }

    [TestMethod]
    public void GridColumnDefaultsYieldToColumnValues()
    {
        using var grid = new DrawingDataGrid();
        var plain = new DrawingDataGridTextColumn { Header = "A" };
        var own = new DrawingDataGridTextColumn { Header = "B", Width = GridLength.Pixels(77) };
        grid.Columns.Add(plain); grid.Columns.Add(own);
        grid.ColumnWidth = GridLength.Star(1); grid.MinColumnWidth = 40;
        Assert.AreEqual(GridLength.Star(1), plain.Width, "Grid default applies to columns without their own width.");
        Assert.AreEqual(GridLength.Pixels(77), own.Width, "A column's own width wins.");
        Assert.AreEqual(40d, plain.MinWidth);
        var late = new DrawingDataGridTextColumn { Header = "C" }; grid.Columns.Add(late);
        Assert.AreEqual(GridLength.Star(1), late.Width, "Columns added later get the defaults.");
        grid.ColumnWidth = null;
        Assert.AreEqual(GridLength.Pixels(120), plain.Width, "Clearing the default restores the column default.");

        grid.CurrentColumnIndex = 1;
        Assert.AreSame(own, grid.CurrentColumn);
        grid.CurrentColumn = late;
        Assert.AreEqual(2, grid.CurrentColumnIndex);
    }

    [TestMethod]
    public void RowDetailsFollowTheSelection()
    {
        using var grid = new DrawingDataGrid { ItemsSource = new[] { "a", "b", "c" }, SelectionMode = SelectionMode.Single };
        grid.RowDetailsVisibilityMode = DataGridRowDetailsVisibilityMode.VisibleWhenSelected;
        grid.SelectedIndex = 1;
        Assert.IsTrue(grid.IsRowDetailsExpanded(1)); Assert.IsFalse(grid.IsRowDetailsExpanded(0));
        grid.SelectedIndex = 2;
        Assert.IsFalse(grid.IsRowDetailsExpanded(1)); Assert.IsTrue(grid.IsRowDetailsExpanded(2));
        grid.RowDetailsVisibilityMode = DataGridRowDetailsVisibilityMode.Visible;
        Assert.IsTrue(grid.IsRowDetailsExpanded(0) && grid.IsRowDetailsExpanded(1) && grid.IsRowDetailsExpanded(2));
    }

    [TestMethod]
    public void ContentPresenterTextSettingsReachTheGeneratedText()
    {
        using var presenter = new DrawingContentPresenter { Content = "hello", Wrapping = TextLayoutWrapping.Wrap, MaxLines = 2 };
        var text = (DrawingTextBlock)presenter.PresentedContent!;
        Assert.AreEqual(TextLayoutWrapping.Wrap, text.Wrapping);
        Assert.AreEqual(2, text.MaxLines);
        presenter.Trimming = TextLayoutTrimming.CharacterEllipsis;
        Assert.AreEqual(TextLayoutTrimming.CharacterEllipsis, text.Trimming);
    }

    [TestMethod]
    public void PopupOpeningCanBeCanceled()
    {
        using var popup = new DrawingPopup();
        var cancel = true; popup.Opening += (_, e) => e.Cancel = cancel;
        popup.IsOpen = true;
        Assert.IsFalse(popup.IsOpen, "A canceled Opening keeps the popup closed.");
        cancel = false; popup.IsOpen = true;
        Assert.IsTrue(popup.IsOpen);
        popup.IsOpen = false;
    }
}
