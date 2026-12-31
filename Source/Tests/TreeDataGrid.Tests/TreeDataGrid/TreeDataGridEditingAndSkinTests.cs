using MicroSugar.Mxui.Input;
using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.DrawControls.TreeDataGrid.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class TreeDataGridEditingAndSkinTests
{
    [TestMethod]
    public void ResizeStripUsesOnlyRightEdgeAndAcceptsApplicationStyles()
    {
        using var m = new Mount();
        var grid = m.Grid;
        grid.CanUserResizeColumns = true;
        m.Scene.UpdateLayout();
        var header = (DrawingTreeDataGridColumnHeader)grid.ColumnHeadersPresenter!.TryGetElement(0)!;
        var column = m.Source.Columns[0];
        var thumb = header.TemplateNameScope!.Get<DrawingThumb>("PART_ResizeThumb");
        Assert.AreEqual(Brushes.Transparent, thumb.Background);
        Assert.AreEqual(header.LayoutRect.Height, thumb.LayoutRect.Height);
        Assert.AreEqual(5d, thumb.LayoutRect.Width);
        var line = thumb.TemplateNameScope!.Get<DrawingBorder>("PART_Line");
        Assert.AreEqual(0d, line.Opacity);
        Assert.AreEqual(2d, line.LayoutRect.Width);
        double x = thumb.LayoutRect.Width / 2, y = thumb.LayoutRect.Height / 2;
        for (IDrawingElement? v = thumb; v != null && v != m.Scene; v = v.VisualParent)
        {
            x += v.LayoutRect.X;
            y += v.LayoutRect.Y;
        }
        PointerEventArgs Pointer(PointerPhase phase, double dx = 0) =>
            new(phase, PointerDeviceType.Mouse) { PointerId = 7, X = x + dx, Y = y, Button = MouseButton.Left };
        m.Scene.OnPointerMoved(Pointer(PointerPhase.Moved));
        Assert.AreEqual(1d, line.Opacity);
        var width = column.Width.Value;
        m.Scene.OnPointerPressed(Pointer(PointerPhase.Pressed));
        m.Scene.OnPointerMoved(Pointer(PointerPhase.Moved, 12));
        Assert.AreEqual(1d, line.Opacity);
        m.Scene.OnPointerReleased(Pointer(PointerPhase.Released, 12));
        Assert.AreEqual(width + 12, column.Width.Value);
        m.Scene.OnPointerMoved(Pointer(PointerPhase.Moved, -30));
        Assert.AreEqual(0d, line.Opacity);
        m.Scene.Styles.Add(new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingThumb>(),
            [new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Blue),
             new DrawingStyleSetter(DrawingElement.BorderBrushProperty, Brushes.Red)])]));
        grid.UpdateLayout();
        Assert.AreEqual(Brushes.Blue, thumb.Background);
        Assert.AreEqual(Brushes.Red, line.Background);
        grid.CanUserResizeColumns = false;
        grid.UpdateLayout();
        Assert.IsFalse(thumb.IsVisible);
        grid.CanUserResizeColumns = true;
        column.CanUserResize = false;
        grid.UpdateLayout();
        Assert.IsFalse(thumb.IsVisible);
    }

    [TestMethod]
    public void NativeTableScrollCapabilityFollowsTheLivePresenterSourceAndEdit()
    {
        using var m = new Mount();
        var viewer = m.Grid.Scroll!;
        var presenter = (IDrawingTableScrollViewport)m.Grid.RowsPresenter!;
        Assert.IsTrue(presenter.TryGetTableScrollState(viewer, out var initial));
        Assert.AreSame(m.Source, initial.Source);
        Assert.IsTrue(initial.AllowsInput);
        using var other = new DrawingScrollViewer();
        Assert.IsFalse(presenter.TryGetTableScrollState(other, out _));

        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
        Assert.IsTrue(presenter.TryGetTableScrollState(viewer, out var editing));
        Assert.IsFalse(editing.AllowsInput);
        Assert.IsTrue(m.Grid.CancelEdit());

        using var replacement = new DrawingFlatTreeDataGridSource<TreeDataGridSourceTests.Node>(
            new[] { new TreeDataGridSourceTests.Node("replacement") });
        replacement.Columns.Add(new DrawingTreeDataGridTextColumn());
        m.Grid.Source = replacement;
        m.Scene.UpdateLayout();
        Assert.IsTrue(presenter.TryGetTableScrollState(viewer, out var next));
        Assert.AreSame(replacement, next.Source);
        Assert.IsTrue(next.AllowsInput);
        m.Grid.Template = null;
        Assert.IsFalse(presenter.TryGetTableScrollState(viewer, out _));
    }

    [TestMethod]
    public void NarrowViewportScrollsTheFrozenPrefixAndRetainsAnEditAcrossResize()
    {
        using var m = new Mount();
        m.Scene.OnGotFocus(EventArgs.Empty);
        m.Grid.FrozenColumnCount = 1;
        m.Scene.UpdateLayout();
        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
        var cell = (DrawingTreeDataGridCell)m.Grid.TryGetCell(0, 0)!;
        var editor = m.Scene.FocusedElement as DrawingTextBox;
        Assert.IsNotNull(editor);
        editor.Text = "Retained tree draft";

        Resize(170);
        Assert.AreEqual(1, m.Grid.FrozenColumnCount);
        Assert.AreSame(cell, m.Grid.TryGetCell(0, 0));
        Assert.IsTrue(cell.IsEditing);
        Assert.AreSame(editor, m.Scene.FocusedElement);
        var arrangedViewport = m.Grid.RowsPresenter!.Viewport;
        m.Grid.Scroll!.Measure(830, 520);
        m.Grid.Scroll.Measure(1290, 520);
        Assert.AreEqual(arrangedViewport, m.Grid.RowsPresenter.Viewport,
            "Measuring a wider provisional size should not replace the arranged column window.");
        Assert.AreSame(editor, m.Scene.FocusedElement);

        Resize(960);
        Assert.AreSame(cell, m.Grid.TryGetCell(0, 0));
        Assert.AreSame(editor, m.Scene.FocusedElement);
        Assert.AreEqual("Retained tree draft", editor.Text);
        Assert.IsTrue(m.Grid.CancelEdit());
        Assert.AreEqual("Row 0000", ((TreeDataGridSourceTests.Node)m.Source.Rows[0].Model!).Name);

        Resize(170);
        m.Grid.Scroll!.ScrollTo(45, 0);
        m.Scene.UpdateLayout();
        Assert.AreEqual(45d, m.Grid.Scroll.HorizontalOffset);
        Assert.IsTrue(cell.LayoutRect.X < 0, "The frozen prefix should scroll at the compact width.");

        ((DrawingTreeDataGridTextColumn)m.Source.Columns[1]).Binding =
            new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name, (row, value) => row.Name = value);
        m.Source.Columns.Add(new DrawingTreeDataGridTextColumn { Width = new GridLength(240) });
        m.Scene.UpdateLayout();
        m.Grid.Scroll.ScrollTo(140, 0);
        Assert.IsTrue(m.Grid.BeginEdit(1, 0));
        var nextEditor = m.Scene.FocusedElement as DrawingTextBox;
        Assert.IsNotNull(nextEditor);
        nextEditor.Text = "Draft beyond the frozen column";
        Resize(320);
        Assert.AreEqual(0d, m.Grid.Scroll.HorizontalOffset,
            "When the first column freezes again, reveal the editor past its right edge.");
        Assert.AreSame(nextEditor, m.Scene.FocusedElement);
        Assert.AreEqual("Draft beyond the frozen column", nextEditor.Text);

        void Resize(double width)
        {
            m.Grid.Width = width;
            m.Scene.Measure(width, 640);
            m.Scene.Arrange(new Rect(0, 0, width, 640));
            m.Scene.UpdateLayout();
        }
    }

    [TestMethod]
    public void RecycledExpanderCellsRetainTheirClearedInnerTemplateAndDisposeItWithThePool()
    {
        var column = new DrawingTreeDataGridHierarchicalExpanderColumn {
            Width = new GridLength(140), Inner = new DrawingTreeDataGridTextColumn {
                Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name, (row, value) => row.Name = value) } };
        using var m = new Mount(column: column);
        var original = m.Grid.RowsPresenter!.GetRealizedElements().Cast<DrawingTreeDataGridRow>()
            .Select(row => (DrawingTreeDataGridExpanderCell)row.TryGetCell(0)!).ToDictionary(cell => cell, cell => (DrawingTreeDataGridCell)cell.Content!);
        Assert.IsTrue(original.Count > 5);
        var templates = 0;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        using (RenderPerformanceDiagnostics.Subscribe(sample =>
            { if (sample.Stage == "Template.Create" && sample.Subject == nameof(DrawingTreeDataGridTextCell)) templates++; }))
        {
            m.Grid.RowsPresenter.SetViewport(new Rect(0, 15000, 960, 500)); m.Scene.UpdateLayout();
        }
        timer.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"Recycled viewport: {timer.Elapsed.TotalMilliseconds:F3} ms; {allocated} B.");
        var reused = m.Grid.RowsPresenter.GetRealizedElements().Cast<DrawingTreeDataGridRow>()
            .Select(row => (DrawingTreeDataGridExpanderCell)row.TryGetCell(0)!).Where(original.ContainsKey).ToArray();
        Assert.IsTrue(reused.Length >= original.Count * 3 / 4);
        Console.WriteLine("Text-cell templates created by recycling: " + templates);
        Assert.AreEqual(0, templates, "Recycling a default expander must reuse its compatible inner cell template.");
        foreach (var cell in reused)
        {
            var inner = (DrawingTreeDataGridTextCell)cell.Content!;
            Assert.AreSame(original[cell], inner);
            Assert.AreSame(m.Source.Rows[cell.RowIndex].Model, inner.DataContext);
            Assert.AreEqual(((TreeDataGridSourceTests.Node)inner.DataContext!).Name, inner.Value);
        }
        Assert.IsTrue(m.Grid.BeginEdit(0, reused[0].RowIndex)); Assert.IsTrue(m.Grid.CancelEdit());
        m.Grid.RowsPresenter.ClearRealization();
        Assert.IsTrue(original.Values.All(cell => cell.IsDisposed), "Explicit retirement must drain the retained inner cells too.");
    }
    [TestMethod]
    public void MountedExpanderRetainsItsBorrowedVisualDuringVerticalScroll()
    {
        using var m = new Mount(column: new DrawingTreeDataGridHierarchicalExpanderColumn
        {
            Width = new GridLength(140),
            Inner = new DrawingTreeDataGridTextColumn
            {
                Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(item => item.Name)
            }
        });
        var presenter = m.Grid.RowsPresenter!;
        var original = presenter.GetRealizedElements().Cast<DrawingTreeDataGridRow>()
            .Select(row => (DrawingTreeDataGridExpanderCell)row.TryGetCell(0)!)
            .ToDictionary(cell => cell, cell => (DrawingTreeDataGridTextCell)cell.Content!);
        var withdrawn = new HashSet<DrawingTreeDataGridTextCell>();
        foreach (var view in original.Values)
            view.AncestryChanged += (_, _) =>
            {
                if (view.VisualParent is null)
                    withdrawn.Add(view);
            };

        m.Grid.Scroll!.ScrollTo(15000);
        m.Scene.UpdateLayout();

        var reused = presenter.GetRealizedElements().Cast<DrawingTreeDataGridRow>()
            .Select(row => (DrawingTreeDataGridExpanderCell)row.TryGetCell(0)!).Where(original.ContainsKey).ToArray();
        Assert.IsTrue(original.Count > 5 && reused.Length >= original.Count * 3 / 4);
        Assert.IsTrue(reused.Count(cell => !withdrawn.Contains(original[cell])) >= original.Count * 3 / 4);
        foreach (var cell in reused)
        {
            var view = original[cell];
            var item = (TreeDataGridSourceTests.Node)m.Source.Rows[cell.RowIndex].Model!;
            Assert.AreSame(view, cell.Content);
            Assert.AreSame(item, view.DataContext);
            Assert.AreEqual(item.Name, view.Value);
        }
    }

    [TestMethod]
    public void ScrollingTemplateCellsNeverBuildsAViewForIntermediateNullData()
    {
        var presented = new List<object?>();
        using var m = new Mount(column: new DrawingTreeDataGridTemplateColumn
        {
            Width = new GridLength(140),
            CellTemplate = new DrawingDataTemplate(item =>
            {
                presented.Add(item);
                return new DrawingTextBlock { Text = (item as TreeDataGridSourceTests.Node)?.Name };
            })
        });
        presented.Clear();
        m.Grid.Scroll!.ScrollTo(15000);
        m.Scene.UpdateLayout();
        Assert.IsTrue(presented.Count > 0);
        Assert.IsTrue(presented.All(item => item is TreeDataGridSourceTests.Node));
    }

    [TestMethod]
    public void RecycledDisplayTemplateKeepsItsVisualAndRebindsToTheNewModel()
    {
        using var m = new Mount(column: new DrawingTreeDataGridTemplateColumn
        {
            Width = new GridLength(140),
            CellTemplate = new DrawingDataTemplate(_ =>
            {
                var button = new DrawingButton();
                button.SetBinding(DrawingButton.ContentProperty,
                    new DrawingDataContextBinding(typeof(TreeDataGridSourceTests.Node),
                        item => ((TreeDataGridSourceTests.Node)item).Name, nameof(TreeDataGridSourceTests.Node.Name)));
                button.SetDataContextBinding(StyleClass.ConditionProperty("initial-rows"), typeof(TreeDataGridSourceTests.Node),
                    static item => IsInitialRow((TreeDataGridSourceTests.Node)item), nameof(TreeDataGridSourceTests.Node.Name));
                return button;
            }, typeof(TreeDataGridSourceTests.Node)) { CanRebindDataContext = true }
        });
        var rows = m.Grid.RowsPresenter!;
        var original = rows.GetRealizedElements().OfType<DrawingTreeDataGridRow>().ToDictionary(row => row,
            row => Descendants(row.TryGetCell(0)!).OfType<DrawingButton>().Single());
        Assert.IsTrue(original.Values.All(button => StyleClass.Matches(button, "initial-rows")));

        m.Grid.Scroll!.ScrollTo(15000);
        m.Scene.UpdateLayout();
        var reused = rows.GetRealizedElements().OfType<DrawingTreeDataGridRow>().Where(original.ContainsKey).ToArray();
        Assert.IsTrue(reused.Length > 0);
        foreach (var row in reused)
        {
            var button = Descendants(row.TryGetCell(0)!).OfType<DrawingButton>().Single();
            var model = (TreeDataGridSourceTests.Node)row.Model!;
            Assert.AreSame(original[row], button);
            Assert.AreSame(model, button.DataContext);
            Assert.AreEqual(model.Name, button.Content);
            Assert.IsFalse(StyleClass.Matches(button, "initial-rows"));
        }

        static bool IsInitialRow(TreeDataGridSourceTests.Node model) => model.Name.StartsWith("Row 00", StringComparison.Ordinal);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void RecycledExpanderInnerCellsRebindOrRetireWhenTheirColumnTypeChanges(bool changeType)
    {
        using var m = new Mount(column: new DrawingTreeDataGridHierarchicalExpanderColumn {
            Width = new GridLength(140), Inner = new DrawingTreeDataGridTextColumn {
                Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name) } });
        var old = m.Grid.RowsPresenter!.GetRealizedElements().Cast<DrawingTreeDataGridRow>()
            .Select(row => (DrawingTreeDataGridCell)((DrawingTreeDataGridExpanderCell)row.TryGetCell(0)!).Content!).ToArray();
        using var replacement = new DrawingFlatTreeDataGridSource<TreeDataGridSourceTests.Node>(
            new[] { new TreeDataGridSourceTests.Node("replacement") });
        DrawingTreeDataGridColumn inner = changeType
            ? new DrawingTreeDataGridCheckBoxColumn { Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, bool>(_ => true) }
            : new DrawingTreeDataGridTextColumn { Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name) };
        replacement.Columns.Add(new DrawingTreeDataGridHierarchicalExpanderColumn { Width = new GridLength(140), Inner = inner });
        m.Grid.Source = replacement; m.Scene.UpdateLayout();
        var current = (DrawingTreeDataGridCell)((DrawingTreeDataGridExpanderCell)m.Grid.TryGetCell(0, 0)!).Content!;
        Assert.AreSame(replacement.Rows[0].Model, current.DataContext);
        if (changeType)
        {
            Assert.IsInstanceOfType<DrawingTreeDataGridCheckBoxCell>(current);
            Assert.AreEqual(true, ((DrawingTreeDataGridCheckBoxCell)current).Value);
            Assert.IsTrue(old.Any(cell => cell.IsDisposed));
        }
        else
        {
            Assert.IsTrue(old.Contains(current), "A compatible cell must be rebound to the replacement source.");
            Assert.AreEqual("replacement", ((DrawingTreeDataGridTextCell)current).Value);
        }
        foreach (var cell in old.Where(cell => !ReferenceEquals(cell, current)))
        {
            Assert.IsNull(cell.DataContext); Assert.IsNull(cell.Model);
            Assert.AreEqual(-1, cell.RowIndex); Assert.AreEqual(-1, cell.ColumnIndex);
            Assert.IsFalse(cell.IsEditing);
        }
        m.Grid.RowsPresenter.ClearRealization();
        Assert.IsTrue(old.All(cell => cell.IsDisposed)); Assert.IsTrue(current.IsDisposed);
    }

    [TestMethod]
    public void DisposingAnExpanderDuringItsClearDoesNotResurrectItsInnerPool()
    {
        using var m = new Mount(column: new DrawingTreeDataGridHierarchicalExpanderColumn {
            Width = new GridLength(140), Inner = new DrawingTreeDataGridTextColumn {
                Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name) } });
        var cells = m.Grid.RowsPresenter!.GetRealizedElements().Cast<DrawingTreeDataGridRow>()
            .Select(row => (DrawingTreeDataGridExpanderCell)row.TryGetCell(0)!).ToArray();
        var inners = cells.Select(cell => (DrawingTreeDataGridCell)cell.Content!).ToArray();
        m.Grid.CellClearing += (_, args) => { if (args.Cell is DrawingTreeDataGridExpanderCell cell) cell.Dispose(); };
        m.Grid.RowsPresenter.ClearRealization();
        Assert.IsTrue(cells.All(cell => cell.IsDisposed));
        Assert.IsTrue(inners.All(cell => cell.IsDisposed && cell.DataContext is null && cell.Model is null));
    }

    private sealed class Mount : IDisposable
    {
        internal DrawingScene Scene = new();
        internal DrawingFlatTreeDataGridSource<TreeDataGridSourceTests.Node> Source;
        internal DrawingTreeDataGrid Grid;
        internal Mount(bool drawn = false, DrawingTreeDataGridColumn? column = null)
        {
            TestAppContext.EnsureInitialized();
            Scene.AnimationsEnabled = false;
            Scene.Styles.Add(new AntDesignTheme());
            Scene.Styles.Add(new AntDesignTreeDataGridTheme());
            Source = new(new ObservableCollection<TreeDataGridSourceTests.Node>(Enumerable.Range(0, 1000).Select(i => new TreeDataGridSourceTests.Node($"Row {i:0000}"))));
            Source.Columns.Add(column ?? new DrawingTreeDataGridTextColumn { Header = "Name", UseDrawnCells = drawn, Width = new GridLength(140), Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name, (row, value) => row.Name = value) });
            Source.Columns.Add(new DrawingTreeDataGridTextColumn { Header = "Other", UseDrawnCells = drawn, Width = new GridLength(140), Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name) });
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
    public void RecycledRowsRetainClearedCellContainersAndDisposeTheirPoolsWithThePresenter()
    {
        using var m = new Mount();
        var original = m.Grid.RowsPresenter!.GetRealizedElements().Cast<DrawingTreeDataGridRow>()
            .SelectMany(row => row.CellsPresenter!.GetRealizedElements()).Cast<DrawingTreeDataGridCell>().ToArray();
        Assert.IsTrue(original.Length > 20);
        Assert.IsNotNull(m.Grid.BringRowIntoView(900));
        m.Scene.UpdateLayout();
        var current = m.Grid.RowsPresenter!.GetRealizedElements().Cast<DrawingTreeDataGridRow>()
            .SelectMany(row => row.CellsPresenter!.GetRealizedElements()).Cast<DrawingTreeDataGridCell>().ToArray();
        Assert.IsTrue(current.Count(cell => original.Contains(cell)) >= original.Length * 3 / 4,
            "A recycled viewport must reuse its cell templates instead of rebuilding every cell.");
        Assert.IsTrue(current.All(cell => cell.RowIndex > 850 && cell.RowIndex < 950));
        Assert.IsTrue(current.All(cell => cell.Model is not null && cell.DataContext is TreeDataGridSourceTests.Node));
        m.Grid.RowsPresenter.ClearRealization();
        Assert.IsTrue(original.All(cell => cell.IsDisposed), "Explicit retirement must dispose both live and pooled cells.");
        Assert.IsTrue(current.All(cell => cell.IsDisposed));
    }
    [TestMethod]
    public void VerticalScrollRebindsMountedCellToTheNewModel()
    {
        using var m = new Mount(column: new DrawingTreeDataGridTextColumn
        {
            Width = new GridLength(140),
            Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(
                row => row.Expanded ? "Expanded" : row.Name,
                propertyName: nameof(TreeDataGridSourceTests.Node.Expanded))
        });
        var original = m.Grid.RowsPresenter!.GetRealizedElements().Cast<DrawingTreeDataGridRow>()
            .ToDictionary(row => row, row => row.TryGetCell(0)!);
        var emptyContent = new HashSet<DrawingTreeDataGridTextCell>();
        foreach (var text in original.Values.Cast<DrawingTreeDataGridTextCell>())
            text.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(text.Content) && text.Content is null)
                    emptyContent.Add(text);
            };
        Assert.IsNotNull(m.Grid.BringRowIntoView(900));
        m.Scene.UpdateLayout();

        var reused = m.Grid.RowsPresenter.GetRealizedElements().Cast<DrawingTreeDataGridRow>()
            .Where(row => original.ContainsKey(row)).ToArray();
        Assert.IsTrue(reused.Length > 0);
        var row = reused.First();
        var cell = (DrawingTreeDataGridTextCell)original[row];
        var item = (TreeDataGridSourceTests.Node)m.Source.Rows[row.RowIndex].Model!;
        Assert.AreSame(cell, row.TryGetCell(0));
        Assert.AreSame(item, cell.DataContext);
        Assert.AreEqual(item.Name, cell.Value);
        Assert.IsFalse(emptyContent.Contains(cell), "A reused slot should publish the new text without an intermediate empty presentation.");

        m.Source.Items.First().Expanded = true;
        Assert.AreEqual(item.Name, cell.Value);
        item.Expanded = true;
        Assert.AreEqual("Expanded", cell.Value);
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void ShrinkingTheSourceClearsPooledPresenterModelCollections(bool customRowTemplate)
    {
        using var m = new Mount();
        if (customRowTemplate)
        {
            m.Grid.RowTheme = new DrawingControlTheme(typeof(DrawingTreeDataGridRow), template:
                new DrawingControlTemplate(_ => new DrawingTreeDataGridCellsPresenter(),
                    context => context.RegisterName("PART_CellsPresenter", context.Root)));
            m.Scene.UpdateLayout();
        }
        var previous = m.Grid.RowsPresenter!.GetRealizedElements().Cast<DrawingTreeDataGridRow>().ToArray();
        var presenters = previous.ToDictionary(row => row, row => row.CellsPresenter!);
        using var replacement = new DrawingFlatTreeDataGridSource<TreeDataGridSourceTests.Node>(
            new[] { new TreeDataGridSourceTests.Node("replacement") });
        replacement.Columns.Add(new DrawingTreeDataGridTextColumn {
            Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name) });
        m.Grid.Source = replacement;
        m.Scene.UpdateLayout();
        var pooled = previous.Where(row => row.Model is null).ToArray();
        Assert.IsTrue(pooled.Length > 5);
        foreach (var row in pooled)
        {
            // Clearing an explicit row theme may retire the custom presenter.
            // A retained presenter must release its old source fallback slots.
            if (row.CellsPresenter is { } presenter)
            {
                Assert.IsNull(presenter.Items, "A pooled row must not retain the former source's columns.");
                Assert.IsNull(presenter.Rows, "A pooled row must not retain the former source's models.");
            }
            else Assert.IsTrue(presenters[row].IsDisposed, "A retired custom presenter must release its realization and pool.");
            Assert.IsNull(row.Rows);
            Assert.IsNull(row.Columns);
        }
    }
    [TestMethod]
    public void DirectCellsRemainLogicalUntilEditAndSkinCanChooseTemplates()
    {
        using var m = new Mount(true);
        var row = m.Grid.TryGetRow(0)!;
        Assert.AreEqual(0, row.CellsPresenter!.GetRealizedElements().Count());
        Assert.IsTrue(m.Grid.RowsPresenter!.GetRealizedElements().Count() < 30);
        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
        Assert.AreEqual(1, row.CellsPresenter.GetRealizedElements().Count());
        ((DrawingTreeDataGridTextCell)m.Grid.TryGetCell(0, 0)!).EditText = "changed";
        Assert.IsTrue(m.Grid.CommitEdit());
        Assert.AreEqual("changed", m.Source.Items.First().Name);
        // A skin selects full cell templates with an ordinary setter, no alternate presenter class.
        m.Grid.SetStyleValue(DrawingTreeDataGrid.PreferCellTemplatesProperty, true);
        m.Scene.UpdateLayout();
        Assert.IsInstanceOfType<DrawingTreeDataGridCellsPresenter>(m.Grid.TryGetRow(0)!.CellsPresenter);
        Assert.AreEqual(2, m.Grid.TryGetRow(0)!.CellsPresenter!.GetRealizedElements().Count());
    }

    [TestMethod]
    public void SortingPreservesActiveEditorAndDraftAtNewVisualIndex()
    {
        using var m = new Mount();
        var editorCell = (DrawingTreeDataGridTextCell)m.Grid.TryGetCell(0, 0)!;
        var model = m.Source.Items.First();
        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
        editorCell.EditText = "draft";
        Assert.IsTrue(m.Source.SortBy(m.Source.Columns[0], ListSortDirection.Descending));
        m.Scene.UpdateLayout();
        Assert.AreSame(editorCell, m.Grid.TryGetCell(0, 999));
        Assert.IsTrue(editorCell.IsEditing);
        Assert.AreEqual("draft", editorCell.EditText);
        Assert.IsTrue(m.Grid.CommitEdit());
        Assert.AreEqual("draft", model.Name);
    }

    [TestMethod]
    public void CellSelectionDoesNotApplySelectedAppearanceToOtherCells()
    {
        using var m = new Mount();
        m.Grid.SelectionMode = DrawingTreeDataGridSelectionMode.Cell;
        m.Source.CellSelection!.SelectedIndex = new(0, 0);
        Assert.IsTrue(((DrawingTreeDataGridCell)m.Grid.TryGetCell(0, 0)!).IsEffectivelySelected);
        Assert.IsFalse(((DrawingTreeDataGridCell)m.Grid.TryGetCell(1, 0)!).IsEffectivelySelected);
    }

    private sealed class CustomColumn(CustomRenderer renderer) : DrawingTreeDataGridTextColumn
    {
        public override DrawingTreeDataGridCellRenderer CellRenderer => renderer;
    }

    private sealed class CustomRenderer : DrawingTreeDataGridCellRenderer
    {
        internal int Created, Committed;
        internal DrawingTextBox? Editor;
        public override Size MeasureContent(DrawingControl owner, object? value, Size constraint) => new(100, 24);
        public override void RenderContent(DrawingControl owner, IDrawingContext context, object? value, Rect bounds, bool selected)
        {
        }

        public override DrawingControl CreateEditControl(object? value)
        {
            Created++;
            return Editor = new()
            {
                Text = Convert.ToString(value) ?? ""
            };
        }

        public override void CommitEdit(DrawingControl editor)
        {
            Assert.AreSame(Editor, editor);
            Committed++;
        }
    }

    [TestMethod]
    public void CustomRendererEditorIsOwnedCommittedAndReleased()
    {
        var renderer = new CustomRenderer();
        using var m = new Mount(column: new CustomColumn(renderer) { Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name, (row, value) => row.Name = value), Width = new GridLength(140) });
        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
        Assert.AreEqual(1, renderer.Created);
        Assert.IsNotNull(renderer.Editor!.VisualParent);
        Assert.IsTrue(m.Grid.CommitEdit());
        Assert.AreEqual(1, renderer.Committed);
        Assert.IsTrue(renderer.Editor.IsDisposed);
    }

    [TestMethod]
    public void ReentrantClearAndThemeReplacementLeaveNoStaleEditingState()
    {
        using var m = new Mount();
        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
        var cleared = 0;
        m.Grid.CellClearing += (_, _) =>
        {
            cleared++;
            m.Grid.RowsPresenter?.ClearRealization();
        };
        m.Grid.CellTheme = new DrawingControlTheme(typeof(DrawingTreeDataGridTextCell), new DrawingStyleSheet(Array.Empty<DrawingStyleRule>()));
        Assert.IsTrue(cleared > 0);
        Assert.IsFalse(m.Grid.CancelEditCommand.CanExecute(null));
        m.Grid.CellTheme = null;
        m.Scene.UpdateLayout();
        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
    }

    [TestMethod]
    public void NullRowsCanBeSelectedAndEqualReferenceReplacementIsDeselected()
    {
        using var source = new DrawingFlatTreeDataGridSource<string?>(new ObservableCollection<string?> { null, "a" });
        source.RowSelection!.SelectedIndex = 0;
        Assert.AreEqual(1, source.RowSelection.Count);
        Assert.IsNull(source.RowSelection.SelectedItem);
        var a = new EqualityModel(1);
        var roots = new ObservableCollection<EqualityModel>
        {
            a
        };
        using var equality = new DrawingFlatTreeDataGridSource<EqualityModel>(roots);
        equality.RowSelection!.SelectedIndex = 0;
        roots[0] = new(1);
        Assert.AreEqual(0, equality.RowSelection.Count);
    }

    [TestMethod]
    public void NestedScrollingGridSettlesAcrossNaturalAndResolvedMeasureBudgets()
    {
        using var m = new Mount();
        m.Scene.Content = null;
        var stack = new DrawingStack
        {
            Spacing = 16
        };
        stack.Children.Add(new DrawingTextBlock { Text = "Header", Height = 70 });
        m.Grid.Height = 520;
        stack.Children.Add(m.Grid);
        m.Scene.Content = new DrawingScrollViewer
        {
            Content = stack
        };
        var prepared = 0;
        m.Grid.RowPrepared += (_, _) => prepared++;
        for (var pass = 0; pass < 8; pass++)
        {
            m.Scene.Measure(960, 640);
            m.Scene.Arrange(new Rect(0, 0, 960, 640));
            m.Scene.UpdateLayout();
        }

        var settled = prepared;
        for (var pass = 0; pass < 8; pass++)
        {
            m.Scene.Measure(960, 640);
            m.Scene.Arrange(new Rect(0, 0, 960, 640));
            m.Scene.UpdateLayout();
        }

        Assert.AreEqual(settled, prepared, "Steady layout must not repeatedly mount and recycle the probe's extra rows.");
        Assert.IsTrue(m.Grid.RowsPresenter!.GetRealizedElements().Count() < 30);
    }

    [TestMethod]
    public void ReservedEditorReturnCommitsAfterTheEditorAndEscapeCancels()
    {
        using var m = new Mount();
        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
        var cell = (DrawingTreeDataGridTextCell)m.Grid.TryGetCell(0, 0)!;
        var editor = Descendants(cell).OfType<DrawingTextBox>().Single();
        editor.Text = "keyboard";
        var enter = new KeyEventArgs(MicroSugar.Mxui.Input.Key.Enter)
        {
            IsTextInputReserved = true
        };
        DrawingInputRoutedEvents.RaiseKeyDown(editor, enter);
        Assert.IsTrue(enter.Handled);
        Assert.IsFalse(cell.IsEditing);
        Assert.AreEqual("keyboard", m.Source.Items.First().Name);
        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
        editor = Descendants(cell).OfType<DrawingTextBox>().Single();
        editor.Text = "cancelled";
        var escape = new KeyEventArgs(MicroSugar.Mxui.Input.Key.Escape)
        {
            IsTextInputReserved = true
        };
        DrawingInputRoutedEvents.RaiseKeyDown(editor, escape);
        Assert.IsFalse(cell.IsEditing);
        Assert.AreEqual("keyboard", m.Source.Items.First().Name);
    }

    [TestMethod]
    public void HierarchyTablePeersKeepCellChildrenAndExposeAnInnerEditor()
    {
        using var m = new Mount();
        var root = new TreeDataGridSourceTests.Node("parent");
        root.Children.Add(new("child"));
        using var source = new DrawingHierarchicalTreeDataGridSource<TreeDataGridSourceTests.Node>(root);
        source.Columns.Add(new DrawingTreeDataGridHierarchicalExpanderColumn { Header = "Name", Width = new GridLength(250), Inner = new DrawingTreeDataGridTextColumn { Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name, (row, value) => row.Name = value) }, ChildrenBinding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, ObservableCollection<TreeDataGridSourceTests.Node>>(row => row.Children) });
        m.Grid.Source = source;
        source.Expand(0);
        m.Scene.UpdateLayout();
        using var bridge = new MicroSugar.Mxui.Rendering.DrawingSemanticBridge(() =>
        {
        }, deferUpdates: true);
        bridge.SetRoot(m.Scene);
        var table = bridge.Snapshot().Single(node => node.Role == DrawingSemanticRole.TreeGrid);
        var rowId = bridge.GetChildren(table.Id).Single(id => bridge.TryGetNode(id, out var node) && node.Role == DrawingSemanticRole.Row && node.Name == "parent");
        var children = bridge.GetChildren(rowId);
        Assert.AreEqual(children.Length, children.Distinct().Count());
        Assert.IsTrue(children.Any(id => bridge.TryGetNode(id, out var node) && node.Role == DrawingSemanticRole.Cell));
        Assert.IsTrue(children.Any(id => bridge.TryGetNode(id, out var node) && node.Role == DrawingSemanticRole.Row && node.Name == "child"));
        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
        m.Scene.UpdateLayout();
        Assert.IsTrue(bridge.Snapshot().Any(node => node.Role == DrawingSemanticRole.TextBox), "An expander's inner editor must not be hidden by its outer semantic boundary.");
        var oldCell = bridge.GetTableCell(table.Id, 0, 0);
        source.Items = new[]
        {
            new TreeDataGridSourceTests.Node("replacement")
        };
        m.Scene.UpdateLayout();
        Assert.IsFalse(bridge.Invoke(oldCell));
    }

    [TestMethod]
    public void LogicalRowHeightPersistsOutsideTheViewportAndSurvivesInsertion()
    {
        using var m = new Mount();
        m.Source.Rows[500].Height = new GridLength(120);
        Assert.AreEqual(new GridLength(120), m.Source.Rows[500].Height);
        ((ObservableCollection<TreeDataGridSourceTests.Node>)m.Source.Items).Insert(0, new("inserted"));
        Assert.AreEqual(new GridLength(120), m.Source.Rows[501].Height);
        m.Grid.BringRowIntoView(501);
        m.Scene.UpdateLayout();
        Assert.AreEqual(120d, m.Grid.TryGetRow(501)!.LayoutRect.Height, .01);
    }

    [TestMethod]
    public void AReplacementTemplateCanOmitScrollingChromeWithoutReplacingThePresenter()
    {
        using var m = new Mount();
        m.Grid.Template = new DrawingControlTemplate(_ => new DrawingBorder { Child = new DrawingTreeDataGridRowsPresenter() }, context => context.RegisterName("PART_RowsPresenter", ((DrawingBorder)context.Root).Child!));
        m.Scene.UpdateLayout();
        Assert.IsNull(m.Grid.Scroll);
        Assert.IsNotNull(m.Grid.TryGetRow(0));
        Assert.IsTrue(m.Grid.RowsPresenter!.GetRealizedElements().Count() < 30);
    }

    [TestMethod]
    public void PositionalStylesUseLogicalIndexesAfterVirtualScrollingAndSorting()
    {
        using var m = new Mount();
        var selector = DrawingStyleSelector.ForType<DrawingTreeDataGridRow>().And(DrawingStyleSelector.NthChild(2, 1));
        m.Scene.Styles.Add(new DrawingStyleSheet(new[] { new DrawingStyleRule(selector, new[] { new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Blue) }) }));
        m.Grid.Scroll!.ScrollTo(15000);
        m.Scene.UpdateLayout();
        void AssertStripes()
        {
            foreach (var row in m.Grid.RowsPresenter!.GetRealizedElements().OfType<DrawingTreeDataGridRow>())
                Assert.AreEqual(row.RowIndex % 2 == 0, Equals(row.Background, Brushes.Blue), $"Row {row.RowIndex}");
        }

        AssertStripes();
        m.Source.SortBy(m.Source.Columns[0], ListSortDirection.Descending);
        m.Scene.UpdateLayout();
        AssertStripes();
    }

    [TestMethod]
    public void SoftKeyboardReturnValidatesAndRestoresGridFocusOnlyAfterCommit()
    {
        using var m = new Mount(column: new DrawingTreeDataGridTextColumn { Width = new GridLength(140), Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, int>(row => int.TryParse(row.Name, out var value) ? value : 0, (row, value) => row.Name = value.ToString()) });
        m.Scene.OnGotFocus(EventArgs.Empty);
        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
        var cell = (DrawingTreeDataGridTextCell)m.Grid.TryGetCell(0, 0)!;
        var editor = Descendants(cell).OfType<DrawingTextBox>().Single();
        Assert.IsNotNull(editor.ReturnCommand);
        editor.Text = "invalid";
        Assert.IsFalse(editor.PerformTextInputAction(MicroSugar.Mxui.Input.TextInputReturnKey.Done));
        Assert.IsTrue(cell.IsEditing);
        Assert.IsTrue(editor.IsFocused);
        editor.Text = "42";
        Assert.IsTrue(editor.PerformTextInputAction(MicroSugar.Mxui.Input.TextInputReturnKey.Done));
        Assert.AreEqual("42", m.Source.Items.First().Name);
        Assert.IsFalse(cell.IsEditing);
        Assert.AreSame(m.Grid, m.Scene.FocusedElement);
    }

    [TestMethod]
    public void PreparingRowsAndCellsCanReplaceTheSourceWithoutPublishingRetiredContainers()
    {
        using var m = new Mount();
        using var second = new DrawingFlatTreeDataGridSource<TreeDataGridSourceTests.Node>(new[] { new TreeDataGridSourceTests.Node("second") });
        second.Columns.Add(new DrawingTreeDataGridTextColumn { Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name) });
        var rowReplaced = false;
        m.Grid.RowPrepared += (_, _) =>
        {
            if (rowReplaced)
                return;
            rowReplaced = true;
            m.Grid.Source = second;
        };
        m.Grid.RowsPresenter!.ClearRealization();
        m.Grid.RowsPresenter.Synchronize();
        m.Scene.UpdateLayout();
        Assert.IsTrue(rowReplaced);
        Assert.AreEqual("second", ((TreeDataGridSourceTests.Node)m.Grid.TryGetRow(0)!.Model!).Name);
        var cellReplaced = false;
        m.Grid.CellPrepared += (_, _) =>
        {
            if (cellReplaced)
                return;
            cellReplaced = true;
            m.Grid.Source = m.Source;
        };
        m.Grid.TryGetRow(0)!.CellsPresenter!.ClearRealization();
        m.Grid.TryGetRow(0)!.CellsPresenter!.Synchronize();
        m.Scene.UpdateLayout();
        Assert.IsTrue(cellReplaced);
        Assert.AreEqual("Row 0000", ((TreeDataGridSourceTests.Node)m.Grid.TryGetRow(0)!.Model!).Name);
        Assert.IsTrue(m.Grid.TryGetRow(0)!.CellsPresenter!.GetRealizedElements().Cast<DrawingTreeDataGridCell>().All(cell => cell.RowIndex == 0));
    }

    [TestMethod]
    public void PresenterContainerThemesAndColumnTemplatesRemainStyleOverridable()
    {
        using var m = new Mount();
        var rows = m.Grid.RowsPresenter!;
        var theme = new DrawingControlTheme(typeof(DrawingTreeDataGridRow), new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.Scope, new[] { new DrawingStyleSetter(DrawingElement.MinHeightProperty, 64d) }) }));
        rows.ItemContainerTheme = theme;
        m.Scene.UpdateLayout();
        Assert.IsTrue(m.Grid.TryGetRow(0)!.LayoutRect.Height >= 64);
        rows.ItemContainerTheme = null;
        m.Scene.UpdateLayout();
        Assert.IsNull(m.Grid.TryGetRow(0)!.Theme);
        var declared = new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "column" });
        var skin = new DrawingDataTemplate(_ => new DrawingTextBlock { Text = "skin" });
        using var source = new DrawingFlatTreeDataGridSource<TreeDataGridSourceTests.Node>(new[] { new TreeDataGridSourceTests.Node("model") });
        source.Columns.Add(new DrawingTreeDataGridTemplateColumn { CellTemplate = declared });
        m.Grid.Source = source;
        m.Scene.UpdateLayout();
        var cell = (DrawingTreeDataGridTemplateCell)m.Grid.TryGetCell(0, 0)!;
        cell.SetStyleValue(DrawingContentControl.ContentTemplateProperty, skin);
        Assert.AreSame(skin, cell.ContentTemplate);
        source.Items = new[]
        {
            source.Items.First()
        };
        m.Scene.UpdateLayout();
        Assert.AreSame(skin, ((DrawingTreeDataGridTemplateCell)m.Grid.TryGetCell(0, 0)!).ContentTemplate);
        Assert.AreSame(m.Grid.Rows, m.Grid.GetValue(DrawingTreeDataGrid.RowsProperty));
        Assert.AreSame(m.Grid.Columns, m.Grid.GetValue(DrawingTreeDataGrid.ColumnsProperty));
    }

    [TestMethod]
    public void RuntimeInteractionSettingsRefreshHeaderStateAndCommandAvailability()
    {
        using var m = new Mount();
        var header = (DrawingTreeDataGridColumnHeader)m.Grid.ColumnHeadersPresenter!.TryGetElement(0)!;
        m.Grid.CanUserResizeColumns = true;
        Assert.IsTrue(header.CanUserResize);
        m.Grid.CanUserResizeColumns = false;
        Assert.IsFalse(header.CanUserResize);
        var changes = 0;
        m.Grid.SortCommand.CanExecuteChanged += (_, _) => changes++;
        m.Grid.IsEnabled = false;
        Assert.IsTrue(changes > 0);
        Assert.IsFalse(m.Grid.SortCommand.CanExecute(m.Source.Columns[0]));
    }

    private sealed class ReplaceOnMeasure(Action replace) : DrawingControl
    {
        private bool _replaced;
        protected override Size MeasureOverride(Size constraint)
        {
            if (!_replaced)
            {
                _replaced = true;
                replace();
            }

            return new(100, 24);
        }
    }

    [TestMethod]
    public void MeasuringHeaderContentCanReplaceADataSourceWithFewerColumns()
    {
        using var m = new Mount();
        using var replacement = new DrawingFlatTreeDataGridSource<TreeDataGridSourceTests.Node>(new[] { new TreeDataGridSourceTests.Node("replacement") });
        replacement.Columns.Add(new DrawingTreeDataGridTextColumn { Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name) });
        m.Source.Columns[0].Header = new ReplaceOnMeasure(() => m.Grid.Source = replacement);
        m.Scene.UpdateLayout();
        Assert.AreEqual("replacement", ((TreeDataGridSourceTests.Node)m.Grid.TryGetRow(0)!.Model!).Name);
    }

    [TestMethod]
    public void ActualWidthNotificationsMayRemoveAColumnWithoutCorruptingGeometry()
    {
        using var m = new Mount();
        var changed = false;
        m.Source.Columns[0].PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DrawingTreeDataGridColumn.ActualWidth) && !changed)
            {
                changed = true;
                m.Source.Columns.RemoveAt(1);
            }
        };
        m.Source.Columns[0].Width = new GridLength(180);
        m.Scene.UpdateLayout();
        Assert.IsTrue(changed);
        Assert.AreEqual(1, m.Source.Columns.Count);
        Assert.AreEqual(180d, m.Source.Columns[0].ActualWidth, .01);
        Assert.IsNull(m.Grid.ColumnHeadersPresenter!.TryGetElement(1));
    }

    [TestMethod]
    public void ReadingADirectCellCanReplaceTheSourceWithoutPublishingItsRetiredEntry()
    {
        using var m = new Mount(true);
        using var replacement = new DrawingFlatTreeDataGridSource<TreeDataGridSourceTests.Node>(new[] { new TreeDataGridSourceTests.Node("replacement") });
        replacement.Columns.Add(new DrawingTreeDataGridTextColumn { UseDrawnCells = true, Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name) });
        var replaced = false;
        ((DrawingTreeDataGridTextColumn)m.Source.Columns[0]).Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row =>
        {
            if (!replaced)
            {
                replaced = true;
                m.Grid.Source = replacement;
            }

            return row.Name;
        });
        m.Scene.UpdateLayout();
        Assert.IsTrue(replaced);
        Assert.AreEqual("replacement", ((TreeDataGridSourceTests.Node)m.Grid.TryGetRow(0)!.Model!).Name);
    }

    [TestMethod]
    public void DirectDrawingCellsReceiveRealScenePointerHitsAndDoubleTapEditing()
    {
        using var m = new Mount(true);
        m.Scene.OnGotFocus(EventArgs.Empty);
        var presenter = m.Grid.TryGetRow(0)!.CellsPresenter!;
        var bounds = DrawingVisualGeometry.GetBounds(m.Scene, presenter)!.Value;
        var point = new Point(bounds.X + 20, bounds.Y + 12);
        Assert.AreSame(presenter, m.Scene.HitTest(point));
        for (var i = 0; i < 2; i++)
        {
            m.Scene.OnPointerPressed(new(MicroSugar.Mxui.Input.PointerPhase.Pressed, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { Button = MicroSugar.Mxui.Input.MouseButton.Left, X = point.X, Y = point.Y });
            m.Scene.OnPointerReleased(new(MicroSugar.Mxui.Input.PointerPhase.Released, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { Button = MicroSugar.Mxui.Input.MouseButton.Left, X = point.X, Y = point.Y });
        }

        Assert.AreEqual(new DrawingTreeDataGridIndexPath(0), m.Grid.SelectedIndex);
        Assert.IsTrue(((DrawingTreeDataGridCell)m.Grid.TryGetCell(0, 0)!).IsEditing);
    }

    [TestMethod]
    public void TabContinuesPastDirectToggleAndReadonlyColumnsToTheNextEditor()
    {
        using var m = new Mount();
        m.Scene.OnGotFocus(EventArgs.Empty);
        m.Source.Columns.Insert(1, new DrawingTreeDataGridCheckBoxColumn { Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, bool>(_ => true, (_, _) =>
        {
        }) });
        m.Source.Columns.Add(new DrawingTreeDataGridTextColumn { Width = new GridLength(140), Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, string>(row => row.Name, (row, value) => row.Name = value) });
        m.Scene.UpdateLayout();
        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
        var editor = Descendants(m.Grid.TryGetCell(0, 0)!).OfType<DrawingTextBox>().Single();
        editor.Text = "tab value";
        var key = new KeyEventArgs(MicroSugar.Mxui.Input.Key.Tab)
        {
            IsTextInputReserved = true
        };
        m.Scene.OnKeyDown(key);
        Assert.IsTrue(key.Handled);
        Assert.IsTrue(((DrawingTreeDataGridCell)m.Grid.TryGetCell(3, 0)!).IsEditing);
        Assert.AreEqual("tab value", m.Source.Items.First().Name);
    }

    [TestMethod]
    public void ReorderingMixedColumnsPreservesTheirContainerKindsAndActiveEditor()
    {
        using var m = new Mount();
        m.Source.Columns.Add(new DrawingTreeDataGridCheckBoxColumn { Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, bool>(_ => true, (_, _) =>
        {
        }) });
        m.Scene.UpdateLayout();
        var original = m.Grid.TryGetCell(0, 0)!;
        Assert.IsTrue(m.Grid.BeginEdit(0, 0));
        m.Source.Columns.Move(0, 2);
        m.Scene.UpdateLayout();
        Assert.AreSame(original, m.Grid.TryGetCell(2, 0));
        Assert.IsInstanceOfType<DrawingTreeDataGridCheckBoxCell>(m.Grid.TryGetCell(1, 0));
        Assert.IsTrue(((DrawingTreeDataGridCell)original).IsEditing);
        Assert.AreEqual(2, ((DrawingTreeDataGridCell)original).ColumnIndex);
    }

    [TestMethod]
    public void DirectCellReorderResizeAndScrollInvalidateCachedDrawingCommands()
    {
        using var m = new Mount(true);
        m.Source.Columns.Add(new DrawingTreeDataGridCheckBoxColumn { Width = new GridLength(140), Binding = new DrawingTreeDataGridBinding<TreeDataGridSourceTests.Node, bool>(_ => true) });
        m.Scene.UpdateLayout();
        var presenter = m.Grid.TryGetRow(0)!.CellsPresenter!;
        var revision = (IDrawingRenderRevision)presenter;
        var previous = revision.DrawingContentVersion;
        m.Source.Columns.Move(0, 2);
        m.Scene.UpdateLayout();
        Assert.IsTrue(revision.DrawingContentVersion > previous, "Reordering must discard text at the retired column position.");
        previous = revision.DrawingContentVersion;
        m.Source.Columns[0].Width = new GridLength(1200);
        m.Scene.UpdateLayout();
        Assert.IsTrue(revision.DrawingContentVersion > previous);
        previous = revision.DrawingContentVersion;
        m.Grid.Scroll!.ScrollTo(120, 0);
        m.Scene.UpdateLayout();
        Assert.IsTrue(revision.DrawingContentVersion > previous, "Scrolling must update direct-cell command coordinates.");
        previous = revision.DrawingContentVersion;
        m.Grid.FrozenColumnCount = 1;
        m.Scene.UpdateLayout();
        Assert.IsTrue(revision.DrawingContentVersion > previous, "Changing the frozen area must update direct-cell clipping.");
    }

    [TestMethod]
    public void MovingDeclarativeColumnsKeepsDrawingAndReplacementSourceInTheSameOrder()
    {
        using var m = new Mount(true);
        var columns = m.Source.Columns.ToArray();
        m.Grid.Source = null;
        m.Grid.ItemsSource = m.Source.Items;
        m.Grid.Columns.AddRange(columns);
        m.Grid.CanUserReorderColumns = true;
        m.Scene.UpdateLayout();
        Assert.IsTrue(m.Grid.MoveColumn(0, 1));
        Assert.AreSame(columns[0], m.Grid.Columns[1]);
        m.Grid.ItemsSource = m.Source.Items.ToArray();
        m.Scene.UpdateLayout();
        Assert.AreSame(columns[0], m.Grid.Columns[1]);
        Assert.IsTrue(m.Grid.BeginEdit(1, 0));
    }

    [TestMethod, DataRow(false), DataRow(true)]
    public void RemovingAnAppearanceStyleRestoresTheDefaultTemplateAndLiveCells(bool batchStyles)
    {
        using var m = new Mount(true);
        var original = m.Grid.Template;
        var card = new DrawingControlTemplate(_ => new DrawingScrollViewer { Content = new DrawingTreeDataGridRowsPresenter() }, context =>
        {
            var scroll = (DrawingScrollViewer)context.Root;
            context.RegisterName("PART_ScrollViewer", scroll);
            context.RegisterName("PART_RowsPresenter", (DrawingTreeDataGridRowsPresenter)scroll.Content!);
        });
        var rowTheme = new DrawingControlTheme(typeof(DrawingTreeDataGridRow), template:
            new DrawingControlTemplate(_ => new DrawingTreeDataGridCellsPresenter(),
                context => context.RegisterName("PART_CellsPresenter", context.Root)));
        m.Scene.Styles.Add(new DrawingStyleSheet([
            new(DrawingStyleSelector.ForId("cards"), [
                new(DrawingTreeDataGrid.RowThemeProperty, rowTheme),
                new(DrawingTreeDataGrid.PreferCellTemplatesProperty, true),
                new(DrawingTemplatedControl.TemplateProperty, card)])
        ]));
        DrawingTreeDataGridRowsPresenter? outgoing = null;
        var obsoletePreparations = 0;
        m.Grid.RowPrepared += (_, _) =>
        {
            if (ReferenceEquals(m.Grid.RowsPresenter, outgoing)) obsoletePreparations++;
        };
        void ChangeAppearance(string styleId)
        {
            outgoing = m.Grid.RowsPresenter;
            using (batchStyles ? DrawingStyles.BeginUpdate() : null)
                m.Grid.StyleId = styleId;
            m.Scene.UpdateLayout();
            Assert.IsNotNull(outgoing);
            Assert.IsTrue(outgoing.IsDisposed);
        }

        for (var i = 0; i < 3; i++)
        {
            ChangeAppearance("cards");
            Assert.AreSame(card, m.Grid.Template);
            Assert.IsNotNull(m.Grid.TryGetCell(0, 0));
            ChangeAppearance("table");
            Assert.AreSame(original, m.Grid.Template);
            Assert.IsNotNull(m.Grid.RowsPresenter);
            Assert.IsNotNull(m.Grid.ColumnHeadersPresenter);
            Assert.IsTrue(m.Grid.RowsPresenter.GetRealizedElements().Any());
            Assert.IsTrue(m.Grid.RowsPresenter.LayoutRect.Height > 100);
        }
        Console.WriteLine($"Rows prepared in the outgoing template: {obsoletePreparations}");
        Assert.AreEqual(0, obsoletePreparations, "An appearance change must not rebuild rows in a presenter it is replacing.");
    }

    [TestMethod]
    public void ChangingSelectionDoesNotInvalidateUnchangedRowsOrReprojectTheSource()
    {
        using var m = new Mount();
        var row = m.Grid.TryGetRow(5)!;
        var invalidations = 0;
        row.Invalidated += (_, _) => invalidations++;
        var version = m.Source.Version;
        m.Grid.SelectedIndex = 1;
        Assert.AreEqual(0, invalidations);
        Assert.AreEqual(version, m.Source.Version);
        m.Source.RowSelection!.SingleSelect = false;
        m.Source.RowSelection.Select(2);
        Assert.IsTrue(((DrawingTreeDataGridCell)m.Grid.TryGetCell(0, 1)!).IsEffectivelySelected);
        Assert.IsTrue(((DrawingTreeDataGridCell)m.Grid.TryGetCell(0, 2)!).IsEffectivelySelected);
    }

    [TestMethod]
    public void BringingAnUnmeasuredLastRowIntoViewSettlesItsActualHeightAndPreservesHorizontalOffset()
    {
        using var m = new Mount();
        m.Grid.RowTheme = new DrawingControlTheme(typeof(DrawingTreeDataGridRow), new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.Scope, new[] { new DrawingStyleSetter(DrawingElement.MinHeightProperty, 64d) }) }));
        m.Source.Columns[0].Width = new GridLength(1200);
        m.Scene.UpdateLayout();
        m.Grid.Scroll!.ScrollTo(200, 0);
        Assert.IsNotNull(m.Grid.BringRowIntoView(999));
        m.Scene.UpdateLayout();
        var row = m.Grid.TryGetRow(999)!;
        Assert.IsTrue(row.LayoutRect.Y >= -.5);
        Assert.IsTrue(row.LayoutRect.Bottom <= m.Grid.RowsPresenter!.Viewport.Height + .5, $"{row.LayoutRect} vs {m.Grid.RowsPresenter.Viewport}");
        Assert.AreEqual(200d, m.Grid.Scroll.HorizontalOffset, .01);
    }

    private static IEnumerable<IDrawingElement> Descendants(IDrawingElement root)
    {
        yield return root;
        if (root is IDrawingContainer container)
            foreach (var child in container.Children)
                foreach (var descendant in Descendants(child))
                    yield return descendant;
    }

    private sealed record EqualityModel(int Id);
}
