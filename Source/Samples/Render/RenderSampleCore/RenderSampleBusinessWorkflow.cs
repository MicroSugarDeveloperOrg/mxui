using System.Collections;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>A normal consumer page: typed bindings, commands and business state only.</summary>
public sealed class RenderSampleBusinessWorkflow : DrawingStack
{
    public BusinessWorkflowModel Model { get; }
    public DrawingTextBox Search { get; } = new() { Placeholder = "按客户名称查询", AutomationName = "查询客户" };
    public DrawingListBox Rows { get; } = new() { Height = 300, ItemExtent = 44, AutomationName = "订单列表" };
    public DrawingPagination Pager { get; } = new() { PageSize = 6, ShowTotal = true };
    public DrawingTextBox Customer { get; } = new() { AutomationName = "客户名称", Placeholder = "至少两个字符" };
    public DrawingButton Edit { get; }
    public DrawingButton Save { get; }
    public DrawingDrawer Editor { get; }
    public DrawingMessage FeedbackMessage { get; }
    public RenderSampleBusinessWorkflow(BusinessWorkflowModel? model = null)
    {
        Model = model ?? new(); Spacing = 12;
        Search[!DrawingTextBox.TextProperty] = TypedBinding.Create(Model, static m => m.Query, nameof(Model.Query), static (m, value) => m.Query = value ?? "");
        var query = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 8 };
        Search.Width = 280; query.Children.Add(Search);
        query.Children.Add(new DrawingButton { Content = "查询", Command = Model.SearchCommand }); Children.Add(query);
        Rows[!DrawingListBox.ItemsSourceProperty] = TypedBinding.Create<BusinessWorkflowModel, IEnumerable?>(Model, static m => m.Rows, nameof(Model.Rows));
        Rows[!DrawingListBox.SelectedItemProperty] = TypedBinding.Create<BusinessWorkflowModel, object?>(Model, static m => m.Selected, nameof(Model.Selected), static (m, value) => m.Selected = value as BusinessOrder);
        Rows.ItemTemplate = new DrawingDataTemplate(static item => new DrawingTextBlock { Text = item is BusinessOrder row ? $"{row.Id:000}　{row.Customer}　{row.Amount:C}" : "" });
        Rows.SemanticItemNameSelector = static item => item is BusinessOrder row ? $"订单 {row.Id}，{row.Customer}" : null;
        Children.Add(Rows);
        Pager[!DrawingPagination.TotalItemsProperty] = TypedBinding.Create(Model, static m => m.Total, nameof(Model.Total));
        Pager[!DrawingPagination.CurrentPageProperty] = TypedBinding.Create(Model, static m => m.Page, nameof(Model.Page), static (m, value) => m.Page = value);
        Children.Add(Pager);
        Edit = new DrawingButton { Content = "编辑选中订单", AutomationName = "编辑选中订单", Command = Model.EditCommand }; Children.Add(Edit);
        var status = new DrawingTextBlock();
        status[!DrawingTextBlock.TextProperty] = TypedBinding.Create(Model, static m => m.Status, nameof(Model.Status)); Children.Add(status);
        Customer[!DrawingTextBox.TextProperty] = TypedBinding.Create(Model, static m => m.Customer, nameof(Model.Customer), static (m, value) => m.Customer = value ?? "");
        Customer[!DrawingControl.IsEnabledProperty] = TypedBinding.Create(Model, static m => !m.IsBusy, nameof(Model.IsBusy));
        var body = new DrawingStack { Spacing = 12, Margin = new Thickness(16) };
        body.Children.Add(new DrawingTextBlock { Text = "修改草稿后保存；关闭抽屉会取消尚未完成的保存。" });
        body.Children.Add(Customer); body.Children.Add(new DrawingValidationMessage { Target = Customer });
        Save = new DrawingButton { Content = "保存", AutomationName = "保存订单", Command = Model.SaveCommand };
        Save[!DrawingButton.IsLoadingProperty] = TypedBinding.Create(Model, static m => m.IsBusy, nameof(Model.IsBusy));
        body.Children.Add(Save);
        body.Children.Add(new DrawingButton { Content = "模拟一次保存失败", Command = Model.FailNextCommand });
        body.Children.Add(new DrawingButton { Content = "取消", Command = Model.CancelCommand });
        var error = new DrawingTextBlock(); error[!DrawingTextBlock.TextProperty] = TypedBinding.Create(Model, static m => m.Status, nameof(Model.Status)); body.Children.Add(error);
        Editor = new DrawingDrawer { Title = "编辑订单", Content = body, PlacementTarget = Edit, Extent = 420 };
        Editor[!DrawingPopup.IsOpenProperty] = TypedBinding.Create(Model, static m => m.IsEditorOpen, nameof(Model.IsEditorOpen), static (m, value) => m.IsEditorOpen = value);
        FeedbackMessage = new DrawingMessage { PlacementTarget = this };
        FeedbackMessage[!DrawingContentControl.ContentProperty] = TypedBinding.Create<BusinessWorkflowModel, object?>(Model, static m => m.Status, nameof(Model.Status));
        FeedbackMessage[!DrawingPopup.IsOpenProperty] = TypedBinding.Create(Model, static m => m.IsFeedbackOpen, nameof(Model.IsFeedbackOpen), static (m, value) => m.IsFeedbackOpen = value);
    }
}

public sealed record BusinessOrder(int Id, string Customer, decimal Amount);
public sealed record BusinessWorkflowDraft(string? Query, string? Filter, int Page, int? SelectedOrderId,
    int? EditingOrderId, string? Customer);

public sealed class BusinessWorkflowModel : INotifyPropertyChanged, INotifyDataErrorInfo
{
    private readonly List<BusinessOrder> _orders = Enumerable.Range(1, 40).Select(i => new BusinessOrder(i, "客户 " + i, i * 12.5m)).ToList();
    private readonly Func<BusinessOrder, CancellationToken, Task> _save;
    private string _query = "", _filter = "", _customer = "", _status = "请选择订单进行编辑。";
    private int _page = 1, _editingId;
    private bool _open, _busy, _failNext, _feedback;
    private BusinessOrder? _selected;
    private CancellationTokenSource? _operation;
    public string Query { get => _query; set { _query = value; Notify(nameof(Query)); } }
    public int Page { get => _page; set { var next = Math.Max(1, Math.Min(Math.Max(1, (Total + 5) / 6), value)); if (_page == next) return; _page = next; Refresh(); } }
    public int Total { get; private set; }
    public IReadOnlyList<BusinessOrder> Rows { get; private set; } = Array.Empty<BusinessOrder>();
    public BusinessOrder? Selected { get => _selected; set { if (ReferenceEquals(_selected, value)) return; _selected = value; Notify(nameof(Selected)); EditCommand.RaiseCanExecuteChanged(); } }
    public string Customer { get => _customer; set { _customer = value; Notify(nameof(Customer)); ErrorsChanged?.Invoke(this, new(nameof(Customer))); } }
    public string Status { get => _status; private set { _status = value; Notify(nameof(Status)); } }
    public bool IsEditorOpen { get => _open; set { if (_open == value) return; _open = value; if (!value) _operation?.Cancel(); Notify(nameof(IsEditorOpen)); SaveCommand.RaiseCanExecuteChanged(); } }
    public bool IsBusy { get => _busy; private set { _busy = value; Notify(nameof(IsBusy)); SaveCommand.RaiseCanExecuteChanged(); EditCommand.RaiseCanExecuteChanged(); } }
    public bool IsFeedbackOpen { get => _feedback; set { if (_feedback == value) return; _feedback = value; Notify(nameof(IsFeedbackOpen)); } }
    public bool HasErrors => Customer.Trim().Length < 2;
    public IEnumerable GetErrors(string? propertyName) => propertyName == nameof(Customer) && HasErrors ? new[] { "客户名称至少两个字符。" } : Array.Empty<string>();
    public Command SearchCommand { get; }
    public Command EditCommand { get; }
    public Command SaveCommand { get; }
    public Command CancelCommand { get; }
    public Command FailNextCommand { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;
    public BusinessWorkflowModel(Func<BusinessOrder, CancellationToken, Task>? save = null)
    {
        _save = save ?? (static async (_, token) => await Task.Delay(500, token));
        SearchCommand = new(() => { _filter = Query.Trim(); _page = 1; Refresh(); });
        EditCommand = new(() => { if (Selected is not { } row || IsBusy) return; _editingId = row.Id; Customer = row.Customer; Status = "编辑中"; IsEditorOpen = true; }, () => Selected is not null && !IsBusy);
        SaveCommand = new(async () => await SaveAsync(), () => IsEditorOpen && !IsBusy);
        CancelCommand = new(() => { IsEditorOpen = false; Status = "已取消编辑，原订单未改变。"; });
        FailNextCommand = new(() => { _failNext = true; Status = "下一次保存将模拟失败，可保留草稿重试。"; });
        Refresh();
    }

    public BusinessWorkflowDraft CaptureDraft() => new(Query, _filter, Page, Selected?.Id,
        IsEditorOpen ? _editingId : null, IsEditorOpen ? Customer : null);

    /// <summary>Restore the selected record and edit transaction by ID without resuming a save operation.</summary>
    public void RestoreDraft(BusinessWorkflowDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        IsEditorOpen = false;
        Query = draft.Query ?? "";
        _filter = draft.Filter ?? "";
        _page = draft.Page;
        Refresh();
        Selected = Rows.FirstOrDefault(row => row.Id == draft.SelectedOrderId);
        if (_orders.FirstOrDefault(row => row.Id == draft.EditingOrderId) is not { } editing) return;
        _editingId = editing.Id;
        Customer = draft.Customer ?? editing.Customer;
        Status = "编辑中";
        IsEditorOpen = true;
    }
    public async Task SaveAsync()
    {
        if (!IsEditorOpen || IsBusy) return;
        ErrorsChanged?.Invoke(this, new(nameof(Customer)));
        if (HasErrors) { Status = "请修正客户名称。"; return; }
        var original = _orders.Single(row => row.Id == _editingId);
        var draft = original with { Customer = Customer.Trim() };
        using var operation = new CancellationTokenSource(); _operation = operation; IsFeedbackOpen = false; IsBusy = true; Status = "保存中…";
        try
        {
            await _save(draft, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (_failNext) { _failNext = false; throw new InvalidOperationException("模拟服务暂时不可用，请重试。"); }
            _orders[_orders.IndexOf(original)] = draft;
            IsEditorOpen = false; Refresh(); Status = "订单已保存。"; IsFeedbackOpen = true;
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { Status = "保存已取消，原订单未改变。"; }
        catch (Exception error) { Status = "保存失败：" + error.Message; IsFeedbackOpen = true; }
        finally { if (ReferenceEquals(_operation, operation)) _operation = null; IsBusy = false; }
    }
    private void Refresh()
    {
        var rows = _orders.Where(row => row.Customer.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
        Total = rows.Length; _page = Math.Max(1, Math.Min(Math.Max(1, (Total + 5) / 6), _page));
        Rows = rows.Skip((_page - 1) * 6).Take(6).ToArray(); Selected = null;
        Notify(nameof(Total)); Notify(nameof(Page)); Notify(nameof(Rows));
    }
    private void Notify(string name) => PropertyChanged?.Invoke(this, new(name));
}
