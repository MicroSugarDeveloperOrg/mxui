namespace MicroSugar.Mxui;

/// <summary>One-based page navigation shared by native and drawing implementations.
/// Navigation does not enumerate data or start requests; the application owns those operations.</summary>
public interface IPagination
{
    int TotalItems { get; set; }
    int PageSize { get; set; }
    int CurrentPage { get; set; }
    int PageCount { get; }
    bool NavigateTo(int page);
    event EventHandler<PaginationChangedEventArgs>? PageChanged;
}

public sealed class PaginationChangedEventArgs(int oldPage, int page, int oldPageSize, int pageSize) : EventArgs
{
    public int OldPage { get; } = oldPage;
    public int Page { get; } = page;
    public int OldPageSize { get; } = oldPageSize;
    public int PageSize { get; } = pageSize;
}
