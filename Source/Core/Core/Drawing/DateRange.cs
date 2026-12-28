using System.Collections.ObjectModel;
using System.Globalization;
using MicroSugar.Mxui.Markup;

namespace MicroSugar.Mxui;

/// <summary>Inclusive date-only interval, usable by native and drawing date controls.</summary>
[XamlValue("date-range")]
public readonly struct DateRange
{
    public DateTime Start { get; }
    public DateTime End { get; }
    [XamlConstructor]
    public DateRange(DateTime start, DateTime end)
    { Start = start.Date; End = end.Date; if (End < Start) throw new ArgumentException("End precedes Start."); }
    public bool Contains(DateTime value) => value.Date >= Start && value.Date <= End;
    public static DateRange Parse(string value)
    {
        var parts = value.Split(new[] { ".." }, StringSplitOptions.None);
        if (parts.Length is < 1 or > 2) throw new FormatException("Expected yyyy-MM-dd[..yyyy-MM-dd].");
        var start = DateTime.ParseExact(parts[0].Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new DateRange(start, parts.Length == 1 ? start : DateTime.ParseExact(parts[1].Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture));
    }
}
[XamlCollection("date-ranges")]
public sealed class DateRangeCollection : ObservableCollection<DateRange> { }
