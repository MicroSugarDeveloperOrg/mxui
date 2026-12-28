using System.Globalization;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Editable date selection using a retained scene-local calendar, not a native popup.</summary>
[DrawingPseudoClasses("hasnodate")]
public partial class DrawingDatePicker : DrawingPickerBase, IDrawingDatePicker
{
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (SelectedDate is null) yield return "hasnodate"; } // :hasnodate
    protected override bool IsPseudoClassSource(MicroSugar.Mxui.Data.BindableProperty property) => property == SelectedDateProperty || base.IsPseudoClassSource(property);
    public static readonly BindableProperty<DrawingDatePicker, DateTime?> SelectedDateProperty =
        BindableProperty<DrawingDatePicker, DateTime?>.Create(nameof(SelectedDate), null,
            coerceValue: static (p, d) => d is DateTime date && p.IsAllowed(date) ? date.Date : null,
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.SelectionChanged());
    public static readonly BindableProperty<DrawingDatePicker, DateTime?> DisplayDateStartProperty =
        BindableProperty<DrawingDatePicker, DateTime?>.Create(nameof(DisplayDateStart), null, coerceValue: static (_, d) => d?.Date, propertyChanged: static (p, _, _) => p.Normalize());
    public static readonly BindableProperty<DrawingDatePicker, DateTime?> DisplayDateEndProperty =
        BindableProperty<DrawingDatePicker, DateTime?>.Create(nameof(DisplayDateEnd), null,
            coerceValue: static (p, d) => d is DateTime date && date.Date < (p.DisplayDateStart ?? DateTime.MinValue) ? p.DisplayDateStart : d?.Date,
            propertyChanged: static (p, _, _) => p.Normalize());
    public static readonly BindableProperty<DrawingDatePicker, string> FormatStringProperty =
        BindableProperty<DrawingDatePicker, string>.Create(nameof(FormatString), "yyyy-MM-dd", validateValue: static (_, v) => ValidFormat(v), propertyChanged: static (p, _, _) => p.RefreshText());
    public static readonly BindableProperty<DrawingDatePicker, DayOfWeek> FirstDayOfWeekProperty =
        BindableProperty<DrawingDatePicker, DayOfWeek>.Create(nameof(FirstDayOfWeek), DayOfWeek.Sunday,
            validateValue: static (_, value) => value is >= DayOfWeek.Sunday and <= DayOfWeek.Saturday, propertyChanged: static (p, _, _) => p.SyncCalendar());
    public DayOfWeek FirstDayOfWeek { get => GetValue(FirstDayOfWeekProperty); set => SetValue(FirstDayOfWeekProperty, value); }
    public DateTime? SelectedDate { get => GetValue(SelectedDateProperty); set => SetValue(SelectedDateProperty, value); }
    public DateTime? DisplayDateStart { get => GetValue(DisplayDateStartProperty); set => SetValue(DisplayDateStartProperty, value); }
    public DateTime? DisplayDateEnd { get => GetValue(DisplayDateEndProperty); set => SetValue(DisplayDateEndProperty, value); }
    public string FormatString { get => GetValue(FormatStringProperty); set => SetValue(FormatStringProperty, value); }
    public DateRangeCollection BlackoutDates => _calendar.BlackoutDates;
    public event EventHandler? SelectedDateChanged;
    private readonly DrawingCalendar _calendar = new();
    private readonly IDisposable _blackoutSubscription;
    private bool _syncing, _normalizing;
    private CultureInfo? _cultureSource, _culture;
    protected override CultureInfo Culture
    {
        get { var source = base.Culture; if (!ReferenceEquals(source, _cultureSource)) { _cultureSource = source; _culture = DrawingCalendar.GregorianCulture(source); } return _culture!; }
    }
    private static bool ValidFormat(string value) { if (value is null || value.Length == 0) return false; try { DateTime.Today.ToString(value, CultureInfo.InvariantCulture); return true; } catch (FormatException) { return false; } }
    public DrawingDatePicker()
    {
        SetPopupContent(_calendar);
        _calendar.SelectedDateChanged += CalendarChanged; _calendar.DateCommitted += CalendarCommitted; _calendar.SetFooterOwner(this);
        _blackoutSubscription = new DrawingWeakCollectionSubscription<DrawingDatePicker>(BlackoutDates, this,
            static (picker, _, _) => picker.Normalize());
    }
    private bool IsAllowed(DateTime value) => value.Date >= (DisplayDateStart ?? DateTime.MinValue) && value.Date <= (DisplayDateEnd ?? DateTime.MaxValue.Date) && DisabledDate?.Invoke(value.Date) != true && !BlackoutDates.Any(range => range.Contains(value));
    protected override string FormatValue() => SelectedDate is { } value ? FormatDate(value) : "";
    protected override bool TryCommitValue(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) { SelectedDate = null; return true; }
        if (!TryReadDate(text, out var date) || !IsAllowed(date)) return false;
        SelectedDate = date.Date; return true;
    }
    private void Normalize()
    {
        if (_normalizing || IsDisposed) return;
        _normalizing = true;
        try { ReCoerceValue(DisplayDateEndProperty); ReCoerceValue(SelectedDateProperty); SyncCalendar(); }
        finally { _normalizing = false; }
    }
    private void SelectionChanged()
    { using var update = DrawingUpdates.Begin(this); PendingDate = SelectedDate; RefreshText(); if (!IsDisposed) SyncCalendar(); SelectedDateChanged?.Invoke(this, EventArgs.Empty); }
    private void SyncCalendar(bool resetDisplay = false)
    {
        if (_syncing || IsDisposed) return; _syncing = true;
        try
        {
            using var update = _calendar.BeginRefreshUpdate();
            _calendar.DisplayDateStart = DisplayDateStart; _calendar.DisplayDateEnd = DisplayDateEnd;
            _calendar.CultureName = CultureName; _calendar.DisabledDate = DisabledDate; _calendar.SelectedDate = SelectedDate;
            _calendar.SelectionUnit = PickerKind;
            _calendar.FirstDayOfWeek = FirstDayOfWeek; _calendar.IsTodayHighlighted = IsTodayHighlighted;
            if (SelectedDate is DateTime date) _calendar.DisplayDate = date;
            else if (resetDisplay) _calendar.DisplayDate = DisplayDate ?? DateTime.Today;
        }
        finally { _syncing = false; }
    }
    private void CalendarChanged(object? sender, EventArgs e)
    { if (_syncing || IsDisposed) return; PendingDate = _calendar.SelectedDate; }
    private void CalendarCommitted(object? sender, EventArgs e) { if (_syncing || IsDisposed) return; PendingDate = _calendar.SelectedDate; if (!NeedConfirm) Confirm(); }
    protected override void PreparePopup() { PendingDate = SelectedDate; SyncCalendar(resetDisplay: true); _calendar.DisplayMode = PickerKind == DrawingDatePickerKind.Year ? CalendarMode.Decade : PickerKind is DrawingDatePickerKind.Month or DrawingDatePickerKind.Quarter ? CalendarMode.Year : CalendarMode.Month; }
    protected override void FocusPopupContent() => _calendar.Focus();
    protected override void OnBindablePropertyValueChanged(MicroSugar.Mxui.Data.BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == CultureNameProperty && !IsDisposed) SyncCalendar(); }
    protected override void OnDispose() { _blackoutSubscription.Dispose(); _calendar.SelectedDateChanged -= CalendarChanged; _calendar.DateCommitted -= CalendarCommitted; base.OnDispose(); _calendar.Dispose(); }
}

/// <summary>Conventional XAML calendar date-picker spelling; shares the exact same implementation.</summary>
/// <summary>How <see cref="DrawingCalendarDatePicker.SelectedDateFormat"/> formats the date text.</summary>
public enum CalendarDatePickerFormat { Long, Short, Custom }

/// <summary>Standard CalendarDatePicker: a date picker whose text format follows <see cref="SelectedDateFormat"/>
/// (Short "d", Long "D"; Custom keeps <see cref="DrawingDatePicker.FormatString"/>, the standard CustomDateFormatString).</summary>
public class DrawingCalendarDatePicker : DrawingDatePicker
{
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingCalendarDatePicker, CalendarDatePickerFormat> SelectedDateFormatProperty =
        MicroSugar.Mxui.Data.BindableProperty<DrawingCalendarDatePicker, CalendarDatePickerFormat>.Create(nameof(SelectedDateFormat), CalendarDatePickerFormat.Custom,
            propertyChanged: static (picker, _, format) => { if (format != CalendarDatePickerFormat.Custom) picker.FormatString = format == CalendarDatePickerFormat.Long ? "D" : "d"; });
    public CalendarDatePickerFormat SelectedDateFormat { get => GetValue(SelectedDateFormatProperty); set => SetValue(SelectedDateFormatProperty, value); }
    /// <summary>Typed text is not a valid date; set ThrowException to rethrow.</summary>
    public event EventHandler<CalendarDatePickerDateValidationErrorEventArgs>? DateValidationError;
    protected override void OnTextCommitFailed(string text)
    {
        var args = new CalendarDatePickerDateValidationErrorEventArgs(new FormatException($"'{text}' is not a valid date."), text);
        DateValidationError?.Invoke(this, args);
        if (args.ThrowException) throw args.Exception;
    }
    /// <summary>The standard name of <see cref="DrawingPickerBase.DropDownOpened"/>.</summary>
    public event EventHandler? CalendarOpened { add => DropDownOpened += value; remove => DropDownOpened -= value; }
    /// <summary>The standard name of <see cref="DrawingPickerBase.DropDownClosed"/>.</summary>
    public event EventHandler? CalendarClosed { add => DropDownClosed += value; remove => DropDownClosed -= value; }
}
