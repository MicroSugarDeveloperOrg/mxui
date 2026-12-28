using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard NumericUpDown affordances any theme can present: content beside the number (InnerLeftContent /
/// InnerRightContent) and whether the increase/decrease buttons are offered (ShowButtonSpinner). The buttons'
/// behavior is the existing PART_IncreaseButton / PART_DecreaseButton wiring; IsButtonSpinnerVisible is the derived
/// state a template binds (offered, enabled and editable). How the buttons appear (e.g. on hover) is the theme's.
/// </summary>
public partial class DrawingNumericUpDown
{
    public static readonly BindableProperty<DrawingNumericUpDown, object?> InnerLeftContentProperty =
        BindableProperty<DrawingNumericUpDown, object?>.Create(nameof(InnerLeftContent), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingNumericUpDown, object?> InnerRightContentProperty =
        BindableProperty<DrawingNumericUpDown, object?>.Create(nameof(InnerRightContent), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingNumericUpDown, bool> ShowButtonSpinnerProperty =
        BindableProperty<DrawingNumericUpDown, bool>.Create(nameof(ShowButtonSpinner), true, propertyChanged: static (n, _, _) => n.UpdateParts());
    private static readonly BindablePropertyKey<DrawingNumericUpDown, bool> IsButtonSpinnerVisibleKey =
        BindableProperty<DrawingNumericUpDown, bool>.CreateReadOnly(nameof(IsButtonSpinnerVisible), true);
    public static readonly BindableProperty<DrawingNumericUpDown, bool> IsButtonSpinnerVisibleProperty = IsButtonSpinnerVisibleKey.BindableProperty;

    /// <summary>Content before the number (a prefix label or icon).</summary>
    public object? InnerLeftContent { get => GetValue(InnerLeftContentProperty); set => SetValue(InnerLeftContentProperty, value); }
    /// <summary>Content after the number (a suffix label or unit).</summary>
    public object? InnerRightContent { get => GetValue(InnerRightContentProperty); set => SetValue(InnerRightContentProperty, value); }
    /// <summary>Offer the increase/decrease buttons (default true).</summary>
    public bool ShowButtonSpinner { get => GetValue(ShowButtonSpinnerProperty); set => SetValue(ShowButtonSpinnerProperty, value); }
    /// <summary>ShowButtonSpinner, enabled and not read-only.</summary>
    public bool IsButtonSpinnerVisible => GetValue(IsButtonSpinnerVisibleProperty);

    private void UpdateSpinnerVisibility()
    {
        var visible = ShowButtonSpinner && IsInputEnabled && !IsReadOnly;
        if (visible != IsButtonSpinnerVisible) SetValue(IsButtonSpinnerVisibleKey, visible);
    }
}
