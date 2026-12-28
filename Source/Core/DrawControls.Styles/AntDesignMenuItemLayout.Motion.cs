using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

public sealed partial class AntDesignMenuItemLayout
{
    private readonly object _collapseAppearance = new();
    private AntDesignMenuPresenter? _collapsePresenter;
    private double _expandedWidth;
    private bool IsCollapseSlot => Owner is { IsTopLevel: true, NavigationMenu: { Mode: DrawingMenuMode.Inline } };
    public double CollapseProgress => IsCollapseSlot ? _collapsePresenter?.CollapseProgress ?? (Collapsed ? 1 : 0) : 0;
    public bool IsCollapseAnimating => IsCollapseSlot && _collapsePresenter?.IsCollapseAnimating == true;

    private void ConnectCollapse()
    {
        AntDesignMenuPresenter? presenter = null;
        if (!_unloaded && !IsDisposed && VisualRoot is not null)
            for (var node = VisualParent; node is not null; node = node.VisualParent)
                if (node is AntDesignMenuPresenter found) { presenter = found; break; }
        if (ReferenceEquals(presenter, _collapsePresenter)) return;
        DisconnectCollapse(); _collapsePresenter = presenter;
        if (presenter is not null) presenter.CollapseChanged += CollapseFrame;
        InvalidateMeasure();
    }
    private void DisconnectCollapse()
    {
        if (_collapsePresenter is not null) _collapsePresenter.CollapseChanged -= CollapseFrame;
        _collapsePresenter = null; ClearCollapseAppearance();
    }
    private void CollapseFrame() { if (!IsDisposed) { if (!IsCollapseAnimating) ClearCollapseAppearance(); InvalidateMeasure(); } }
    private void ApplyCollapseAppearance()
    {
        for (var i = 0; i < Children.Count; i++)
        {
            if (Children[i] is not DrawingElement { IsDisposed: false } child) continue;
            if (!IsCollapseAnimating) child.ClearValueFromProvider(OpacityProperty, _collapseAppearance);
            else child.SetValueFromProvider(OpacityProperty,
                i == 1 ? Owner?.Icon is null ? CollapseProgress : 1d : 1 - CollapseProgress,
                BindableValuePriority.ThemeTrigger, _collapseAppearance);
        }
    }
    private void ClearCollapseAppearance()
    { foreach (var child in Children.OfType<DrawingElement>()) if (!child.IsDisposed) child.ClearValueFromProvider(OpacityProperty, _collapseAppearance); }
}
