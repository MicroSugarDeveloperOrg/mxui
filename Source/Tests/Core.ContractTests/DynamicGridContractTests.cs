using System.Collections.ObjectModel;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DynamicGridContractTests
{
    IMxuiApplication? _previousApplication;
    // These are synchronous headless layout tests, not a message-loop dispatcher fixture.
    // Do not reuse an application whose synchronization context was captured by another test.
    [TestInitialize]
    public void IsolateApplication() { _previousApplication = MxuiApplication.SharedApplication; MxuiApplication.SharedApplication = null!; }
    [TestCleanup]
    public void RestoreApplication() => MxuiApplication.SharedApplication = _previousApplication!;
    private static double SecondColumn(DrawingGrid grid)
    { grid.Measure(300, 80); grid.Arrange(new Rect(0, 0, 300, 80)); return ((DrawingElement)grid.Children[0]).LayoutRect.X; }
    private static DrawingGrid MakeGrid(IList<ColumnDefinition> columns)
    {
        var grid = new DrawingGrid { ColumnDefinitions = columns };
        var cell = new DrawingPanel(); DrawingGrid.SetColumn(cell, 1); grid.Children.Add(cell); return grid;
    }
    [TestMethod]
    public void ObservableInsertRemoveReplaceMoveResetAndMemberChangesReflow()
    {
        var columns = new ObservableCollection<ColumnDefinition> { new(50), new(GridLength.Star(1)) };
        using var grid = MakeGrid(columns);
        Assert.AreEqual(50d, SecondColumn(grid));
        columns[0].Width = GridLength.Pixels(70); Assert.AreEqual(70d, SecondColumn(grid));
        columns.Insert(0, new(20)); Assert.AreEqual(20d, SecondColumn(grid));
        columns.RemoveAt(0); Assert.AreEqual(70d, SecondColumn(grid));
        columns[0] = new(40); Assert.AreEqual(40d, SecondColumn(grid));
        columns.Add(new(30)); columns.Move(2, 0); Assert.AreEqual(30d, SecondColumn(grid));
        columns.Clear(); Assert.AreEqual(150d, SecondColumn(grid));
    }
    [TestMethod]
    public void SharedDefinitionsNotifyBothGridsAndOldSourcesDetach()
    {
        var old = new ColumnDefinitionCollection { new(40), new(GridLength.Star(1)) };
        using var first = MakeGrid(old); using var second = MakeGrid(old);
        old[0].Width = GridLength.Pixels(60);
        Assert.AreEqual(60d, SecondColumn(first)); Assert.AreEqual(60d, SecondColumn(second));
        first.ColumnDefinitions = new ColumnDefinitionCollection { new(90), new(GridLength.Star(1)) };
        old[0].Width = GridLength.Pixels(70);
        Assert.AreEqual(90d, SecondColumn(first)); Assert.AreEqual(70d, SecondColumn(second));
        first.Dispose(); Assert.AreEqual(2, first.ColumnDefinitions.Count);
        old[0].Width = GridLength.Pixels(80); Assert.AreEqual(80d, SecondColumn(second));
    }
    [TestMethod]
    public void NativeGridBorrowsCollectionWithoutAppendingImplicitTracks()
    {
        TestAppContext.EnsureInitialized();
        var columns = new ColumnDefinitionCollection { new(40) };
        using var grid = new Grid { ColumnDefinitions = columns };
        var cell = new Panel(); Grid.SetColumn(cell, 2); grid.Children.Add(cell);
        grid.Measure(300, 80); grid.Arrange(new Rect(0, 0, 300, 80));
        Assert.AreEqual(1, columns.Count);
        columns.Add(new(60)); grid.Measure(300, 80); grid.Arrange(new Rect(0, 0, 300, 80));
        Assert.AreEqual(100d, cell.LayoutRect.X);
        grid.Dispose(); Assert.AreEqual(2, columns.Count);
        columns.Clear();
    }
    [TestMethod]
    public void TypedExplicitSourceBindingWorksForNativeAndDrawingAndReleases()
    {
        TestAppContext.EnsureInitialized();
        var model = new RenderSampleBindingModel();
        using var native = new Grid(); using var drawing = new DrawingGrid();
        native.SetBinding(Grid.ColumnDefinitionsProperty, new TypedBinding<RenderSampleBindingModel, IList<ColumnDefinition>>(model, static source => source.Columns, nameof(model.Columns)));
        drawing.SetBinding(DrawingGrid.ColumnDefinitionsProperty, new TypedBinding<RenderSampleBindingModel, IList<ColumnDefinition>>(model, static source => source.Columns, nameof(model.Columns)));
        var next = new ColumnDefinitionCollection { new(90) }; model.Columns = next;
        Assert.AreSame(next, native.ColumnDefinitions); Assert.AreSame(next, drawing.ColumnDefinitions);
        drawing.ClearAllBindings(); var detached = drawing.ColumnDefinitions; model.Columns = new ColumnDefinitionCollection();
        Assert.AreSame(detached, drawing.ColumnDefinitions); Assert.AreEqual(0, native.ColumnDefinitions.Count);
    }
    [TestMethod]
    public void GeneratedSampleUpdatesWholeCollectionsAndDefinitionBindings()
    {
        TestAppContext.EnsureInitialized(); using var window = new RenderSampleWindow();
        var grid = (DrawingGrid)((DrawingStack)window.DynamicGridScene.Children[0]).Children[1];
        Assert.AreSame(window.BindingExample.Columns, grid.ColumnDefinitions);
        Assert.AreSame(window.BindingExample.Columns, window.NativeDynamicGrid.ColumnDefinitions);
        Assert.AreEqual(GridLength.Pixels(28), grid.RowDefinitions[0].Height);
        window.BindingExample.AdvanceGrid(); Assert.AreEqual(GridLength.Pixels(40), grid.RowDefinitions[0].Height);
        window.BindingExample.AdvanceGrid(); Assert.AreEqual(3, grid.ColumnDefinitions.Count);
        window.BindingExample.AdvanceGrid(); Assert.AreEqual(2, grid.ColumnDefinitions.Count);
        Assert.AreSame(window.BindingExample.Columns, window.NativeDynamicGrid.ColumnDefinitions);
        var row = grid.RowDefinitions[0]; grid.RowDefinitions.Clear();
        Assert.AreEqual(ValueSource.Default, row.GetValueSource(RowDefinition.HeightProperty));
    }
    [TestMethod]
    public void ResourceReplacementAndScopedDefinitionLifetimeFollowTheGrid()
    {
        using var grid = MakeGrid(new ColumnDefinitionCollection { new(20), new(GridLength.Star(1)) });
        grid.Resources["columns"] = grid.ColumnDefinitions;
        grid.SetDynamicResource(DrawingGrid.ColumnDefinitionsProperty, "columns");
        var replacement = new ColumnDefinitionCollection { new(60), new(GridLength.Star(1)) };
        grid.Resources["columns"] = replacement;
        Assert.AreSame(replacement, grid.ColumnDefinitions);
        grid.Resources["width"] = GridLength.Pixels(80);
        grid.BindDefinitionResource(replacement[0], ColumnDefinition.WidthProperty, "width");
        Assert.AreEqual(80d, SecondColumn(grid));
        grid.Resources["width"] = GridLength.Pixels(100);
        Assert.AreEqual(100d, SecondColumn(grid));
        var removed = replacement[0]; replacement.RemoveAt(0);
        Assert.AreEqual(ValueSource.Default, removed.GetValueSource(ColumnDefinition.WidthProperty));
        grid.Resources["width"] = GridLength.Pixels(120);
        Assert.AreEqual(GridLength.Star(1), removed.Width);
        grid.Dispose(); Assert.AreEqual(1, replacement.Count);
    }
    [TestMethod]
    public void NonvisualDefinitionResourcesFollowLocalAndInheritedThemes()
    {
        using var parent = new DrawingPanel(); using var grid = new DrawingGrid(); parent.Children.Add(grid);
        var row = new RowDefinition(); grid.RowDefinitions.Add(row);
        grid.Resources.ThemeDictionaries["light"] = new DrawingResourceDictionary { ["height"] = GridLength.Pixels(20) };
        grid.Resources.ThemeDictionaries["dark"] = new DrawingResourceDictionary { ["height"] = GridLength.Pixels(40) };
        grid.BindDefinitionResource(row, RowDefinition.HeightProperty, "height");
        Assert.AreEqual(GridLength.Pixels(20), row.Height);
        parent.ThemeVariant = "dark"; Assert.AreEqual(GridLength.Pixels(40), row.Height);
        grid.ThemeVariant = "light"; Assert.AreEqual(GridLength.Pixels(20), row.Height);
        grid.Dispose(); parent.ThemeVariant = "light";
        Assert.AreEqual(ValueSource.Default, row.GetValueSource(RowDefinition.HeightProperty));
    }
    [TestMethod]
    public void DefinitionBindingSwitchesContextAndOneTimeStopsUpdating()
    {
        using var grid = new DrawingGrid(); var row = new RowDefinition(); grid.RowDefinitions.Add(row);
        var path = new DrawingBindingPathSegment(typeof(RenderSampleBindingModel), static source => ((RenderSampleBindingModel)source).TrackHeight, nameof(RenderSampleBindingModel.TrackHeight));
        grid.BindDefinition(row, RowDefinition.HeightProperty, null, path);
        var first = new RenderSampleBindingModel(); grid.DataContext = first;
        Assert.AreEqual(GridLength.Pixels(28), row.Height);
        var second = new RenderSampleBindingModel { TrackHeight = GridLength.Pixels(70) }; grid.DataContext = second;
        first.TrackHeight = GridLength.Pixels(90); Assert.AreEqual(GridLength.Pixels(70), row.Height);
        second.TrackHeight = GridLength.Pixels(80); Assert.AreEqual(GridLength.Pixels(80), row.Height);
        grid.BindDefinition(row, RowDefinition.HeightProperty, new DrawingBindingValueOptions(false, null, false, null, mode: BindingMode.OneTime), path);
        second.TrackHeight = GridLength.Pixels(100); Assert.AreEqual(GridLength.Pixels(80), row.Height);
        grid.Dispose(); Assert.AreEqual(ValueSource.Default, row.GetValueSource(RowDefinition.HeightProperty));
        second.TrackHeight = GridLength.Pixels(120); Assert.AreEqual(GridLength.Star(1), row.Height);
    }
    [TestMethod]
    public void DefaultCollectionsAreStableAndIndependentAndOneTimeBorrowsTheSelectedCollection()
    {
        using var first = new DrawingGrid(); using var second = new DrawingGrid();
        var rows = first.RowDefinitions; rows.Add(new RowDefinition());
        Assert.AreSame(rows, first.RowDefinitions);
        Assert.AreEqual(0, second.RowDefinitions.Count);
        Assert.AreNotSame(first.RowDefinitions, second.RowDefinitions);
        var model = new RenderSampleBindingModel(); var selected = model.Columns;
        first.SetBinding(DrawingGrid.ColumnDefinitionsProperty, new TypedBinding<RenderSampleBindingModel, IList<ColumnDefinition>>(model, static source => source.Columns, nameof(model.Columns), BindingMode.OneTime));
        model.Columns = new ColumnDefinitionCollection();
        Assert.AreSame(selected, first.ColumnDefinitions);
        selected.Add(new(30)); Assert.AreEqual(3, first.ColumnDefinitions.Count);
    }
    [TestMethod]
    public void DefinitionConstraintsAndCollectionValidationRejectInvalidInput()
    {
        using var grid = new DrawingGrid(); var old = grid.RowDefinitions;
        grid.RowDefinitions = null!;
        Assert.AreSame(old, grid.RowDefinitions);
        var rows = new RowDefinitionCollection { new() };
        Assert.ThrowsExactly<InvalidOperationException>(() => rows.Add(rows[0]));
        Assert.ThrowsExactly<ArgumentNullException>(() => rows.Add(null!));
        Assert.AreEqual(1, rows.Count);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(false, false)]
    public void ZeroStarKeepsStarSemanticsForGroupsAndSpans(bool horizontal, bool grouped)
    {
        double First(double weight)
        {
            using var scope = new DrawingPanel();
            DrawingGrid.SetIsSharedSizeScope(scope, true);
            using var grid = new DrawingGrid();
            scope.Children.Add(grid);
            var child = new DrawingBorder { Width = 90, Height = 90 };
            grid.Children.Add(child);
            if (!grouped)
            {
                if (horizontal) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                else grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                if (horizontal) DrawingGrid.SetColumnSpan(child, 2);
                else DrawingGrid.SetRowSpan(child, 2);
            }
            var group = grouped ? "Content" : null;
            if (horizontal)
                grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(weight)) { SharedSizeGroup = group });
            else
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(weight)) { SharedSizeGroup = group });
            grid.Measure(300, 300);
            grid.Arrange(new Rect(0, 0, 300, 300));
            return horizontal ? grid.GetArrangedTracks(Orientation.Horizontal)[0].Width
                              : grid.GetArrangedTracks(Orientation.Vertical)[0].Height;
        }

        var reference = First(1);
        Assert.AreEqual(grouped ? 90d : 0d, reference);
        Assert.AreEqual(reference, First(0));
    }

    [TestMethod]
    public void ZeroStarBindingReservesMinimumAndRedistributes()
    {
        var source = new ColumnDefinition(GridLength.Star(0));
        var track = new ColumnDefinition { MinWidth = 12 };
        track.SetBinding(ColumnDefinition.WidthProperty, new TypedBinding<ColumnDefinition, GridLength>(
            source, static definition => definition.Width, nameof(source.Width)));
        using var grid = MakeGrid(new ColumnDefinitionCollection { track, new(GridLength.Star(1)) });
        Assert.AreEqual(12d, SecondColumn(grid));
        source.Width = GridLength.Star(2);
        Assert.AreEqual(200d, SecondColumn(grid));
        source.Width = GridLength.Star(0);
        Assert.AreEqual(12d, SecondColumn(grid));
        Assert.AreEqual(288d, grid.GetArrangedTracks(Orientation.Horizontal)[1].Width);
    }

    [TestMethod]
    public void ZeroStarSpansStayFiniteInSharedAndUnboundedLayout()
    {
        using var scope = new DrawingStack();
        DrawingGrid.SetIsSharedSizeScope(scope, true);
        using var grid = new DrawingGrid();
        scope.Children.Add(grid);
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(0)) { SharedSizeGroup = "X" });
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(0)));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(0)));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(0)) { MinHeight = 7 });
        var child = new DrawingBorder { Width = 140, Height = 40 };
        DrawingGrid.SetColumnSpan(child, 2);
        DrawingGrid.SetRowSpan(child, 2);
        grid.Children.Add(child);
        grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(140d, grid.DesiredSize.Width);
        Assert.AreEqual(40d, grid.DesiredSize.Height);
        grid.Arrange(new Rect(0, 0, 300, 100));
        Assert.AreEqual(0d, grid.GetArrangedTracks(Orientation.Horizontal).Sum(track => track.Width));
        Assert.AreEqual(7d, grid.GetArrangedTracks(Orientation.Vertical).Sum(track => track.Height));
    }

    [TestMethod]
    public void NativeZeroStarUsesContentThenReservesMinimum()
    {
        TestAppContext.EnsureInitialized();
        using var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(0)) { MinWidth = 12 });
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star(0)) { MinHeight = 7 });
        grid.Children.Add(new Button { Width = 140, Height = 40 });
        grid.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(140d, grid.DesiredSize.Width);
        Assert.AreEqual(40d, grid.DesiredSize.Height);
        grid.Measure(300, 100);
        grid.Arrange(new Rect(0, 0, 300, 100));
        Assert.AreEqual(12d, grid.DesiredSize.Width);
        Assert.AreEqual(7d, grid.DesiredSize.Height);
    }
}
