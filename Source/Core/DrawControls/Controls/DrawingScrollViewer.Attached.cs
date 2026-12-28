using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard attached ScrollViewer settings (ScrollViewer.HorizontalScrollBarVisibility="Disabled" on a ListBox, ...):
// a ScrollViewer inside a control template takes each setting from the nearest templated parent that sets it, at
// template priority (so a value set directly on the viewer still wins), and follows later changes.
public partial class DrawingScrollViewer
{
    private static readonly object s_ownerSettings = new();
    // Built on first use: field initializers in other partial files may not have run yet.
    private static BindableProperty[]? s_ownerSettingPropertiesCache;
    private static BindableProperty[] s_ownerSettingProperties =>
        s_ownerSettingPropertiesCache ??= new BindableProperty[] { VerticalScrollBarVisibilityProperty, HorizontalScrollBarVisibilityProperty, AutoHideScrollBarsProperty,
            HorizontalSnapPointsTypeProperty, VerticalSnapPointsTypeProperty, HorizontalSnapPointsAlignmentProperty, VerticalSnapPointsAlignmentProperty,
            IsScrollChainingEnabledProperty, IsInertiaEnabledProperty, BringIntoViewOnFocusChangeProperty, IsDeferredScrollingEnabledProperty };

    /// <summary>Focus moving to a descendant scrolls it into this viewer (default true).</summary>
    public static readonly BindableProperty<DrawingElement, bool> BringIntoViewOnFocusChangeProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingScrollViewer), nameof(BringIntoViewOnFocusChange), true,
            propertyChanged: static (element, _, _) => OwnerSettingChanged(element));
    /// <summary>While a scroll bar thumb is dragged, the content moves only when the drag ends (default false).</summary>
    public static readonly BindableProperty<DrawingElement, bool> IsDeferredScrollingEnabledProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingScrollViewer), nameof(IsDeferredScrollingEnabled), false,
            propertyChanged: static (element, _, _) => OwnerSettingChanged(element));
    public bool BringIntoViewOnFocusChange { get => GetValue(BringIntoViewOnFocusChangeProperty); set => SetValue(BringIntoViewOnFocusChangeProperty, value); }
    public bool IsDeferredScrollingEnabled { get => GetValue(IsDeferredScrollingEnabledProperty); set => SetValue(IsDeferredScrollingEnabledProperty, value); }

    public static SnapPointsType GetHorizontalSnapPointsType(DrawingElement element) => element.GetValue(HorizontalSnapPointsTypeProperty);
    public static void SetHorizontalSnapPointsType(DrawingElement element, SnapPointsType value) => element.SetValue(HorizontalSnapPointsTypeProperty, value);
    public static SnapPointsType GetVerticalSnapPointsType(DrawingElement element) => element.GetValue(VerticalSnapPointsTypeProperty);
    public static void SetVerticalSnapPointsType(DrawingElement element, SnapPointsType value) => element.SetValue(VerticalSnapPointsTypeProperty, value);
    public static SnapPointsAlignment GetHorizontalSnapPointsAlignment(DrawingElement element) => element.GetValue(HorizontalSnapPointsAlignmentProperty);
    public static void SetHorizontalSnapPointsAlignment(DrawingElement element, SnapPointsAlignment value) => element.SetValue(HorizontalSnapPointsAlignmentProperty, value);
    public static SnapPointsAlignment GetVerticalSnapPointsAlignment(DrawingElement element) => element.GetValue(VerticalSnapPointsAlignmentProperty);
    public static void SetVerticalSnapPointsAlignment(DrawingElement element, SnapPointsAlignment value) => element.SetValue(VerticalSnapPointsAlignmentProperty, value);
    public static bool GetIsScrollChainingEnabled(DrawingElement element) => element.GetValue(IsScrollChainingEnabledProperty);
    public static void SetIsScrollChainingEnabled(DrawingElement element, bool value) => element.SetValue(IsScrollChainingEnabledProperty, value);
    public static bool GetIsInertiaEnabled(DrawingElement element) => element.GetValue(IsInertiaEnabledProperty);
    public static void SetIsInertiaEnabled(DrawingElement element, bool value) => element.SetValue(IsInertiaEnabledProperty, value);
    public static bool GetBringIntoViewOnFocusChange(DrawingElement element) => element.GetValue(BringIntoViewOnFocusChangeProperty);
    public static void SetBringIntoViewOnFocusChange(DrawingElement element, bool value) => element.SetValue(BringIntoViewOnFocusChangeProperty, value);
    public static bool GetIsDeferredScrollingEnabled(DrawingElement element) => element.GetValue(IsDeferredScrollingEnabledProperty);
    public static void SetIsDeferredScrollingEnabled(DrawingElement element, bool value) => element.SetValue(IsDeferredScrollingEnabledProperty, value);

    // Settings the viewer reads on demand: on a control they reach the viewers its template generated.
    private static void OwnerSettingChanged(DrawingElement element)
    {
        if (element is DrawingScrollViewer) return;
        foreach (var generated in DrawingTemplatedControl.EnumerateGeneratedTree(element))
            if (generated is DrawingScrollViewer templated) templated.ApplyOwnerScrollSettings();
    }

    public static ScrollBarVisibility GetVerticalScrollBarVisibility(DrawingElement element) => element.GetValue(VerticalScrollBarVisibilityProperty);
    public static void SetVerticalScrollBarVisibility(DrawingElement element, ScrollBarVisibility value) => element.SetValue(VerticalScrollBarVisibilityProperty, value);
    public static ScrollBarVisibility GetHorizontalScrollBarVisibility(DrawingElement element) => element.GetValue(HorizontalScrollBarVisibilityProperty);
    public static void SetHorizontalScrollBarVisibility(DrawingElement element, ScrollBarVisibility value) => element.SetValue(HorizontalScrollBarVisibilityProperty, value);
    public static bool GetAutoHideScrollBars(DrawingElement element) => element.GetValue(AutoHideScrollBarsProperty);
    public static void SetAutoHideScrollBars(DrawingElement element, bool value) => element.SetValue(AutoHideScrollBarsProperty, value);

    private static void ScrollSettingChanged(DrawingElement element, bool policy)
    {
        if (element is DrawingScrollViewer viewer)
        {
            if (policy) viewer.ScrollBarPolicyChanged(); else viewer.SynchronizeScrollBars();
            return;
        }
        // A control's setting reaches the viewers generated by its template (and nested templates).
        foreach (var generated in DrawingTemplatedControl.EnumerateGeneratedTree(element))
            if (generated is DrawingScrollViewer templated) templated.ApplyOwnerScrollSettings();
    }

    public override void OnAncestryChanged() { base.OnAncestryChanged(); ApplyOwnerScrollSettings(); }

    /// <summary>Takes each attached setting from the nearest template owner that sets it.</summary>
    internal void ApplyOwnerScrollSettings()
    {
        if (IsDisposed) return;
        foreach (var property in s_ownerSettingProperties)
        {
            object? value = null; var found = false;
            for (IDrawingElement? owner = DrawingTree.GetTemplateOwner(this); owner is not null; owner = DrawingTree.GetTemplateOwner(owner))
                if (owner is DrawingElement element && element is not DrawingScrollViewer && element.GetValueSource(property) != ValueSource.Default)
                { value = element.GetValue(property); found = true; break; }
            if (found) SetValueFromProvider(property, value, BindableValuePriority.Template, s_ownerSettings);
            else ClearValueFromProvider(property, s_ownerSettings);
        }
    }
}
