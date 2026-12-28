using System.Collections.Specialized;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingCalendar
{
    public static readonly BindableProperty<DrawingCalendar, CalendarSelectionMode> SelectionModeProperty =
        BindableProperty<DrawingCalendar, CalendarSelectionMode>.Create(nameof(SelectionMode), CalendarSelectionMode.SingleDate,
            validateValue: static (_, value) => value is >= CalendarSelectionMode.None and <= CalendarSelectionMode.MultipleRange,
            propertyChanged: static (calendar, _, _) => calendar.NormalizeSelection());
    public static readonly BindableProperty<DrawingCalendar, CalendarMode> DisplayModeProperty =
        BindableProperty<DrawingCalendar, CalendarMode>.Create(nameof(DisplayMode), CalendarMode.Month,
            validateValue: static (_, value) => value is >= CalendarMode.Month and <= CalendarMode.Decade,
            propertyChanged: static (calendar, old, now) => { calendar.Refresh(); calendar.DisplayModeChanged?.Invoke(calendar, new CalendarModeChangedEventArgs(old, now)); }, defaultBindingMode: BindingMode.TwoWay);
    public CalendarSelectionMode SelectionMode { get => GetValue(SelectionModeProperty); set => SetValue(SelectionModeProperty, value); }
    public CalendarMode DisplayMode { get => GetValue(DisplayModeProperty); set => SetValue(DisplayModeProperty, value); }
    public DateCollection SelectedDates { get; }
    public event EventHandler? SelectedDatesChanged;
    private bool _synchronizingDates;
    private DateTime? _rangeAnchor;
    internal event EventHandler? RangeCommitted;
    internal void ResetRangeGesture() { _rangeAnchor = null; _tapRangeArmed = false; }
    private void ValidateSelectedDates(IReadOnlyList<DateTime> dates)
    {
        if (dates.Count > 100000 || SelectionMode == CalendarSelectionMode.None && dates.Count > 0 || SelectionMode == CalendarSelectionMode.SingleDate && dates.Count > 1)
            throw new ArgumentException("Selected dates do not satisfy the calendar selection mode or limit.");
        if (SelectionMode == CalendarSelectionMode.SingleRange)
            for (var index = 1; index < dates.Count; index++)
                if ((dates[index] - dates[index - 1]).TotalDays != 1) throw new ArgumentException("SingleRange requires one contiguous date interval.");
    }
    private void SetDates(IEnumerable<DateTime> dates)
    { if (SelectedDates is not null) SelectedDates.Replace(dates); }
    private void DatesChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        if (_synchronizingDates || IsDisposed) return;
        using var update = BeginRefreshUpdate();
        _synchronizingDates = true;
        try
        {
            if (SelectionMode == CalendarSelectionMode.SingleDate && SelectedDates.Count > 1)
                SetDates(new[] { SelectedDates[SelectedDates.Count - 1] });
            SelectedDate = SelectedDates.Count == 0 ? null : SelectedDates[0];
        }
        finally { _synchronizingDates = false; }
        if (!IsDisposed) { Refresh(); if (!IsDisposed) SelectedDatesChanged?.Invoke(this, EventArgs.Empty); }
    }
    private void NormalizeSelection()
    {
        _rangeAnchor = null;
        if (SelectedDates is null) return;
        if (SelectionMode == CalendarSelectionMode.None) { SetDates(Array.Empty<DateTime>()); if (!IsDisposed) SelectedDate = null; }
        else if (SelectionMode is CalendarSelectionMode.SingleDate or CalendarSelectionMode.SingleRange && SelectedDates.Count > 0)
            SetDates(new[] { SelectedDates[0] });
        Refresh();
    }
    public bool SelectRange(DateTime start, DateTime end, bool add = false)
    {
        if (IsDisposed || !IsInputEnabled || SelectionMode is not (CalendarSelectionMode.SingleRange or CalendarSelectionMode.MultipleRange)) return false;
        start = start.Date; end = end.Date; if (end < start) (start, end) = (end, start);
        var count = (int)((end - start).TotalDays) + 1;
        if (count > 100000) return false; // Bounded public operation, never a multi-million-day allocation.
        var dates = new List<DateTime>(count);
        for (var index = 0; index < count; index++) { var date = start.AddDays(index); if (!CanSelect(date)) return false; dates.Add(date); }
        using var update = BeginRefreshUpdate();
        if (add && SelectionMode == CalendarSelectionMode.MultipleRange) dates.AddRange(SelectedDates);
        SetDates(dates); if (!IsDisposed) DisplayDate = end;
        return !IsDisposed;
    }
    internal bool IsDateSelected(DateTime date) => SelectionUnit == DrawingDatePickerKind.Week && SelectedDate is { } selected
        ? date.Date.AddDays(-((int)date.DayOfWeek - (int)FirstDayOfWeek + 7) % 7) == selected.AddDays(-((int)selected.DayOfWeek - (int)FirstDayOfWeek + 7) % 7)
        : SelectedDates.Contains(date.Date);
    internal bool SelectDateGesture(DateTime date, bool extend) =>
        SelectDateGesture(date, extend ? ModifierKeys.Shift : ModifierKeys.None);
    internal bool SelectDateGesture(DateTime date, ModifierKeys modifiers)
    {
        var extend = (modifiers & ModifierKeys.Shift) != 0;
        var ranges = SelectionMode is CalendarSelectionMode.SingleRange or CalendarSelectionMode.MultipleRange;
        // Shift-extend, or (AllowTapRangeSelection) the second plain tap after an anchor tap, selects the range.
        var range = ranges && _rangeAnchor is { } start && (extend || AllowTapRangeSelection && _tapRangeArmed && date.Date != start);
        var action = RequestDate(date, modifiers, !range ? DrawingSelectionAction.Replace :
            SelectionMode == CalendarSelectionMode.MultipleRange ? DrawingSelectionAction.AppendRange : DrawingSelectionAction.Extend);
        if (action is null) return false;
        if (_rangeAnchor is { } anchor && action is DrawingSelectionAction.Extend or DrawingSelectionAction.AppendRange)
        {
            _tapRangeArmed = false;
            var accepted = SelectRange(anchor, date, action == DrawingSelectionAction.AppendRange);
            if (accepted && !IsDisposed) RangeCommitted?.Invoke(this, EventArgs.Empty);
            return accepted && !IsDisposed;
        }
        _rangeAnchor = date.Date; _tapRangeArmed = ranges && AllowTapRangeSelection;
        return SelectDate(date);
    }
    internal void SelectPeriod(DateTime date)
    {
        if (!IsInputEnabled) return;
        if (SelectionUnit == DrawingDatePickerKind.Year && DisplayMode == CalendarMode.Decade || SelectionUnit is DrawingDatePickerKind.Month or DrawingDatePickerKind.Quarter && DisplayMode == CalendarMode.Year)
        {
            var value = Clamp(date); if (!CanSelect(value)) return;
            SelectedDate = value; DisplayDate = value; DateCommitted?.Invoke(this, EventArgs.Empty); return;
        }
        using var update = BeginRefreshUpdate(); DisplayDate = Clamp(date);
        DisplayMode = DisplayMode == CalendarMode.Decade ? CalendarMode.Year : CalendarMode.Month;
    }
    private void HandlePeriodKey(KeyEventArgs key)
    {
        if (SelectionKeyBindings.ActionKey(key) == Key.Escape) { DisplayMode = CalendarMode.Month; key.Handled = true; return; }
        if (SelectionKeyBindings.ActionKey(key) == Key.Enter) { SelectPeriod(DisplayDate); key.Handled = true; return; }
        var step = DrawingFlowLayout.LogicalKey(this, SelectionKeyBindings.ActionKey(key)) switch { Key.Left => -1, Key.Right => 1, Key.Up => -3, Key.Down => 3, Key.PageUp => -12, Key.PageDown => 12, _ => 0 };
        if (step == 0) return;
        try { DisplayDate = Clamp(DisplayMode == CalendarMode.Year ? DisplayDate.AddMonths(step) : DisplayDate.AddYears(step)); }
        catch (ArgumentOutOfRangeException) { }
        key.Handled = true;
    }
}
