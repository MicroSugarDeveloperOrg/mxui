using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Independent compact strip. No inheritance/wrapping of the framework pagination presenter.</summary>
public class RenderSamplePaginationPresenter : DrawingStack, IDrawingPaginationPresenter
{
    private IDrawingPaginationPresentationContext? _context;
    private readonly List<DrawingButton> _buttons = new();
    public RenderSamplePaginationPresenter() { Orientation = Orientation.Horizontal; Spacing = 8; }
    public IDisposable Attach(IDrawingPaginationPresentationContext context)
    {
        if (_context is not null) throw new InvalidOperationException("Already attached.");
        _context = context; return new Lease(this, context);
    }
    public void Synchronize()
    {
        if (_context is not { IsActive: true } context || IsDisposed) return;
        var plan = context.Plan; var revision = context.Revision;
        bool Live() => ReferenceEquals(_context, context) && context.IsActive && revision == context.Revision && !IsDisposed;
        while (_buttons.Count < plan.Count && Live())
        {
            var button = new DrawingButton(); var index = _buttons.Count;
            button.Click += (_, _) => { if (_context is { IsActive: true } current && index < current.Plan.Count) current.Navigate(current.Plan[index]); };
            _buttons.Add(button); Children.Add(button);
        }
        for (var i = 0; i < _buttons.Count && Live(); i++)
        {
            var button = _buttons[i]; button.IsVisible = i < plan.Count;
            if (!Live() || i >= plan.Count) continue;
            var item = plan[i]; button.Content = item.IsCurrent ? $"[{item.TargetPage}]" : item.Kind == DrawingPaginationItemKind.Page ? item.TargetPage.ToString() : $"…{item.TargetPage}";
            if (Live()) button.AutomationName = "Go to page " + item.TargetPage;
        }
    }
    private void Retire(IDrawingPaginationPresentationContext? context)
    {
        if (!ReferenceEquals(_context, context)) return;
        _context = null; var buttons = _buttons.ToArray(); _buttons.Clear();
        foreach (var button in buttons) { if (!IsDisposed) Children.Remove(button); }
    }
    private sealed class Lease(RenderSamplePaginationPresenter owner, IDrawingPaginationPresentationContext context) : IDisposable
    {
        private RenderSamplePaginationPresenter? _owner = owner;
        public void Dispose() { var owner = _owner; _owner = null; owner?.Retire(context); }
    }
    protected override void OnDispose() { Retire(_context); base.OnDispose(); }
}
