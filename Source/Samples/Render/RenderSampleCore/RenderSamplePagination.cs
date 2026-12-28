using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.RenderSample;
public partial class RenderSamplePagination
{
    public PaginationExampleModel Model { get; } = new();
    public RenderSamplePagination()
    {
        InitializeModule();
        foreach (var pager in new[] { Pager, Simple })
        {
            pager.SetBinding(DrawingPagination.TotalItemsProperty, new TypedBinding<PaginationExampleModel, int>(Model, m => m.TotalItems, nameof(PaginationExampleModel.TotalItems)));
            pager.SetBinding(DrawingPagination.PageSizeProperty, new TypedBinding<PaginationExampleModel, int>(Model, m => m.PageSize, nameof(PaginationExampleModel.PageSize), BindingMode.TwoWay, (m, v) => m.PageSize = v));
            pager.SetBinding(DrawingPagination.CurrentPageProperty, new TypedBinding<PaginationExampleModel, int>(Model, m => m.CurrentPage, nameof(PaginationExampleModel.CurrentPage), BindingMode.TwoWay, (m, v) => m.CurrentPage = v));
        }
        Rows.SetBinding(DrawingListBox.ItemsSourceProperty, new TypedBinding<PaginationExampleModel, System.Collections.IEnumerable?>(Model, m => m.Rows, nameof(PaginationExampleModel.Rows)));
        Status.SetBinding(DrawingTextBlock.TextProperty, new TypedBinding<PaginationExampleModel, string>(Model, m => m.Status, nameof(PaginationExampleModel.Status)));
        LastPage.Command = Model.LastPage; LargePageSize.Command = Model.UseLargePageSize; Reset.Command = Model.ToggleTotal;
    }
}
public sealed class PaginationExampleModel : INotifyPropertyChanged
{
    private int _total = 20000, _size = 10, _page = 1;
    public int TotalItems { get => _total; private set { if (_total == value) return; _total = value; Publish(nameof(TotalItems)); } }
    public int PageSize { get => _size; set { if (value <= 0 || _size == value) return; _size = value; Publish(nameof(PageSize)); } }
    public int CurrentPage { get => _page; set { value = Math.Max(1, Math.Min(PageCount, value)); if (_page == value) return; _page = value; Publish(nameof(CurrentPage)); } }
    public int PageCount => TotalItems == 0 ? 1 : 1 + (TotalItems - 1) / PageSize;
    public IReadOnlyList<string> Rows { get; private set; } = Array.Empty<string>();
    public string Status => $"VM Page={CurrentPage}/{PageCount}; PageSize={PageSize}; 只创建当前页的 {Rows.Count} 个模型。";
    public Command LastPage { get; }
    public Command ToggleTotal { get; }
    public Command UseLargePageSize { get; }
    public PaginationExampleModel() { LastPage = new(() => CurrentPage = PageCount, () => CurrentPage < PageCount); ToggleTotal = new(() => TotalItems = TotalItems == 0 ? 20000 : 0); UseLargePageSize = new(() => PageSize = 50); Publish(nameof(TotalItems)); }
    private void Publish(string property)
    {
        _page = Math.Max(1, Math.Min(PageCount, _page));
        var start = (_page - 1) * _size; var count = Math.Min(_size, Math.Max(0, _total - start));
        Rows = Enumerable.Range(start, count).Select(index => "Row " + (index + 1)).ToArray();
        PropertyChanged?.Invoke(this, new(property));
        if (property != nameof(CurrentPage)) PropertyChanged?.Invoke(this, new(nameof(CurrentPage)));
        PropertyChanged?.Invoke(this, new(nameof(Rows))); PropertyChanged?.Invoke(this, new(nameof(Status))); LastPage.RaiseCanExecuteChanged();
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
