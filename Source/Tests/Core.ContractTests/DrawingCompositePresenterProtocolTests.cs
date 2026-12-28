using System.Collections;
using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingCompositePresenterProtocolTests
{
    private sealed class PagerPart : DrawingPanel, IDrawingPaginationPresenter
    {
        internal IDrawingPaginationPresentationContext? Context;
        internal Action? Attaching;
        internal bool FailAttach, NullLease, FailRetire;
        internal int Retirements, Updates;
        public IDisposable Attach(IDrawingPaginationPresentationContext context)
        {
            Context = context; var lease = new Lease(() => { Retirements++; if (FailRetire) throw new InvalidOperationException("retire"); });
            try { Attaching?.Invoke(); if (FailAttach) throw new InvalidOperationException("attach"); return NullLease ? null! : lease; }
            catch { lease.Dispose(); throw; }
        }
        public void Synchronize() => Updates++;
    }
    // Independent implementation from the shared example, never an inner built-in grid.
    private sealed class GridPart : RenderSampleDataGridPresenter, IDrawingDataGridPresenter
    {
        internal IDrawingDataGridPresentationContext? Context;
        internal Action? Attaching;
        internal bool FailAttach, NullLease, FailRetire, ReadOnlyPart;
        internal int Retirements;
        public new bool SupportsEditing => !ReadOnlyPart;
        public new IDisposable Attach(IDrawingDataGridPresentationContext context)
        {
            Context = context; var inner = base.Attach(context);
            var lease = new Lease(() => { inner.Dispose(); Retirements++; if (FailRetire) throw new InvalidOperationException("retire"); });
            try { Attaching?.Invoke(); if (FailAttach) throw new InvalidOperationException("attach"); return NullLease ? null! : lease; }
            catch { lease.Dispose(); throw; }
        }
    }
    private sealed class Lease(Action action) : IDisposable
    {
        private Action? _action = action;
        public void Dispose() { var action = _action; _action = null; action?.Invoke(); }
    }
    private static DrawingControlTemplate Template(IDrawingElement part, string name) =>
        new(_ => part, context => context.RegisterName(name, part));
    private static DrawingPagination Pager(PagerPart part) => new() { Theme = null, TotalItems = int.MaxValue, PageSize = 1, Template = Template(part, "PART_Pages") };
    private static DrawingDataGrid Grid(GridPart part, bool readOnly = false)
    {
        var grid = new DrawingDataGrid { Theme = null, IsReadOnly = readOnly, Width = 340, Height = 180 };
        grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Name", Width = GridLength.Pixels(160),
            Binding = new DrawingDataGridValueAccessor<RenderSampleFunctionalParts.PresenterRow, string>(row => row.Name, (row, value) => row.Name = value, DrawingDataGridValueParsers.String, "Name") });
        grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Value", Width = GridLength.Pixels(400),
            Binding = new DrawingDataGridValueAccessor<RenderSampleFunctionalParts.PresenterRow, int>(row => row.Value, (row, value) => row.Value = value, DrawingDataGridValueParsers.Int32, "Value") });
        grid.ItemsSource = Enumerable.Range(0, 1000).Select(index => new RenderSampleFunctionalParts.PresenterRow { Name = "Row " + index, Value = index }).ToArray();
        grid.Template = Template(part, "PART_DataGridPresenter"); return grid;
    }
    private static void Mount(DrawingScene scene, DrawingDataGrid grid)
    { scene.Children.Add(grid); scene.Arrange(new(0, 0, 600, 400)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); grid.Measure(340, 180); grid.Arrange(new(0, 0, 340, 180)); }

    [TestMethod]
    public void PaginationPlanIsBoundedImmutableCanonicalAndRejectsRetiredOrForgedItems()
    {
        using var part = new PagerPart(); using var pager = Pager(part); var context = part.Context!;
        Assert.AreEqual(int.MaxValue, context.PageCount); Assert.IsTrue(context.Plan.Count <= 9);
        Assert.Throws<NotSupportedException>(() => ((IList<DrawingPaginationItem>)context.Plan)[0] = context.Plan[0]);
        Assert.IsFalse(context.Navigate(context.Plan[0] with { TargetPage = 900 }));
        var old = context.Plan.Last(); Assert.IsTrue(context.Navigate(old)); Assert.AreEqual(int.MaxValue, pager.CurrentPage);
        Assert.IsFalse(context.Navigate(old)); Assert.IsTrue(context.Plan.Any(item => item.IsCurrent));
        pager.TotalItems = 0; Assert.AreEqual(1, context.Plan.Count); Assert.AreEqual(1, context.Plan[0].TargetPage);
        var current = context.Plan[0]; part.Dispose(); Assert.IsFalse(context.IsActive); Assert.AreEqual(0, context.Plan.Count);
        Assert.IsFalse(context.Navigate(current)); Assert.IsFalse(context.ChangePageSize(20));
        Assert.Throws<ObjectDisposedException>(() => _ = context.Scope);
    }
    [TestMethod]
    public void PaginationSizeRequestsClampOnceAndOptionsDoNotBecomeWritableOrReallocated()
    {
        using var part = new PagerPart(); using var pager = Pager(part); var context = part.Context!;
        pager.TotalItems = 25; pager.CurrentPage = 25;
        var notices = 0; pager.PageChanged += (_, _) => notices++;
        var options = context.PageSizeOptions; Assert.AreSame(options, context.PageSizeOptions);
        Assert.Throws<NotSupportedException>(() => ((IList<int>)options)[0] = 500);
        Assert.IsFalse(context.ChangePageSize(7)); Assert.AreEqual(0, notices);
        Assert.IsTrue(context.ChangePageSize(10)); Assert.AreEqual(3, pager.CurrentPage); Assert.AreEqual(1, notices);
        pager.PageSizeOptions.Add(7); Assert.AreNotSame(options, context.PageSizeOptions); Assert.IsTrue(context.ChangePageSize(7)); Assert.AreEqual(2, notices);
        pager.IsEnabled = false; Assert.IsFalse(context.NavigateTo(1)); Assert.IsFalse(context.ChangePageSize(20));
    }
    [TestMethod]
    public void PaginationNewAndLegacyPartsPreserveRequiredValidationAndTemplateOwnedAppearance()
    {
        using var part = new PagerPart { Opacity = .4, IsVisible = true, Width = 120 }; using var pager = Pager(part);
        pager.IsSimple = true; Assert.IsTrue(part.IsVisible); Assert.AreEqual(.4, part.Opacity); Assert.AreEqual(120d, part.Width);
        Assert.IsFalse(typeof(IDrawingPaginationPresenter).IsAssignableFrom(typeof(DrawingStack)));
        Assert.Throws<DrawingTemplatePartException>(() => pager.Template = Template(new DrawingPanel(), "PART_Pages"));
        Assert.AreSame(part, pager.TemplateRoot); Assert.IsTrue(part.Context!.IsActive);
        var oldContext = part.Context; var stack = new DrawingStack(); pager.IsSimple = false; pager.Template = Template(stack, "PART_Pages");
        Assert.IsFalse(oldContext.IsActive); Assert.IsTrue(stack.Children.Count is > 0 and <= 9);
        var button = (DrawingButton)stack.Children.Last(); button.OnClick(); Assert.IsTrue(pager.CurrentPage > 1);
        pager.Template = Template(new PagerPart(), "PART_Pages"); Assert.IsTrue(stack.IsDisposed && button.IsDisposed);
    }
    [TestMethod]
    [DataRow(false, false)] [DataRow(false, true)] [DataRow(true, false)] [DataRow(true, true)]
    public void FailedOrNullAttachRetiresTheContext(bool gridCase, bool nullLease)
    {
        if (gridCase)
        {
            using var part = new GridPart { FailAttach = !nullLease, NullLease = nullLease };
            using var grid = new DrawingDataGrid { Theme = null };
            Assert.Throws<InvalidOperationException>(() => grid.Template = Template(part, "PART_DataGridPresenter"));
            Assert.IsFalse(part.Context!.IsActive); Assert.AreEqual(0, part.Context.RowCount);
        }
        else
        {
            using var part = new PagerPart { FailAttach = !nullLease, NullLease = nullLease };
            using var pager = new DrawingPagination { Theme = null };
            Assert.Throws<InvalidOperationException>(() => pager.Template = Template(part, "PART_Pages"));
            Assert.IsFalse(part.Context!.IsActive); Assert.AreEqual(0, part.Context.Plan.Count);
        }
    }
    [TestMethod]
    [DataRow(false, false)] [DataRow(false, true)] [DataRow(true, false)] [DataRow(true, true)]
    public void AttachReentryReleasesLateLeaseOnce(bool gridCase, bool disposeOwner)
    {
        if (gridCase)
        {
            using var part = new GridPart(); using var grid = new DrawingDataGrid { Theme = null };
            part.Attaching = disposeOwner ? grid.Dispose : part.Dispose; grid.Template = Template(part, "PART_DataGridPresenter");
            Assert.IsFalse(part.Context!.IsActive); Assert.AreEqual(1, part.Retirements);
        }
        else
        {
            using var part = new PagerPart(); using var pager = new DrawingPagination { Theme = null };
            part.Attaching = disposeOwner ? pager.Dispose : part.Dispose; pager.Template = Template(part, "PART_Pages");
            Assert.IsFalse(part.Context!.IsActive); Assert.AreEqual(1, part.Retirements);
        }
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void ThrowingRetirementDoesNotKeepOldContextsOrPreventNewActivation(bool gridCase)
    {
        if (gridCase)
        {
            using var old = new GridPart(); using var grid = Grid(old); old.FailRetire = true; var next = new GridPart();
            Assert.Throws<InvalidOperationException>(() => grid.Template = Template(next, "PART_DataGridPresenter"));
            Assert.IsFalse(old.Context!.IsActive); Assert.IsTrue(next.Context!.IsActive); Assert.IsTrue(old.IsDisposed);
        }
        else
        {
            using var old = new PagerPart(); using var pager = Pager(old); old.FailRetire = true; var next = new PagerPart();
            Assert.Throws<InvalidOperationException>(() => pager.Template = Template(next, "PART_Pages"));
            Assert.IsFalse(old.Context!.IsActive); Assert.IsTrue(next.Context!.IsActive); Assert.IsTrue(old.IsDisposed);
        }
    }
    [TestMethod]
    public void ReadOnlyGridPresenterIsRejectedBeforeCommitAndBeforeEnablingEditing()
    {
        using var old = new GridPart(); using var grid = Grid(old); var readOnly = new GridPart { ReadOnlyPart = true };
        Assert.Throws<DrawingTemplatePartException>(() => grid.Template = Template(readOnly, "PART_DataGridPresenter"));
        Assert.AreSame(old, grid.TemplateRoot); Assert.IsTrue(old.Context!.IsActive); Assert.IsNull(readOnly.Context);
        grid.IsReadOnly = true; var next = new GridPart { ReadOnlyPart = true }; grid.Template = Template(next, "PART_DataGridPresenter");
        Assert.IsFalse(old.Context.IsActive); Assert.IsTrue(next.Context!.IsActive);
        Assert.Throws<DrawingTemplatePartException>(() => grid.IsReadOnly = false); Assert.IsTrue(grid.IsReadOnly);
    }
    [TestMethod]
    public void GridTokensAreCanonicalOccurrenceBasedAndExpireOnDataColumnsAndTemplateChanges()
    {
        using var part = new GridPart(); using var grid = Grid(part); var context = part.Context!;
        var shared = new RenderSampleFunctionalParts.PresenterRow { Name = "Shared" };
        grid.ItemsSource = new[] { shared, shared }; var first = context.GetCellIdentity(0, 0); var second = context.GetCellIdentity(1, 0);
        Assert.AreNotSame(first.Identity, second.Identity); Assert.AreSame(first.Item, second.Item);
        Assert.IsFalse(context.Select(first with { RowIndex = 1 })); Assert.IsTrue(context.Select(second)); Assert.AreEqual(1, grid.SelectedIndex);
        Assert.IsFalse(context.Columns is IList<DrawingDataGridColumn>); grid.Columns[0].Header = "Changed"; Assert.IsFalse(context.IsCurrent(first));
        var current = context.GetCellIdentity(0, 0); grid.ItemsSource = new[] { shared }; Assert.IsFalse(context.IsCurrent(current));
        current = context.GetCellIdentity(0, 0); grid.Template = Template(new GridPart(), "PART_DataGridPresenter");
        Assert.IsFalse(context.IsActive); Assert.IsFalse(context.Select(current)); Assert.AreEqual(0, context.Columns.Count); Assert.AreEqual(0, context.RowCount);
        Assert.Throws<ObjectDisposedException>(() => _ = context.Scope);
    }
    [TestMethod]
    public void IndependentCellsSupportSemanticEditValidationCancelAndBorrowedModels()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); using var part = new GridPart(); using var grid = Grid(part); Mount(scene, grid);
        Assert.IsTrue(part.RealizedRowCount is > 0 and < 20); Assert.IsTrue(part.RealizedCellCount < 40);
        var model = (RenderSampleFunctionalParts.PresenterRow)part.Context!.GetItem(0)!;
        var cell = grid.GetSemanticCell(0, 1); Assert.IsNotNull(cell); Assert.IsFalse(cell is DrawingDataGridCell);
        Assert.IsTrue(cell.SetSemanticValue("123")); Assert.AreEqual(123, model.Value); Assert.IsFalse(grid.IsEditing);
        Assert.IsFalse(cell.SetSemanticValue("bad")); Assert.IsTrue(grid.IsEditing); Assert.IsNotNull(grid.EditError);
        grid.CancelEdit(); Assert.IsFalse(grid.IsEditing); Assert.IsNull(grid.EditError);
        Assert.IsTrue(part.Context.BeginEdit(part.Context.GetCellIdentity(0, 0))); var host = (IDrawingDataGridCellEditHost)part.FindPresentedCell(0, 0)!;
        var editor = ((IDrawingContainer)host).Children.OfType<DrawingTextBox>().Single(); editor.Text = "pending";
        part.Context.RetireCell(host); Assert.IsFalse(grid.IsEditing); Assert.IsTrue(editor.IsDisposed); Assert.AreEqual("Row 0", model.Name);
        grid.Template = Template(new GridPart(), "PART_DataGridPresenter"); Assert.AreEqual(123, model.Value);
    }
    [TestMethod]
    public void IndependentViewportRevealsOffscreenRowsAndColumnsAndUsesActualCellGeometry()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); using var part = new GridPart(); using var grid = Grid(part); Mount(scene, grid);
        grid.ScrollIntoView(999, 1); Assert.IsTrue(part.VerticalOffset > 0); Assert.IsTrue(part.HorizontalOffset > 0);
        var cell = part.FindPresentedCell(999, 1)!; Assert.IsNotNull(cell); Assert.AreSame(cell, grid.GetSemanticCell(999, 1));
        var point = new Point(Math.Max(1, cell.LayoutRect.X + 10), cell.LayoutRect.Y + 10);
        Assert.AreSame(cell, part.HitCell(point)); Assert.IsTrue(part.Context!.Select(cell.PresentationIdentity!)); Assert.AreEqual(999, grid.SelectedIndex);
        Assert.IsTrue(part.RealizedRowCount < 20); Assert.IsFalse(part.Context.Select(cell.PresentationIdentity! with { ColumnIndex = 0 }));
    }
    [TestMethod]
    public void GridContextExposesIndexedAdvancedLayoutWithoutCopyingTheSource()
    {
        using var part = new GridPart(); using var grid = Grid(part); var context = part.Context!;
        var calls = 0; grid.RowHeightSelector = _ => { calls++; return 40; }; var before = calls;
        Assert.AreEqual(40d, context.GetRowLayout(500).CellHeight); Assert.AreEqual(500, context.FindLayoutEntry(20000)); Assert.AreEqual(before, calls);
        var identity = context.GetCellIdentity(500, 0); grid.AutoRowHeight = true; context.ReportMeasuredHeight(identity, 70);
        Assert.AreEqual(70d, context.GetRowLayout(500).CellHeight);
        grid.RowDetailsTemplate = new DrawingDataTemplate(_ => new DrawingTextBlock()); grid.SetRowDetailsExpanded(500, true);
        Assert.AreEqual(grid.RowDetailsHeight, context.GetRowLayout(500).DetailsHeight);
        grid.GroupBy([new DrawingDataGridGroupDescription(new DrawingDataGridValueAccessor<RenderSampleFunctionalParts.PresenterRow, int>(row => row.Value % 2), "Parity")]);
        Assert.AreEqual(2, context.Groups.Count); Assert.IsTrue(context.GetLayoutEntry(0).Group is not null);
        Assert.IsTrue(context.SetGroupExpanded(context.Groups[0], false)); Assert.IsFalse(context.Groups[0].IsExpanded);
        var retiredGroup = context.Groups[0]; grid.GroupBy(Array.Empty<DrawingDataGridGroupDescription>());
        Assert.IsFalse(context.SetGroupExpanded(retiredGroup, false));
    }
    [TestMethod]
    public void DefaultBarTemplateConsumesAvailabilityWithoutOverwritingLocalPolicy()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 340, Height = 180, ItemsSource = new[] { "one" } };
        grid.Columns.Add(new DrawingDataGridTextColumn { Width = GridLength.Pixels(80), IsReadOnly = true }); Mount(scene, grid);
        var bar = grid.TemplateNameScope!.Get<DrawingScrollBar>("PART_VerticalScrollBar"); Assert.IsFalse(bar.IsEnabled);
        bar.IsEnabled = true; grid.ItemsSource = Array.Empty<string>(); Assert.IsTrue(bar.IsEnabled);
        bar.IsEnabled = false; grid.ItemsSource = Enumerable.Range(0, 1000).ToArray(); Assert.IsFalse(bar.IsEnabled); Assert.IsTrue(grid.CanScrollVertical);
    }
    [TestMethod]
    public void DefaultPageActionsHaveThemedCurrentStateWithoutOwnerLocalAppearance()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        using var pager = new DrawingPagination { TotalItems = 1000, CurrentPage = 3 }; scene.Children.Add(pager);
        pager.Measure(800, 100); pager.Arrange(new(0, 0, 800, 100));
        var strip = pager.TemplateNameScope!.Get<DrawingPaginationPresenter>("PART_Pages");
        var selected = strip.Children.OfType<DrawingPaginationPageButton>().Single(button => button.IsCurrent);
        Assert.AreEqual("3", selected.Content); Assert.IsTrue(selected.StyleStates.Contains("current"));
        Assert.IsFalse(selected.StyleClasses.Contains("primary"));
        Assert.AreEqual(ValueSource.StyleTrigger, selected.GetValueSource(DrawingContentControl.PaddingProperty));
        Assert.AreEqual(ValueSource.ThemeTrigger, selected.GetValueSource(DrawingControl.BackgroundProperty));
        selected.Padding = new Thickness(19); pager.CurrentPage = 4;
        Assert.AreEqual(new Thickness(19), selected.Padding); Assert.IsFalse(selected.IsCurrent);
        Assert.AreEqual("4", strip.Children.OfType<DrawingPaginationPageButton>().Single(button => button.IsCurrent).Content);
    }
    private sealed class AsyncRows(int count) : IAsyncIndexedItems
    {
        internal readonly DrawingDataGridContractTests.IndexedRows Inner = new(count);
        public event EventHandler<DataPageLoadedEventArgs>? PageLoaded;
        internal void Complete(int start, int length) => PageLoaded?.Invoke(this, new(start, length));
        public void RequestRange(int startIndex, int count) { }
        public bool IsLoaded(int index) => true;
        public int Count => Inner.Count;
        public object? this[int index] { get => Inner[index]; set => throw new NotSupportedException(); }
        public bool IsReadOnly => true; public bool IsFixedSize => true; public bool IsSynchronized => false; public object SyncRoot => this;
        public IEnumerator GetEnumerator() => Inner.GetEnumerator();
        public int Add(object? value) => throw new NotSupportedException(); public void Clear() => throw new NotSupportedException();
        public bool Contains(object? value) => throw new NotSupportedException(); public int IndexOf(object? value) => throw new NotSupportedException();
        public void Insert(int index, object? value) => throw new NotSupportedException(); public void Remove(object? value) => throw new NotSupportedException();
        public void RemoveAt(int index) => throw new NotSupportedException(); public void CopyTo(Array array, int index) => throw new NotSupportedException();
    }
    [TestMethod]
    public void UnrelatedPageCompletionRenewsVisibleTokensWithoutRereadingRetainedRows()
    {
        var source = new AsyncRows(1000); using var mounted = new DrawingDataGridContractTests.Mounted(source, 3);
        var cell = mounted.Part.FindCell(0, 0)!; var oldIdentity = cell.PresentationIdentity!;
        source.Inner.Reads = 0; source.Complete(900, 10);
        Assert.AreEqual(0, source.Inner.Reads); Assert.AreSame(cell, mounted.Grid.GetSemanticCell(0, 0));
        Assert.AreNotSame(oldIdentity, cell.PresentationIdentity); Assert.AreEqual(oldIdentity.Revision + 1, cell.PresentationIdentity!.Revision);
        Assert.IsTrue(cell.SelectSemantic(true)); Assert.AreEqual(0, mounted.Grid.SelectedIndex);
    }
    [TestMethod]
    public void DefaultViewportHitUsesPresentedFrozenAndScrollingGeometry()
    {
        using var mounted = new DrawingDataGridContractTests.Mounted(new DrawingDataGridContractTests.IndexedRows(1000), 8);
        mounted.Grid.FrozenColumnCount = 1; mounted.Grid.ScrollTo(240, 180.4);
        var part = (IDrawingDataGridPresenter)mounted.Part;
        var frozen = part.HitCell(new(10, mounted.Grid.ActualColumnHeaderHeight + 10));
        var scrolling = part.HitCell(new(130, mounted.Grid.ActualColumnHeaderHeight + 10));
        Assert.IsNotNull(frozen); Assert.AreEqual(0, frozen.ColumnIndex); Assert.IsNotNull(scrolling); Assert.IsTrue(scrolling.ColumnIndex > 1);
        Assert.IsNull(part.HitCell(new(130, mounted.Grid.ActualColumnHeaderHeight - 1)));
        Assert.IsNull(part.HitCell(new(-1, mounted.Grid.ActualColumnHeaderHeight + 10)));
        Assert.IsTrue(DrawingItemsViewportHitTesting.TryGeometry(mounted.Part, scrolling, new(130, mounted.Grid.ActualColumnHeaderHeight + 10), out _));
    }
    [TestMethod]
    public void IndependentMinimalEditorCommitsThroughDraftWithoutConcreteTextBox()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); using var part = new GridPart(); using var grid = Grid(part); Mount(scene, grid);
        RenderSampleTextEditor? editor = null;
        grid.Columns[0].CellEditingTemplate = new DrawingDataTemplate(item =>
        {
            var draft = (DrawingDataGridEditContext)item!; var created = editor = new RenderSampleTextEditor { Text = draft.Text };
            created.TextChanged += (_, _) => draft.Text = created.Text; return created;
        }, typeof(DrawingDataGridEditContext));
        grid.Select(0); Assert.IsTrue(grid.BeginEdit()); Assert.IsNotNull(editor);
        editor.Text = "Independent editor"; Assert.IsTrue(grid.CommitEdit()); Assert.IsTrue(editor.IsDisposed);
        Assert.AreEqual("Independent editor", ((RenderSampleFunctionalParts.PresenterRow)part.Context!.GetItem(0)!).Name);
        Assert.IsTrue(grid.BeginEdit()); var canceled = editor!; canceled.Text = "Canceled"; grid.CancelEdit();
        Assert.IsTrue(canceled.IsDisposed); Assert.AreEqual("Independent editor", ((RenderSampleFunctionalParts.PresenterRow)part.Context.GetItem(0)!).Name);
    }
    private sealed class ReentrantEditor : RenderSampleTextEditor, IDrawingTextEditorValidationPart
    {
        internal Action? Observing, Reserving;
        internal int ObservationsRetired, ReservationsRetired, ReservationCalls;
        public IDisposable ObserveValidation(object? source, string? propertyName)
        { Observing?.Invoke(); return new Lease(() => ObservationsRetired++); }
        public void PresentValidation(object source, string? error) { }
        public override IDisposable RegisterKeyReservation(Func<KeyEventArgs, bool> reservation)
        { ReservationCalls++; Reserving?.Invoke(); return new Lease(() => ReservationsRetired++); }
    }
    [TestMethod]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(3)]
    public void EditorObservationAndKeyLeaseReentryOrFailureCannotRetainAnEditSession(int scenario)
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); using var part = new GridPart(); using var grid = Grid(part); Mount(scene, grid);
        var editor = new ReentrantEditor();
        if (scenario == 0) editor.Observing = grid.CancelEdit;
        if (scenario == 1) editor.Reserving = grid.CancelEdit;
        if (scenario == 2) editor.Observing = () => throw new InvalidOperationException("observation");
        if (scenario == 3) editor.Reserving = () => throw new InvalidOperationException("reservation");
        grid.Columns[0].CellEditingTemplate = new DrawingDataTemplate(_ => editor); grid.Select(0);
        if (scenario >= 2) Assert.Throws<InvalidOperationException>(() => grid.BeginEdit()); else Assert.IsFalse(grid.BeginEdit());
        Assert.IsFalse(grid.IsEditing); Assert.IsTrue(editor.IsDisposed);
        Assert.AreEqual(scenario == 2 ? 0 : 1, editor.ObservationsRetired);
        Assert.AreEqual(scenario == 1 ? 1 : 0, editor.ReservationsRetired);
        Assert.AreEqual(scenario is 1 or 3 ? 1 : 0, editor.ReservationCalls);
        Assert.AreEqual("Row 0", ((RenderSampleFunctionalParts.PresenterRow)part.Context!.GetItem(0)!).Name);
    }
    [TestMethod]
    public void SharedPageIncludesBothIndependentCompositePresentersAndRetiresThem()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); var page = new RenderSampleFunctionalParts(); scene.Children.Add(page);
        page.Measure(800, 1800); page.Arrange(new(0, 0, 800, 1800));
        Assert.IsInstanceOfType<RenderSamplePaginationPresenter>(page.Paging.TemplateRoot);
        Assert.IsInstanceOfType<RenderSampleDataGridPresenter>(page.Table.TemplateRoot);
        var table = page.Table.TemplateRoot!; var pages = page.Paging.TemplateRoot!;
        page.Paging.NavigateTo(99); Assert.AreEqual(99, page.Paging.CurrentPage); page.Dispose(); Assert.IsTrue(table.IsDisposed && pages.IsDisposed);
    }
}
