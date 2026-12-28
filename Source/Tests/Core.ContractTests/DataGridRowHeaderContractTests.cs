using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DataGridRowHeaderContractTests
{
    private sealed class Host : IDisposable
    {
        public DrawingScene Scene { get; } = new(null);
        private readonly IDisposable _styles;
        public DrawingDataGrid Grid { get; } = new() { Height = 360, Width = 400 };
        public DrawingDataGridPresenter Part => Grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
        public Host(int rows)
        {
            _styles = AntDesignStyles.Attach(Scene);
            Grid.Columns.Add(new DrawingDataGridTextColumn { Header = "ID", Width = GridLength.Star(1), Binding = new DrawingDataGridValueAccessor<int, string>(value => value.ToString()) });
            Grid.ItemsSource = new ObservableCollection<int>(Enumerable.Range(0, rows));
            Grid.LoadingRow += (_, e) => e.Row.Header = "#" + e.Row.ItemIndex;
            Scene.Content = Grid; Scene.OnLoaded(); Layout(); Scene.OnGotFocus(EventArgs.Empty);
        }
        public void Layout() { Scene.Measure(400, 400); Scene.Arrange(new Rect(0, 0, 400, 400)); Scene.UpdateLayout(); }
        public void Dispose() { Grid.Dispose(); _styles.Dispose(); Scene.Dispose(); }
    }

    [TestMethod]
    public void RowHeadersAppearOnlyWhenRequestedAndNarrowTheColumns()
    {
        using var host = new Host(100); var grid = host.Grid;
        var cellWidth = host.Part.RealizedRows.First().RealizedCells.First().LayoutRect.Width;
        Assert.IsFalse(host.Part.RealizedRowHeaders.Any(), "Default HeadersVisibility (Column) shows no row headers.");
        grid.HeadersVisibility = DrawingDataGridHeadersVisibility.All; grid.RowHeaderWidth = 48; host.Layout();
        var headers = host.Part.RealizedRowHeaders.ToArray();
        Assert.AreEqual(host.Part.RealizedRows.Count(), headers.Length, "One header per realized row.");
        Assert.AreEqual(cellWidth - 48, host.Part.RealizedRows.First().RealizedCells.First().LayoutRect.Width, 0.5, "Star columns share the remaining width.");
        foreach (var header in headers)
        {
            Assert.AreEqual(48, header.LayoutRect.Width); Assert.AreEqual("#" + header.Row!.ItemIndex, header.Content);
            Assert.AreEqual(header.Row.LayoutRect.Y, header.LayoutRect.Y, "Headers line up with their rows.");
        }
        Assert.IsTrue(host.Part.RowHeaderCorner.IsVisible);
        grid.HeadersVisibility = DrawingDataGridHeadersVisibility.Column; host.Layout();
        Assert.IsFalse(host.Part.RowHeaderCorner.IsVisible);
        Assert.AreEqual(cellWidth, host.Part.RealizedRows.First().RealizedCells.First().LayoutRect.Width, 0.5);
    }

    [TestMethod]
    public void RowHeadersFollowScrollingAndSelectOnClick()
    {
        using var host = new Host(1000); var grid = host.Grid;
        grid.HeadersVisibility = DrawingDataGridHeadersVisibility.All; host.Layout();
        grid.ScrollTo(0, 3600); host.Layout();
        var headers = host.Part.RealizedRowHeaders.ToArray();
        Assert.IsTrue(headers.All(h => h.Row!.ItemIndex >= 90), "Only rows in the scrolled window keep visible headers.");
        Assert.AreEqual(host.Part.RealizedRows.Count(), headers.Length);
        var header = headers.OrderBy(h => h.Row!.ItemIndex).Skip(2).First();
        var index = header.Row!.ItemIndex;
        Assert.IsTrue(header.InvokeSemantic(), "Clicking a row header selects its row.");
        Assert.AreEqual(index, grid.SelectedIndex);
        Assert.IsTrue(header.Row!.IsSelected); CollectionAssert.Contains(header.StyleStates.ToArray(), "selected");
    }

    [TestMethod]
    public void RowHeaderPublishesCurrentEditingAndInvalidRowStates()
    {
        using var host = new Host(20); var grid = host.Grid;
        grid.Columns[0].Binding = new DrawingDataGridValueAccessor<Box, int>(box => box.Value, (box, value) => box.Value = value, DrawingDataGridValueParsers.Int32);
        grid.ItemsSource = new ObservableCollection<Box>(Enumerable.Range(0, 20).Select(i => new Box { Value = i }));
        grid.HeadersVisibility = DrawingDataGridHeadersVisibility.All; host.Layout();
        grid.SelectedIndex = 1; grid.CurrentColumnIndex = 0; host.Layout();
        var header = host.Part.RealizedRowHeaders.First(h => h.Row!.ItemIndex == 1);
        CollectionAssert.Contains(header.StyleStates.ToArray(), "current");
        Assert.IsTrue(grid.BeginEdit());
        var cell = (DrawingDataGridCell)host.Part.FindCell(1, 0)!; ((DrawingTextBox)cell.Content!).Text = "x";
        Assert.IsFalse(grid.CommitEdit());
        CollectionAssert.IsSubsetOf(new[] { "editing", "invalid" }, header.StyleStates.ToArray());
        grid.CancelEdit();
        CollectionAssert.DoesNotContain(header.StyleStates.ToArray(), "invalid");
        Assert.IsTrue(header.AreSeparatorsVisible, "The Ant theme draws row separators.");
    }

    public sealed class Box { public int Value { get; set; } }
}
