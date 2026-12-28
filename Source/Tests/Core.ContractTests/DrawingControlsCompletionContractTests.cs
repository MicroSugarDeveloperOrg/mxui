using System.Collections;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public partial class DrawingControlsCompletionContractTests
{
    [TestMethod]
    public void LogicalSnapshotsAreReadOnlyStableAndInvalidateOnMembershipChanges()
    {
        using var panel = new DrawingPanel(); using var first = new DrawingTextBlock(); using var second = new DrawingTextBlock();
        panel.Children.Add(first); var snapshot = panel.LogicalChildren;
        Assert.AreSame(snapshot, panel.LogicalChildren);
        Assert.Throws<NotSupportedException>(() => ((IList<IDrawingElement>)snapshot)[0] = second);
        panel.Children.Add(second); Assert.AreEqual(1, snapshot.Count); Assert.AreEqual(2, panel.LogicalChildren.Count);
        panel.Children.Remove(first); Assert.AreEqual(1, panel.LogicalChildren.Count); Assert.AreSame(second, panel.LogicalChildren[0]);
    }

    [TestMethod]
    public void CalendarMultipleSelectionAndNoneModeKeepScalarAndCollectionConsistent()
    {
        using var calendar = new DrawingCalendar { SelectionMode = CalendarSelectionMode.MultipleRange };
        var date = new DateTime(2026, 10, 7);
        Assert.IsTrue(calendar.SelectDate(date)); Assert.IsTrue(calendar.SelectDate(date.AddDays(2)));
        Assert.AreEqual(2, calendar.SelectedDates.Count); Assert.AreEqual(date, calendar.SelectedDate);
        Assert.IsTrue(calendar.SelectDate(date)); Assert.AreEqual(date.AddDays(2), calendar.SelectedDate);
        calendar.SelectedDates.Add(date.AddHours(12)); Assert.IsTrue(calendar.SelectedDates.Contains(date));
        calendar.SelectionMode = CalendarSelectionMode.None;
        Assert.AreEqual(0, calendar.SelectedDates.Count); Assert.IsNull(calendar.SelectedDate);
        calendar.SelectedDate = date; Assert.IsNull(calendar.SelectedDate); Assert.IsFalse(calendar.SelectDate(date));
    }

    [TestMethod]
    public void CalendarRangeIsAtomicBoundedAndRejectsBlackouts()
    {
        using var calendar = new DrawingCalendar { SelectionMode = CalendarSelectionMode.SingleRange };
        var date = new DateTime(2026, 10, 7); var notifications = 0;
        calendar.SelectedDatesChanged += (_, _) => notifications++;
        Assert.IsTrue(calendar.SelectRange(date.AddDays(2), date)); Assert.AreEqual(3, calendar.SelectedDates.Count); Assert.AreEqual(1, notifications);
        calendar.BlackoutDates.Add(new(date.AddDays(5), date.AddDays(6))); var retained = calendar.SelectedDates.ToArray();
        Assert.IsFalse(calendar.SelectRange(date, date.AddDays(7))); CollectionAssert.AreEqual(retained, calendar.SelectedDates.ToArray());
        Assert.IsFalse(calendar.SelectRange(DateTime.MinValue, DateTime.MaxValue));
        calendar.SelectionMode = CalendarSelectionMode.MultipleRange;
        Assert.IsTrue(calendar.SelectRange(date.AddDays(9), date.AddDays(10), add: true)); Assert.AreEqual(5, calendar.SelectedDates.Count);
    }

    [TestMethod]
    public void CalendarCollectionRejectsInvalidModesBeforePublishingAndKeepsContiguousRanges()
    {
        using var calendar = new DrawingCalendar(); var date = new DateTime(2026, 10, 7); var notifications = 0;
        calendar.SelectedDates.CollectionChanged += (_, _) => notifications++;
        calendar.SelectedDates.Add(date); Assert.AreEqual(1, notifications);
        Assert.Throws<ArgumentException>(() => calendar.SelectedDates.Add(date.AddDays(1))); Assert.AreEqual(1, notifications);
        Assert.IsTrue(calendar.SelectDate(date.AddDays(2))); Assert.AreEqual(date.AddDays(2), calendar.SelectedDate);
        calendar.SelectionMode = CalendarSelectionMode.SingleRange; Assert.IsTrue(calendar.SelectRange(date, date.AddDays(3)));
        Assert.Throws<ArgumentException>(() => calendar.SelectedDates.Remove(date.AddDays(1))); Assert.AreEqual(4, calendar.SelectedDates.Count);
        calendar.BlackoutDates.Add(new(date.AddDays(2), date.AddDays(2))); Assert.AreEqual(2, calendar.SelectedDates.Count);
    }

    [TestMethod]
    public void CalendarKeyboardExtendsTheRangeEndpointAndRangePickerSupportsGregorianBoundaries()
    {
        using var calendar = new DrawingCalendar { SelectionMode = CalendarSelectionMode.SingleRange };
        var date = new DateTime(2026, 10, 7); calendar.SelectDate(date);
        calendar.OnKeyDown(new(Key.Right, ModifierKeys.Shift)); calendar.OnKeyDown(new(Key.Right, ModifierKeys.Shift));
        Assert.AreEqual(3, calendar.SelectedDates.Count); Assert.AreEqual(date.AddDays(2), calendar.DisplayDate);
        using var picker = new DrawingDateRangePicker { CultureName = "ar-SA", SelectedRange = new(DateTime.MinValue, DateTime.MinValue.AddDays(1)) };
        Assert.IsTrue(picker.Text.Length > 0);
    }

    [TestMethod]
    public void DateRangePickerCommitsTwoCalendarClicksAndDoesNotPublishAfterCallbackDisposal()
    {
        using var picker = new DrawingDateRangePicker(); var date = new DateTime(2026, 10, 7);
        picker.IsDropDownOpen = true; // The picker attaches its retained body lazily on first open.
        var calendar = (DrawingCalendar)picker.LogicalChildren.OfType<DrawingPopup>().Single().Content!;
        calendar.SelectDate(date.AddDays(3)); Assert.IsNull(picker.SelectedRange);
        calendar.SelectDate(date); Assert.AreEqual(new DateRange(date, date.AddDays(3)), picker.SelectedRange);
        Assert.AreEqual(4, calendar.SelectedDates.Count);
        var notices = 0; picker.SelectedRangeChanged += (_, _) => notices++;
        picker.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(DrawingDateRangePicker.Text)) picker.Dispose(); };
        picker.SelectedRange = new(date, date.AddDays(5)); Assert.IsTrue(picker.IsDisposed); Assert.AreEqual(0, notices);
        using var detached = new DrawingCalendar(); var dateNotices = 0;
        detached.SelectedDateChanged += (_, _) => detached.Dispose(); detached.SelectedDatesChanged += (_, _) => dateNotices++;
        Assert.IsFalse(detached.SelectDate(date)); Assert.AreEqual(0, dateNotices);
    }

    [TestMethod]
    public void PaginationClampsRangesPublishesOnceAndDoesNotEnumerateData()
    {
        using var pager = new DrawingPagination { TotalItems = int.MaxValue, PageSize = 1 };
        Assert.AreEqual(int.MaxValue, pager.PageCount); Assert.IsTrue(pager.NavigateTo(int.MaxValue));
        var changes = new List<PaginationChangedEventArgs>(); pager.PageChanged += (_, args) => changes.Add(args);
        pager.TotalItems = 25; Assert.AreEqual(25, pager.CurrentPage); Assert.AreEqual(1, changes.Count);
        pager.PageSize = 10; Assert.AreEqual(3, pager.PageCount); Assert.AreEqual(3, pager.CurrentPage); Assert.AreEqual(2, changes.Count);
        Assert.IsFalse(pager.NavigateTo(4)); pager.PageSize = 0; Assert.AreEqual(10, pager.PageSize);
        pager.OnKeyDown(new(Key.Home)); Assert.AreEqual(1, pager.CurrentPage);
        pager.OnKeyDown(new(Key.End)); Assert.AreEqual(3, pager.CurrentPage);
        pager.TotalItems = 0; Assert.AreEqual(1, pager.PageCount); Assert.AreEqual(1, pager.CurrentPage);
        pager.IsEnabled = false; Assert.IsFalse(pager.NavigateTo(1));
    }

    [TestMethod]
    public void PaginationRetainsBoundedButtonsAcrossLargePageCountsAndTemplateReplacement()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var pager = new DrawingPagination { TotalItems = int.MaxValue, PageSize = 1, ShowQuickJumper = true, ShowSizeChanger = true };
        scene.Children.Add(pager);
        var parts = pager.TemplateNameScope!; var pages = parts.Get<DrawingStack>("PART_Pages");
        pager.NavigateTo(100); var buttons = pages.Children.ToArray(); Assert.IsTrue(buttons.Length <= 9);
        pager.NavigateTo(int.MaxValue); CollectionAssert.AreEqual(buttons, pages.Children.ToArray()); Assert.IsFalse(parts.Get<DrawingButton>("PART_Next").IsEnabled);
        pager.IsSimple = true; Assert.IsFalse(pages.IsVisible);
        pager.Template = MinimalPaginationTemplate(); Assert.IsTrue(pages.IsDisposed);
        pager.NavigateTo(1); Assert.AreEqual(1, pager.CurrentPage);
    }

    [TestMethod]
    public void PaginationStopsPublishingToPartsDisposedByReentrantTemplateReplacement()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var pager = new DrawingPagination { TotalItems = 20000, ShowSizeChanger = true }; scene.Children.Add(pager);
        var options = pager.TemplateNameScope!.Get<DrawingComboBox>("PART_PageSize").ItemsSource;
        pager.NavigateTo(2); Assert.AreSame(options, pager.TemplateNameScope.Get<DrawingComboBox>("PART_PageSize").ItemsSource);
        var pages = pager.TemplateNameScope.Get<DrawingStack>("PART_Pages"); var button = (DrawingButton)pages.Children[1];
        button.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(DrawingButton.Content)) pager.Template = MinimalPaginationTemplate(); };
        var notices = 0; pager.PageChanged += (_, _) => notices++;
        pager.NavigateTo(100); Assert.AreEqual(100, pager.CurrentPage); Assert.AreEqual(1, notices); Assert.IsTrue(pages.IsDisposed);
    }

    [TestMethod]
    public void PaginationCanBeDisposedByAPartNotificationOrFinalPageChangedCallback()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var pager = new DrawingPagination { ShowTotal = true }; scene.Children.Add(pager);
        var summary = pager.TemplateNameScope!.Get<DrawingTextBlock>("PART_Summary");
        summary.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(DrawingTextBlock.IsVisible)) pager.Dispose(); };
        pager.ShowTotal = false; Assert.IsTrue(pager.IsDisposed);
        using var detached = new DrawingPagination { TotalItems = 100 };
        detached.PageChanged += (_, _) => detached.Dispose(); Assert.IsFalse(detached.NavigateTo(2));
    }

    private static IDrawingTemplate MinimalPaginationTemplate()
    {
        var pages = new DrawingStack();
        return new DrawingControlTemplate(_ => pages, context => context.RegisterName("PART_Pages", pages));
    }

    [TestMethod]
    public void CalendarYearDecadePanelsAreRetainedAndKeyboardDrillsDown()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var calendar = new DrawingCalendar { DisplayDate = new DateTime(2026, 10, 7) }; scene.Children.Add(calendar);
        var part = calendar.TemplateNameScope!.Get<DrawingCalendarPresenter>("PART_Days");
        calendar.DisplayMode = CalendarMode.Year; var periods = part.Children.OfType<DrawingCalendarPeriodButton>().ToArray();
        Assert.AreEqual(12, periods.Length); Assert.AreEqual(12, part.Children.Count(child => child.IsVisible));
        calendar.DisplayMode = CalendarMode.Decade; calendar.MoveMonth(1); Assert.AreEqual(2036, calendar.DisplayDate.Year);
        calendar.OnKeyDown(new(Key.Enter)); Assert.AreEqual(CalendarMode.Year, calendar.DisplayMode);
        calendar.OnKeyDown(new(Key.Enter)); Assert.AreEqual(CalendarMode.Month, calendar.DisplayMode);
        calendar.DisplayMode = CalendarMode.Year; CollectionAssert.AreEqual(periods, part.Children.OfType<DrawingCalendarPeriodButton>().ToArray());
        calendar.DisplayDate = DateTime.MaxValue.Date; calendar.DisplayMode = CalendarMode.Decade;
        Assert.IsTrue(periods.Any(button => !button.IsEnabled));
    }

    [TestMethod]
    public void DateRangePickerValidatesTextAndRangeWithoutPartialWrites()
    {
        using var picker = new DrawingDateRangePicker();
        picker.Text = "2026-10-07 .. 2026-10-09"; Assert.IsTrue(picker.CommitText());
        Assert.AreEqual(new DateTime(2026, 10, 9), picker.SelectedRange!.Value.End);
        picker.BlackoutDates.Add(new(new DateTime(2026, 10, 10), new DateTime(2026, 10, 12)));
        picker.Text = "2026-10-07 .. 2026-10-11"; Assert.IsFalse(picker.CommitText()); Assert.IsTrue(picker.HasInvalidText);
        Assert.AreEqual(new DateTime(2026, 10, 9), picker.SelectedRange!.Value.End);
        picker.Text = ""; Assert.IsTrue(picker.CommitText()); Assert.IsNull(picker.SelectedRange);
    }

    [TestMethod]
    public void TreeSelectAndCascaderKeepFullPathsAndExplicitNodesBorrowed()
    {
        using var root = new DrawingTreeViewItem { Header = "Root" }; using var child = new DrawingTreeViewItem { Header = "Child" };
        root.Items.Add(child);
        using (var picker = new DrawingCascader())
        {
            picker.Items.Add(root); Assert.AreSame(picker, root.LogicalParent);
            Assert.IsFalse(picker.SelectItem(root)); Assert.IsTrue(picker.SelectItem(child));
            CollectionAssert.AreEqual(new object[] { root, child }, picker.SelectedPath.ToArray()); Assert.AreEqual("Root / Child", picker.SelectionText);
            root.IsEnabled = false; Assert.IsFalse(picker.SelectItem(child));
        }
        Assert.IsFalse(root.IsDisposed); Assert.IsFalse(child.IsDisposed); Assert.IsNull(root.LogicalParent);
    }

    [TestMethod]
    public async Task LazyTreeLoadingDoesNotStartDuringIndexingAndSupportsRetryAndLateResultIsolation()
    {
        var root = new object(); var child = new object(); var calls = 0;
        using var picker = new DrawingTreeSelect { ItemsSource = new[] { root }, HasUnloadedChildren = _ => true,
            LoadChildrenAsync = (_, _) => { calls++; return Task.FromResult<IEnumerable?>(new[] { child }); } };
        picker.RefreshItems(); Assert.AreEqual(0, calls);
        Assert.IsTrue(await picker.ExpandAsync(root)); Assert.AreEqual(1, calls); Assert.IsTrue(picker.SelectItem(child));
        Assert.IsTrue(await picker.ExpandAsync(root)); Assert.AreEqual(1, calls);
        var completion = new TaskCompletionSource<IEnumerable?>(); picker.ItemsSource = new[] { root };
        picker.LoadChildrenAsync = (_, _) => completion.Task;
        var pending = picker.ExpandAsync(root); picker.ItemsSource = new[] { new object() }; completion.SetResult(new[] { child });
        Assert.IsFalse(await pending); Assert.IsFalse(picker.SelectItem(child));
        picker.LoadChildrenAsync = (_, _) => throw new InvalidOperationException("first failure");
        Assert.IsFalse(await picker.ExpandAsync(root)); Assert.IsNotNull(picker.LoadError);
        picker.LoadChildrenAsync = (_, _) => Task.FromResult<IEnumerable?>(Array.Empty<object>());
        Assert.IsTrue(await picker.ExpandAsync(root)); Assert.IsNull(picker.LoadError);
    }

    [TestMethod]
    public void CascaderCreatesOnlyOpenLevelsAndSearchUsesVirtualizedRows()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var parent = new DrawingTreeViewItem { Header = "Parent" };
        var children = Enumerable.Range(0, 2000).Select(index => new DrawingTreeViewItem { Header = "Child " + index }).ToArray();
        foreach (var child in children) parent.Items.Add(child);
        using var picker = new DrawingCascader { ItemsSource = new[] { parent } }; scene.Children.Add(picker); scene.Arrange(new Rect(0, 0, 800, 600));
        picker.IsDropDownOpen = true; Assert.AreEqual(1, picker.OpenLevelCount);
        Assert.IsTrue(picker.BrowseItem(0, parent)); Assert.AreEqual(2, picker.OpenLevelCount);
        Assert.IsTrue(picker.BrowseItem(1, children[1999])); Assert.IsTrue(picker.SelectItem(children[1999]));
        picker.SearchText = "Child 1999"; Assert.AreEqual(1, picker.OpenLevelCount);
        picker.IsDropDownOpen = false; Assert.IsFalse(DrawingTemplatedControl.EnumerateGeneratedTree(scene).OfType<DrawingPopup>().Any(popup => popup.IsOpen));
        foreach (var child in children) child.Dispose();
    }

    [TestMethod]
    public Task TreeSelectCanLoadExplicitNodesWithoutTakingOwnershipOfLoadedChildren()
        => DrawingUiThreadTest.Run(async dispatcher =>
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var root = new DrawingTreeViewItem { Header = "Root" }; using var child = new DrawingTreeViewItem { Header = "Child" };
        var children = new TaskCompletionSource<IEnumerable?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var picker = new DrawingTreeSelect { Dispatcher = dispatcher, ItemsSource = new[] { root },
            HasUnloadedChildren = item => ReferenceEquals(item, root), LoadChildrenAsync = (_, _) => children.Task };
        scene.Children.Add(picker); picker.IsDropDownOpen = true;
        var tree = DrawingTemplatedControl.EnumerateGeneratedTree(scene).OfType<DrawingTreeView>().Single();
        tree.SetIsExpanded(root, true);
        var pending = picker.ExpandAsync(root);
        Assert.IsFalse(pending.IsCompleted);
        await Task.Run(() => children.SetResult(new[] { child }));
        Assert.IsTrue(await pending); Assert.AreEqual(2, tree.VisibleItemCount);
        Assert.IsTrue(picker.SelectItem(child)); Assert.AreEqual(2, picker.SelectedPath.Count); Assert.AreEqual(0, root.Items.Count);
        picker.Dispose(); Assert.IsFalse(child.IsDisposed); Assert.IsNull(child.LogicalParent);
    });

    [TestMethod]
    public void DataGridColumnDragPinsOnlyOneHeaderAndStopsItsEdgeClockAfterCancel()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); using var grid = Grid();
        grid.Columns[1].IsVisible = false;
        scene.Children.Add(grid); scene.Arrange(new Rect(0, 0, 700, 500)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); grid.Arrange(new Rect(0, 0, 420, 260));
        var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
        var header = DrawingTemplatedControl.EnumerateGeneratedTree(part).OfType<DrawingDataGridColumnHeader>().First(item => item.SemanticColumnIndex == 0);
        var start = ScenePoint(header, new Point(20, 15)); var edge = ScenePoint(part, new Point(part.LayoutRect.Width + 20, 15));
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, start)); AssertInHeader(scene.GetCapturedElement(1), $"Hit={scene.HitTest(start)?.GetType().Name}; start={start}; header={header.LayoutRect}; part={part.LayoutRect}"); scene.OnPointerMoved(Pointer(PointerPhase.Moved, edge));
        for (var index = 0; index < 60; index++) part.AdvanceDrag(TimeSpan.FromMilliseconds(16));
        Assert.IsTrue(part.HorizontalOffset > 240, $"offset={part.HorizontalOffset}; dragging={header.IsPointerDragging}; capture={scene.GetCapturedElement(1)?.GetType().Name}"); AssertInHeader(scene.GetCapturedElement(1)); Assert.IsFalse(header.IsDisposed);
        Assert.IsTrue(header.LayoutRect.Right <= 0);
        Assert.IsTrue(DrawingTemplatedControl.EnumerateGeneratedTree(part).OfType<DrawingDataGridColumnHeader>().Count(item => item.IsVisible) <= 8);
        scene.OnPointerCancelled(Pointer(PointerPhase.Cancelled, edge)); var offset = part.HorizontalOffset;
        part.AdvanceDrag(TimeSpan.FromMilliseconds(16)); Assert.AreEqual(offset, part.HorizontalOffset); Assert.IsFalse(header.IsPointerDragging);
        // A press on a part of the header is captured by that part; the header follows the events that bubble to it.
        void AssertInHeader(IDrawingElement? captured, string? message = null)
        { for (var e = captured; e is not null; e = e.VisualParent) if (ReferenceEquals(e, header)) return; Assert.Fail("Not in the header. " + message); }
    }

    [TestMethod]
    public void DataGridDetailsUpdateOneIndexedRowWithoutReadingAllHeightsAgain()
    {
        using var grid = new DrawingDataGrid(); var reads = 0;
        grid.ItemsSource = Enumerable.Range(0, 10000).ToArray(); grid.RowHeightSelector = _ => { reads++; return 36; };
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock()); reads = 0;
        grid.SetRowDetailsExpanded(9000, true); Assert.AreEqual(0, reads); Assert.AreEqual(36 + grid.RowDetailsHeight, grid.RowLayout!.Entries[9000].Height);
        grid.SetRowDetailsExpanded(9000, false); Assert.AreEqual(0, reads); Assert.AreEqual(36d, grid.RowLayout.Entries[9000].Height);
    }

    [TestMethod]
    public void DataGridPlainCellsPruneOnlyTheirEmptySemanticChrome()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var grid = Grid(); scene.Children.Add(grid); scene.Arrange(new Rect(0, 0, 700, 500)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); grid.Arrange(new Rect(0, 0, 420, 260));
        var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter"); var cell = part.FindCell(0, 0)!;
        Assert.IsFalse(cell.HasSemanticDescendants); var first = cell.SemanticName; Assert.AreSame(first, cell.SemanticName);
        grid.Columns[0].CellTemplate = new DrawingDataTemplate(_ => new DrawingButton { Content = "Rich cell" });
        cell = part.FindCell(0, 0)!; Assert.IsTrue(cell.HasSemanticDescendants);
        using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
        Assert.IsTrue(bridge.Snapshot().Any(node => node.Role == DrawingSemanticRole.Button && node.Name == "Rich cell"));
    }

    [TestMethod]
    public void DataGridRangeDragKeepsStableCaptureAndEdgeScrollStopsOnRelease()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); using var grid = Grid(); grid.SelectionUnit = DrawingDataGridSelectionUnit.Cell;
        scene.Children.Add(grid); scene.Arrange(new Rect(0, 0, 700, 500)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); grid.Arrange(new Rect(0, 0, 420, 260));
        var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter"); var cell = part.FindCell(0, 0)!;
        var start = ScenePoint(cell, new Point(20, 15));
        scene.OnPointerPressed(Pointer(PointerPhase.Pressed, start)); Assert.AreSame(grid, scene.GetCapturedElement(1), $"Hit={scene.HitTest(start)?.GetType().Name}; capture={scene.GetCapturedElement(1)?.GetType().Name}; start={start}; cell={cell.LayoutRect}; part={part.LayoutRect}");
        var edge = ScenePoint(part, new Point(part.LayoutRect.Width + 20, part.LayoutRect.Height + 20));
        scene.OnPointerMoved(Pointer(PointerPhase.Moved, edge));
        for (var i = 0; i < 20; i++) part.AdvanceDrag(TimeSpan.FromMilliseconds(16));
        Assert.IsTrue(part.HorizontalOffset > 0); Assert.IsTrue(part.VerticalOffset > 0); Assert.IsTrue(grid.SelectedCellRange!.Value.LastRow > 0);
        scene.OnPointerReleased(Pointer(PointerPhase.Released, edge)); Assert.IsFalse(grid.IsPointerDragging);
        var offset = part.VerticalOffset; part.AdvanceDrag(TimeSpan.FromMilliseconds(16)); Assert.AreEqual(offset, part.VerticalOffset);
    }

    private static DrawingDataGrid Grid()
    {
        var grid = new DrawingDataGrid { Width = 420, Height = 260, ItemsSource = Enumerable.Range(0, 1000).ToArray() };
        for (var column = 0; column < 20; column++) grid.Columns.Add(new DrawingDataGridTextColumn { Header = "C" + column, Width = GridLength.Pixels(120), Binding = new DrawingDataGridValueAccessor<int, string>(row => "Row " + row) });
        return grid;
    }
    private static Point ScenePoint(IDrawingElement element, Point point)
    { for (IDrawingElement? node = element; node is not null; node = node.VisualParent) { if (node.VisualParent is not null) point = new Point(point.X + node.LayoutRect.X, point.Y + node.LayoutRect.Y); } return point; }
    private static PointerEventArgs Pointer(PointerPhase phase, Point point) => new(phase, PointerDeviceType.Mouse) { X = point.X, Y = point.Y, PointerId = 1, Button = MouseButton.Left };
}
