using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard DatePicker field visibility mapped onto PickerKind: hiding the day picks a month, hiding day and month a year.
public partial class DrawingDatePicker
{
    public static readonly BindableProperty<DrawingDatePicker, bool> DayVisibleProperty =
        BindableProperty<DrawingDatePicker, bool>.Create(nameof(DayVisible), true, propertyChanged: static (picker, _, _) => picker.ApplyFieldVisibility());
    public static readonly BindableProperty<DrawingDatePicker, bool> MonthVisibleProperty =
        BindableProperty<DrawingDatePicker, bool>.Create(nameof(MonthVisible), true, propertyChanged: static (picker, _, _) => picker.ApplyFieldVisibility());
    public static readonly BindableProperty<DrawingDatePicker, bool> YearVisibleProperty =
        BindableProperty<DrawingDatePicker, bool>.Create(nameof(YearVisible), true, propertyChanged: static (picker, _, _) => picker.ApplyFieldVisibility());
    public bool DayVisible { get => GetValue(DayVisibleProperty); set => SetValue(DayVisibleProperty, value); }
    public bool MonthVisible { get => GetValue(MonthVisibleProperty); set => SetValue(MonthVisibleProperty, value); }
    /// <summary>Recorded for compatibility: a year is always part of a picked date.</summary>
    public bool YearVisible { get => GetValue(YearVisibleProperty); set => SetValue(YearVisibleProperty, value); }
    private void ApplyFieldVisibility()
    {
        PickerKind = DayVisible ? DrawingDatePickerKind.Date : MonthVisible ? DrawingDatePickerKind.Month : DrawingDatePickerKind.Year;
    }
}

// Standard DatePicker DayFormat / MonthFormat / YearFormat. Mxui shows the date as one text; when a segment format is
// set (and FormatString is not), the visible segments are composed in the culture's date order, separated by spaces
// (unset segments use the standard defaults "d", "MMMM", "yyyy"); typed text is parsed with the same format.
public partial class DrawingDatePicker
{
    public static readonly BindableProperty<DrawingDatePicker, string?> DayFormatProperty =
        BindableProperty<DrawingDatePicker, string?>.Create(nameof(DayFormat), null, validateValue: static (_, v) => v is null || ValidFormat(v), propertyChanged: static (p, _, _) => p.RefreshText());
    public static readonly BindableProperty<DrawingDatePicker, string?> MonthFormatProperty =
        BindableProperty<DrawingDatePicker, string?>.Create(nameof(MonthFormat), null, validateValue: static (_, v) => v is null || ValidFormat(v), propertyChanged: static (p, _, _) => p.RefreshText());
    public static readonly BindableProperty<DrawingDatePicker, string?> YearFormatProperty =
        BindableProperty<DrawingDatePicker, string?>.Create(nameof(YearFormat), null, validateValue: static (_, v) => v is null || ValidFormat(v), propertyChanged: static (p, _, _) => p.RefreshText());
    /// <summary>Format of the day segment (e.g. "%d", "dd", "ddd dd").</summary>
    public string? DayFormat { get => GetValue(DayFormatProperty); set => SetValue(DayFormatProperty, value); }
    /// <summary>Format of the month segment (e.g. "MMMM", "MM").</summary>
    public string? MonthFormat { get => GetValue(MonthFormatProperty); set => SetValue(MonthFormatProperty, value); }
    /// <summary>Format of the year segment (e.g. "yyyy", "yy").</summary>
    public string? YearFormat { get => GetValue(YearFormatProperty); set => SetValue(YearFormatProperty, value); }

    /// <summary>The composed segment format, or null when no segment format is set.</summary>
    private string? SegmentFormat()
    {
        if (DayFormat is null && MonthFormat is null && YearFormat is null) return null;
        static string Segment(string format) => format.Length == 2 && format[0] == '%' ? format.Substring(1) : format;
        var pattern = Culture.DateTimeFormat.ShortDatePattern;
        int Order(char field) { var index = pattern.IndexOf(field); return index < 0 ? int.MaxValue : index; }
        var segments = new List<(int Order, string Format)>();
        if (DayVisible && PickerKind == DrawingDatePickerKind.Date) segments.Add((Order('d'), Segment(DayFormat ?? "%d")));
        if (MonthVisible && PickerKind is DrawingDatePickerKind.Date or DrawingDatePickerKind.Month) segments.Add((Order('M'), Segment(MonthFormat ?? "MMMM")));
        segments.Add((Order('y'), Segment(YearFormat ?? "yyyy")));
        var composed = string.Join(" ", segments.OrderBy(s => s.Order).Select(s => s.Format));
        // A one-character custom format needs '%' to stay custom ("d" alone is the short date pattern).
        return composed.Length == 1 ? "%" + composed : composed;
    }
}

// Standard TextConverter: formats the selected date as text (Convert to string) and parses typed text (ConvertBack to
// DateTime); without one the format string is used.
public partial class DrawingDatePicker
{
    public static readonly BindableProperty<DrawingDatePicker, IValueConverter?> TextConverterProperty =
        BindableProperty<DrawingDatePicker, IValueConverter?>.Create(nameof(TextConverter), null, propertyChanged: static (picker, _, _) => picker.RefreshText());
    public IValueConverter? TextConverter { get => GetValue(TextConverterProperty); set => SetValue(TextConverterProperty, value); }
}
