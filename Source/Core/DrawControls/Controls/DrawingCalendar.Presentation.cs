using System.Globalization;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingCalendar
{
    private DrawingPresenterAttachment? _daysSession;
    private sealed class CalendarPresentationContext(DrawingCalendar owner) : IDrawingCalendarPresentationContext, IDrawingCalendarBlackoutContext, IDrawingCalendarCellPresentationContext, IDrawingCalendarTodayHighlight, ICalendarDateInput, IDisposable
    {
        public bool IsBlackout(DateTime date) => IsActive && _owner!.BlackoutDates.Any(range => range.Contains(date));
        private DrawingCalendar? _owner = owner;
        private CultureInfo? _culture, _readOnlyCulture;
        public bool IsActive => _owner is { IsDisposed: false };
        public DateTime DisplayDate => IsActive ? _owner!.DisplayDate : DateTime.MinValue;
        public DateTime? DisplayDateStart => IsActive ? _owner!.DisplayDateStart : null;
        public DateTime? DisplayDateEnd => IsActive ? _owner!.DisplayDateEnd : null;
        public CalendarMode DisplayMode => IsActive ? _owner!.DisplayMode : CalendarMode.Month;
        public DayOfWeek FirstDayOfWeek => IsActive ? _owner!.FirstDayOfWeek : DayOfWeek.Sunday;
        public bool IsTodayHighlighted => !IsActive || _owner!.IsTodayHighlighted;
        public CultureInfo Culture
        {
            get
            {
                if (!IsActive) return CultureInfo.InvariantCulture;
                var culture = _owner!.Culture;
                if (!ReferenceEquals(_culture, culture)) { _culture = culture; _readOnlyCulture = CultureInfo.ReadOnly((CultureInfo)culture.Clone()); }
                return _readOnlyCulture!;
            }
        }
        public DrawingDatePickerKind SelectionUnit => IsActive ? _owner!.SelectionUnit : DrawingDatePickerKind.Date;
        public IDrawingDataTemplate? CellTemplate => IsActive ? _owner!.CellTemplate : null;
        public IDrawingDataTemplate? MonthCellTemplate => IsActive ? _owner!.MonthCellTemplate : null;
        public object? GetCellContent(DateTime date) => IsActive ? _owner!.CellContentSelector?.Invoke(date) ?? date : null;
        public object? GetMonthCellContent(DateTime date) => IsActive ? _owner!.MonthCellContentSelector?.Invoke(date) ?? date : null;
        public bool CanSelect(DateTime date) => IsActive && _owner!.CanSelect(date);
        public bool IsDateSelected(DateTime date) => IsActive && _owner!.IsDateSelected(date);
        public bool SelectDateGesture(DateTime date, bool extend) =>
            SelectDateGesture(date, extend ? ModifierKeys.Shift : ModifierKeys.None);
        public bool SelectDateGesture(DateTime date, ModifierKeys modifiers) =>
            IsActive && _owner!.IsInputEnabled && _owner.DisplayMode == CalendarMode.Month && _owner.SelectDateGesture(date, modifiers);
        public bool SelectPeriod(DateTime date)
        {
            if (!IsActive || !_owner!.IsInputEnabled || _owner.DisplayMode == CalendarMode.Month) return false;
            var end = _owner.DisplayMode == CalendarMode.Year
                ? _owner.SelectionUnit == DrawingDatePickerKind.Quarter ? new DateTime(date.Year, date.Month + 2, DateTime.DaysInMonth(date.Year, date.Month + 2)) : new DateTime(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month)) : new DateTime(date.Year, 12, 31);
            if (date > (_owner.DisplayDateEnd ?? DateTime.MaxValue) || end < (_owner.DisplayDateStart ?? DateTime.MinValue)) return false;
            _owner.SelectPeriod(date); return IsActive;
        }
        public void HandleKey(KeyEventArgs args) { if (IsActive && _owner!.IsInputEnabled) _owner.TryInvokeInputBinding(args, true, _owner); }
        public void Dispose() { _owner = null; _culture = _readOnlyCulture = null; }
    }
}
