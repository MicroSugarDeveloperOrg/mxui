using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Localization;
using Row = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Row;
using Mounted = MicroSugar.Mxui.ContractTests.DrawingDataGridContractTests.Mounted;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingDataGridDistinctFilterTests
{
    private static DrawingDataGridDistinctFilterSession Open(DrawingDataGrid grid, int index = 0)
    {
        DrawingDataGridDistinctFilterSession? session = null;
        grid.CanUserFilterColumns = true;
        grid.DistinctEditorTemplate = new DrawingDataTemplate(value =>
        {
            session = (DrawingDataGridDistinctFilterSession)value!;
            return new DrawingTextBlock { Text = "filter" };
        });
        DrawingChromeRegressionTests.Descendants(grid).OfType<DrawingDataGridColumnHeader>()
            .First(h => h.Column == grid.Columns[index]).ToggleFilterEditor();
        return session ?? throw new AssertFailedException("Template not opened");
    }

    [TestMethod]
    public void StatusAndMethodFiltersReopenCancelAndClearOnlyOneColumn()
    {
        using var m = new Mounted(Enumerable.Range(0, 38).Select(i => new Row
            { Name = i < 26 ? "Complete" : "Pending", Amount = i < 26 ? 1 : i % 2 + 2 }).ToArray(), 2);
        var g = m.Grid;
        Assert.AreEqual(38, g.VisibleRowCount);
        var s = Open(g);
        var complete = s.Values.Single(v => v.Label == "Complete");
        Assert.AreEqual(26L, complete.Count);
        complete.IsChecked = false;
        s.ApplySelection.Execute(null);
        Assert.AreEqual(12, g.VisibleRowCount);
        Assert.IsFalse(s.ApplySelection.CanExecute(null));
        g.Columns[1].Binding = new DrawingDataGridValueAccessor<Row, string?>(r => r.Amount switch
            { 1 => "MD26110501_1", 2 => "MD26111001_1", _ => null });
        var language = new Language();
        DrawingControlText.SetSource(m.Scene, language);
        var methods = Open(g, 1);
        CollectionAssert.AreEquivalent(new[] { "MD26111001_1", "(Blanks)" }, methods.Values.Select(v => v.Label).ToArray());
        methods.Values.Single(v => v.Key is null).IsChecked = false;
        language.Switch();
        var blank = methods.Values.Single(v => v.Key is null);
        Assert.AreEqual("（空白）", blank.Label);
        Assert.IsFalse(blank.IsChecked);
        methods.Cancel.Execute(null);
        var again = Open(g);
        Assert.IsFalse(again.Values.Single(v => v.Label == "Complete").IsChecked);
        again.SelectAll.Execute(null);
        again.Cancel.Execute(null);
        Assert.AreEqual(12, g.VisibleRowCount);
        Open(g).ClearFilter.Execute(null);
        Assert.AreEqual(38, g.VisibleRowCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SearchPolicyIsCapturedAtOpenAndLabelsDoNotMergeKeys(bool check)
    {
        using var m = new Mounted(new[] { "A", "B", "C" }.Select(x => new Row { Name = x }).ToArray(), 1);
        var g = m.Grid;
        Assert.AreEqual(DistinctSearchBehavior.KeepSelection, g.DistinctSearchBehavior);
        if (check) g.DistinctSearchBehavior = DistinctSearchBehavior.CheckMatches;
        var s = Open(g);
        g.DistinctSearchBehavior = check ? DistinctSearchBehavior.KeepSelection : DistinctSearchBehavior.CheckMatches;
        s.Search = "B";
        Assert.AreEqual("B", s.Values.Single().Key);
        (check ? s.ApplyMatches : s.ApplySelection).Execute(null);
        Assert.AreEqual(check ? 1 : 3, g.VisibleRowCount);
        if (!check) Assert.AreEqual(0, g.ColumnFilters.Count);
        g.ClearColumnFilters();
        g.Columns[0].DistinctLabel = _ => "same";
        s = Open(g);
        s.ClearMatches.Execute(null);
        s.Search = "sam";
        Assert.AreEqual(!check, s.AreAllMatchesChecked);
        s.Values.First().IsChecked = false;
        g.Columns[0].DistinctLabel = _ => "相同";
        Assert.AreEqual(0, s.Values.Count);
        s.Cancel.Execute(null);
        Assert.AreEqual(3, Open(g).Values.Count);
    }

    private sealed class UiQueue : SynchronizationContext
    {
        private readonly Queue<Action> _work = new();
        public override void Post(SendOrPostCallback callback, object? state) => _work.Enqueue(() => callback(state));
        public void Step() => _work.Dequeue()();
        public void Drain()
        {
            while (_work.TryDequeue(out var step)) step();
        }
    }

    [TestMethod]
    [DataRow(2)] [DataRow(9)] [DataRow(38)] [DataRow(90)] [DataRow(150)] [DataRow(2000)]
    public void CountsPagingAndAppend(int count)
    {
        var rows = new ObservableCollection<Row>(Enumerable.Range(0,count).Select(i => new Row { Name = i.ToString() }));
        using var m = new Mounted(rows, 1);
        var g = m.Grid;
        g.DistinctPageSize = 9;
        var queue = new UiQueue();
        DrawingDataGridDistinctFilterSession OpenAndDrain()
        {
            var previous = SynchronizationContext.Current;
            try
            {
                SynchronizationContext.SetSynchronizationContext(queue);
                var draft = Open(g);
                if (count > 256) Assert.IsTrue(draft.IsBusy);
                queue.Drain();
                Assert.IsFalse(draft.IsBusy);
                return draft;
            }
            finally { SynchronizationContext.SetSynchronizationContext(previous); }
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var s = OpenAndDrain();
        var first = watch.Elapsed.TotalMilliseconds;
        s.Cancel.Execute(null);
        watch.Restart();
        s = OpenAndDrain();
        var again = watch.Elapsed.TotalMilliseconds;
        Console.WriteLine($"rows={count} firstMs={first:F3} reopenMs={again:F3} bytes={GC.GetAllocatedBytesForCurrentThread()-allocated} workingSetPeak={System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64}");
        Assert.AreEqual(Math.Min(9, count), s.Values.Count);
        s.Values[0].IsChecked = false;
        if (count > 9) s.LoadNextPage.Execute(null);
        Assert.IsFalse(s.Values[0].IsChecked);
        s.ApplySelection.Execute(null);
        Assert.AreEqual(count - 1, g.VisibleRowCount);
        for (int i = 0; i < 200; i++) rows.Add(new Row { Name = "new" });
        Assert.AreEqual(count + 199, g.VisibleRowCount);
    }

    [TestMethod]
    public void BoundedSnapshotKeepsOrderAndRejectsInvalidBudget()
    {
        using var g = new DrawingDataGrid();
        foreach (int n in new[] { 0, 4, 5, 6 })
        {
            g.ItemsSource = Enumerable.Range(0, n).ToArray();
            CollectionAssert.AreEqual(Enumerable.Range(0, Math.Min(n,5)).Cast<object>().ToArray(), g.GetViewItemsSnapshot(5).ToArray());
        }
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => g.GetViewItemsSnapshot(0));
    }

    private sealed class Language : IControlTextSource
    {
        public System.Globalization.CultureInfo FormattingCulture { get; private set; } = new("en-US");
        public event EventHandler? Changed;
        public void Switch()
        {
            FormattingCulture = new("zh-CN");
            Changed?.Invoke(this, EventArgs.Empty);
        }
        public string Get(string key, IReadOnlyDictionary<string, object?>? arguments = null)
            => key == "Filter.Blanks" && FormattingCulture.Name == "zh-CN" ? "（空白）" : ControlTextResources.Get(key);
    }

    [TestMethod]
    public void HiddenRowEditsAndSnapshotsTrackTheCommittedView()
    {
        var rows = new[] { new Row { Name = "A" }, new Row { Name = "B" } };
        using var m = new Mounted(rows, 1);
        var grid = m.Grid;
        grid.IsLiveFiltering = true;
        var before = grid.GetViewItemsSnapshot();
        object?[] keys = ["A"];
        grid.SetColumnFilter(grid.Columns[0], DrawingDataGridColumnFilter.FromValues(grid.Columns[0], keys));
        keys[0] = "B";
        Assert.AreEqual(1, grid.VisibleRowCount);
        rows[1].Name = "A";
        Assert.AreEqual(2, grid.VisibleRowCount);
        rows[0].Name = "Z";
        Assert.AreSame(rows[1], grid.GetViewItemsSnapshot().Single());
        Assert.AreEqual(2, before.Count);
        var s = Open(grid);
        s.Search = "absent";
        s.ApplyMatches.Execute(null);
        Assert.AreEqual(0, grid.VisibleRowCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AntEditorKeepsFooterInsideFlyoutAndShowsOnlyAvailableActions(bool matches)
    {
        using var m = new Mounted(new[] { new Row { Name = "A" } }, 1);
        var provider = new Provider();
        var grid = m.Grid;
        grid.CanUserFilterColumns = true;
        grid.DistinctValueSource = provider;
        var key = matches ? "DataGrid.DistinctMatchesEditor" : "DataGrid.DistinctEditor";
        var template = (IDrawingDataTemplate)AntDesignStyles.CreateResources()[key]!;
        DrawingPanel? panel = null;
        grid.DistinctEditorTemplate = new DrawingDataTemplate(value => panel = (DrawingPanel)template.Create(value));
        DrawingChromeRegressionTests.Descendants(grid).OfType<DrawingDataGridColumnHeader>().First().ToggleFilterEditor();
        Assert.IsNotNull(panel);
        var session = (DrawingDataGridDistinctFilterSession)panel.DataContext!;
        DrawingButton Button(System.Windows.Input.ICommand command) =>
            panel.Children.OfType<DrawingButton>().Single(b => b.Command == command);
        var clear = Button(session.ClearFilter);
        var apply = Button(matches ? session.ApplyMatches : session.ApplySelection);
        var cancel = Button(session.Cancel);
        var list = panel.Children.OfType<DrawingListBox>().Single();
        void Layout(int height)
        {
            panel.Measure(280, height);
            panel.Arrange(new Rect(0, 0, 280, height));
            Console.WriteLine($"height={height} list={list.LayoutRect} clear={clear.LayoutRect} apply={apply.LayoutRect} cancel={cancel.LayoutRect}");
            foreach (var b in new[] { cancel, apply, clear })
            {
                var rect = b.LayoutRect;
                Assert.IsTrue(rect.Height >= b.DesiredSize.Height && rect.Width > 0 && rect.Height > 0);
                Assert.IsTrue(rect.Top >= 0 && rect.Bottom <= height && rect.Left >= 0 && rect.Right <= 280);
            }
            Assert.AreEqual(clear.LayoutRect.Top, cancel.LayoutRect.Top);
            Assert.AreEqual(apply.LayoutRect.Top, cancel.LayoutRect.Top);
            Assert.IsTrue(clear.LayoutRect.Right <= apply.LayoutRect.Left && apply.LayoutRect.Right <= cancel.LayoutRect.Left);
            Assert.IsTrue(list.LayoutRect.Height >= 96 && list.LayoutRect.Bottom <= clear.LayoutRect.Top);
        }
        void Actions(bool more, bool retry)
        {
            Assert.AreEqual(more, Button(session.LoadNextPage).IsVisible);
            Assert.AreEqual(retry, Button(session.Retry).IsVisible);
        }
        // The Ant flyout reserves 12 DIP padding and 1 DIP border on each edge.
        Layout(480 - 2 * (12 + 1));
        var tall = list.LayoutRect.Height;
        Layout(360);
        Assert.IsTrue(list.LayoutRect.Height < tall);
        Assert.IsTrue(session.IsBusy);
        Actions(false, false);
        void CheckAvailability(System.Windows.Input.ICommand command)
        {
            int notifications = 0;
            command.CanExecuteChanged += (_, _) => notifications++;
            grid.IsEnabled = false;
            Assert.IsFalse(session.IsBusy);
            Assert.IsFalse(command.CanExecute(null));
            Actions(false, false);
            grid.IsEnabled = true;
            Assert.IsFalse(session.IsBusy);
            Assert.IsTrue(command.CanExecute(null));
            Assert.IsTrue(Button(command).IsVisible);
            Assert.AreEqual(2, notifications);
        }
        var revision = provider.Calls[0].Query.Revision;
        provider.Calls[0].Result.SetResult(new([new("A", "A", 1)], "next", revision));
        Actions(true, false);
        CheckAvailability(session.LoadNextPage);
        Layout(360);
        session.LoadNextPage.Execute(null);
        Actions(false, false);
        provider.Calls[1].Result.SetException(new Exception("failed"));
        Actions(false, true);
        CheckAvailability(session.Retry);
        Layout(360);
        Assert.AreEqual(HorizontalAlignment.Left, clear.HorizontalAlignment);
        Assert.AreEqual(clear.DesiredSize.Width, clear.LayoutRect.Width);
        session.Retry.Execute(null);
        Actions(false, false);
        provider.Calls[2].Result.SetResult(new([new("B", "B", 1)], null, revision));
        Actions(false, false);
        session.Cancel.Execute(null);
    }

    private sealed class Provider : IDistinctValueSource
    {
        public readonly List<(DistinctValueQuery Query, CancellationToken Token, TaskCompletionSource<DistinctValuePage> Result)> Calls = new();
        public Task<DistinctValuePage> ReadAsync(DistinctValueQuery query, CancellationToken token)
        {
            var result = new TaskCompletionSource<DistinctValuePage>();
            Calls.Add((query, token, result));
            return result.Task;
        }
    }

    [TestMethod]
    public void StaleResponseRetryNextPageAndUnloadRespectTheSession()
    {
        using var m = new Mounted(new[] { new Row { Name = "A" } }, 1);
        var provider = new Provider();
        m.Grid.DistinctValueSource = provider;
        m.Grid.DistinctSearchBehavior = DistinctSearchBehavior.CheckMatches;
        var s = Open(m.Grid);
        var calls = provider.Calls;
        Assert.IsTrue(s.IsBusy);
        s.Search = "a";
        Assert.IsTrue(calls[0].Token.IsCancellationRequested);
        calls[0].Result.SetException(new Exception("stale"));
        Assert.IsTrue(s.IsBusy);
        Assert.IsNull(s.Error);
        long revision = calls[1].Query.Revision;
        calls[1].Result.SetResult(new([new("A", "a", 1)], "next", revision));
        Assert.IsFalse(s.ApplyMatches.CanExecute(null));
        s.Values[0].IsChecked = false;
        s.LoadNextPage.Execute(null);
        calls[2].Result.SetException(new Exception("retry"));
        Assert.AreEqual("retry", s.Error);
        Assert.IsTrue(s.Retry.CanExecute(null));
        s.Retry.Execute(null);
        Assert.AreEqual(calls[2].Query, calls[3].Query);
        calls[3].Result.SetResult(new([new("B", "ab", 1)], null, revision));
        Assert.IsTrue(s.ApplyMatches.CanExecute(null));
        Assert.AreEqual(2, s.Values.Count);
        Assert.IsFalse(s.Values[0].IsChecked);
        s.Search = "";
        m.Scene.Children.Remove(m.Grid);
        Assert.IsTrue(calls[4].Token.IsCancellationRequested);
        calls[4].Result.SetResult(new([], null, calls[4].Query.Revision));
        Assert.IsFalse(s.Cancel.CanExecute(null));
        Assert.AreEqual(0, s.Values.Count);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ThemeTemplatesBindSearchAndCommitTheIntendedCommand(bool matches)
    {
        using var m = new Mounted(new[] { new Row { Name = "A" }, new Row { Name = "B" } }, 1);
        var g = m.Grid;
        if (matches) g.FlowDirection = DrawingFlowDirection.RightToLeft;
        var key = matches ? "DataGrid.DistinctMatchesEditor" : "DataGrid.DistinctEditor";
        var template = (IDrawingDataTemplate)AntDesignStyles.CreateResources()[key]!;
        DrawingPanel? panel = null;
        g.CanUserFilterColumns = true;
        g.DistinctEditorTemplate = new DrawingDataTemplate(value => panel = (DrawingPanel)template.Create(value));
        DrawingChromeRegressionTests.Descendants(g).OfType<DrawingDataGridColumnHeader>().First().ToggleFilterEditor();
        Assert.IsNotNull(panel);
        var session = (DrawingDataGridDistinctFilterSession)panel.DataContext!;
        var list = panel.Children.OfType<DrawingListBox>().Single();
        Assert.AreSame(session.Values, list.ItemsSource);
        var all = panel.Children.OfType<DrawingCheckBox>().Single();
        all.OnClick();
        Assert.IsFalse(session.AreAllMatchesChecked);
        all.OnClick();
        Assert.IsTrue(session.AreAllMatchesChecked);
        panel.Children.OfType<DrawingTextBox>().Single().Text = "B";
        Assert.AreEqual("B", session.Search);
        panel.Children.OfType<DrawingButton>().Single(b => b.Command == (matches ? session.ApplyMatches : session.ApplySelection)).OnClick();
        Assert.AreEqual(matches ? 1 : 2, g.VisibleRowCount);
    }

    [TestMethod]
    public void ScopedCandidatesRespectOtherFiltersAndBasePredicate()
    {
        using var m = new Mounted(new[] { new Row { Name = "A", Amount = 1 }, new Row { Name = "A", Amount = 2 },
            new Row { Name = "B", Amount = 3 }, new Row { Name = "private", Amount = 4 } }, 2);
        var grid = m.Grid;
        grid.SetFilter(row => ((Row)row!).Amount < 4);
        grid.SetColumnFilters([DrawingDataGridColumnFilter.FromValues(grid.Columns[0], ["A"]),
            DrawingDataGridColumnFilter.FromValues(grid.Columns[1], [1])]);
        var s = Open(grid, 1);
        Assert.AreEqual(2, s.Values.Count);
        grid.DistinctScope = DistinctValueScope.BaseRows;
        Assert.AreEqual(3, s.Values.Count);
        grid.DistinctScope = DistinctValueScope.CurrentResult;
        Assert.AreEqual(1, s.Values.Count);
        s.Cancel.Execute(null);
        Assert.AreEqual(1, grid.VisibleRowCount);
    }

    [TestMethod]
    public void LocalPagesAppendOnceWithStableItemsAndExactOffsets()
    {
        using var m = new Mounted(Enumerable.Range(0, 11).Select(i => new Row { Name = $"k{i:D2}" }).ToArray(), 1);
        m.Grid.DistinctPageSize = 4;
        var s = Open(m.Grid);
        var pages = new List<NotifyCollectionChangedEventArgs>();
        var properties = new List<string>();
        ((INotifyCollectionChanged)s.Values).CollectionChanged += (_, change) => pages.Add(change);
        ((INotifyPropertyChanged)s.Values).PropertyChanged += (_, change) => properties.Add(change.PropertyName!);
        var first = s.Values[0];
        first.IsChecked = false;
        s.LoadNextPage.Execute(null);
        s.LoadNextPage.Execute(null);
        Assert.AreEqual(2, pages.Count);
        Assert.AreEqual(11, s.Values.Count);
        Assert.IsFalse(s.LoadNextPage.CanExecute(null));
        CollectionAssert.AreEqual(new[] { "Count", "Item[]", "Count", "Item[]" }, properties);
        for (int p = 0; p < pages.Count; p++)
        {
            var change = pages[p];
            Assert.AreEqual(NotifyCollectionChangedAction.Add, change.Action);
            Assert.AreEqual(4 * (p + 1), change.NewStartingIndex);
            Assert.IsNotNull(change.NewItems);
            Assert.AreEqual(4 - p, change.NewItems.Count);
            for (int i = 0; i < change.NewItems.Count; i++)
                Assert.AreSame(s.Values[change.NewStartingIndex + i], change.NewItems[i]);
        }
        Assert.AreSame(first, s.Values[0]);
        Assert.IsFalse(first.IsChecked);
        s.Search = "missing";
        Assert.AreEqual(0, s.Values.Count);
        Assert.AreEqual(3, pages.Count);
        Assert.AreEqual(NotifyCollectionChangedAction.Reset, pages[2].Action);
        s.Search = "k";
        Assert.AreEqual(4, pages[^1].NewItems!.Count);
        Assert.AreEqual(0, pages[^1].NewStartingIndex);
        Assert.IsFalse(s.Values[0].IsChecked);
    }

    [TestMethod]
    public void ChangingSearchDuringCountNotificationRetiresTheOldPage()
    {
        using var m = new Mounted(new[] { "A", "B", "C", "D" }.Select(name => new Row { Name = name }).ToArray(), 1);
        m.Grid.DistinctPageSize = 2;
        var s = Open(m.Grid);
        var additions = new List<NotifyCollectionChangedEventArgs>();
        ((INotifyCollectionChanged)s.Values).CollectionChanged += (_, change) =>
        {
            if (change.Action == NotifyCollectionChangedAction.Add) additions.Add(change);
        };
        ((INotifyPropertyChanged)s.Values).PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == "Count" && s.Values.Count == 4) s.Search = "C";
        };
        s.LoadNextPage.Execute(null);
        Assert.AreEqual("C", s.Values.Single().Key);
        Assert.AreEqual(1, additions.Count);
        Assert.AreEqual(0, additions[0].NewStartingIndex);
        Assert.AreSame(s.Values[0], additions[0].NewItems![0]);
        Assert.IsFalse(s.LoadNextPage.CanExecute(null));
    }

    [TestMethod]
    public void ProviderPagesPublishOneRangeAndIgnoreSupersededCompletion()
    {
        using var m = new Mounted(new[] { new Row { Name = "A" } }, 1);
        var provider = new Provider();
        m.Grid.DistinctValueSource = provider;
        var s = Open(m.Grid);
        var calls = provider.Calls;
        var changes = new List<NotifyCollectionChangedEventArgs>();
        ((INotifyCollectionChanged)s.Values).CollectionChanged += (_, change) =>
        {
            if (change.Action != NotifyCollectionChangedAction.Add) return;
            changes.Add(change);
            if (changes.Count == 2) s.Search = "new";
        };
        var revision = calls[0].Query.Revision;
        calls[0].Result.SetResult(new([new("A", "A", 1), new("B", "B", 1)], "next", revision));
        Assert.AreEqual(1, changes.Count);
        Assert.AreEqual(2, changes[0].NewItems!.Count);
        Assert.AreEqual(0, changes[0].NewStartingIndex);
        s.LoadNextPage.Execute(null);
        calls[1].Result.SetResult(new([new("C", "C", 1), new("D", "D", 1)], null, revision));
        Assert.AreEqual(2, changes.Count);
        Assert.AreEqual(2, changes[1].NewStartingIndex);
        Assert.AreEqual(2, changes[1].NewItems!.Count);
        Assert.IsTrue(s.IsBusy);
        Assert.AreEqual(0, s.Values.Count);
        calls[2].Result.SetResult(new([], null, calls[2].Query.Revision));
        Assert.IsFalse(s.IsBusy);
        Assert.AreEqual(2, changes.Count);
    }

    [TestMethod]
    public void VirtualListKeepsRealizationBoundedWhenRowsArriveAfterOpening()
    {
        var rows = new ObservableCollection<Row>(Enumerable.Range(0, 2000).Select(i => new Row { Name = $"key{i:D4}" }));
        using var m = new Mounted(rows, 1);
        var grid = m.Grid;
        grid.CanUserFilterColumns = true;
        var template = (IDrawingDataTemplate)AntDesignStyles.CreateResources()["DataGrid.DistinctEditor"]!;
        DrawingPanel? panel = null;
        grid.DistinctEditorTemplate = new DrawingDataTemplate(value => panel = (DrawingPanel)template.Create(value));
        var previous = SynchronizationContext.Current;
        var queue = new UiQueue();
        try
        {
            SynchronizationContext.SetSynchronizationContext(queue);
            DrawingChromeRegressionTests.Descendants(grid).OfType<DrawingDataGridColumnHeader>().First().ToggleFilterEditor();
            Assert.IsNotNull(panel);
            var s = (DrawingDataGridDistinctFilterSession)panel.DataContext!;
            var list = panel.Children.OfType<DrawingListBox>().Single();
            panel.Measure(280, 500);
            panel.Arrange(new Rect(0, 0, 280, 500));
            var generator = DrawingChromeRegressionTests.Descendants(list).OfType<DrawingListBoxItems>().Single();
            var diagnostics = generator.RealizationDiagnostics = new DrawingItemsRealizationDiagnostics();
            queue.Drain();
            Assert.IsTrue(generator.ItemContainers.Count > 0);
            Assert.AreEqual((long)generator.ItemContainers.Count, diagnostics.AttachedContainers);
            Assert.AreEqual(0L, diagnostics.DetachedContainers);
            panel.Measure(280, 500);
            panel.Arrange(new Rect(0, 0, 280, 500));
            Assert.AreEqual(100, s.Values.Count);
            int realized = DrawingChromeRegressionTests.Descendants(list).OfType<DrawingListBoxItem>().Count();
            Assert.IsTrue(realized > 0 && realized < s.Values.Count);
            Console.WriteLine($"page={s.Values.Count} realized={realized}");
            s.Values[0].IsChecked = false;
            list.SelectedIndex = 2;
            var selected = s.Values[2];
            var retained = generator.ItemContainers.ToArray();
            s.LoadNextPage.Execute(null);
            CollectionAssert.AreEqual(retained, generator.ItemContainers.ToArray());
            panel.Measure(280, 500);
            panel.Arrange(new Rect(0, 0, 280, 500));
            Assert.AreEqual(200, s.Values.Count);
            Assert.AreEqual(2, list.SelectedIndex);
            Assert.AreSame(selected, list.SelectedItem);
            Assert.IsFalse(s.Values[0].IsChecked);
            int after = DrawingChromeRegressionTests.Descendants(list).OfType<DrawingListBoxItem>().Count();
            Assert.IsTrue(after > 0 && after < 100);
            list.ScrollIntoView(199);
            list.UpdateLayout();
            var tail = DrawingChromeRegressionTests.Descendants(list).OfType<DrawingListBoxItem>().ToArray();
            Assert.IsTrue(tail.Length < 100 && tail.Any(row => row.ItemIndex == 199));
            list.ScrollIntoView(2);
            list.UpdateLayout();
            Assert.IsTrue(DrawingChromeRegressionTests.Descendants(list).OfType<DrawingListBoxItem>()
                .Any(row => row.ItemIndex == 2 && row.IsSelected));
            for (int i = 0; i < 200; i++) rows.Add(new Row { Name = $"more{i}" });
            queue.Drain();
            Assert.IsFalse(s.Values[0].IsChecked);
            s.ApplySelection.Execute(null);
            Assert.AreEqual(2199, grid.VisibleRowCount);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [TestMethod]
    public void DefaultFilteringDoesNotObserveRowsOrRefreshDraftUntilExplicitRefresh()
    {
        var hidden = new Row { Name = "B" };
        using var m = new Mounted(new[] { new Row { Name = "A" }, hidden }, 1);
        var g = m.Grid;
        g.SetFilter(item => ((Row)item!).Name == "A");
        var s = Open(g);
        var first = s.Values.Single();
        hidden.Name = "A";
        Assert.AreEqual(1, g.VisibleRowCount);
        Assert.AreSame(first, s.Values.Single());
        Assert.AreEqual(0, hidden.Subscribers);
        g.RefreshItems();
        Assert.AreEqual(2, g.VisibleRowCount);
        Assert.AreEqual(2L, s.Values.Single().Count);
    }

    [TestMethod]
    public void ReplacingComparerDuringMergeDiscardsOldRunsAndRestoresOrdinalOrder()
    {
        var names = Enumerable.Range(0, 4097).Select(i => $"{(i % 2 == 0 ? "a" : "Z")}{i * 73 % 4097:D4}").ToArray();
        var rows = new ObservableCollection<Row>(names.Select(name => new Row { Name = name }));
        using var m = new Mounted(rows, 1);
        var column = m.Grid.Columns[0];
        int comparisons = 0;
        column.DistinctComparer = Comparer<object?>.Create((a, b) =>
        {
            comparisons++;
            return string.CompareOrdinal((string?)b, (string?)a);
        });
        m.Grid.DistinctPageSize = 500;
        var queue = new UiQueue();
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(queue);
            var s = Open(m.Grid);
            while (comparisons < 10000 && s.IsBusy) queue.Step();
            Assert.IsTrue(s.IsBusy);
            int before = comparisons;
            column.DistinctComparer = null;
            queue.Drain();
            Assert.IsFalse(s.IsBusy);
            Assert.AreEqual(before, comparisons);
            while (s.LoadNextPage.CanExecute(null)) s.LoadNextPage.Execute(null);
            CollectionAssert.AreEqual(names.OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                s.Values.Select(v => (string)v.Key!).ToArray());
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [TestMethod]
    public void SlicedMergePreservesTiesCountsAndSelectionAcrossSearches()
    {
        var names = Enumerable.Range(0, 4097).Select(i => $"K{(i * 73) % 4097:D4}").ToArray();
        var rows = new ObservableCollection<Row>(names.Append(names[0]).Select(name => new Row { Name = name }));
        using var m = new Mounted(rows, 1);
        var column = m.Grid.Columns[0];
        int comparisons = 0, labels = 0;
        column.DistinctLabel = key => { labels++; return (string)key!; };
        column.DistinctComparer = Comparer<object?>.Create((a, b) =>
        {
            comparisons++;
            return ((string)b!)[^1].CompareTo(((string)a!)[^1]);
        });
        m.Grid.DistinctPageSize = 100;
        var queue = new UiQueue();
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(queue);
            var s = Open(m.Grid);
            while (comparisons < 10000 && s.IsBusy) queue.Step();
            Assert.IsTrue(s.IsBusy);
            Assert.AreEqual(0, s.Values.Count);
            s.Search = "k0";
            queue.Drain();
            Assert.IsFalse(s.IsBusy);
            while (s.LoadNextPage.CanExecute(null)) s.LoadNextPage.Execute(null);
            var expected = names.Where(x => x.StartsWith("K0", StringComparison.Ordinal))
                .OrderByDescending(x => x[^1]).ToArray();
            CollectionAssert.AreEqual(expected, s.Values.Select(v => (string)v.Key!).ToArray());
            Assert.AreEqual(2L, s.Values.Single(v => Equals(v.Key, names[0])).Count);
            s.Values[0].IsChecked = false;
            int sorted = comparisons;
            s.Search = "k";
            Assert.IsTrue(s.IsBusy);
            Assert.IsFalse(s.ApplyMatches.CanExecute(null));
            s.Search = expected[0];
            queue.Drain();
            Assert.AreEqual(expected[0], s.Values.Single().Key);
            Assert.IsFalse(s.Values.Single().IsChecked);
            Assert.AreEqual(sorted, comparisons);
            Assert.AreEqual(names.Length, labels);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [TestMethod]
    public void CancelledMatchNeverChecksAbandonedKeysOrPublishesAfterClose()
    {
        var rows = new ObservableCollection<Row>(Enumerable.Range(0, 2048).Select(i => new Row { Name = $"K{i:D4}" }));
        using var m = new Mounted(rows, 1);
        m.Grid.DistinctSearchBehavior = DistinctSearchBehavior.CheckMatches;
        var queue = new UiQueue();
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(queue);
            var s = Open(m.Grid);
            queue.Drain();
            s.ClearMatches.Execute(null);
            s.Search = "K";
            Assert.IsTrue(s.IsBusy);
            s.Search = "k2047";
            queue.Drain();
            Assert.IsTrue(s.Values.Single().IsChecked);
            s.ApplySelection.Execute(null);
            Assert.AreEqual(1, m.Grid.VisibleRowCount);
            s = Open(m.Grid);
            queue.Drain();
            s.Search = "K";
            Assert.IsTrue(s.IsBusy);
            s.Cancel.Execute(null);
            queue.Drain();
            Assert.AreEqual(0, s.Values.Count);
            Assert.IsFalse(s.IsBusy);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [TestMethod]
    public void SearchUsesSortedIndexUntilItsInputsChange()
    {
        var rows = new ObservableCollection<Row> { new() { Name = "Alpha" }, new() { Name = "Beta" } };
        using var m = new Mounted(rows, 1);
        var g = m.Grid;
        int labels = 0;
        var language = new Language();
        DrawingControlText.SetSource(m.Scene, language);
        var column = g.Columns[0];
        column.DistinctLabel = key => { labels++; return key!.ToString()!; };
        var s = Open(g);
        Assert.AreEqual(2, labels);
        s.Search = "AL";
        Assert.AreEqual("Alpha", s.Values.Single().Key);
        s.Search = "beta";
        Assert.AreEqual("Beta", s.Values.Single().Key);
        Assert.AreEqual(2, labels);
        rows.Add(new Row { Name = "Betamax" });
        Assert.AreEqual(5, labels);
        Assert.AreEqual(2, s.Values.Count);
        language.Switch();
        Assert.AreEqual(8, labels);
        g.DistinctScope = DistinctValueScope.BaseRows;
        Assert.AreEqual(11, labels);
        column.DistinctComparer = Comparer<object?>.Create((a,b) => string.CompareOrdinal((string?)b,(string?)a));
        Assert.AreEqual("Betamax", s.Values.First().Key);
        Assert.AreEqual(14, labels);
        column.Binding = new DrawingDataGridValueAccessor<Row, string>(r => r.Name + "!");
        Assert.AreEqual(17, labels);
        Assert.AreEqual("Betamax!", s.Values.First().Key);
        s.Search = "";
        Assert.AreEqual(17, labels);
    }
    [TestMethod]
    public void LiveFilteringCoalescesOneHundredChangesAndRetiresQueuedWork()
    {
        var row = new Row { Name = "A" };
        using var m = new Mounted(new[] { row }, 1);
        var grid = m.Grid;
        Assert.IsFalse(grid.IsLiveFiltering);
        grid.IsLiveFiltering = true;
        int scans = 0, labels = 0;
        grid.SetFilter(item => { scans++; return ((Row)item!).Name != "hidden"; });
        grid.Columns[0].DistinctLabel = key => { labels++; return (string)key!; };
        var draft = Open(grid);
        var queue = new UiQueue();
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(queue);
            scans = labels = 0;
            for (int i = 0; i < 100; i++) row.Name = $"v{i}";
            Assert.AreEqual(0, scans);
            queue.Drain();
            Assert.AreEqual(2, scans); // one projection, one index
            Assert.AreEqual(1, labels);
            Assert.AreEqual("v99", draft.Values.Single().Key);
            row.Name = "hidden";
            draft.Cancel.Execute(null);
            queue.Drain();
            Assert.AreEqual(1, labels);
            Assert.AreEqual(0, grid.VisibleRowCount);
            Assert.AreEqual(1, row.Subscribers);
            row.Name = "show";
            grid.IsLiveFiltering = false;
            queue.Drain();
            Assert.AreEqual(0, grid.VisibleRowCount);
            Assert.AreEqual(0, row.Subscribers);
            grid.IsLiveFiltering = true;
            row.Name = "visible";
            int before = scans;
            m.Scene.Children.Remove(grid);
            queue.Drain();
            Assert.AreEqual(before, scans);
            Assert.AreEqual(0, row.Subscribers);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [TestMethod]
    public void NoFilterMeansNoLiveDraftSubscriptionAndPendingIndexUsesLatestSearch()
    {
        var rows = Enumerable.Range(0, 600).Select(i => new Row { Name = i.ToString() }).ToArray();
        using var m = new Mounted(rows, 1);
        m.Grid.IsLiveFiltering = true;
        int reads = 0;
        m.Grid.Columns[0].Binding = new DrawingDataGridValueAccessor<Row, string>(r => { reads++; return r.Name; });
        var queue = new UiQueue();
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(queue);
            var s = Open(m.Grid);
            Assert.IsTrue(s.IsBusy);
            s.Search = "59";
            s.Search = "599";
            queue.Drain();
            Assert.AreEqual("599", s.Values.Single().Key);
            Assert.AreEqual(0, rows[599].Subscribers);
            var before = reads;
            rows[599].Name = "other";
            s.Search = "598";
            Assert.AreEqual("598", s.Values.Single().Key);
            Assert.AreEqual(before, reads);
            m.Grid.RefreshItems();
            Assert.IsTrue(s.IsBusy);
            m.Scene.Children.Remove(m.Grid);
            before = reads;
            queue.Drain();
            Assert.AreEqual(before, reads);
            Assert.IsFalse(s.Cancel.CanExecute(null));
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [TestMethod]
    public void OtherColumnAndResetInvalidateTheIndexWithoutLiveObservation()
    {
        var rows = new ObservableCollection<Row> { new() { Name = "A", Amount = 1 }, new() { Name = "B", Amount = 2 } };
        using var m = new Mounted(rows, 2);
        var g = m.Grid;
        var draft = Open(g);
        var amount = g.Columns[1];
        g.SetColumnFilter(amount, DrawingDataGridColumnFilter.FromValues(amount, [2]));
        Assert.AreEqual("B", draft.Values.Single().Key);
        draft.Search = "A";
        Assert.AreEqual(0, draft.Values.Count);
        g.ClearColumnFilters();
        Assert.AreEqual("A", draft.Values.Single().Key);
        rows.Clear();
        Assert.AreEqual(0, draft.Values.Count);
        Assert.AreEqual(0, g.VisibleRowCount);
    }

    private sealed class QueuedDispatcher : MxuiDispatcherBase
    {
        private readonly Queue<Action> _posted = new();
        public override bool IsInvokeRequired => false;
        protected override void Post(Action action) => _posted.Enqueue(action);
        public int Count => _posted.Count;
        public void Drain()
        {
            while (_posted.TryDequeue(out var step)) step();
        }
    }

    [TestMethod]
    public void NativeQueueCoalescesWithoutAmbientContextAndDisposalRetiresCallback()
    {
        var row = new Row { Name = "hidden" };
        using var m = new Mounted(new[] { row }, 1);
        var grid = m.Grid;
        var dispatcher = new QueuedDispatcher();
        m.Scene.CompositionDispatcher = dispatcher;
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(null);
            int projections = 0;
            grid.IsLiveFiltering = true;
            grid.SetFilter(item => { projections++; return ((Row)item!).Name == "show"; });
            projections = 0;
            for (int i = 0; i < 100; i++) row.Name = i.ToString();
            Assert.AreEqual(1, dispatcher.Count);
            dispatcher.Drain();
            Assert.AreEqual(1, projections);
            row.Name = "show";
            Assert.AreEqual(1, dispatcher.Count);
            grid.Dispose();
            dispatcher.Drain();
            Assert.AreEqual(1, projections);
            Assert.AreEqual(0, row.Subscribers);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [TestMethod]
    public void IncrementalAppendIncludesEarlierChangesInTheSameTurn()
    {
        var rows = new ObservableCollection<Row> { new() { Name = "hidden" } };
        using var m = new Mounted(rows, 1);
        var grid = m.Grid;
        grid.IsLiveFiltering = true;
        grid.SetFilter(item => ((Row)item!).Name == "show");
        var queue = new UiQueue();
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(queue);
            rows[0].Name = "show";
            rows.Add(new Row { Name = "show" });
            queue.Drain();
            Assert.AreEqual(2, grid.VisibleRowCount);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    private sealed class InlineFallbackDispatcher : MxuiDispatcherBase
    {
        private int _depth;
        public int MaxDepth { get; private set; }
        public override bool IsInvokeRequired => false;
        protected override void Post(Action action)
        {
            MaxDepth = Math.Max(MaxDepth, ++_depth);
            try { action(); }
            finally { _depth--; }
        }
    }

    [TestMethod]
    public void InlineFallbackDrainsSlicesWithoutRecursion()
    {
        using var m = new Mounted(Enumerable.Range(0, 2048).Select(i => new Row { Name = i.ToString() }).ToArray(), 1);
        var dispatcher = new InlineFallbackDispatcher();
        m.Scene.CompositionDispatcher = dispatcher;
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(null);
            var draft = Open(m.Grid);
            Assert.IsFalse(draft.IsBusy);
            Assert.AreEqual(1, dispatcher.MaxDepth);
            Assert.AreEqual(100, draft.Values.Count);
            draft.Cancel.Execute(null);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    private sealed class InlineDispatcher : MxuiDispatcherBase
    {
        private readonly Queue<Action> _idle = new();
        public override bool IsInvokeRequired => false;
        protected override void Post(Action action) => action();
        internal override void PostBackground(Action action) => _idle.Enqueue(action);
        public int Count => _idle.Count;
        public void Drain() { while (_idle.TryDequeue(out var action)) action(); }
    }

    [TestMethod]
    public void InlineOrdinaryPostUsesQueuedBackgroundForIndexAndLiveRefresh()
    {
        using var m = new Mounted(Enumerable.Range(0, 1024).Select(i => new Row { Name = i.ToString() }).ToArray(), 1);
        var dispatcher = new InlineDispatcher();
        m.Scene.CompositionDispatcher = dispatcher;
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(null);
            using var scope = dispatcher.EnterSynchronizationContext();
            bool inline = false;
            SynchronizationContext.Current!.Post(_ => inline = true, null);
            Assert.IsTrue(inline);
            var g = m.Grid;
            g.IsLiveFiltering = true;
            int calls = 0;
            g.SetFilter(_ => { calls++; return true; });
            var draft = Open(g);
            Assert.IsTrue(draft.IsBusy);
            Assert.AreEqual(1, dispatcher.Count);
            dispatcher.Drain();
            Assert.IsFalse(draft.IsBusy);
            calls = 0;
            var row = (Row)g.Rows[0]!;
            for (int i = 0; i < 100; i++) row.Name = $"next{i}";
            Assert.AreEqual(0, calls);
            Assert.AreEqual(1, dispatcher.Count);
            dispatcher.Drain();
            Assert.AreEqual(2048, calls);
            Assert.IsFalse(draft.IsBusy);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }
}
