using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class CalendarDayButtonPointerEventsTests
{
    [TestMethod]
    public void DayButtonsRaiseMouseDownAndUpWithThePointerArguments()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var calendar = new DrawingCalendar { DisplayDate = new DateTime(2024, 6, 15) };
        scene.Children.Add(calendar); scene.Arrange(new Rect(0, 0, 400, 400)); calendar.Arrange(new Rect(0, 0, 320, 320)); scene.OnLoaded(); scene.UpdateLayout();
        var day = DrawingTemplatedControl.EnumerateGeneratedTree(calendar).OfType<DrawingCalendarDayButton>().First(d => d.IsCurrentMonth);
        var log = new List<string>();
        day.CalendarDayButtonMouseDown += (sender, e) => log.Add("down:" + ReferenceEquals(sender, day) + ":" + e.Button);
        day.CalendarDayButtonMouseUp += (_, e) => log.Add("up:" + e.Button);
        DrawingInputRoutedEvents.RaisePointer(day, DrawingInputRoutedEvents.PointerPressed, new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 2, Y = 2, Button = MouseButton.Left });
        DrawingInputRoutedEvents.RaisePointer(day, DrawingInputRoutedEvents.PointerReleased, new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Mouse) { X = 2, Y = 2, Button = MouseButton.Left });
        CollectionAssert.AreEqual(new[] { "down:True:Left", "up:Left" }, log);
    }
}
