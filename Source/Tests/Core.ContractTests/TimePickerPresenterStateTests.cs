using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class TimePickerPresenterStateTests
{
    [TestMethod]
    public void PresenterPublishesThePickersSettingsAndDraftTime()
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var picker = new DrawingTimePicker { SelectedTime = new TimeSpan(22, 30, 0), MinuteIncrement = 5, SecondIncrement = 15, ClockIdentifier = "12HourClock", Width = 200, Height = 32 };
        scene.Children.Add(picker); scene.Arrange(new Rect(0, 0, 500, 400)); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        picker.IsDropDownOpen = true;
        var presenter = (DrawingTimePickerPresenter)picker.LogicalChildren.OfType<DrawingPopup>().Single().Content!;
        Assert.AreEqual("12HourClock", presenter.ClockIdentifier);
        Assert.AreEqual(5, presenter.MinuteIncrement); Assert.AreEqual(15, presenter.SecondIncrement);
        Assert.AreEqual(new TimeSpan(22, 30, 0), presenter.Time);
        picker.PendingTime = new TimeSpan(8, 15, 0);
        Assert.AreEqual(new TimeSpan(8, 15, 0), presenter.Time, "The draft time follows the picker.");
        picker.MinuteIncrement = 10; Assert.AreEqual(10, presenter.MinuteIncrement);
    }
}
