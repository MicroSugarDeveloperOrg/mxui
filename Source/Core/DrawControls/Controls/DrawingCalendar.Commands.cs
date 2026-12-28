using System.Windows.Input;
using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingCalendar
{
    private Command? _previousCommand, _nextCommand, _todayCommand;
    public ICommand PreviousCommand => _previousCommand ??= new Command(() => MoveMonth(-1), () => CanMove(-1));
    public ICommand NextCommand => _nextCommand ??= new Command(() => MoveMonth(1), () => CanMove(1));
    public ICommand TodayCommand => _todayCommand ??= new Command(() => SelectDate(DateTime.Today), () => IsInputEnabled && CanSelect(DateTime.Today));
    private bool CanMove(int delta)
    {
        if (!IsInputEnabled) return false;
        int Period(DateTime value) => DisplayMode switch { CalendarMode.Year => value.Year, CalendarMode.Decade => value.Year / 10, _ => value.Year * 12 + value.Month };
        return delta < 0 ? Period(DisplayDate) > Period(Start) : Period(DisplayDate) < Period(End);
    }
    private void RefreshCalendarCommands() { _previousCommand?.RaiseCanExecuteChanged(); _nextCommand?.RaiseCanExecuteChanged(); _todayCommand?.RaiseCanExecuteChanged(); }
    protected override void OnEffectiveInputStateChanged() { RefreshCalendarCommands(); base.OnEffectiveInputStateChanged(); }
}
