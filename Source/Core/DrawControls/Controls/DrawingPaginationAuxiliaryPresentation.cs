using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Default optional-part cooperation; formatting is presentation, not navigation policy.</summary>
internal sealed class DrawingPaginationAuxiliaryPresentation : IDisposable
{
    private IDrawingPaginationPresentationContext? _context;
    private IDrawingButton? _previous, _next, _go;
    private IDrawingTextBlock? _summary;
    private IDrawingListBox? _sizes;
    private IDrawingNumericUpDown? _jump, _simplePage;
    private IDrawingTextBlock? _simpleTotal;
    private IDisposable? _simpleKeys;
    private bool _synchronizing;
    private IDisposable? _jumpKeys;
    internal DrawingPaginationAuxiliaryPresentation(IDrawingPaginationPresentationContext context, DrawingNameScope scope)
    {
        _context = context;
        _previous = scope.Find<IDrawingButton>("PART_Previous"); _next = scope.Find<IDrawingButton>("PART_Next");
        _go = scope.Find<IDrawingButton>("PART_Go"); _summary = scope.Find<IDrawingTextBlock>("PART_Summary");
        _simplePage = scope.Find<IDrawingNumericUpDown>("PART_SimplePage"); _simpleTotal = scope.Find<IDrawingTextBlock>("PART_SimpleTotal");
        _sizes = scope.Find<IDrawingListBox>("PART_PageSize"); _jump = scope.Find<IDrawingNumericUpDown>("PART_Jump");
    }
    internal void Activate()
    {
        try
        {
            if (_simplePage is IDrawingElement simple) _simpleKeys = DrawingTree.AddHandler(simple, DrawingInputRoutedEvents.KeyDown, (_, e) =>
            { if (!e.Key.IsComposing && e.Key.Key == Key.Enter && e.Key.Modifiers == ModifierKeys.None) { if (!e.Key.IsRepeat) Submit(_simplePage); e.Key.Handled = e.Handled = true; } }, handledEventsToo: true);
            if (_jump is IDrawingElement jump) _jumpKeys = DrawingTree.AddHandler(jump, DrawingInputRoutedEvents.KeyDown, (_, e) =>
            { if (!e.Key.IsComposing && e.Key.Key == Key.Enter && e.Key.Modifiers == ModifierKeys.None) { if (!e.Key.IsRepeat) Go(this, new ClickEventArgs(isKeyboardOriginated: true)); e.Key.Handled = e.Handled = true; } }, handledEventsToo: true);
            Add(_previous, Previous);
            if (_context is not { IsActive: true }) return;
            Add(_next, Next);
            if (_context is not { IsActive: true }) return;
            Add(_go, Go);
            if (_context is not { IsActive: true }) return;
            if (_sizes is { } sizes)
            {
                try { sizes.SelectionChanged += SizeSelected; }
                catch (Exception error)
                { var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error); cleanup.Run(() => sizes.SelectionChanged -= SizeSelected); cleanup.ThrowIfAny(); }
                if (_context is not { IsActive: true }) sizes.SelectionChanged -= SizeSelected;
            }
        }
        catch (Exception error)
        { var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error); cleanup.Run(Dispose); cleanup.ThrowIfAny(); }
    }
    private void Add(IDrawingButton? button, EventHandler<ClickEventArgs> handler)
    {
        if (button is null) return;
        try { button.Click += handler; }
        catch (Exception error)
        { var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error); cleanup.Run(() => button.Click -= handler); cleanup.ThrowIfAny(); }
        if (_context is not { IsActive: true }) button.Click -= handler;
    }
    internal bool OwnsNavigationButton(IDrawingElement? source) =>
        source is not null && (ReferenceEquals(_previous, source) || ReferenceEquals(_next, source));

    internal void Synchronize()
    {
        if (_context is not { IsActive: true } context || _synchronizing) return;
        var revision = context.Revision;
        bool Live() => ReferenceEquals(_context, context) && context.IsActive && context.Revision == revision;
        _synchronizing = true;
        try
        {
            if (_summary is { IsDisposed: false } summary)
            { summary.Text = DrawingControlText.Get(summary,context.IsSimple ? "Pagination.Summary" : "Pagination.Total",new Dictionary<string,object?>{{"page",context.CurrentPage},{"pages",context.PageCount},{"count",context.TotalItems}}); if (!Live()) return; }
            if (_sizes is { IsDisposed: false } sizes)
            { sizes.ItemsSource = context.PageSizeOptions; if (!Live()) return; sizes.SelectedItem = context.PageSize; if (!Live()) return; }
            if (_simpleTotal is { IsDisposed: false } simpleTotal) simpleTotal.Text = "/ " + context.PageCount;
            if (_simplePage is { IsDisposed: false } simplePage) { simplePage.Maximum = context.PageCount; if (!Live()) return; simplePage.Value = context.CurrentPage; }
            if (_jump is { IsDisposed: false } jump)
            { jump.Maximum = context.PageCount; if (!Live()) return; jump.Value = context.CurrentPage; }
        }
        finally { _synchronizing = false; }
    }
    private void Previous(object? sender, ClickEventArgs args)
    { if (_context is { IsActive: true } context) context.NavigateTo(context.CurrentPage - 1); }
    private void Next(object? sender, ClickEventArgs args)
    { if (_context is { IsActive: true } context && context.CurrentPage < context.PageCount) context.NavigateTo(context.CurrentPage + 1); }
    private void Go(object? sender, ClickEventArgs args)
    {
        Submit(_jump);
    }
    private void Submit(IDrawingNumericUpDown? jump)
    {
        var context = _context;
        if (context is not { IsActive: true } || jump is not { IsDisposed: false } || !jump.CommitText() || !ReferenceEquals(_context, context) || !context.IsActive) return;
        if (jump.Value is decimal page && page == decimal.Truncate(page) && page >= 1 && page <= context.PageCount) context.NavigateTo((int)page);
    }
    private void SizeSelected(object? sender, SelectionChangedEventArgs args)
    { if (!_synchronizing && _sizes?.SelectedItem is int size) _context?.ChangePageSize(size); }
    public void Dispose()
    {
        _simpleKeys?.Dispose(); _simpleKeys = null; _simplePage = null; _simpleTotal = null;
        _jumpKeys?.Dispose(); _jumpKeys = null;
        _context = null; var previous = _previous; var next = _next; var go = _go; var sizes = _sizes;
        _previous = _next = _go = null; _sizes = null; _summary = null; _jump = null;
        var cleanup = new DrawingNotificationBatch();
        if (previous is not null) cleanup.Run(() => previous.Click -= Previous);
        if (next is not null) cleanup.Run(() => next.Click -= Next);
        if (go is not null) cleanup.Run(() => go.Click -= Go);
        if (sizes is not null) cleanup.Run(() => sizes.SelectionChanged -= SizeSelected);
        cleanup.ThrowIfAny();
    }
}
