using System.Globalization;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public enum DrawingDatePickerKind { Date, Week, Month, Quarter, Year }

public interface IDrawingCalendarPresenter : IDrawingElement
{
    IDisposable Attach(IDrawingCalendarPresentationContext context);
    void Refresh();
}

/// <summary>Optional: whether a date is one of the calendar's BlackoutDates (standard CalendarDayButton :blackout).</summary>
public interface IDrawingCalendarBlackoutContext
{
    bool IsBlackout(DateTime date);
}

public interface IDrawingCalendarPresentationContext
{
    bool IsActive { get; }
    DateTime DisplayDate { get; }
    DateTime? DisplayDateStart { get; }
    DateTime? DisplayDateEnd { get; }
    CalendarMode DisplayMode { get; }
    DayOfWeek FirstDayOfWeek { get; }
    CultureInfo Culture { get; }
    bool CanSelect(DateTime date);
    bool IsDateSelected(DateTime date);
    bool SelectDateGesture(DateTime date, bool extend);
    bool SelectPeriod(DateTime date);
    void HandleKey(KeyEventArgs args);
}

/// <summary>Optional data-cell extension; existing third-party calendar contexts remain valid.</summary>
public interface IDrawingCalendarCellPresentationContext
{
    DrawingDatePickerKind SelectionUnit { get; }
    IDrawingDataTemplate? CellTemplate { get; }
    object? GetCellContent(DateTime date);
    IDrawingDataTemplate? MonthCellTemplate { get; }
    object? GetMonthCellContent(DateTime date);
}

/// <summary>Optional presentation policy: whether today's cell is marked (standard Calendar.IsTodayHighlighted).</summary>
public interface IDrawingCalendarTodayHighlight
{
    bool IsTodayHighlighted { get; }
}
