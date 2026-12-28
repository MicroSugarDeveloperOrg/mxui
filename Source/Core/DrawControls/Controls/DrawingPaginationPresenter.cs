using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Default page-strip skin. A plain Stack has no pagination responsibilities.</summary>
public class DrawingPaginationPresenter : DrawingStack, IDrawingPaginationPresenter
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingPaginationPresenter);
    public override Type? ChildClipStateOwner => typeof(DrawingPaginationPresenter);
    private DrawingPaginationButtons? _buttons;
    public DrawingPaginationPresenter() { RegisterControlTextRefresh(Synchronize); Orientation = Orientation.Horizontal; Spacing = 6; }
    public IDisposable Attach(IDrawingPaginationPresentationContext context)
    { _buttons?.Dispose(); return _buttons = new(this, context); }
    public void Synchronize() => _buttons?.Synchronize();
    internal bool OwnsButton(DrawingPaginationPageButton button) => _buttons?.OwnsButton(button) == true;
    internal bool FocusCurrentPage() => _buttons?.FocusCurrentPage() == true;
    protected override void OnDispose()
    { var cleanup = new DrawingNotificationBatch(); cleanup.Dispose(_buttons); _buttons = null; cleanup.Run(() => base.OnDispose()); cleanup.ThrowIfAny(); }
}

/// <summary>Optional page-strip generator; owns only its generated buttons, never the borrowed host.</summary>
public sealed class DrawingPaginationButtons : IDisposable
{
    private DrawingStack? _host;
    private IDrawingPaginationPresentationContext? _context;
    private readonly List<(DrawingPaginationPageButton Button, DrawingPaginationItem? Item)> _buttons = new();
    public DrawingPaginationButtons(DrawingStack host, IDrawingPaginationPresentationContext context)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        if (host.IsDisposed || !context.IsActive) throw new ObjectDisposedException(nameof(DrawingPaginationButtons));
    }
    public void Synchronize()
    {
        if (_context is not { IsActive: true } context || _host is not { IsDisposed: false } host) return;
        if (context.IsSimple) return;
        var revision = context.Revision; var plan = context.Plan;
        bool Live() => ReferenceEquals(_context, context) && context.IsActive && context.Revision == revision && !host.IsDisposed;
        // Retain up to nine nodes even when the plan becomes shorter.
        while (_buttons.Count < plan.Count && Live())
        {
            var button = new DrawingPaginationPageButton();
            context.OwnGeneratedElement(button); button.Click += Click;
            _buttons.Add((button, null)); host.Children.Add(button);
            if (Live()) button.RefreshControlTheme(resourceAncestryChanged: true);
        }
        for (var i = 0; i < _buttons.Count && Live(); i++)
        {
            var button = _buttons[i].Button; var item = i < plan.Count ? plan[i] : null;
            _buttons[i] = (button, item); button.IsVisible = item is not null;
            if (!Live() || item is null) continue;
            button.Content = item.Kind switch { DrawingPaginationItemKind.JumpPrevious => "«", DrawingPaginationItemKind.JumpNext => "»", _ => item.TargetPage.ToString() };
            if (!Live()) return;
            button.AutomationName = DrawingControlText.Get(host,"Pagination.Page",new Dictionary<string,object?>{{"page",item.TargetPage}});
            if (!Live()) return;
            button.IsCurrent = item.IsCurrent;
        }
    }
    internal bool OwnsButton(DrawingPaginationPageButton button) =>
        _buttons.Any(entry => ReferenceEquals(entry.Button, button) && entry.Item is not null);

    internal bool FocusCurrentPage()
    {
        foreach (var entry in _buttons)
            if (entry.Item is { IsCurrent: true }) return entry.Button.Focus();
        return false;
    }

    private void Click(object? sender, ClickEventArgs args)
    { foreach (var entry in _buttons) if (ReferenceEquals(sender, entry.Button) && entry.Item is { } item) { _context?.Navigate(item); break; } }
    public void Dispose()
    {
        var host = _host; _host = null; _context = null;
        var buttons = _buttons.ToArray(); _buttons.Clear(); var cleanup = new DrawingNotificationBatch();
        foreach (var entry in buttons)
        {
            cleanup.Run(() => entry.Button.Click -= Click);
            if (host is { IsDisposed: false }) cleanup.Run(() => host.Children.Remove(entry.Button));
            cleanup.Run(entry.Button.Dispose);
        }
        cleanup.ThrowIfAny();
    }
}

/// <summary>Default generated page action. Current-page state is functional; its skin lives in the theme.</summary>
[DrawingPseudoClasses("current")]
public class DrawingPaginationPageButton : DrawingButton
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingPaginationPageButton);
    private static readonly BindablePropertyKey<DrawingPaginationPageButton, bool> IsCurrentKey =
        BindableProperty<DrawingPaginationPageButton, bool>.CreateReadOnly(nameof(IsCurrent), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingPaginationPageButton, bool> IsCurrentProperty = IsCurrentKey.BindableProperty;
    public bool IsCurrent { get => GetValue(IsCurrentProperty); internal set => SetValue(IsCurrentKey, value); }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (IsCurrent) yield return "current"; }
}

internal sealed class DrawingLegacyPaginationPresenter(DrawingStack host) : DrawingElement, IDrawingPaginationPresenter
{
    private DrawingPaginationButtons? _buttons;
    public IDisposable Attach(IDrawingPaginationPresentationContext context) => _buttons = new(host, context);
    public void Synchronize() => _buttons?.Synchronize();
    internal bool OwnsButton(DrawingPaginationPageButton button) => _buttons?.OwnsButton(button) == true;
    internal bool FocusCurrentPage() => _buttons?.FocusCurrentPage() == true;
    protected override void OnDispose() { _buttons?.Dispose(); _buttons = null; base.OnDispose(); }
}
