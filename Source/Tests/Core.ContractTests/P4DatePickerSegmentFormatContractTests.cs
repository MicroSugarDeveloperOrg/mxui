using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: DatePicker DayFormat / MonthFormat / YearFormat compose the displayed text.</summary>
[TestClass]
public class P4DatePickerSegmentFormatContractTests
{
    [TestMethod]
    public void SegmentFormatsComposeInCultureOrderAndParseBack()
    {
        var picker = new DrawingDatePicker { CultureName = "en-US", SelectedDate = new DateTime(2024, 3, 7) };
        Assert.AreEqual("2024-03-07", picker.Text, "Without segment formats the existing format applies.");

        picker.MonthFormat = "MMM";
        Assert.AreEqual("Mar 7 2024", picker.Text, "en-US order M d y; unset segments use d / yyyy.");
        picker.DayFormat = "dd"; picker.YearFormat = "yy";
        Assert.AreEqual("Mar 07 24", picker.Text);

        picker.CultureName = "de-DE";
        var de = System.Globalization.CultureInfo.GetCultureInfo("de-DE"); var date = new DateTime(2024, 3, 7);
        Assert.AreEqual(date.ToString("dd MMM yy", de), picker.Text, "de-DE order d M y.");

        picker.DayVisible = false;
        Assert.AreEqual(date.ToString("MMM yy", de), picker.Text, "Hidden segments are left out.");

        picker.FormatString = "yyyy/MM/dd";
        Assert.AreEqual(date.ToString("yyyy/MM/dd", de), picker.Text, "An explicit FormatString wins over segment formats.");
    }

    [TestMethod]
    public void TypedTextUsesTheComposedFormat()
    {
        var picker = new DrawingDatePicker { CultureName = "en-US", MonthFormat = "MMMM", DayFormat = "%d", YearFormat = "yyyy" };
        picker.Text = "December 25 2023";
        Assert.IsTrue(picker.CommitText());
        Assert.AreEqual(new DateTime(2023, 12, 25), picker.SelectedDate);
    }
}
