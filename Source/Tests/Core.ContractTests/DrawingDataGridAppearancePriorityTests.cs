using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class DrawingDataGridAppearancePriorityTests
{
    private static Row[] Rows() => Enumerable.Range(0, 100).Select(i => new Row { Name = "Row " + i, Amount = i / 4 }).ToArray();
    private static DrawingDataGridCell Cell(Mounted mounted) => mounted.Part.RealizedRows.First(row => row.ItemIndex == 0).RealizedCells.First(cell => cell.ColumnIndex == 0);
    private static DrawingControlTheme Theme<T>(DrawingElement target)
        where T : DrawingControl
    {
        Assert.IsTrue(target.TryFindResource(typeof(T), out var theme));
        return new(typeof(T), basedOn: (DrawingControlTheme)theme!);
    }

    [TestMethod]
    public void GeneratedPartThemesAreDefaultsAndCannotReplaceApplicationLocalChoices()
    {
        using var mounted = new Mounted(Rows(), 2);
        var grid = mounted.Grid;
        grid.CellTheme = Theme<DrawingDataGridCell>(grid);
        grid.RowTheme = Theme<DrawingDataGridRow>(grid);
        grid.ColumnHeaderTheme = Theme<DrawingDataGridColumnHeader>(grid);
        grid.UpdateLayout();
        var cell = Cell(mounted);
        var row = mounted.Part.RealizedRows.First(part => part.ItemIndex == 0);
        var header = DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridColumnHeader>().First(part => part.SemanticColumnIndex == 0);
        foreach (var part in new DrawingControl[]
        {
            cell,
            row,
            header
        }

        )
            Assert.AreNotEqual(ValueSource.Local, part.GetValueSource(DrawingControl.ThemeProperty));
        var cellTheme = Theme<DrawingDataGridCell>(grid);
        var rowTheme = Theme<DrawingDataGridRow>(grid);
        var headerTheme = Theme<DrawingDataGridColumnHeader>(grid);
        cell.Theme = cellTheme;
        row.Theme = rowTheme;
        header.Theme = headerTheme;
        grid.CellTheme = Theme<DrawingDataGridCell>(grid);
        grid.RowTheme = Theme<DrawingDataGridRow>(grid);
        grid.ColumnHeaderTheme = Theme<DrawingDataGridColumnHeader>(grid);
        grid.UpdateLayout();
        Assert.AreSame(cellTheme, cell.Theme);
        Assert.AreSame(rowTheme, row.Theme);
        Assert.AreSame(headerTheme, header.Theme);
        grid.CellTheme = null;
        grid.RowTheme = null;
        grid.ColumnHeaderTheme = null;
        grid.UpdateLayout();
        Assert.AreSame(cellTheme, cell.Theme);
        Assert.AreSame(rowTheme, row.Theme);
        Assert.AreSame(headerTheme, header.Theme);
        foreach (var part in new DrawingControl[]
        {
            cell,
            row,
            header
        }

        )
            part.ClearValue(DrawingControl.ThemeProperty);
        grid.UpdateLayout();
        foreach (var part in new DrawingTemplatedControl[]
        {
            cell,
            row,
            header
        }

        )
            Assert.IsNotNull(part.TemplateRoot);
    }

    [TestMethod]
    public void DifferentCellTemplatesReuseThePresenterAndPreserveTheActiveEditor()
    {
        using var mounted = new Mounted(Rows(), 2);
        var grid = mounted.Grid;
        DrawingControlTheme Skin(bool stacked)
        {
            DrawingContentPresenter? content = null;
            return new(typeof(DrawingDataGridCell), template: new DrawingControlTemplate(_ =>
            {
                content = new DrawingContentPresenter
                {
                    Theme = null
                };
                if (!stacked)
                    return new DrawingBorder
                    {
                        Child = content
                    };
                var root = new DrawingStack();
                root.Children.Add(content);
                return root;
            }, context =>
            {
                context.RegisterName("PART_ContentPresenter", content!);
                context.PresentContent(content!);
                context.Bind(content!, DrawingContentPresenter.HorizontalContentAlignmentProperty, DrawingContentControl.HorizontalContentAlignmentProperty);
                context.Bind(content!, DrawingContentPresenter.VerticalContentAlignmentProperty, DrawingContentControl.VerticalContentAlignmentProperty);
            }));
        }

        var originalPresenter = mounted.Part;
        grid.CellTheme = Skin(false);
        grid.UpdateLayout();
        var cell = Cell(mounted);
        Assert.IsInstanceOfType<DrawingBorder>(cell.TemplateRoot);
        grid.Select(0);
        Assert.IsTrue(grid.BeginEdit());
        var editor = (DrawingTextBox)cell.Content!;
        editor.Text = "Keep editing";
        var oldRoot = (DrawingElement)cell.TemplateRoot!;
        grid.CellTheme = Skin(true);
        grid.UpdateLayout();
        Assert.AreSame(originalPresenter, mounted.Part);
        Assert.IsInstanceOfType<DrawingStack>(cell.TemplateRoot);
        Assert.IsTrue(oldRoot.IsDisposed);
        Assert.IsTrue(cell.IsEditing);
        Assert.AreSame(editor, cell.Content);
        Assert.IsFalse(editor.IsDisposed);
        Assert.IsTrue(grid.CommitEdit());
        Assert.AreEqual("Keep editing", ((Row)grid.Rows[0]!).Name);
        grid.CellTheme = null;
        grid.UpdateLayout();
        Assert.IsInstanceOfType<DrawingDataGridCellPresenter>(cell.TemplateRoot);
        Assert.AreSame(originalPresenter, mounted.Part);
    }

    [TestMethod]
    public void CellThemeForegroundOverridesTheGridDefaultAndWithdrawalRestoresIt()
    {
        using var mounted = new Mounted(Rows(), 2);
        var grid = mounted.Grid;
        grid.Foreground = Brushes.Red;
        grid.CellTheme = new DrawingControlTheme(typeof(DrawingDataGridCell), new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Scope, [new DrawingStyleSetter(DrawingTemplatedControl.ForegroundProperty, Brushes.Green)])]), basedOn: Theme<DrawingDataGridCell>(grid));
        grid.UpdateLayout();
        Assert.AreSame(Brushes.Green, Cell(mounted).Foreground);
        grid.Foreground = Brushes.Blue;
        grid.UpdateLayout();
        Assert.AreSame(Brushes.Green, Cell(mounted).Foreground);
        grid.CellTheme = null;
        grid.UpdateLayout();
        Assert.AreSame(Brushes.Blue, Cell(mounted).Foreground);
    }

    [TestMethod]
    public void CellThemeStyleCanBeWithdrawnToRevealTheCurrentColumnDefault()
    {
        using var mounted = new Mounted(Rows(), 2);
        var grid = mounted.Grid;
        var fromColumn = Theme<DrawingDataGridCell>(grid);
        var fromStyle = Theme<DrawingDataGridCell>(grid);
        grid.Columns[0].CellTheme = fromColumn;
        var style = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingDataGridCell>(), [new DrawingStyleSetter(DrawingControl.ThemeProperty, fromStyle)])]);
        mounted.Scene.Styles.Add(style);
        grid.UpdateLayout();
        Assert.AreSame(fromStyle, Cell(mounted).Theme);
        mounted.Scene.Styles.Remove(style);
        grid.UpdateLayout();
        Assert.AreSame(fromColumn, Cell(mounted).Theme);
        grid.Columns[0].CellTheme = null;
        grid.UpdateLayout();
        Assert.IsNull(Cell(mounted).Theme);
        Assert.IsNotNull(Cell(mounted).TemplateRoot);
    }

    [TestMethod]
    public void CellAlignmentStylesAndLocalValuesSurviveRefreshAndEditing()
    {
        using var mounted = new Mounted(Rows(), 2);
        var grid = mounted.Grid;
        grid.Columns[0].HorizontalContentAlignment = HorizontalAlignment.Right;
        grid.Columns[0].VerticalContentAlignment = VerticalAlignment.Top;
        var style = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingDataGridCell>(), [new DrawingStyleSetter(DrawingContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center), new DrawingStyleSetter(DrawingContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Bottom)])]);
        mounted.Scene.Styles.Add(style);
        grid.UpdateLayout();
        var cell = Cell(mounted);
        Assert.AreEqual(HorizontalAlignment.Center, cell.HorizontalContentAlignment);
        Assert.AreEqual(VerticalAlignment.Bottom, cell.VerticalContentAlignment);
        cell.HorizontalContentAlignment = HorizontalAlignment.Right;
        cell.VerticalContentAlignment = VerticalAlignment.Top;
        grid.HorizontalContentAlignment = HorizontalAlignment.Left;
        grid.UpdateLayout();
        grid.Select(0);
        Assert.IsTrue(grid.BeginEdit());
        Assert.AreEqual(HorizontalAlignment.Right, cell.HorizontalContentAlignment);
        Assert.AreEqual(VerticalAlignment.Top, cell.VerticalContentAlignment);
        grid.CancelEdit();
        Assert.AreEqual(HorizontalAlignment.Right, cell.HorizontalContentAlignment);
        cell.ClearValue(DrawingContentControl.HorizontalContentAlignmentProperty);
        cell.ClearValue(DrawingContentControl.VerticalContentAlignmentProperty);
        Assert.AreEqual(HorizontalAlignment.Center, cell.HorizontalContentAlignment);
        mounted.Scene.Styles.Remove(style);
        grid.UpdateLayout();
        Assert.AreEqual(HorizontalAlignment.Right, cell.HorizontalContentAlignment);
        Assert.AreEqual(VerticalAlignment.Top, cell.VerticalContentAlignment);
    }

    [TestMethod]
    public void DefaultEditingThemeStretchesAndRestoresTheColumnAlignment()
    {
        using var mounted = new Mounted(Rows(), 2);
        var grid = mounted.Grid;
        grid.Columns[0].HorizontalContentAlignment = HorizontalAlignment.Right;
        grid.Columns[0].VerticalContentAlignment = VerticalAlignment.Bottom;
        grid.UpdateLayout();
        var cell = Cell(mounted);
        Assert.AreEqual(HorizontalAlignment.Right, cell.HorizontalContentAlignment);
        Assert.AreEqual(VerticalAlignment.Bottom, cell.VerticalContentAlignment);
        grid.Select(0);
        Assert.IsTrue(grid.BeginEdit());
        grid.UpdateLayout();
        Assert.AreEqual(HorizontalAlignment.Stretch, cell.HorizontalContentAlignment);
        Assert.AreEqual(VerticalAlignment.Stretch, cell.VerticalContentAlignment);
        Assert.AreNotEqual(ValueSource.Local, cell.GetValueSource(DrawingContentControl.HorizontalContentAlignmentProperty));
        grid.CancelEdit();
        grid.UpdateLayout();
        Assert.AreEqual(HorizontalAlignment.Right, cell.HorizontalContentAlignment);
        Assert.AreEqual(VerticalAlignment.Bottom, cell.VerticalContentAlignment);
    }

    [TestMethod]
    public void GroupHeaderThemeAndLocalPaddingSurviveRefreshAndRestoreTheDefaultIndent()
    {
        using var mounted = new Mounted(Rows(), 2);
        var grid = mounted.Grid;
        grid.GroupBy([new DrawingDataGridGroupDescription(grid.Columns[1].Binding!, "Amount"), new DrawingDataGridGroupDescription(grid.Columns[0].Binding!, "Name")]);
        grid.UpdateLayout();
        var headers = DrawingTemplatedControl.EnumerateGeneratedTree(mounted.Part).OfType<DrawingDataGridRowGroupHeader>().ToArray();
        foreach (var part in headers)
            Assert.AreEqual(new Thickness(8 + part.Level * 16, 0, 8, 0), part.Padding, $"Level={part.Level}; source={part.GetValueSource(DrawingContentControl.PaddingProperty)}; errors={part.ValidationMessage}; theme={part.Theme}");
        var header = headers.First();
        var theme = new DrawingControlTheme(typeof(DrawingDataGridRowGroupHeader), new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Scope, [new DrawingStyleSetter(DrawingContentControl.PaddingProperty, new Thickness(23)), new DrawingStyleSetter(DrawingContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center)])]), basedOn: Theme<DrawingDataGridRowGroupHeader>(grid));
        grid.RowGroupTheme = theme;
        grid.UpdateLayout();
        Assert.AreEqual(new Thickness(23), header.Padding);
        Assert.AreEqual(HorizontalAlignment.Center, header.HorizontalContentAlignment);
        header.Padding = new Thickness(31);
        header.HorizontalContentAlignment = HorizontalAlignment.Right;
        grid.RowGroupTheme = null;
        grid.UpdateLayout();
        Assert.AreEqual(new Thickness(31), header.Padding);
        Assert.AreEqual(HorizontalAlignment.Right, header.HorizontalContentAlignment);
        header.ClearValue(DrawingContentControl.PaddingProperty);
        header.ClearValue(DrawingContentControl.HorizontalContentAlignmentProperty);
        grid.UpdateLayout();
        Assert.AreEqual(new Thickness(8, 0, 8, 0), header.Padding);
    }
}
