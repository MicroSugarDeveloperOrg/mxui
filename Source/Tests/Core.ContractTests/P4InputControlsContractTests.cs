using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 batch 2: AutoCompleteBox, NumericUpDown, CalendarDatePicker, DatePicker, ToggleSwitch, ToolTip, TabItem.</summary>
[TestClass]
public class P4InputControlsContractTests
{
    [TestMethod]
    public void ConvertedPageCompiles()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing">
              <DrawingAutoCompleteBox TextSearchMode="Contains" MinimumPopulateDelay="0:0:0.3" MaxLength="12" PlaceholderText="Search" />
              <DrawingNumericUpDown AllowSpin="False" Placeholder="Qty" />
              <DrawingCalendarDatePicker SelectedDateFormat="Long" PlaceholderText="Date" />
              <DrawingDatePicker DayVisible="False" />
              <DrawingSwitch CheckedContent="Yes" UncheckedContent="No" />
              <DrawingButton Content="x" DrawingToolTip.Tip="Hint" DrawingToolTip.ShowOnDisabled="True" DrawingToolTip.ServiceEnabled="True" />
              <DrawingTabControl SelectedIndex="1"><DrawingTabItem Header="A" /><DrawingTabItem Header="B" /></DrawingTabControl>
            </DrawingStack>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, ".MinimumPopulateDelay = ");
    }

    [TestMethod]
    public void NumericUpDownAllowSpinAndSpinned()
    {
        using var box = new DrawingNumericUpDown { Value = 1, Minimum = 0, Maximum = 10 };
        var spins = new List<bool>(); box.Spinned += (_, e) => spins.Add(e.IsIncrease);
        box.Spin(1); box.Spin(-1);
        CollectionAssert.AreEqual(new[] { true, false }, spins);
        box.AllowSpin = false;
        Assert.IsFalse(box.CanIncrease); Assert.IsFalse(box.CanDecrease);
        box.Spin(1);
        Assert.AreEqual(1m, box.Value, "AllowSpin false ignores spins.");
        Assert.AreEqual(2, spins.Count);
    }

    [TestMethod]
    public void DatePickersMapStandardFormatsAndVisibility()
    {
        using var picker = new DrawingDatePicker();
        picker.DayVisible = false;
        Assert.AreEqual(DrawingDatePickerKind.Month, picker.PickerKind);
        picker.MonthVisible = false;
        Assert.AreEqual(DrawingDatePickerKind.Year, picker.PickerKind);

        using var calendar = new DrawingCalendarDatePicker();
        calendar.SelectedDateFormat = CalendarDatePickerFormat.Long;
        Assert.AreEqual("D", calendar.FormatString);
        calendar.SelectedDateFormat = CalendarDatePickerFormat.Short;
        Assert.AreEqual("d", calendar.FormatString);
        var log = new List<string>();
        calendar.CalendarOpened += (_, _) => log.Add("opened"); calendar.CalendarClosed += (_, _) => log.Add("closed");
        calendar.IsDropDownOpen = true; calendar.IsDropDownOpen = false;
        CollectionAssert.AreEqual(new[] { "opened", "closed" }, log);
    }

    [TestMethod]
    public void AutoCompleteDelayAndMaxLengthReachTheEditor()
    {
        using var scene = new DrawingScene(); using var styles = AntDesignStyles.Attach(scene);
        var box = new DrawingAutoCompleteBox { MinimumPopulateDelay = TimeSpan.FromMilliseconds(250), MaxLength = 3 };
        Assert.AreEqual(250, box.SearchDelay);
        scene.Children.Add(box); box.Arrange(new Rect(0, 0, 200, 32)); box.UpdateLayout();
        Assert.AreEqual(3, ((DrawingTextBox)box.EditorPart!).MaxLength, "MaxLength reaches the editable text box.");
        box.MaxLength = 5;
        Assert.AreEqual(5, ((DrawingTextBox)box.EditorPart!).MaxLength);
    }

    [TestMethod]
    public void ToolTipServiceEnabledSuppressesTheTip()
    {
        using var button = new DrawingButton();
        DrawingToolTip.SetTip(button, "hint");
        Assert.IsTrue(DrawingToolTip.GetServiceEnabled(button));
        DrawingToolTip.SetServiceEnabled(button, false); DrawingToolTip.SetShowOnDisabled(button, true);
        Assert.IsFalse(DrawingToolTip.GetServiceEnabled(button));
        Assert.IsTrue(DrawingToolTip.GetShowOnDisabled(button));
    }

    [TestMethod]
    public void ToolTipServiceSettingsInheritToDescendants()
    {
        using var panel = new DrawingPanel();
        using var button = new DrawingButton();
        panel.Children.Add(button);
        DrawingToolTip.SetServiceEnabled(panel, false); DrawingToolTip.SetShowOnDisabled(panel, true);
        Assert.IsFalse(DrawingToolTip.GetServiceEnabled(button), "Disabling tips on a container applies to its children.");
        Assert.IsTrue(DrawingToolTip.GetShowOnDisabled(button));
        DrawingToolTip.SetServiceEnabled(button, true);
        Assert.IsTrue(DrawingToolTip.GetServiceEnabled(button), "A local value still wins.");
    }
}
