namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingPagination
{
    private sealed class PaginationContext(DrawingPagination owner) : IDrawingPaginationPresentationContext, IDisposable
    {
        private DrawingPagination? _owner = owner;
        private IReadOnlyList<DrawingPaginationItem>? _plan;
        private int[]? _options;
        private IReadOnlyList<int>? _optionsView;
        public bool IsActive => _owner is { IsDisposed: false };
        public long Revision { get; private set; }
        public IDrawingElement Scope => _owner ?? throw new ObjectDisposedException(nameof(PaginationContext));
        public int CurrentPage => IsActive ? _owner!.CurrentPage : 1;
        public int PageCount => IsActive ? _owner!.PageCount : 1;
        public int TotalItems => IsActive ? _owner!.TotalItems : 0;
        public int PageSize => IsActive ? _owner!.PageSize : 10;
        public bool IsSimple => IsActive && _owner!.IsSimple;
        public IReadOnlyList<int> PageSizeOptions
        {
            get
            {
                if (!IsActive) return Array.Empty<int>();
                var options = _owner!._pageSizeSnapshot ??= _owner.PageSizeOptions.Where(size => size > 0).Concat(new[] { _owner.PageSize }).Distinct().ToArray();
                if (!ReferenceEquals(options, _options)) { _options = options; _optionsView = Array.AsReadOnly(options); }
                return _optionsView!;
            }
        }
        internal void InvalidatePlan() { Revision++; _plan = null; }
        public IReadOnlyList<DrawingPaginationItem> Plan
        {
            get
            {
                if (!IsActive) return Array.Empty<DrawingPaginationItem>();
                if (_plan is not null) return _plan;
                var plan = new List<DrawingPaginationItem>(9);
                void Add(int page, DrawingPaginationItemKind kind = DrawingPaginationItemKind.Page) =>
                    plan.Add(new(Revision, page, kind, kind == DrawingPaginationItemKind.Page && page == CurrentPage));
                var radius = _owner!.ShowLessItems ? 1 : 2; var window = radius * 2 + 1; var jump = window;
                if (PageCount <= window + 4) for (var page = 1; page <= PageCount; page++) Add(page);
                else
                {
                    Add(1);
                    var start = Math.Max(2, Math.Min(CurrentPage - radius, PageCount - window));
                    var end = Math.Min(PageCount - 1, start + window - 1);
                    if (start > 2) Add(Math.Max(2, CurrentPage - jump), DrawingPaginationItemKind.JumpPrevious);
                    for (var page = start; page <= end; page++) Add(page);
                    if (end < PageCount - 1) Add(CurrentPage + Math.Min(jump, PageCount - CurrentPage), DrawingPaginationItemKind.JumpNext);
                    Add(PageCount);
                }
                return _plan = plan.AsReadOnly();
            }
        }
        public bool Navigate(DrawingPaginationItem item) => IsActive && item is not null && item.Revision == Revision &&
            Plan.Any(candidate => ReferenceEquals(candidate, item)) && NavigateTo(item.TargetPage);
        public bool NavigateTo(int page) => IsActive && _owner!.IsVisible && _owner.NavigateTo(page);
        public bool ChangePageSize(int size)
        {
            if (!IsActive || !_owner!.IsVisible || !_owner.IsInputEnabled || size <= 0 || !PageSizeOptions.Contains(size)) return false;
            _owner.PageSize = size; return IsActive;
        }
        public void OwnGeneratedElement(IDrawingElement element)
        { if (!IsActive) throw new ObjectDisposedException(nameof(PaginationContext)); _owner!.OwnTemplateElement(element); }
        public void Dispose() { _owner = null; _plan = null; _options = null; _optionsView = null; Revision++; }
    }
}
