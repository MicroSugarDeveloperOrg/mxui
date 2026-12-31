using System.Collections.ObjectModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.DrawControls.TreeDataGrid.Styles;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class TreeDataGridPresentationTests
{
    [TestMethod]
    public void ZeroStarColumnsReserveOnlyTheirMinimum()
    {
        using var mounted = new Mounted(2, 2);
        var columns = mounted.Source.Columns;
        foreach (var column in columns)
            column.Width = GridLength.Star(1);
        mounted.Scene.UpdateLayout();
        var available = columns[0].ActualWidth + columns[1].ActualWidth;
        Assert.IsTrue(available > 900);
        foreach (var column in columns)
            column.Width = GridLength.Star(0);
        mounted.Scene.UpdateLayout();
        foreach (var column in columns)
            Assert.AreEqual(column.MinWidth.Value, column.ActualWidth);
        columns[1].Width = GridLength.Star(1);
        mounted.Scene.UpdateLayout();
        Assert.AreEqual(columns[0].MinWidth.Value, columns[0].ActualWidth);
        Assert.AreEqual(available - columns[0].ActualWidth, columns[1].ActualWidth, .01);
    }

    private sealed class Mounted : IDisposable
    {
        public DrawingScene Scene { get; } = new();
        public DrawingTreeDataGrid Grid { get; }
        public DrawingFlatTreeDataGridSource<TreeDataGridSourceTests.Node> Source { get; }

        public Mounted(int count = 1000, int columns = 20)
        {
            TestAppContext.EnsureInitialized();
            Scene.AnimationsEnabled = false;
            Scene.Styles.Add(new AntDesignTheme());
            Scene.Styles.Add(new AntDesignTreeDataGridTheme());
            Source = new(new ObservableCollection<TreeDataGridSourceTests.Node>(Enumerable.Range(0, count).Select(i => new TreeDataGridSourceTests.Node("Row " + i))));
            for (var i = 0; i < columns; i++)
                Source.Columns.Add(new DrawingTreeDataGridTextColumn { Header = "Column " + i, Width = new GridLength(120), Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(n => n.Name, (n, value) => n.Name = value, propertyName: nameof(TreeDataGridSourceTests.Node.Name)) });
            Grid = new()
            {
                Source = Source
            };
            Scene.Content = Grid;
            Scene.Measure(960, 640);
            Scene.Arrange(new Rect(0, 0, 960, 640));
            Scene.OnLoaded();
            Scene.UpdateLayout();
        }

        public void Dispose()
        {
            Scene.Dispose();
            Source.Dispose();
        }
    }

    [TestMethod]
    public void NormalThemeRealizesTwoAxesAndScrollsWithoutEnumeratingVisualsForAllRows()
    {
        using var mounted = new Mounted();
        var grid = mounted.Grid;
        var presenter = grid.RowsPresenter!;
        Assert.IsNotNull(presenter);
        Assert.IsNotNull(grid.Scroll);
        Assert.IsTrue(presenter.GetRealizedElements().Any());
        Assert.IsTrue(presenter.GetRealizedElements().Count() < 30);
        var first = grid.TryGetRow(0)!;
        Assert.IsNotNull(first.CellsPresenter);
        Assert.IsTrue(first.CellsPresenter.GetRealizedElements().Count() < 12);
        grid.Scroll!.ScrollTo(1000, 15000);
        grid.UpdateLayout();
        Assert.IsNull(grid.TryGetRow(0));
        Assert.IsTrue(presenter.GetRealizedElements().Count() < 30);
        Assert.IsTrue(presenter.GetRealizedElements().OfType<DrawingTreeDataGridRow>().All(row => row.RowIndex > 400));
        Assert.IsTrue(presenter.GetRealizedElements().OfType<DrawingTreeDataGridRow>().SelectMany(row => row.CellsPresenter!.GetRealizedElements()).Cast<DrawingTreeDataGridCell>().All(cell => cell.ColumnIndex > 5));
    }

    [TestMethod]
    public void TextEditorIsLazyCommitsAndCancelRestoresWithoutChangingThePresenter()
    {
        using var mounted = new Mounted(50, 2);
        var grid = mounted.Grid;
        var cell = (DrawingTreeDataGridTextCell)grid.TryGetCell(0, 0)!;
        Assert.IsFalse(Descendants(cell).OfType<DrawingTextBox>().Any());
        Assert.AreEqual("Row 0", cell.Value);
        Assert.IsNotNull(cell.EditingTemplate);
        Assert.IsTrue(grid.BeginEdit(0, 0));
        Assert.IsTrue(cell.IsEditing);
        Assert.IsTrue(Descendants(cell).OfType<DrawingTextBox>().Any(), string.Join(" / ", Descendants(cell).Select(node => node.GetType().Name + (node is DrawingContentPresenter content ? $"(content={content.Content?.GetType().Name},template={content.ContentTemplate is not null},visual={content.PresentedContent?.GetType().Name})" : ""))));
        var editor = Descendants(cell).OfType<DrawingTextBox>().Single();
        editor.Text = "edited";
        Assert.AreEqual("edited", cell.EditText);
        Assert.IsTrue(grid.CommitEdit());
        Assert.AreEqual("edited", mounted.Source.Items.First().Name);
        Assert.IsFalse(cell.IsEditing);
        Assert.IsFalse(Descendants(cell).OfType<DrawingTextBox>().Any());
        Assert.IsTrue(grid.BeginEdit(0, 0));
        cell.EditText = "cancelled";
        grid.CancelEdit();
        Assert.AreEqual("edited", mounted.Source.Items.First().Name);
    }

    [TestMethod]
    public void StyleAndTemplateOnlyReplacementChangesWholeRowSkinAndCleansOldTree()
    {
        using var mounted = new Mounted(50, 2);
        var grid = mounted.Grid;
        var presenter = grid.RowsPresenter!;
        var row = grid.TryGetRow(0)!;
        var old = row.TemplateRoot!;
        var template = new DrawingControlTemplate(_ => new DrawingBorder { Child = new DrawingTreeDataGridCellsPresenter() }, context =>
        {
            var border = (DrawingBorder)context.Root;
            context.RegisterName("PART_CellsPresenter", border.Child!);
            context.Bind(border, DrawingElement.BackgroundProperty, DrawingElement.BackgroundProperty);
            context.Bind(border, DrawingElement.CornerRadiusProperty, DrawingElement.CornerRadiusProperty);
        });
        var theme = new DrawingControlTheme(typeof(DrawingTreeDataGridRow), new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.Scope, new[] { new DrawingStyleSetter(DrawingElement.MinHeightProperty, 58d), new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Blue), new DrawingStyleSetter(DrawingElement.CornerRadiusProperty, new CornerRadius(12)) }) }), template);
        grid.RowTheme = theme;
        grid.UpdateLayout();
        var replacement = grid.TryGetRow(0)!;
        Assert.AreSame(presenter, grid.RowsPresenter);
        Assert.IsTrue(old.IsDisposed);
        Assert.AreEqual(Brushes.Blue, replacement.Background);
        Assert.IsTrue(replacement.LayoutRect.Height >= 58);
        Assert.IsNotNull(replacement.TryGetCell(0));
        grid.SelectedIndex = 0;
        grid.Scroll!.ScrollTo(250);
        grid.UpdateLayout();
        grid.RowTheme = null;
        grid.UpdateLayout();
        Assert.AreSame(presenter, grid.RowsPresenter);
        Assert.IsTrue(grid.RowsPresenter!.GetRealizedElements().All(control => control.Theme is null));
    }

    private static IEnumerable<IDrawingElement> Descendants(IDrawingElement root)
    {
        yield return root;
        if (root is IDrawingContainer container)
            foreach (var child in container.Children)
                foreach (var node in Descendants(child))
                    yield return node;
    }
}
