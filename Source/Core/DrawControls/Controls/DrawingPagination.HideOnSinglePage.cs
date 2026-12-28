using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Hide the pager while there is at most one page (behavior, so it works with any theme).</summary>
public partial class DrawingPagination
{
    public static readonly BindableProperty<DrawingPagination, bool> HideOnSinglePageProperty =
        BindableProperty<DrawingPagination, bool>.Create(nameof(HideOnSinglePage), false, propertyChanged: static (p, _, _) => p.ApplySinglePageVisibility());
    /// <summary>When true the pager is not visible while PageCount is 1 or less; an explicit IsVisible still wins.</summary>
    public bool HideOnSinglePage { get => GetValue(HideOnSinglePageProperty); set => SetValue(HideOnSinglePageProperty, value); }

    private readonly object _singlePageVisibility = new();
    private void ApplySinglePageVisibility()
    {
        if (IsDisposed) return;
        if (HideOnSinglePage && PageCount <= 1) SetValueFromProvider(IsVisibleProperty, false, BindableValuePriority.ThemeTrigger, _singlePageVisibility);
        else ClearValueFromProvider(IsVisibleProperty, _singlePageVisibility);
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == PageCountProperty) ApplySinglePageVisibility();
    }
}
