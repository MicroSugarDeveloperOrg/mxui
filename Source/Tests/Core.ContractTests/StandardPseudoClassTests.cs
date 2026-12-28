using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard pseudo-classes added for Avalonia parity (ButtonSpinner, CalendarDayButton, ColorSlider, ColorSpectrum,
/// SplitView, Track, WindowNotificationManager).</summary>
[TestClass]
public sealed class StandardPseudoClassTests
{
    private static List<string> States(IStyleable element) => element.StyleStates.ToList();
    private static IEnumerable<IDrawingElement> Walk(IDrawingElement root)
    { yield return root; if (root is IDrawingContainer container) foreach (var child in container.Children.ToArray()) foreach (var item in Walk(child)) yield return item; }

    [TestMethod]
    public void ButtonSpinnerReportsTheButtonSide()
    {
        using var spinner = new DrawingButtonSpinner();
        CollectionAssert.Contains(States(spinner), "right");
        spinner.ButtonSpinnerLocation = SpinnerLocation.Left;
        CollectionAssert.Contains(States(spinner), "left");
        CollectionAssert.DoesNotContain(States(spinner), "right");
    }

    [TestMethod]
    public void CalendarDayButtonReportsInactiveBlackoutAndDayFocused()
    {
        using var day = new DrawingCalendarDayButton { IsCurrentMonth = false, IsBlackout = true };
        var states = States(day);
        CollectionAssert.Contains(states, "inactive");
        CollectionAssert.Contains(states, "outside");
        CollectionAssert.Contains(states, "blackout");
        CollectionAssert.DoesNotContain(states, "dayfocused");
        day.IsCurrentMonth = true; day.IsBlackout = false;
        CollectionAssert.DoesNotContain(States(day), "inactive");
        CollectionAssert.DoesNotContain(States(day), "blackout");
    }

    [TestMethod]
    public void CalendarMarksBlackoutDays()
    {
        using var scene = new DrawingScene(null); using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        using var calendar = new DrawingCalendar { DisplayDate = new DateTime(2026, 3, 15) };
        calendar.BlackoutDates.Add(new(new DateTime(2026, 3, 10), new DateTime(2026, 3, 10)));
        scene.Children.Add(calendar); scene.Arrange(new Rect(0, 0, 400, 400)); calendar.Arrange(new Rect(0, 0, 320, 320)); scene.OnLoaded(); scene.UpdateLayout();
        var days = DrawingTemplatedControl.EnumerateGeneratedTree(calendar).OfType<DrawingCalendarDayButton>().ToList();
        Assert.IsTrue(days.Count > 0, "The calendar template presents day buttons.");
        Assert.IsTrue(days.Single(day => day.Date == new DateTime(2026, 3, 10)).IsBlackout);
        Assert.IsFalse(days.Single(day => day.Date == new DateTime(2026, 3, 11)).IsBlackout);
    }

    [TestMethod]
    public void ColorPickersContrastTheSelector()
    {
        using var slider = new DrawingColorSlider { SelectedColor = Colors.White };
        CollectionAssert.Contains(States(slider), "dark-selector");
        slider.SelectedColor = Colors.Black;
        CollectionAssert.Contains(States(slider), "light-selector");
        using var spectrum = new DrawingColorSpectrum { SelectedColor = Color.FromRgb(255, 255, 0) };
        CollectionAssert.Contains(States(spectrum), "dark-selector");
        CollectionAssert.DoesNotContain(States(spectrum), "pressed");
    }

    [TestMethod]
    public void SplitViewNotificationsAndTrackUseStandardNames()
    {
        using var manager = new DrawingNotificationManager { Position = NotificationPlacement.BottomCenter };
        CollectionAssert.Contains(States(manager), "bottomcenter");
        CollectionAssert.Contains(States(manager), "bottom");
        manager.Position = NotificationPlacement.TopCenter;
        CollectionAssert.Contains(States(manager), "topcenter");
        using var track = new DrawingRangePresenter();
        CollectionAssert.Contains(States(track), "horizontal");
    }
}
