using MicroSugar.Mxui.Input;
using System.Globalization;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingDatePicker
{
    public static readonly BindableProperty<DrawingDatePicker, DrawingDatePickerKind> PickerKindProperty = BindableProperty<DrawingDatePicker, DrawingDatePickerKind>.Create(nameof(PickerKind), DrawingDatePickerKind.Date,
        validateValue: static (_, v) => v >= DrawingDatePickerKind.Date && v <= DrawingDatePickerKind.Year, propertyChanged: static (p, _, _) => { p.RefreshText(); p.SyncCalendar(); });
    public static readonly BindableProperty<DrawingDatePicker, bool> NeedConfirmProperty = BindableProperty<DrawingDatePicker, bool>.Create(nameof(NeedConfirm), false, propertyChanged: static (p, _, _) => p.RefreshAdditionalPickerCommands());
    public static readonly BindableProperty<DrawingDatePicker, DateTime?> PendingDateProperty = BindableProperty<DrawingDatePicker, DateTime?>.Create(nameof(PendingDate), null, defaultBindingMode: BindingMode.TwoWay,
        propertyChanged: static (p, _, _) => p.PendingDateChanged());
    public static readonly BindableProperty<DrawingDatePicker, Func<DateTime, bool>?> DisabledDateProperty = BindableProperty<DrawingDatePicker, Func<DateTime, bool>?>.Create(nameof(DisabledDate), null, propertyChanged: static (p, _, _) => p.Normalize());
    public DrawingDatePickerKind PickerKind { get => GetValue(PickerKindProperty); set => SetValue(PickerKindProperty, value); }
    public bool NeedConfirm { get => GetValue(NeedConfirmProperty); set => SetValue(NeedConfirmProperty, value); }
    public DateTime? PendingDate { get => GetValue(PendingDateProperty); set => SetValue(PendingDateProperty, value); }
    public Func<DateTime, bool>? DisabledDate { get => GetValue(DisabledDateProperty); set => SetValue(DisabledDateProperty, value); }
    public DrawingCalendar Calendar => _calendar;
    private Command? _confirmDateCommand, _todayDateCommand;
    public ICommand ConfirmCommand => _confirmDateCommand ??= new Command(() => Confirm(), () => IsInputEnabled && !IsReadOnly && IsDropDownOpen && PendingDate is { } value && IsAllowed(value));
    public ICommand TodayCommand => _todayDateCommand ??= new Command(() => { if (IsInputEnabled && !IsReadOnly) _calendar.SelectDate(DateTime.Today); }, () => IsInputEnabled && !IsReadOnly && IsAllowed(DateTime.Today));
    protected override void RefreshAdditionalPickerCommands() { _confirmDateCommand?.RaiseCanExecuteChanged(); _todayDateCommand?.RaiseCanExecuteChanged(); _calendar.RefreshFooter(); }
    private void PendingDateChanged()
    {
        _confirmDateCommand?.RaiseCanExecuteChanged();
        if (_syncing || IsDisposed || !IsDropDownOpen || _calendar.SelectedDate == PendingDate) return;
        _syncing = true;
        try { _calendar.SelectedDate = PendingDate; if (PendingDate is { } date && !IsDisposed) _calendar.DisplayDate = date; }
        finally { _syncing = false; }
    }
    public bool Confirm()
    {
        if (!IsInputEnabled || IsReadOnly || !IsDropDownOpen || PendingDate is not { } value || !IsAllowed(value)) return false;
        SelectedDate = value; if (!IsDisposed) IsDropDownOpen = false; return !IsDisposed;
    }
    private string EffectiveDateFormat => GetValueSource(FormatStringProperty) != ValueSource.Default ? FormatString : SegmentFormat() ?? PickerKind switch { DrawingDatePickerKind.Year => "yyyy", DrawingDatePickerKind.Month => "yyyy-MM", _ => "yyyy-MM-dd" };
    private string FormatDate(DateTime date)
    {
        if (TextConverter is { } converter && converter.Convert(date, typeof(string), null, Culture) is string converted) return converted;
        if (GetValueSource(FormatStringProperty) == ValueSource.Default)
        {
            if (PickerKind == DrawingDatePickerKind.Quarter) return date.Year.ToString("0000", CultureInfo.InvariantCulture) + "-Q" + ((date.Month - 1) / 3 + 1);
            if (PickerKind == DrawingDatePickerKind.Week) { var thursday = date.AddDays(3 - ((int)date.DayOfWeek + 6) % 7); return thursday.Year.ToString("0000", CultureInfo.InvariantCulture) + "-W" + CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(thursday, CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday).ToString("00", CultureInfo.InvariantCulture); }
        }
        return date.ToString(EffectiveDateFormat, Culture);
    }
    private bool TryReadDate(string text, out DateTime date)
    {
        date = default;
        if (TextConverter is { } converter)
        {
            if (converter.ConvertBack(text, typeof(DateTime), null, Culture) is DateTime parsed) { date = parsed; return true; }
            return false;
        }
        if (GetValueSource(FormatStringProperty) == ValueSource.Default && PickerKind is DrawingDatePickerKind.Quarter or DrawingDatePickerKind.Week)
        {
            var quarter = PickerKind == DrawingDatePickerKind.Quarter; var parts = text.Trim().Split('-');
            if (parts.Length != 2 || !int.TryParse(parts[0], out var year) || year is < 1 or > 9999 || parts[1].Length < 2 || parts[1][0] != (quarter ? 'Q' : 'W') || !int.TryParse(parts[1].Substring(1), out var period)) return false;
            if (quarter) { if (period is < 1 or > 4) return false; date = new DateTime(year, period * 3 - 2, 1); return true; }
            if (period is < 1 or > 53) return false;
            try { var jan4 = new DateTime(year, 1, 4); date = jan4.AddDays(-((int)jan4.DayOfWeek + 6) % 7 + (period - 1) * 7); return FormatDate(date) == year.ToString("0000") + "-W" + period.ToString("00"); } catch (ArgumentOutOfRangeException) { return false; }
        }
        return DateTime.TryParseExact(text.Trim(), EffectiveDateFormat, Culture, DateTimeStyles.None, out date);
    }
}
