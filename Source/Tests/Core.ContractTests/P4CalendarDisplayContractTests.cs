using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: Calendar.IsTodayHighlighted; CalendarDatePicker DisplayDate / IsTodayHighlighted.</summary>
[TestClass]
public class P4CalendarDisplayContractTests
{
    [TestMethod]
    public void TodayHighlightCanBeTurnedOff()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var calendar = new DrawingCalendar { DisplayDate = DateTime.Today };
        scene.Children.Add(calendar); scene.Arrange(new Rect(0, 0, 400, 400)); calendar.Arrange(new Rect(0, 0, 320, 320)); scene.OnLoaded(); scene.UpdateLayout();
        IEnumerable<DrawingCalendarDayButton> Days() => DrawingTemplatedControl.EnumerateGeneratedTree(calendar).OfType<DrawingCalendarDayButton>();
        Assert.AreEqual(1, Days().Count(d => d.IsToday));
        calendar.IsTodayHighlighted = false; scene.UpdateLayout();
        Assert.AreEqual(0, Days().Count(d => d.IsToday));
        calendar.IsTodayHighlighted = true; scene.UpdateLayout();
        Assert.AreEqual(1, Days().Count(d => d.IsToday));
    }

    [TestMethod]
    public void PickerDisplayDateAndTodayHighlightReachTheDropDownCalendar()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var picker = new DrawingCalendarDatePicker { DisplayDate = new DateTime(2020, 5, 17, 13, 0, 0), IsTodayHighlighted = false };
        scene.Children.Add(picker); scene.Arrange(new Rect(0, 0, 400, 400)); picker.Arrange(new Rect(0, 0, 240, 32)); scene.OnLoaded(); scene.UpdateLayout();
        Assert.AreEqual(new DateTime(2020, 5, 17), picker.DisplayDate, "Date only.");
        picker.IsDropDownOpen = true;
        Assert.AreEqual(2020, picker.Calendar.DisplayDate.Year); Assert.AreEqual(5, picker.Calendar.DisplayDate.Month);
        Assert.IsFalse(picker.Calendar.IsTodayHighlighted);
        picker.IsDropDownOpen = false;
        picker.SelectedDate = new DateTime(2024, 2, 3);
        picker.IsDropDownOpen = true;
        Assert.AreEqual(2024, picker.Calendar.DisplayDate.Year, "A selected date takes precedence over DisplayDate.");
    }
}
