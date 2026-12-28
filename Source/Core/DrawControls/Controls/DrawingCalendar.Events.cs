namespace MicroSugar.Mxui.DrawControls;

/// <summary>The previous and new displayed date.</summary>
public sealed class CalendarDateChangedEventArgs(DateTime removedDate, DateTime addedDate) : EventArgs
{
    public DateTime RemovedDate { get; } = removedDate;
    public DateTime AddedDate { get; } = addedDate;
}
/// <summary>The previous and new display mode.</summary>
public sealed class CalendarModeChangedEventArgs(CalendarMode oldMode, CalendarMode newMode) : EventArgs
{
    public CalendarMode OldMode { get; } = oldMode;
    public CalendarMode NewMode { get; } = newMode;
}

public partial class DrawingCalendar
{
    /// <summary>The displayed month / year / decade moved (standard DisplayDateChanged).</summary>
    public event EventHandler<CalendarDateChangedEventArgs>? DisplayDateChanged;
    /// <summary>The display mode (month / year / decade) changed.</summary>
    public event EventHandler<CalendarModeChangedEventArgs>? DisplayModeChanged;
}
