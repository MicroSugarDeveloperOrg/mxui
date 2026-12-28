using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// The footer a calendar shows inside a date picker's drop-down: PART_TodayButton runs the picker's TodayCommand and
/// PART_ConfirmButton its ConfirmCommand. Templates bind IsPickerFooterVisible (the calendar belongs to a date picker)
/// and IsConfirmButtonVisible (the picker needs confirmation); the wiring is the calendar's, not the theme's.
/// </summary>
[DrawingTemplatePart("PART_TodayButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_ConfirmButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingCalendar
{
    private static readonly BindablePropertyKey<DrawingCalendar, bool> IsPickerFooterVisibleKey =
        BindableProperty<DrawingCalendar, bool>.CreateReadOnly(nameof(IsPickerFooterVisible), false);
    private static readonly BindablePropertyKey<DrawingCalendar, bool> IsConfirmButtonVisibleKey =
        BindableProperty<DrawingCalendar, bool>.CreateReadOnly(nameof(IsConfirmButtonVisible), false);
    public static readonly BindableProperty<DrawingCalendar, bool> IsPickerFooterVisibleProperty = IsPickerFooterVisibleKey.BindableProperty;
    public static readonly BindableProperty<DrawingCalendar, bool> IsConfirmButtonVisibleProperty = IsConfirmButtonVisibleKey.BindableProperty;
    /// <summary>The calendar is a date picker's drop-down calendar.</summary>
    public bool IsPickerFooterVisible => GetValue(IsPickerFooterVisibleProperty);
    /// <summary>The owning date picker needs an explicit confirmation (NeedConfirm).</summary>
    public bool IsConfirmButtonVisible => GetValue(IsConfirmButtonVisibleProperty);

    private DrawingDatePicker? _footerOwner;
    private DrawingButton? _todayButton, _confirmButton;

    internal void SetFooterOwner(DrawingDatePicker? owner) { _footerOwner = owner; RefreshFooter(); }

    internal void RefreshFooter()
    {
        if (IsDisposed) return;
        var owner = _footerOwner is { IsDisposed: false } live ? live : null;
        if (IsPickerFooterVisible != (owner is not null)) SetValue(IsPickerFooterVisibleKey, owner is not null);
        var confirm = owner?.NeedConfirm == true;
        if (IsConfirmButtonVisible != confirm) SetValue(IsConfirmButtonVisibleKey, confirm);
        if (_todayButton is not null) _todayButton.Command = owner?.TodayCommand;
        if (_confirmButton is not null) _confirmButton.Command = owner?.ConfirmCommand;
    }

    private void AttachFooterParts(DrawingTemplateAppliedEventArgs e)
    {
        _todayButton = e.NameScope.Find<DrawingButton>("PART_TodayButton");
        _confirmButton = e.NameScope.Find<DrawingButton>("PART_ConfirmButton");
        RefreshFooter();
    }

    private void DetachFooterParts()
    {
        if (_todayButton is { IsDisposed: false } today) today.Command = null;
        if (_confirmButton is { IsDisposed: false } confirm) confirm.Command = null;
        _todayButton = _confirmButton = null;
    }
}
