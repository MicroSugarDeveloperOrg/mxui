using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample;

public partial class RenderSampleDateTimeInput
{
    public RenderSampleDateTimeInput(int section = 0)
    {
        InitializeModule(); var sections = new DrawingElement[] { CalendarExamples, DateExamples, TimeExamples };
        Calendar.BlackoutDates.Add(new(DateTime.Today.AddDays(1), DateTime.Today.AddDays(2)));
        Calendar.SelectedDate = DateTime.Today; Calendar.DisplayDate = DateTime.Today;
        Calendar.SelectedDateChanged += (_, _) => Status.Text = "Selected date=" + Calendar.SelectedDate;
        Calendar.SelectedDatesChanged += (_, _) => Status.Text = "Selected dates=" + Calendar.SelectedDates.Count;
        CalendarMultiple.Click += (_, _) => Calendar.SelectionMode = Calendar.SelectionMode == CalendarSelectionMode.MultipleRange ? CalendarSelectionMode.SingleDate : CalendarSelectionMode.MultipleRange;
        CalendarRange.Click += (_, _) => { Calendar.SelectionMode = CalendarSelectionMode.SingleRange; Status.Text = "Range accepted=" + Calendar.SelectRange(DateTime.Today, DateTime.Today.AddDays(6)); };
        CalendarPeriods.Click += (_, _) => Calendar.DisplayMode = Calendar.DisplayMode == CalendarMode.Decade ? CalendarMode.Month : Calendar.DisplayMode + 1;
        DateRange.SelectedRangeChanged += (_, _) => Status.Text = "Selected range=" + DateRange.Text;
        Date.SelectedDateChanged += (_, _) => Status.Text = "Selected date=" + Date.SelectedDate;
        Time.SelectedTimeChanged += (_, _) => Status.Text = "Selected time=" + Time.SelectedTime;
        ClearDate.Click += (_, _) => Date.SelectedDate = null; ClearTime.Click += (_, _) => Time.SelectedTime = null;
        for (var i = 0; i < sections.Length; i++)
            if (i != section) ControlLayout.Children.Remove(sections[i]);
    }
}
