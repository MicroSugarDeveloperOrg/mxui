using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>The date picker footer (Today / Confirm) is wired by the core calendar, not by a theme layout.</summary>
[TestClass]
public partial class DrawingCalendarPickerFooterContractTests
{
    [TestMethod]
    public void APickerOwnedCalendarWiresTodayAndConfirmToThePicker()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene); scene.OnLoaded();
        using var standalone = new DrawingCalendar();
        Assert.IsFalse(standalone.IsPickerFooterVisible, "A standalone calendar has no picker footer.");

        using var picker = new DrawingDatePicker();
        using var calendar = new DrawingCalendar();
        scene.Children.Add(calendar); calendar.Arrange(new Rect(0, 0, 300, 320)); calendar.UpdateLayout();
        calendar.SetFooterOwner(picker);
        Assert.IsTrue(calendar.IsPickerFooterVisible);
        Assert.IsFalse(calendar.IsConfirmButtonVisible);
        var names = calendar.TemplateNameScope!;
        var today = names.Get<DrawingButton>("PART_TodayButton");
        var confirm = names.Get<DrawingButton>("PART_ConfirmButton");
        Assert.AreSame(picker.TodayCommand, today.Command);
        Assert.AreSame(picker.ConfirmCommand, confirm.Command);
        Assert.IsTrue(names.Get<DrawingGrid>("PART_DateFooter").IsVisible, "The Ant theme binds the footer to IsPickerFooterVisible.");

        picker.NeedConfirm = true; calendar.RefreshFooter();
        Assert.IsTrue(calendar.IsConfirmButtonVisible);
        Assert.IsTrue(confirm.IsVisible);

        calendar.SetFooterOwner(null);
        Assert.IsFalse(calendar.IsPickerFooterVisible); Assert.IsNull(today.Command);
        scene.Children.Remove(calendar);
    }

}
