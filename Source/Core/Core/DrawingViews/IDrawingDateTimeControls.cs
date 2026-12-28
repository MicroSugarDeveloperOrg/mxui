namespace MicroSugar.Mxui.DrawControls;

public interface IDrawingCalendar : IDrawingTemplatedControl
{
    DateTime? SelectedDate { get; set; }
    CalendarSelectionMode SelectionMode { get; set; }
    CalendarMode DisplayMode { get; set; }
    DateCollection SelectedDates { get; }
    bool SelectRange(DateTime start, DateTime end, bool add = false);
    DateTime DisplayDate { get; set; }
    DateTime? DisplayDateStart { get; set; }
    DateTime? DisplayDateEnd { get; set; }
    DayOfWeek FirstDayOfWeek { get; set; }
    string CultureName { get; set; }
    DateRangeCollection BlackoutDates { get; }
    bool SelectDate(DateTime date);
    void MoveMonth(int delta);
    event EventHandler? SelectedDateChanged;
    event EventHandler? SelectedDatesChanged;
}
public interface IDrawingPicker : IDrawingTemplatedControl
{
    string Text { get; set; }
    string? PlaceholderText { get; set; }
    bool IsDropDownOpen { get; set; }
    bool IsReadOnly { get; set; }
    bool HasInvalidText { get; }
    string CultureName { get; set; }
    bool CommitText();
}
public interface IDrawingDatePicker : IDrawingPicker
{
    DayOfWeek FirstDayOfWeek { get; set; }
    string FormatString { get; set; }
    DateTime? SelectedDate { get; set; }
    DateTime? DisplayDateStart { get; set; }
    DateTime? DisplayDateEnd { get; set; }
    DateRangeCollection BlackoutDates { get; }
    event EventHandler? SelectedDateChanged;
}
public interface IDrawingTimePicker : IDrawingPicker
{
    TimeSpan? SelectedTime { get; set; }
    int MinuteIncrement { get; set; }
    int SecondIncrement { get; set; }
    bool UseSeconds { get; set; }
    string ClockIdentifier { get; set; }
    event EventHandler? SelectedTimeChanged;
}
public interface IDrawingDateRangePicker : IDrawingPicker
{
    DateRange? SelectedRange { get; set; }
    string FormatString { get; set; }
    DateTime? DisplayDateStart { get; set; }
    DateTime? DisplayDateEnd { get; set; }
    DateRangeCollection BlackoutDates { get; }
    event EventHandler? SelectedRangeChanged;
}
