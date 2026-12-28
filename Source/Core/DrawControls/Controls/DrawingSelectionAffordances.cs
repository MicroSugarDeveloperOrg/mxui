using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Selector affordances any theme can present. The clear actions already exist (ClearCommand / CanClear); these add the
/// switches and the derived state a template binds. Defaults keep the previous behavior of each control.
/// </summary>
public partial class DrawingComboBox
{
    public static readonly BindableProperty<DrawingComboBox, object?> InnerLeftContentProperty =
        BindableProperty<DrawingComboBox, object?>.Create(nameof(InnerLeftContent), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingComboBox, object?> InnerRightContentProperty =
        BindableProperty<DrawingComboBox, object?>.Create(nameof(InnerRightContent), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingComboBox, bool> AllowClearProperty =
        BindableProperty<DrawingComboBox, bool>.Create(nameof(AllowClear), false, propertyChanged: static (c, _, _) => c.RefreshAffordances());
    public static readonly BindableProperty<DrawingComboBox, bool> IsLoadingProperty =
        BindableProperty<DrawingComboBox, bool>.Create(nameof(IsLoading), false, propertyChanged: static (c, _, _) => c.RefreshAffordances());
    private static readonly BindablePropertyKey<DrawingComboBox, bool> IsClearButtonVisibleKey =
        BindableProperty<DrawingComboBox, bool>.CreateReadOnly(nameof(IsClearButtonVisible), false);
    private static readonly BindablePropertyKey<DrawingComboBox, bool> IsBusyKey =
        BindableProperty<DrawingComboBox, bool>.CreateReadOnly(nameof(IsBusy), false);
    public static readonly BindableProperty<DrawingComboBox, bool> IsClearButtonVisibleProperty = IsClearButtonVisibleKey.BindableProperty;
    public static readonly BindableProperty<DrawingComboBox, bool> IsBusyProperty = IsBusyKey.BindableProperty;

    /// <summary>Content before the selection box (a prefix label or icon).</summary>
    public object? InnerLeftContent { get => GetValue(InnerLeftContentProperty); set => SetValue(InnerLeftContentProperty, value); }
    /// <summary>Content after the selection box.</summary>
    public object? InnerRightContent { get => GetValue(InnerRightContentProperty); set => SetValue(InnerRightContentProperty, value); }
    /// <summary>Offer a clear button while there is a selection or text to clear.</summary>
    public bool AllowClear { get => GetValue(AllowClearProperty); set => SetValue(AllowClearProperty, value); }
    /// <summary>The application is loading the options (shown as busy by the theme).</summary>
    public bool IsLoading { get => GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }
    /// <summary>AllowClear and CanClear.</summary>
    public bool IsClearButtonVisible => GetValue(IsClearButtonVisibleProperty);
    /// <summary>IsLoading or an asynchronous search is running.</summary>
    public bool IsBusy => GetValue(IsBusyProperty);

    private void RefreshAffordances()
    {
        if (IsDisposed) return;
        var clear = AllowClear && CanClear; if (clear != IsClearButtonVisible) SetValue(IsClearButtonVisibleKey, clear);
        var busy = IsLoading || IsSearching; if (busy != IsBusy) SetValue(IsBusyKey, busy);
    }
}

public abstract partial class DrawingPickerBase
{
    public static readonly BindableProperty<DrawingPickerBase, object?> InnerLeftContentProperty =
        BindableProperty<DrawingPickerBase, object?>.Create(nameof(InnerLeftContent), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingPickerBase, object?> InnerRightContentProperty =
        BindableProperty<DrawingPickerBase, object?>.Create(nameof(InnerRightContent), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingPickerBase, bool> AllowClearProperty =
        BindableProperty<DrawingPickerBase, bool>.Create(nameof(AllowClear), true, propertyChanged: static (p, _, _) => p.RefreshAffordances());
    private static readonly BindablePropertyKey<DrawingPickerBase, bool> IsClearButtonVisibleKey =
        BindableProperty<DrawingPickerBase, bool>.CreateReadOnly(nameof(IsClearButtonVisible), false);
    public static readonly BindableProperty<DrawingPickerBase, bool> IsClearButtonVisibleProperty = IsClearButtonVisibleKey.BindableProperty;

    /// <summary>Content before the text (a prefix label or icon).</summary>
    public object? InnerLeftContent { get => GetValue(InnerLeftContentProperty); set => SetValue(InnerLeftContentProperty, value); }
    /// <summary>Content after the text.</summary>
    public object? InnerRightContent { get => GetValue(InnerRightContentProperty); set => SetValue(InnerRightContentProperty, value); }
    /// <summary>Offer a clear button while there is a value to clear (default true).</summary>
    public bool AllowClear { get => GetValue(AllowClearProperty); set => SetValue(AllowClearProperty, value); }
    /// <summary>AllowClear and CanClear.</summary>
    public bool IsClearButtonVisible => GetValue(IsClearButtonVisibleProperty);

    private void RefreshAffordances()
    {
        if (IsDisposed) return;
        var clear = AllowClear && CanClear; if (clear != IsClearButtonVisible) SetValue(IsClearButtonVisibleKey, clear);
    }
}

public partial class DrawingMultiSelect
{
    public static readonly BindableProperty<DrawingMultiSelect, bool> AllowClearProperty =
        BindableProperty<DrawingMultiSelect, bool>.Create(nameof(AllowClear), true, propertyChanged: static (m, _, _) => m.RefreshAffordances());
    private static readonly BindablePropertyKey<DrawingMultiSelect, bool> IsClearButtonVisibleKey =
        BindableProperty<DrawingMultiSelect, bool>.CreateReadOnly(nameof(IsClearButtonVisible), false);
    public static readonly BindableProperty<DrawingMultiSelect, bool> IsClearButtonVisibleProperty = IsClearButtonVisibleKey.BindableProperty;

    /// <summary>Offer a clear button while there is a selection (default true).</summary>
    public bool AllowClear { get => GetValue(AllowClearProperty); set => SetValue(AllowClearProperty, value); }
    /// <summary>AllowClear and CanClear.</summary>
    public bool IsClearButtonVisible => GetValue(IsClearButtonVisibleProperty);

    private void RefreshAffordances()
    {
        if (IsDisposed) return;
        var clear = AllowClear && CanClear; if (clear != IsClearButtonVisible) SetValue(IsClearButtonVisibleKey, clear);
    }
}
