using System.ComponentModel;
using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingMenuPresenter
{
    private IReadOnlyList<IDrawingElement> _overflowSource = Array.Empty<IDrawingElement>();
    private DrawingMenu? _overflowOwner;
    private OverflowHeader? _more;
    private OverflowPopup? _overflowPopup;
    private DrawingMenuPresenter? _overflowRows;
    private IReadOnlyList<IDrawingElement> _overflowItems = Array.Empty<IDrawingElement>();
    private readonly Dictionary<IDrawingElement, double> _naturalWidths = new();
    private bool _fittingOverflow;
    private IDisposable? _overflowHoverClose;
    private bool _openingOverflowOnHover;
    private void ResetOverflow(IReadOnlyList<IDrawingElement> items)
    {
        if (_fittingOverflow) return;
        ReleaseOverflowRows();
        foreach (var item in _overflowSource.OfType<DrawingMenuItem>()) { item.PropertyChanged -= OverflowItemChanged; if (_overflowOwner is not null) item.SetInOverflow(false); }
        _overflowSource = items.ToArray(); _naturalWidths.Clear();
        foreach (var item in _overflowSource.OfType<DrawingMenuItem>()) item.PropertyChanged += OverflowItemChanged;
        var owner = !IsDisposed ? DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingMenu : null;
        if (!ReferenceEquals(owner, _overflowOwner))
        {
            DisposeOverflowParts(); _overflowOwner = owner;
            if (owner is not null) owner.PropertyChanged += OverflowOwnerChanged;
        }
    }
    private void OverflowItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_fittingOverflow || sender is not IDrawingElement item) return;
        if (e.PropertyName is nameof(DrawingMenuItem.Content) or nameof(DrawingMenuItem.Icon) or nameof(FontSize) or nameof(FontFamily) or nameof(Width) or nameof(MinWidth) or nameof(DrawingMenuItem.InputGesture)) _naturalWidths.Remove(item);
    }
    private void OverflowOwnerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DrawingMenu.IsOverflowOpen)) SynchronizeOverflowOpen();
        else if (e.PropertyName is nameof(DrawingMenu.IsOverflowEnabled) or nameof(DrawingMenu.Mode)) InvalidateMeasure();
    }
    private void EnsureOverflowParts()
    {
        if (_more is not null || _overflowOwner is not { IsDisposed: false } owner) return;
        _more = new OverflowHeader(this) { Header = "…" };
        _more.SetControlText(DrawingButton.AutomationNameProperty, "Menu.More");
        owner.LogicalOnlyChildren.Add(_more); _more.RefreshMenuState();
        _overflowRows = new DrawingMenuPresenter { Orientation = Orientation.Vertical };
        _overflowPopup = new OverflowPopup { Content = _overflowRows, PlacementTarget = _more, MatchTargetWidth = false, MaxPopupHeight = 480 };
        _more.LogicalOnlyChildren.Add(_overflowPopup);
        _overflowPopup.Closed += OverflowClosed;
        _overflowPopup.PointerEntered += (_, _) => CancelOverflowHoverClose();
        _overflowPopup.PointerExited += (_, _) => ScheduleOverflowHoverClose();
    }
    private void OverflowClosed(object? sender, EventArgs e)
    { if (_overflowOwner is { IsDisposed: false } owner) owner.IsOverflowOpen = false; }
    private void ReleaseOverflowRows()
    { _overflowPopup?.CloseImmediately(); _overflowRows?.PresentItems(Array.Empty<IDrawingElement>()); _overflowItems = Array.Empty<IDrawingElement>(); }
    private void SynchronizeOverflowOpen()
    {
        if (_overflowOwner is not { IsDisposed: false } owner || _overflowPopup is null || _more is null) return;
        if (!owner.IsOverflowOpen) { _overflowPopup.Close(false); return; }
        if (_overflowItems.Count == 0 || !owner.IsInputEnabled || !_more.IsVisible) { owner.IsOverflowOpen = false; return; }
        if (!_overflowPopup.IsOpen) _overflowPopup.FocusOnOpen = !_openingOverflowOnHover;
        owner.BeginSession(); _overflowPopup.IsOpen = true;
    }
    private Size? FitOverflow(Size constraint)
    {
        var owner = _overflowOwner;
        if (_fittingOverflow || owner is null || owner.IsDisposed || Orientation != Orientation.Horizontal || !owner.IsOverflowEnabled) return null;
        if (owner.Width > 0) constraint = new Size(Math.Min(constraint.Width, owner.Width), constraint.Height);
        _fittingOverflow = true;
        using var update = DrawingUpdates.Begin(owner);
        try
        {
            var items = _overflowSource.Where(item => !item.IsDisposed && item.IsVisible).ToArray();
            double total = 0, height = 0;
            foreach (var item in items)
            {
                if (!_naturalWidths.ContainsKey(item) || ReferenceEquals(item.VisualParent, this))
                {
                    // Closed popup rows cannot obtain scene text metrics. Measure a dirty row in the strip's scene scope.
                    if (!ReferenceEquals(item.VisualParent, this))
                    {
                        if (_overflowRows is not null) _overflowRows.PresentItems(_overflowRows.Children.Where(child => !ReferenceEquals(child, item)).ToArray());
                        _presentation.PresentItems(Children.Concat(new[] { item }).ToArray());
                    }
                    if (item is DrawingMenuItem menuItem) menuItem.SetInOverflow(false);
                    item.Measure(double.PositiveInfinity, constraint.Height); _naturalWidths[item] = item.DesiredSize.Width;
                }
                total += _naturalWidths[item]; height = Math.Max(height, item.DesiredSize.Height);
            }
            total += Math.Max(0, items.Length - 1) * Spacing;
            var needed = total > constraint.Width;
            if (needed) { EnsureOverflowParts(); if (_more is not null && _more.VisualParent is null) _presentation.PresentItems(Children.Concat(new[] { _more }).ToArray()); _more?.Measure(double.PositiveInfinity, constraint.Height); }
            var trigger = needed && _more is not null ? _more.DesiredSize.Width : 0;
            var budget = Math.Max(0, constraint.Width - trigger - (needed ? Spacing : 0));
            var inline = new List<IDrawingElement>(); var overflow = new List<IDrawingElement>(); double used = 0;
            foreach (var item in items)
            {
                var width = _naturalWidths[item] + (inline.Count > 0 ? Spacing : 0);
                if (!needed || overflow.Count == 0 && used + width <= budget) { inline.Add(item); used += width; }
                else overflow.Add(item);
            }
            var changed = !_overflowItems.SequenceEqual(overflow);
            if (changed)
            {
                // Withdraw only nodes crossing the partition. Retained rows keep focus and popup lifetime.
                _overflowRows?.PresentItems(_overflowItems.Where(item => overflow.Contains(item) && !item.IsDisposed).ToArray());
                _presentation.PresentItems(Children.Where(item => inline.Contains(item) || ReferenceEquals(item, _more)).ToArray());
            }
            foreach (var item in items.OfType<DrawingMenuItem>()) item.SetInOverflow(overflow.Contains(item));
            _overflowItems = overflow;
            if (_more is not null && overflow.Count > 0)
            {
                inline.Add(_more);
                _more.SetNavigationState(false, overflow.OfType<DrawingMenuItem>().Any(item => item.IsNavigationSelected || item.HasSelectedDescendant), DrawingMenuMode.Horizontal);
            }
            _presentation.PresentItems(inline);
            if (overflow.Count > 0) _overflowRows?.PresentItems(overflow);
            else if (owner.IsOverflowOpen) owner.IsOverflowOpen = false;
            foreach (var item in inline) { item.Measure(double.PositiveInfinity, constraint.Height); height = Math.Max(height, item.DesiredSize.Height); }
            return new Size(Math.Min(constraint.Width, used + (overflow.Count > 0 ? trigger + (used > 0 ? Spacing : 0) : 0)), Math.Min(constraint.Height, height));
        }
        finally { _fittingOverflow = false; }
    }
    private bool ArrangeOverflow(Size size)
    {
        if (FitOverflow(size) is null) return false;
        double x = 0;
        foreach (var child in Children.ToArray())
        {
            if (!child.IsVisible || child.IsDisposed) continue;
            var width = Math.Min(child.DesiredSize.Width, Math.Max(0, size.Width - x));
            child.Arrange(new Rect(x, 0, width, size.Height)); x += width + Spacing;
        }
        SynchronizeOverflowOpen(); return true;
    }
    private void DisposeOverflowParts()
    {
        CancelOverflowHoverClose();
        if (_overflowOwner is not null) _overflowOwner.PropertyChanged -= OverflowOwnerChanged;
        ReleaseOverflowRows();
        if (_overflowPopup is not null) { _overflowPopup.Closed -= OverflowClosed; _more?.LogicalOnlyChildren.Remove(_overflowPopup); _overflowPopup.Dispose(); _overflowPopup = null; }
        _overflowRows?.Dispose(); _overflowRows = null;
        if (_more is not null) { _overflowOwner?.LogicalOnlyChildren.Remove(_more); _more.Dispose(); _more = null; }
        _overflowOwner = null;
    }
    private void DisposeOverflow()
    {
        foreach (var item in _overflowSource.OfType<DrawingMenuItem>()) { item.PropertyChanged -= OverflowItemChanged; if (_overflowOwner is not null) item.SetInOverflow(false); }
        _overflowSource = Array.Empty<IDrawingElement>(); _naturalWidths.Clear(); DisposeOverflowParts();
    }
    private void CancelOverflowHoverClose() { var close = _overflowHoverClose; _overflowHoverClose = null; close?.Dispose(); }
    private void ScheduleOverflowHoverClose()
    {
        CancelOverflowHoverClose();
        if (_more is not { } more || _overflowOwner is not { SubMenuTrigger: DrawingMenuOpenTrigger.Hover } || VisualRoot is not IDrawingFrameClock clock) return;
        double elapsed = 0;
        _overflowHoverClose = clock.SubscribeFrames(more, delta =>
        {
            elapsed += Math.Max(0, delta.TotalSeconds); if (elapsed < .1) return true; _overflowHoverClose = null;
            if (!more.OwnsMenuFocus && !_overflowItems.OfType<DrawingMenuItem>().Any(item => item.OwnsMenuFocus) &&
                VisualRoot is IDrawingPointerPresence mouse && !mouse.IsMouseOver(more) && (_overflowPopup is null || !mouse.IsMouseOver(_overflowPopup)) && !_overflowItems.OfType<DrawingMenuItem>().Any(item => item.ContainsMouse(mouse)))
                if (_overflowOwner is { IsDisposed: false } owner) owner.IsOverflowOpen = false;
            return false;
        });
    }
    private sealed class OverflowPopup : DrawingPopup
    {
        public override Type StyleKey => typeof(DrawingPopup);
        internal bool FocusOnOpen { get; set; } = true;
        public override bool TakesFocusOnOpen => FocusOnOpen;
    }
    private sealed class OverflowHeader : DrawingMenuItem
    {
        private readonly DrawingMenuPresenter presenter;
        internal OverflowHeader(DrawingMenuPresenter owner)
        {
            presenter = owner;
            PointerEntered += (_, e) =>
            {
                if (e.Device != PointerDeviceType.Mouse) return;
                presenter.CancelOverflowHoverClose();
                if (presenter._overflowOwner is not { SubMenuTrigger: DrawingMenuOpenTrigger.Hover } menu) return;
                presenter._openingOverflowOnHover = true;
                try { menu.IsOverflowOpen = true; }
                finally { presenter._openingOverflowOnHover = false; }
            };
            PointerExited += (_, e) => { if (e.Device == PointerDeviceType.Mouse) presenter.ScheduleOverflowHoverClose(); };
        }
        public override Type StyleKey => typeof(DrawingMenuItem);
        public override void OnClick(ClickEventArgs? e = null)
        { if (IsInputEnabled && presenter._overflowOwner is { } owner) owner.IsOverflowOpen = owner.SubMenuTrigger == DrawingMenuOpenTrigger.Hover && e is { IsKeyboardOriginated: false } || !owner.IsOverflowOpen; }
        internal override void NavigateMenu(KeyEventArgs e, Key action)
        {
            if (!e.Handled && !e.IsComposing && action is MicroSugar.Mxui.Input.Key.Down or MicroSugar.Mxui.Input.Key.Up && presenter._overflowOwner is { } owner)
            {
                presenter.CancelOverflowHoverClose();
                owner.IsOverflowOpen = true;
                var items = presenter._overflowItems.OfType<DrawingMenuItem>().Where(item => item.IsInputEnabled && !item.IsGroupHeader).ToArray();
                (action == MicroSugar.Mxui.Input.Key.Up ? items.LastOrDefault() : items.FirstOrDefault())?.Focus(); e.Handled = true; return;
            }
            base.NavigateMenu(e, action);
        }
    }
}
