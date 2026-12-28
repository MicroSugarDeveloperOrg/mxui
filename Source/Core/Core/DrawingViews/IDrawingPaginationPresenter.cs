namespace MicroSugar.Mxui.DrawControls;

public enum DrawingPaginationItemKind { Page, JumpPrevious, JumpNext }

/// <summary>Owner-issued, bounded navigation plan. Labels and visual classes belong to the template.</summary>
public sealed record DrawingPaginationItem(long Revision, int TargetPage, DrawingPaginationItemKind Kind, bool IsCurrent);

public interface IDrawingPaginationPresenter : IDrawingElement
{
    IDisposable Attach(IDrawingPaginationPresentationContext context);
    void Synchronize();
}

public interface IDrawingPaginationPresentationContext
{
    bool IsActive { get; }
    long Revision { get; }
    IDrawingElement Scope { get; }
    int CurrentPage { get; }
    int PageCount { get; }
    int TotalItems { get; }
    int PageSize { get; }
    bool IsSimple { get; }
    IReadOnlyList<int> PageSizeOptions { get; }
    IReadOnlyList<DrawingPaginationItem> Plan { get; }
    bool Navigate(DrawingPaginationItem item);
    bool NavigateTo(int page);
    bool ChangePageSize(int size);
    void OwnGeneratedElement(IDrawingElement element);
}
