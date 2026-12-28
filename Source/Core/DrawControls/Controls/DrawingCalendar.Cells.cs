using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingCalendar
{
    public static readonly BindableProperty<DrawingCalendar, DrawingDatePickerKind> SelectionUnitProperty = BindableProperty<DrawingCalendar, DrawingDatePickerKind>.Create(nameof(SelectionUnit), DrawingDatePickerKind.Date, validateValue: static (_, v) => v >= DrawingDatePickerKind.Date && v <= DrawingDatePickerKind.Year, propertyChanged: static (c, _, _) => c.Refresh());
    public DrawingDatePickerKind SelectionUnit { get => GetValue(SelectionUnitProperty); set => SetValue(SelectionUnitProperty, value); }
    public static readonly BindableProperty<DrawingCalendar, Func<DateTime, bool>?> DisabledDateProperty = BindableProperty<DrawingCalendar, Func<DateTime, bool>?>.Create(nameof(DisabledDate), null, propertyChanged: static (c, _, _) => c.Normalize());
    public Func<DateTime, bool>? DisabledDate { get => GetValue(DisabledDateProperty); set => SetValue(DisabledDateProperty, value); }
    public static readonly BindableProperty<DrawingCalendar, IDrawingDataTemplate?> CellTemplateProperty = BindableProperty<DrawingCalendar, IDrawingDataTemplate?>.Create(nameof(CellTemplate), null, propertyChanged: static (c, _, _) => c.Refresh());
    public static readonly BindableProperty<DrawingCalendar, IDrawingDataTemplate?> MonthCellTemplateProperty = BindableProperty<DrawingCalendar, IDrawingDataTemplate?>.Create(nameof(MonthCellTemplate), null, propertyChanged: static (c, _, _) => c.Refresh());
    public static readonly BindableProperty<DrawingCalendar, Func<DateTime, object?>?> CellContentSelectorProperty = BindableProperty<DrawingCalendar, Func<DateTime, object?>?>.Create(nameof(CellContentSelector), null, propertyChanged: static (c, _, _) => c.Refresh());
    public static readonly BindableProperty<DrawingCalendar, Func<DateTime, object?>?> MonthCellContentSelectorProperty = BindableProperty<DrawingCalendar, Func<DateTime, object?>?>.Create(nameof(MonthCellContentSelector), null, propertyChanged: static (c, _, _) => c.Refresh());
    public IDrawingDataTemplate? CellTemplate { get => GetValue(CellTemplateProperty); set => SetValue(CellTemplateProperty, value); }
    public IDrawingDataTemplate? MonthCellTemplate { get => GetValue(MonthCellTemplateProperty); set => SetValue(MonthCellTemplateProperty, value); }
    public Func<DateTime, object?>? CellContentSelector { get => GetValue(CellContentSelectorProperty); set => SetValue(CellContentSelectorProperty, value); }
    public Func<DateTime, object?>? MonthCellContentSelector { get => GetValue(MonthCellContentSelectorProperty); set => SetValue(MonthCellContentSelectorProperty, value); }
    private DrawingComboBox? _yearSelector, _monthSelector;
    private DrawingButton? _monthView, _yearView;
    private bool _headerSync;
    private int _headerYear;
    private string? _headerCulture;
    private void AttachHeaderSelectors(DrawingTemplateAppliedEventArgs e)
    {
        _yearSelector = e.NameScope.Find<DrawingComboBox>("PART_YearSelector"); _monthSelector = e.NameScope.Find<DrawingComboBox>("PART_MonthSelector");
        _monthView = e.NameScope.Find<DrawingButton>("PART_MonthViewButton"); _yearView = e.NameScope.Find<DrawingButton>("PART_YearViewButton");
        if (_yearSelector is not null) _yearSelector.SelectionChanged += HeaderSelection;
        if (_monthSelector is not null) _monthSelector.SelectionChanged += HeaderSelection;
        if (_monthView is not null) _monthView.Click += MonthView;
        if (_yearView is not null) _yearView.Click += YearView;
        SynchronizeHeaderSelectors();
    }
    private void MonthView(object? sender, ClickEventArgs e) { if (IsInputEnabled) DisplayMode = CalendarMode.Month; }
    private void YearView(object? sender, ClickEventArgs e) { if (IsInputEnabled) DisplayMode = CalendarMode.Year; }
    private void HeaderSelection(object? sender, SelectionChangedEventArgs e)
    {
        if (_headerSync || !IsInputEnabled || IsDisposed) return;
        var year = _yearSelector?.SelectedItem is int y ? y : DisplayDate.Year;
        var month = _monthSelector?.SelectedItem is int m ? m : DisplayDate.Month;
        DisplayDate = new DateTime(year, month, Math.Min(DisplayDate.Day, DateTime.DaysInMonth(year, month)));
    }
    private void SynchronizeHeaderSelectors()
    {
        if (_headerSync || IsDisposed) return; _headerSync = true;
        try
        {
            if (_yearSelector is not null)
            {
                if (_headerYear != DisplayDate.Year || _yearSelector.ItemsSource is null)
                { _headerYear = DisplayDate.Year; var start = Math.Max(Start.Year, DisplayDate.Year - 10); var end = Math.Min(End.Year, DisplayDate.Year + 10); _yearSelector.ItemsSource = Enumerable.Range(start, end - start + 1).ToArray(); }
                _yearSelector.SelectedItem = DisplayDate.Year;
            }
            if (_monthSelector is not null)
            {
                if (_monthSelector.ItemsSource is null || _headerCulture != Culture.Name)
                { _headerCulture = Culture.Name; _monthSelector.TextSelector = value => value is int month ? Culture.DateTimeFormat.GetAbbreviatedMonthName(month) : ""; _monthSelector.ItemsSource = Enumerable.Range(1, 12).ToArray(); }
                _monthSelector.SelectedItem = DisplayDate.Month;
                _monthSelector.ItemEnabledSelector = value => value is int month && new DateTime(DisplayDate.Year, month, DateTime.DaysInMonth(DisplayDate.Year, month)) >= Start && new DateTime(DisplayDate.Year, month, 1) <= End;
            }
        }
        finally { _headerSync = false; }
    }
    private void DetachHeaderSelectors()
    {
        if (_yearSelector is not null) _yearSelector.SelectionChanged -= HeaderSelection;
        if (_monthSelector is not null) _monthSelector.SelectionChanged -= HeaderSelection;
        if (_monthView is not null) _monthView.Click -= MonthView;
        if (_yearView is not null) _yearView.Click -= YearView;
        _yearSelector = _monthSelector = null; _monthView = _yearView = null; _headerYear = 0; _headerCulture = null;
    }
}
