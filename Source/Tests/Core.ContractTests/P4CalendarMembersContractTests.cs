using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: Calendar HeaderBackground / AllowTapRangeSelection; CalendarDatePicker DateValidationError,
/// TextConverter, UseFloatingPlaceholder.</summary>
[TestClass]
public class P4CalendarMembersContractTests
{
    [TestMethod]
    public void SecondTapSelectsTheRange()
    {
        using var calendar = new DrawingCalendar { SelectionMode = CalendarSelectionMode.SingleRange, DisplayDate = new DateTime(2026, 3, 1) };
        Assert.IsTrue(calendar.AllowTapRangeSelection);
        calendar.SelectDateGesture(new DateTime(2026, 3, 5), extend: false);
        calendar.SelectDateGesture(new DateTime(2026, 3, 8), extend: false);
        CollectionAssert.AreEqual(Enumerable.Range(5, 4).Select(day => new DateTime(2026, 3, day)).ToArray(), calendar.SelectedDates.ToArray());
        calendar.SelectDateGesture(new DateTime(2026, 3, 20), extend: false);
        Assert.AreEqual(1, calendar.SelectedDates.Count, "A third tap starts a new range.");

        calendar.AllowTapRangeSelection = false;
        calendar.SelectDateGesture(new DateTime(2026, 3, 22), extend: false);
        Assert.AreEqual(1, calendar.SelectedDates.Count, "Without tap range selection a second tap selects one date.");
        calendar.SelectDateGesture(new DateTime(2026, 3, 24), extend: true);
        Assert.AreEqual(3, calendar.SelectedDates.Count, "Extending still selects the range.");

        using var single = new DrawingCalendar { SelectionMode = CalendarSelectionMode.SingleDate, DisplayDate = new DateTime(2026, 3, 1) };
        single.SelectDateGesture(new DateTime(2026, 3, 5), false); single.SelectDateGesture(new DateTime(2026, 3, 8), false);
        Assert.AreEqual(new DateTime(2026, 3, 8), single.SelectedDate, "Single-date mode is unaffected.");
        calendar.HeaderBackground = new SolidColorBrush(Colors.Red);
        Assert.IsNotNull(calendar.HeaderBackground);
    }

    private sealed class IsoText : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is DateTime date ? date.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture) : null;
        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => DateTime.TryParseExact(value as string, "yyyy.MM.dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    [TestMethod]
    public void PickerTextConverterAndValidationError()
    {
        using var picker = new DrawingCalendarDatePicker { TextConverter = new IsoText(), SelectedDate = new DateTime(2026, 7, 4) };
        Assert.AreEqual("2026.07.04", picker.Text);
        picker.Text = "2026.12.25";
        Assert.IsTrue(picker.CommitText());
        Assert.AreEqual(new DateTime(2026, 12, 25), picker.SelectedDate);

        var errors = new List<string>();
        picker.DateValidationError += (_, e) => errors.Add(e.Text);
        picker.Text = "not a date";
        Assert.IsFalse(picker.CommitText());
        CollectionAssert.AreEqual(new[] { "not a date" }, errors);
        Assert.AreEqual(new DateTime(2026, 12, 25), picker.SelectedDate, "An invalid commit keeps the value.");

        picker.DateValidationError += (_, e) => e.ThrowException = true;
        picker.Text = "still wrong";
        Assert.ThrowsExactly<FormatException>(() => picker.CommitText());

        picker.UseFloatingPlaceholder = true;
        Assert.IsTrue(picker.UseFloatingPlaceholder);
    }
}
