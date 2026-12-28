using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using System.Windows.Input;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleDataGrid
{
    public RenderSampleDataGrid()
    {
        var model = new RenderSampleDataGridModel();
        var normalWidth = GridLength.Pixels(130);
        Action? restoreColumnWidth = null;
        var retryRows = new Command(async () =>
        {
            var source = _remoteRows;
            if (source is null || source.IsLoading || source.LoadError is null) return;
            await source.LoadPageAsync(0);
            if (!IsDisposed && ReferenceEquals(source, _remoteRows)) ShowStatus();
        }, () => _remoteRows is { IsLoading: false, LoadError: not null });
        model.RetryRowsCommand = retryRows;
        model.MergedLocalCommand = new Command(() => ConfigureComposite(false));
        model.MergedPagedCommand = new Command(() => ConfigureComposite(true));
        model.ClearMergesCommand = new Command(() => { model.MergeRegions = Array.Empty<DrawingDataGridMerge>(); ShowStatus(); });
        model.MultiRangeCommand = new Command(() => model.CellSelection = new(new[] { new DrawingDataGridCellRange(0, 1, 2, 2), new DrawingDataGridCellRange(5, 1, 7, 1) }));
        model.ClearRowsCommand = new Command(() => SetRows(Array.Empty<RenderSampleDataGridRowModel>()));
        model.RestoreRowsCommand = new Command(() => SetRows(model.Rows));
        model.FailRowsCommand = new Command(async () => await StartRemoteRows(failFirstPage: true));
        DataContext = model; InitializeModule();
        // Wide data uses the same two-axis viewport, not one surface per column/cell.
        for (var i = 0; i < 28; i++) Table.Columns.Add(new DrawingDataGridTextColumn
        { Header = "Extra " + (i + 1), Width = normalWidth, IsReadOnly = true,
            Binding = new DrawingDataGridValueAccessor<RenderSampleDataGridRowModel, string>(row => row.Status, propertyName: nameof(RenderSampleDataGridRowModel.Status)) });
        var longRangeColumn = Table.Columns[Table.Columns.Count - 2];
        LoadLongRange.Click += (_, _) =>
        {
            const int count = 40_000;
            Table.RowHeightSelector = null;
            Table.AutoRowHeight = false;
            SetRows(new RenderSampleDataGridRows(count));
            model.NextId = Math.Max(model.NextId, count + 1);
            var previousWidth = longRangeColumn.Width;
            var previousMaxWidth = longRangeColumn.MaxWidth;
            restoreColumnWidth = () =>
            {
                restoreColumnWidth = null;
                longRangeColumn.Width = previousWidth;
                longRangeColumn.MaxWidth = previousMaxWidth;
            };
            longRangeColumn.MaxWidth = 1_200_000;
            longRangeColumn.Width = GridLength.Pixels(1_200_000);
            Table.ScrollTo(0, 0);
            ShowStatus();
        };
        JumpLongRange.Click += (_, _) => Table.ScrollTo(748_400.25, 749_650.5);
        ReadLongRange.Click += (_, _) =>
        {
            if (Table.TemplateNameScope?.Find<DrawingDataGridPresenter>("PART_DataGridPresenter") is { } presenter)
                Status.Text = FormattableString.Invariant($"表格位置 X={presenter.HorizontalOffset:0.##} Y={presenter.VerticalOffset:0.##} · 行={Table.SemanticRowCount} · 实现={Table.RealizedRowCount}/{Table.RealizedCellCount}");
        };
        // Theming: the Amount column carries a style class (page CSS colors it); grid lines are presenter-drawn.
        Table.Columns[2].CellStyleClasses.Add("amount");
        var gridLineBrush = new MicroSugar.Mxui.Media.SolidColorBrush(MicroSugar.Mxui.Media.Color.FromArgb(255, 217, 217, 217));
        Table.HorizontalGridLinesBrush = Table.VerticalGridLinesBrush = gridLineBrush;
        ToggleGridLines.Click += (_, _) =>
        {
            Table.GridLinesVisibility = Table.GridLinesVisibility switch
            {
                DrawingDataGridGridLinesVisibility.None => DrawingDataGridGridLinesVisibility.All,
                DrawingDataGridGridLinesVisibility.All => DrawingDataGridGridLinesVisibility.Horizontal,
                _ => DrawingDataGridGridLinesVisibility.None
            };
            ShowStatus();
        };
        void ShowStatus() { if (!IsDisposed) Status.Text = $"Rows={Table.SemanticRowCount}; local models={model.Rows.CreatedRowCount}; groups={Table.Groups.Count}; selected={Table.SelectedIndex}; ranges/cells={Table.SelectedCellRanges.Count}/{Table.CellSelection.CellCount}; realized rows/cells={Table.RealizedRowCount}/{Table.RealizedCellCount}; row transaction={Table.IsRowEditing}; cached pages={_remoteRows?.CachedPageCount ?? 0}; merges={Table.MergedCells.Count}; error={Table.EditError ?? _remoteRows?.LoadError?.Message ?? "none"}"; }
        Table.SelectedCellsChanged += (_, _) => ShowStatus();
        void ConfigureComposite(bool remote)
        {
            if (remote && !MxuiApplication.IsInitialized) { Status.Text = "异步组合需要平台应用 UI dispatcher。"; return; }
            var previous = _remoteRows; _remoteRows = null;
            restoreColumnWidth?.Invoke();
            Table.RowHeightSelector = null; Table.AutoRowHeight = false;
            if (remote)
            {
                _remoteRows = new(new DemoPageProvider(), MxuiApplication.SharedApplication.Dispatcher,
                    initialCount: 20000, pageSize: 128, maximumCachedPages: 8);
                var source = _remoteRows;
                source.PageLoaded += (_, _) => { if (!IsDisposed && ReferenceEquals(_remoteRows, source)) ShowStatus(); };
                model.GroupDefinitions = Array.Empty<DrawingDataGridGroupDescription>();
                model.Items = source;
                model.PageGroups = new(source, Enumerable.Range(0, 2000).Select(index =>
                    new DrawingDataGridPageGroup(index, index * 10, 10, "远程分组")));
            }
            else
            {
                model.Items = new System.Collections.ObjectModel.ObservableCollection<RenderSampleDataGridRowModel>(model.Rows.Cast<RenderSampleDataGridRowModel>().Take(80));
                model.PageGroups = null;
                model.GroupDefinitions = new[] { new DrawingDataGridGroupDescription(
                    new DrawingDataGridValueAccessor<RenderSampleDataGridRowModel, int>(row => (row.Id - 1) / 10), "本地分组") };
            }
            previous?.Dispose(); // Retired business page cache, never a control/tree resource.
            retryRows.RaiseCanExecuteChanged();
            Table.IsReadOnly = false;
            AddRow.IsEnabled = RemoveRow.IsEnabled = FilterRows.IsEnabled = GroupRows.IsEnabled = MultiSort.IsEnabled = !remote;
            Table.SelectionUnit = DrawingDataGridSelectionUnit.Cell;
            model.DetailRows = new[] { 1, 10 };
            model.MergeRegions = new[] { new DrawingDataGridMerge(0, 1, 12, 1), new DrawingDataGridMerge(14, 2, 8, 2) };
            SetCompositeHeaders(true);
            Table.ScrollTo(0, 0); ShowStatus();
        }
        Table.SelectionChanged += (_, _) => ShowStatus(); Table.CellEditEnded += (_, _) => ShowStatus();
        Table.MergedCellsChanged += (_, _) => ShowStatus();
        LastRow.Click += (_, _) => { Table.SelectedIndex = Table.SemanticRowCount - 1; Table.CurrentColumnIndex = Table.Columns.Count - 1; if (Table.SelectedIndex >= 0) Table.ScrollIntoView(Table.SelectedIndex, Table.CurrentColumnIndex); ShowStatus(); };
        EditCell.Click += (_, _) => { if (Table.SelectedIndex < 0 && model.Rows.Count > 0) Table.SelectedIndex = 0; Table.CurrentColumnIndex = 1; Table.BeginEdit(); ShowStatus(); };
        CommitCell.Click += (_, _) => { Table.CommitEdit(); ShowStatus(); };
        CancelCell.Click += (_, _) => { Table.CancelEdit(); ShowStatus(); };
        AddRow.Click += (_, _) => { if (model.Items is IList { IsReadOnly: false, IsFixedSize: false } rows) rows.Add(new RenderSampleDataGridRowModel { Id = model.NextId++, Name = "New 中文", Amount = 100, Status = "New" }); ShowStatus(); };
        RemoveRow.Click += (_, _) => { if (model.Items is IList { IsReadOnly: false, IsFixedSize: false } rows) foreach (var row in Table.SelectedItems.OfType<RenderSampleDataGridRowModel>().ToArray()) rows.Remove(row); ShowStatus(); };
        ToggleTheme.Click += (_, _) => { RequestedThemeVariant = RequestedThemeVariant.Equals(MicroSugar.Mxui.ThemeVariant.Dark) ? MicroSugar.Mxui.ThemeVariant.Light : MicroSugar.Mxui.ThemeVariant.Dark; ShowStatus(); };
        ToggleFlowDirection.Click += (_, _) => Table.FlowDirection = Table.FlowDirection == DrawingFlowDirection.LeftToRight
            ? DrawingFlowDirection.RightToLeft : DrawingFlowDirection.LeftToRight;
        ToggleFrozen.Click += (_, _) => { Table.FrozenColumnCount = Table.FrozenColumnCount == 0 ? 2 : 0; ShowStatus(); };
        MultiSort.Click += (_, _) => { Table.SortByColumns(new[] { new DrawingDataGridSortDescription(Table.Columns[1]), new DrawingDataGridSortDescription(Table.Columns[2], System.ComponentModel.ListSortDirection.Descending) }); ShowStatus(); };
        ClearSort.Click += (_, _) => { Table.SortBy(null); ShowStatus(); };
        FilterRows.Click += (_, _) => { if (_remoteRows is null) Table.SetFilter(Table.Filter is null ? item => ((RenderSampleDataGridRowModel)item!).Status == "Ready" : null); ShowStatus(); };
        GroupRows.Click += (_, _) => { if (_remoteRows is null) model.GroupDefinitions = Table.GroupDescriptions.Count == 0 ? new[] { new DrawingDataGridGroupDescription(new DrawingDataGridValueAccessor<RenderSampleDataGridRowModel, string>(row => row.Status), "Status") } : Array.Empty<DrawingDataGridGroupDescription>(); ShowStatus(); };
        ExpandGroups.Click += (_, _) => { Table.SetGroupsExpanded(Table.Groups, Table.Groups.Any(group => !group.IsExpanded)); ShowStatus(); };
        CellRange.Click += (_, _) => { if (Table.SelectionUnit == DrawingDataGridSelectionUnit.Cell) Table.SelectionUnit = DrawingDataGridSelectionUnit.Row; else if (Table.SemanticRowCount > 0) Table.SelectCells(0, 1, Math.Min(2, Table.SemanticRowCount - 1), 2); ShowStatus(); };
        CopyCells.Click += async (_, _) => { var copied = await Table.CopyAsync(); if (!IsDisposed) Status.Text = copied ? "TSV 已复制；支持 Unicode、换行及引号。" : "剪贴板不可用或选区超出限制。"; };
        PasteCells.Click += async (_, _) => { Table.Focus(); var pasted = await Table.PasteAsync(); if (!IsDisposed) Status.Text = pasted ? "TSV 已粘贴。" : "请选择可编辑且已加载的区域，检查文本格式。"; };
        BeginRow.Click += (_, _) => { Table.BeginRowEdit(); ShowStatus(); };
        CommitRow.Click += (_, _) => { Table.CommitRowEdit(); ShowStatus(); };
        CancelRow.Click += (_, _) => { Table.CancelRowEdit(); ShowStatus(); };
        Details.Click += (_, _) => { if (Table.CurrentRowIndex >= 0) Table.SetRowDetailsExpanded(Table.CurrentRowIndex, !Table.IsRowDetailsExpanded(Table.CurrentRowIndex)); ShowStatus(); };
        VariableHeight.Click += (_, _) => { Table.RowHeightSelector = Table.RowHeightSelector is null ? item => item is RenderSampleDataGridRowModel row && row.Id % 2 == 0 ? 52 : 36 : null; ShowStatus(); };
        RemoteRows.Click += async (_, _) =>
        {
            if (_remoteRows is not null) SetRows(model.Rows);
            else await StartRemoteRows(failFirstPage: false);
        };
        void SetCompositeHeaders(bool enabled)
        {
            var identity = new[] { "库存标识" };
            var attributes = new[] { "库存属性" };
            for (var index = 0; index < Table.Columns.Count; index++)
            {
                var column = Table.Columns[index];
                if (enabled && index < 4)
                    column.HeaderGroups = index < 2 ? identity : attributes;
                else if (column.HeaderGroups.Count > 0)
                    column.HeaderGroups = Array.Empty<string>();
            }
            Table.HeadersVisibility = enabled ? DrawingDataGridHeadersVisibility.All : DrawingDataGridHeadersVisibility.Column;
        }
        // Source selection, cancellation and retry are application data operations.
        // Layout, generated rows and input ownership remain the grid's responsibility.
        void SetRows(IEnumerable items, PagedItemsSource<RenderSampleDataGridRowModel>? remote = null)
        {
            var previous = _remoteRows; _remoteRows = remote;
            restoreColumnWidth?.Invoke();
            model.GroupDefinitions = Array.Empty<DrawingDataGridGroupDescription>();
            SetCompositeHeaders(false);
            model.MergeRegions = Array.Empty<DrawingDataGridMerge>(); model.DetailRows = Array.Empty<int>();
            model.PageGroups = null; model.CellSelection = DrawingDataGridCellSelection.Empty; model.Items = items;
            Table.IsReadOnly = remote is not null;
            AddRow.IsEnabled = RemoveRow.IsEnabled = FilterRows.IsEnabled = GroupRows.IsEnabled = MultiSort.IsEnabled = remote is null;
            previous?.Dispose(); retryRows.RaiseCanExecuteChanged(); ShowStatus();
        }
        async Task StartRemoteRows(bool failFirstPage)
        {
            if (!MxuiApplication.IsInitialized) { Status.Text = "异步分页需要平台应用 UI dispatcher。"; return; }
            Table.RowHeightSelector = null; Table.AutoRowHeight = false;
            var source = new PagedItemsSource<RenderSampleDataGridRowModel>(new DemoPageProvider(failFirstPage),
                MxuiApplication.SharedApplication.Dispatcher, pageSize: 128, maximumCachedPages: 4);
            source.PageLoaded += (_, _) => { if (!IsDisposed && ReferenceEquals(source, _remoteRows)) ShowStatus(); };
            source.PropertyChanged += (_, args) =>
            {
                if (IsDisposed || !ReferenceEquals(source, _remoteRows)) return;
                if (args.PropertyName == nameof(source.IsLoading)) retryRows.RaiseCanExecuteChanged();
                if (args.PropertyName == nameof(source.LoadError)) ShowStatus();
            };
            SetRows(source, source);
            await source.LoadPageAsync(0);
            if (!IsDisposed && ReferenceEquals(source, _remoteRows)) ShowStatus();
        }
        ExportRows.Click += async (_, _) =>
        {
            await ExportExample(false);
        };
        PrintSnapshot.Click += async (_, _) => await ExportExample(true);
        CancelExport.Click += (_, _) => _exportStop?.Cancel();
        async Task ExportExample(bool print)
        {
            if (_exportStop is not null) return;
            using var stop = new CancellationTokenSource(); _exportStop = stop;
            var before = _remoteRows?.CachedPageCount ?? 0;
            try
            {
                string summary;
                if (print)
                {
                    // Capture only immutable accessors/format strings, not live UI state in the background formatter.
                    var columns = Table.Columns.ToDictionary(column => column, column => (column.Binding, column.StringFormat));
                    var culture = System.Globalization.CultureInfo.ReadOnly((System.Globalization.CultureInfo)System.Globalization.CultureInfo.CurrentCulture.Clone());
                    var snapshot = await Table.CaptureExportAsync((column, item) => columns[column] is var spec && spec.Binding is { } binding
                        ? binding.Format(binding.Read(item), spec.StringFormat, culture) : (item as RenderSampleDataGridRowModel)?.Status ?? "", cancellationToken: stop.Token);
                    summary = $"独立打印快照：{snapshot.Rows.Count} 行 × {snapshot.Columns.Count} 列；合并 {snapshot.MergedCells.Count} 个。打印扩展使用 CaptureAdvancedAsync 继续分页／预览／PDF。";
                }
                else
                {
                    using var writer = new ExportSummaryWriter();
                    await Table.ExportAsync(writer, cancellationToken: stop.Token);
                    summary = $"全量 CSV：{Math.Max(0, writer.Lines - 1)} 行，{writer.Characters} 字符；摘要保留前三行，实际输出已逐行写入。\n{writer.Preview}";
                }
                await MxuiApplication.SharedApplication.Dispatcher.InvokeAsync(() =>
                { if (!IsDisposed) Status.Text = summary + $"\n缓存页：{before} → {_remoteRows?.CachedPageCount ?? 0}；没有生成整表控件。"; });
            }
            catch (OperationCanceledException) { if (!IsDisposed) await MxuiApplication.SharedApplication.Dispatcher.InvokeAsync(() => { if (!IsDisposed) Status.Text = "导出／快照已取消，未发布不完整快照。"; }); }
            catch (Exception error) { if (!IsDisposed) await MxuiApplication.SharedApplication.Dispatcher.InvokeAsync(() => { if (!IsDisposed) Status.Text = "导出／快照失败：" + error.Message; }); }
            finally { _exportStop = null; }
        }
        Loaded += (_, _) => ShowStatus();
        Disposed += (_, _) => { _exportStop?.Cancel(); var source = _remoteRows; _remoteRows = null; source?.Dispose(); };
        ShowStatus();
    }
    private PagedItemsSource<RenderSampleDataGridRowModel>? _remoteRows;
    private CancellationTokenSource? _exportStop;
    private sealed class ExportSummaryWriter : System.IO.TextWriter
    {
        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;
        public int Lines { get; private set; }
        public long Characters { get; private set; }
        public string Preview { get; private set; } = "";
        public override Task WriteLineAsync(string? value)
        { Lines++; Characters += (value?.Length ?? 0) + Environment.NewLine.Length; if (Lines <= 3) Preview += value + Environment.NewLine; return Task.CompletedTask; }
    }
    private sealed class DemoPageProvider(bool failFirstPage = false) : IAsyncIndexedDataSource<RenderSampleDataGridRowModel>
    {
        private int _failuresRemaining = failFirstPage ? 1 : 0;
        public async Task<DataPage<RenderSampleDataGridRowModel>> LoadPageAsync(DataPageRequest request, CancellationToken cancellationToken)
        {
            await Task.Delay(30, cancellationToken).ConfigureAwait(false);
            if (Interlocked.Exchange(ref _failuresRemaining, 0) != 0)
                throw new InvalidOperationException("示例数据服务暂时不可用，请重试加载。");
            return new(20000, Enumerable.Range(request.StartIndex, Math.Min(request.Count, Math.Max(0, 20000 - request.StartIndex)))
                .Select(index => new RenderSampleDataGridRowModel { Id = index + 1, Name = "Remote " + (index + 1) + " 中文", Amount = index % 1000 + .25m, Status = "Remote page" }), "demo-v1");
        }
    }
}
public sealed partial class RenderSampleDataGridModel : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    public ICommand? MergedLocalCommand { get; set; }
    public ICommand? MergedPagedCommand { get; set; }
    public ICommand? ClearMergesCommand { get; set; }
    public ICommand? MultiRangeCommand { get; set; }
    public ICommand? ClearRowsCommand { get; set; }
    public ICommand? RestoreRowsCommand { get; set; }
    public ICommand? FailRowsCommand { get; set; }
    public ICommand? RetryRowsCommand { get; set; }
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private DrawingDataGridCellSelection _cellSelection = DrawingDataGridCellSelection.Empty;
    public RenderSampleDataGridRows Rows { get; } = new(20000);
    public int NextId { get; set; } = 20001;
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private IEnumerable _items;
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private IEnumerable<DrawingDataGridMerge> _mergeRegions = Array.Empty<DrawingDataGridMerge>();
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private IEnumerable<DrawingDataGridGroupDescription> _groupDefinitions = Array.Empty<DrawingDataGridGroupDescription>();
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private IEnumerable<int> _detailRows = Array.Empty<int>();
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] private DrawingDataGridPageGrouping? _pageGroups;
    public RenderSampleDataGridModel() => _items = Rows;
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    [CommunityToolkit.Mvvm.ComponentModel.NotifyCanExecuteChangedFor(nameof(RenameFirstCommand))]
    private string _draftName = "Toolkit generated 中文";
    private bool CanRenameFirst() => !string.IsNullOrWhiteSpace(DraftName) && Rows.Count > 0;
    [CommunityToolkit.Mvvm.Input.RelayCommand(CanExecute = nameof(CanRenameFirst))]
    private void RenameFirst() => ((RenderSampleDataGridRowModel)Rows[0]!).Name = DraftName;
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void AppendDraft(string suffix) => DraftName += suffix;
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private async Task ResetDraftAsync() { await Task.Yield(); DraftName = "Toolkit async 中文"; }
}
/// <summary>The stress page creates model objects only for indexed rows actually requested.
/// Explicit sorting/filtering still reads all rows; entering an unsorted page does not.</summary>
public sealed class RenderSampleDataGridRows : IList, INotifyCollectionChanged
{
    private readonly List<int> _ids;
    private readonly Dictionary<int, RenderSampleDataGridRowModel> _cache = new();
    public RenderSampleDataGridRows(int count) { if (count < 0) throw new ArgumentOutOfRangeException(nameof(count)); _ids = Enumerable.Range(1, count).ToList(); }
    public int CreatedRowCount => _cache.Count;
    public int Count => _ids.Count;
    public object? this[int index]
    {
        get { var id = _ids[index]; if (!_cache.TryGetValue(id, out var row)) _cache.Add(id, row = new() { Id = id, Name = "Item " + id + " 中文", Amount = id % 1000 + .25m, Status = id % 2 == 0 ? "Ready" : "Pending" }); return row; }
        set => throw new NotSupportedException();
    }
    public event NotifyCollectionChangedEventHandler? CollectionChanged;
    public int Add(object? value)
    { if (value is not RenderSampleDataGridRowModel row || _ids.Contains(row.Id)) throw new ArgumentException("A new row requires a unique ID."); var index = Count; _ids.Add(row.Id); _cache.Add(row.Id, row); CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Add, row, index)); return index; }
    public int IndexOf(object? value) { foreach (var pair in _cache) if (ReferenceEquals(pair.Value, value)) return _ids.IndexOf(pair.Key); return -1; }
    public void Remove(object? value) { var index = IndexOf(value); if (index >= 0) RemoveAt(index); }
    public void RemoveAt(int index) { var row = this[index]; var id = _ids[index]; _ids.RemoveAt(index); _cache.Remove(id); CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Remove, row, index)); }
    public void Clear() { _ids.Clear(); _cache.Clear(); CollectionChanged?.Invoke(this, new(NotifyCollectionChangedAction.Reset)); }
    public bool Contains(object? value) => IndexOf(value) >= 0;
    public IEnumerator GetEnumerator() { for (var index = 0; index < Count; index++) yield return this[index]; }
    public void CopyTo(Array array, int index) { foreach (var row in this) array.SetValue(row, index++); }
    public void Insert(int index, object? value) => throw new NotSupportedException();
    public bool IsReadOnly => false; public bool IsFixedSize => false; public bool IsSynchronized => false; public object SyncRoot => this;
}
public sealed class RenderSampleDataGridRowModel : INotifyPropertyChanged
{
    private int _id; private string _name = "", _status = ""; private decimal _amount;
    public int Id { get => _id; set { if (_id == value) return; _id = value; Changed(nameof(Id)); } }
    public string Name { get => _name; set { if (_name == value) return; _name = value; Changed(nameof(Name)); } }
    public decimal Amount { get => _amount; set { if (value < 0) throw new ArgumentException("Amount must be nonnegative."); if (_amount == value) return; _amount = value; Changed(nameof(Amount)); } }
    public string Status { get => _status; set { if (_status == value) return; _status = value; Changed(nameof(Status)); } }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(string name) => PropertyChanged?.Invoke(this, new(name));
}
