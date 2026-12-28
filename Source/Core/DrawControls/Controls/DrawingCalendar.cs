using System.Globalization;
using System.Collections.Specialized;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Gregorian calendar with retained month/year panels, bounded selection and blackout intervals.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_Days", typeof(IDrawingCalendarPresenter), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_PreviousButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_NextButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_HeaderButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingCalendar : DrawingTemplatedControl, IDrawingCalendar
{
    public static readonly BindableProperty<DrawingCalendar, DateTime?> SelectedDateProperty =
        BindableProperty<DrawingCalendar, DateTime?>.Create(nameof(SelectedDate), null, defaultBindingMode: BindingMode.TwoWay,
            coerceValue: static (c, value) => c.SelectionMode != CalendarSelectionMode.None && value is DateTime date && c.CanSelect(date) ? date.Date : null,
            propertyChanged: static (c, _, _) => c.SelectionChanged());
    public static readonly BindableProperty<DrawingCalendar, DateTime> DisplayDateProperty =
        BindableProperty<DrawingCalendar, DateTime>.Create(nameof(DisplayDate), DateTime.MinValue,
            defaultValueCreator: static _ => DateTime.Today, coerceValue: static (c, d) => c.Clamp(d.Date), propertyChanged: static (c, old, now) => { c.Refresh(); c.DisplayDateChanged?.Invoke(c, new CalendarDateChangedEventArgs(old, now)); });
    public static readonly BindableProperty<DrawingCalendar, DateTime?> DisplayDateStartProperty =
        BindableProperty<DrawingCalendar, DateTime?>.Create(nameof(DisplayDateStart), null, coerceValue: static (_, d) => d?.Date, propertyChanged: static (c, _, _) => c.Normalize());
    public static readonly BindableProperty<DrawingCalendar, DateTime?> DisplayDateEndProperty =
        BindableProperty<DrawingCalendar, DateTime?>.Create(nameof(DisplayDateEnd), null,
            coerceValue: static (c, d) => d is DateTime date ? (date.Date < c.Start ? c.Start : date.Date) : null, propertyChanged: static (c, _, _) => c.Normalize());
    public static readonly BindableProperty<DrawingCalendar, DayOfWeek> FirstDayOfWeekProperty =
        BindableProperty<DrawingCalendar, DayOfWeek>.Create(nameof(FirstDayOfWeek), DayOfWeek.Sunday,
            validateValue: static (_, d) => d >= DayOfWeek.Sunday && d <= DayOfWeek.Saturday, propertyChanged: static (c, _, _) => c.Refresh());
    public static readonly BindableProperty<DrawingCalendar, string> CultureNameProperty =
        BindableProperty<DrawingCalendar, string>.Create(nameof(CultureName), "", validateValue: static (_, v) => DrawingPickerBase.ValidCulture(v), propertyChanged: static (c, _, _) => c.Refresh());
    private static readonly BindablePropertyKey<DrawingCalendar, string> MonthTextKey =
        BindableProperty<DrawingCalendar, string>.CreateReadOnly(nameof(MonthText), "", options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingCalendar, string> MonthTextProperty = MonthTextKey.BindableProperty;
    public string MonthText => GetValue(MonthTextProperty);
    public DateTime? SelectedDate { get => GetValue(SelectedDateProperty); set => SetValue(SelectedDateProperty, value); }
    public DateTime DisplayDate { get => GetValue(DisplayDateProperty); set => SetValue(DisplayDateProperty, value); }
    public DateTime? DisplayDateStart { get => GetValue(DisplayDateStartProperty); set => SetValue(DisplayDateStartProperty, value); }
    public DateTime? DisplayDateEnd { get => GetValue(DisplayDateEndProperty); set => SetValue(DisplayDateEndProperty, value); }
    public DayOfWeek FirstDayOfWeek { get => GetValue(FirstDayOfWeekProperty); set => SetValue(FirstDayOfWeekProperty, value); }
    public string CultureName { get => GetValue(CultureNameProperty); set => SetValue(CultureNameProperty, value); }
    public DateRangeCollection BlackoutDates { get; } = new();
    public event EventHandler? SelectedDateChanged;
    internal event EventHandler? DateCommitted;
    private IDrawingCalendarPresenter? _days; private DrawingButton? _previous, _next, _header;
    private bool _refreshing, _refreshPending, _normalizing, _navigating;
    private int _refreshUpdateDepth;
    public static readonly RoutedCommand ReturnToMonthCommand = new("ReturnToMonth", typeof(DrawingCalendar));
    static DrawingCalendar()
    {
        SelectionKeyBindings.Register<DrawingCalendar>(new SelectionKeyBindings.Entry[]
        {
            new(Key.Left, DrawingListBox.MoveLeftCommand, GestureModifiers.Shift),
            new(Key.Right, DrawingListBox.MoveRightCommand, GestureModifiers.Shift),
            new(Key.Up, DrawingListBox.MoveUpCommand, GestureModifiers.Shift),
            new(Key.Down, DrawingListBox.MoveDownCommand, GestureModifiers.Shift),
            new(Key.Home, DrawingListBox.MoveFirstCommand, GestureModifiers.Shift),
            new(Key.End, DrawingListBox.MoveLastCommand, GestureModifiers.Shift),
            new(Key.PageUp, DrawingListBox.PageUpCommand, GestureModifiers.Shift),
            new(Key.PageDown, DrawingListBox.PageDownCommand, GestureModifiers.Shift),
            new(Key.Enter, DrawingListBox.AcceptCommand, GestureModifiers.Shift),
            new(Key.Escape, ReturnToMonthCommand, GestureModifiers.Shift)
        }, static (calendar, input, _) => calendar.HandleKey(input),
            static (c, target, _, _) => DrawingInputOwnership.BelongsTo(target, c) ||
                c._previous is not null && DrawingInputOwnership.BelongsTo(target, c._previous) ||
                c._next is not null && DrawingInputOwnership.BelongsTo(target, c._next) ||
                c._header is not null && DrawingInputOwnership.BelongsTo(target, c._header));
    }
    public event EventHandler<DrawingSelectionRequestedEventArgs>? SelectionRequested;
    private DrawingSelectionAction? RequestDate(DateTime date, ModifierKeys modifiers, DrawingSelectionAction action)
    {
        var request = new DrawingSelectionRequestedEventArgs(action, modifiers, date, -1);
        SelectionRequested?.Invoke(this, request);
        return request.Cancel || request.Handled || IsDisposed || !IsInputEnabled || !CanSelect(date) ? null : request.Action;
    }
    private CultureInfo? _cultureSource, _culture;
    internal CultureInfo Culture
    {
        get
        {
            var source = CultureName.Length == 0 ? CultureInfo.CurrentCulture : CultureInfo.GetCultureInfo(CultureName);
            if (!ReferenceEquals(source, _cultureSource)) { _cultureSource = source; _culture = GregorianCulture(source); }
            return _culture!;
        }
    }
    internal static CultureInfo GregorianCulture(CultureInfo source)
    {
        if (source.DateTimeFormat.Calendar is GregorianCalendar) return source;
        var calendar = source.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault();
        if (calendar is null) return CultureInfo.InvariantCulture;
        var clone = (CultureInfo)source.Clone(); clone.DateTimeFormat.Calendar = calendar; return clone;
    }
    private DateTime Start => DisplayDateStart ?? DateTime.MinValue;
    private DateTime End => DisplayDateEnd ?? DateTime.MaxValue.Date;
    private DateTime Clamp(DateTime value) => value < Start ? Start : value > End ? End : value;
    public DrawingCalendar()
    {
        RegisterControlCulture(CultureNameProperty);
        SelectedDates = new(date => !IsDisposed && SelectionMode != CalendarSelectionMode.None && CanSelect(date), ValidateSelectedDates);
        SelectedDates.CollectionChanged += DatesChanged;
        Focusable = true; BlackoutDates.CollectionChanged += BlackoutsChanged;
        Refresh();
    }
    private void BlackoutsChanged(object? sender, NotifyCollectionChangedEventArgs e) => Normalize();
    internal bool CanSelect(DateTime date)
    {
        if (date.Date < Start || date.Date > End) return false;
        if (DisabledDate?.Invoke(date.Date) == true) return false;
        foreach (var range in BlackoutDates) if (range.Contains(date)) return false;
        return true;
    }
    public bool SelectDate(DateTime date)
    {
        if (!IsInputEnabled || !CanSelect(date) || SelectionMode == CalendarSelectionMode.None) return false;
        using (BeginRefreshUpdate())
        {
            if (SelectionMode == CalendarSelectionMode.MultipleRange && !_navigating)
            { if (SelectedDates.Contains(date.Date)) SelectedDates.Remove(date.Date); else SelectedDates.Add(date.Date); }
            else SetDates(new[] { date.Date });
            if (!IsDisposed) DisplayDate = date.Date;
        }
        if (!IsDisposed && !_navigating) DateCommitted?.Invoke(this, EventArgs.Empty);
        return !IsDisposed;
    }
    // Keep property/binding/selection notifications synchronous, but populate the
    // month cells once after related range, culture and selection writes settle.
    internal IDisposable BeginRefreshUpdate()
    { _refreshUpdateDepth++; return new RefreshUpdate(this); }
    private sealed class RefreshUpdate(DrawingCalendar owner) : IDisposable
    {
        private DrawingCalendar? _owner = owner;
        public void Dispose()
        {
            var calendar = _owner; _owner = null;
            if (calendar is not null && --calendar._refreshUpdateDepth == 0 && calendar._refreshPending && !calendar.IsDisposed)
                calendar.Refresh();
        }
    }
    private void SelectionChanged()
    {
        using var update = BeginRefreshUpdate();
        if (!_synchronizingDates) SetDates(SelectedDate is { } date ? new[] { date } : Array.Empty<DateTime>());
        Refresh(); SelectedDateChanged?.Invoke(this, EventArgs.Empty);
    }
    private void Normalize()
    {
        if (_normalizing || IsDisposed) return;
        _normalizing = true;
        using var update = BeginRefreshUpdate();
        try { ReCoerceValue(DisplayDateEndProperty); ReCoerceValue(SelectedDateProperty); ReCoerceValue(DisplayDateProperty); }
        finally { _normalizing = false; }
        if (IsDisposed) return;
        var validDates = SelectedDates.Where(CanSelect).OrderBy(date => date).ToArray();
        if (SelectionMode == CalendarSelectionMode.SingleRange)
        {
            var count = validDates.Length == 0 ? 0 : 1;
            while (count < validDates.Length && (validDates[count] - validDates[count - 1]).TotalDays == 1) count++;
            validDates = validDates.Take(count).ToArray();
        }
        SetDates(validDates);
        Refresh();
    }
    public void MoveMonth(int delta)
    {
        if (!IsInputEnabled || delta == 0) return;
        DateTime date;
        try { date = DisplayMode == CalendarMode.Month ? DisplayDate.AddMonths(delta) : DisplayDate.AddYears(delta * (DisplayMode == CalendarMode.Year ? 1 : 10)); } catch (ArgumentOutOfRangeException) { date = delta > 0 ? End : Start; }
        DisplayDate = Clamp(date);
    }
    private void Refresh()
    {
        if (IsDisposed) return;
        if (_refreshing || _refreshUpdateDepth > 0) { _refreshPending = true; return; }
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Calendar.Refresh", nameof(DrawingCalendar));
        using var styles = DrawingStyles.BeginUpdate();
        _refreshing = true;
        using var update = DrawingUpdates.Begin(this);
        try
        {
            do
            {
                _refreshPending = false;
                SetValue(MonthTextKey, DisplayMode switch { CalendarMode.Year => DisplayDate.Year.ToString(Culture), CalendarMode.Decade => $"{DisplayDate.Year / 10 * 10}–{Math.Min(9999, DisplayDate.Year / 10 * 10 + 9)}", _ => DisplayDate.ToString("Y", Culture) });
                if (IsDisposed) return;
                int Period(DateTime date) => DisplayMode switch { CalendarMode.Year => date.Year, CalendarMode.Decade => date.Year / 10, _ => date.Year * 12 + date.Month };
                if (_previous is { IsDisposed: false }) _previous.IsEnabled = Period(DisplayDate) > Period(Start);
                if (_next is { IsDisposed: false }) _next.IsEnabled = Period(DisplayDate) < Period(End);
                SynchronizeHeaderSelectors();
                _days?.Refresh();
                if (!IsDisposed) RefreshCalendarCommands();
            } while (_refreshPending && !IsDisposed);
        }
        finally { _refreshing = false; }
    }
    private void HandleKey(KeyEventArgs e)
    {
        if (e.Handled || e.IsComposing || !IsInputEnabled || (e.Modifiers & ModifierKeys.Alt) != 0 || e.Modifiers.HasPrimary()) return;
        if (DisplayMode != CalendarMode.Month) { HandlePeriodKey(e); return; }
        if (SelectionKeyBindings.ActionKey(e) == Key.Enter) { if (!e.IsRepeat) RequestNavigation(SelectedDate ?? DisplayDate, DisplayDate, e.Modifiers, false); e.Handled = true; return; }
        var current = SelectionMode is CalendarSelectionMode.SingleRange or CalendarSelectionMode.MultipleRange ? DisplayDate : SelectedDate ?? DisplayDate; DateTime target;
        try { target = DrawingFlowLayout.LogicalKey(this, SelectionKeyBindings.ActionKey(e)) switch
        { Key.Left => current.AddDays(-1), Key.Right => current.AddDays(1), Key.Up => current.AddDays(-7), Key.Down => current.AddDays(7),
          Key.PageUp => current.AddMonths(-1), Key.PageDown => current.AddMonths(1), Key.Home => new DateTime(current.Year, current.Month, 1),
          Key.End => new DateTime(current.Year, current.Month, DateTime.DaysInMonth(current.Year, current.Month)), _ => current }; }
        catch (ArgumentOutOfRangeException) { e.Handled = true; return; }
        if (target == current) return;
        var direction = target > current ? 1 : -1;
        // Bounded skip; a whole blacked-out range must not turn a key into an unbounded search.
        for (var i = 0; i < 366 && target >= Start && target <= End; i++)
        {
            if (CanSelect(target))
            {
                _navigating = true;
                try { RequestNavigation(target, current, e.Modifiers, true); }
                finally { _navigating = false; }
                break;
            }
            if (target == DateTime.MinValue || target == DateTime.MaxValue.Date) break;
            target = target.AddDays(direction);
        }
        e.Handled = true;
    }
    private void RequestNavigation(DateTime date, DateTime current, ModifierKeys modifiers, bool moving)
    {
        var extend = moving && (modifiers & ModifierKeys.Shift) != 0 &&
            SelectionMode is CalendarSelectionMode.SingleRange or CalendarSelectionMode.MultipleRange;
        var action = RequestDate(date, modifiers, extend ? DrawingSelectionAction.Extend : DrawingSelectionAction.Replace);
        if (action is DrawingSelectionAction.Extend or DrawingSelectionAction.AppendRange)
            SelectRange(_rangeAnchor ??= current, date, action == DrawingSelectionAction.AppendRange);
        else if (action == DrawingSelectionAction.Replace)
        {
            if (moving) _rangeAnchor = date;
            SelectDate(date);
        }
    }
    private void PreviousClick(object? sender, ClickEventArgs e) => MoveMonth(-1);
    private void NextClick(object? sender, ClickEventArgs e) => MoveMonth(1);
    private void HeaderClick(object? sender, ClickEventArgs e) { if (DisplayMode != CalendarMode.Decade) DisplayMode++; }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e); _days = e.NameScope.Find<IDrawingCalendarPresenter>("PART_Days");
        _previous = e.NameScope.Find<DrawingButton>("PART_PreviousButton"); _next = e.NameScope.Find<DrawingButton>("PART_NextButton");
        _header = e.NameScope.Find<DrawingButton>("PART_HeaderButton"); if (_header is not null) _header.Click += HeaderClick;
        if (_previous is not null) _previous.Click += PreviousClick; if (_next is not null) _next.Click += NextClick;
        if (_days is { } presenter)
        {
            var context = new CalendarPresentationContext(this);
            _daysSession = DrawingPresenterAttachment.Attach(this, presenter, () =>
            { if (ReferenceEquals(_days, presenter)) _days = null; context.Dispose(); }, () => presenter.Attach(context));
        }
        AttachHeaderSelectors(e);
        AttachFooterParts(e);
        Refresh();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        DetachHeaderSelectors();
        DetachFooterParts();
        if (_previous is not null) _previous.Click -= PreviousClick; if (_next is not null) _next.Click -= NextClick;
        if (_header is not null) _header.Click -= HeaderClick; _header = null;
        _days = null; _previous = _next = null;
        var session = _daysSession; _daysSession = null;
        var cleanup = new DrawingNotificationBatch(); cleanup.Dispose(session);
        cleanup.Run(() => base.OnTemplateRemoving(e)); cleanup.ThrowIfAny();
    }
    protected override void OnDispose() { SelectedDates.CollectionChanged -= DatesChanged; BlackoutDates.CollectionChanged -= BlackoutsChanged; base.OnDispose(); }
}
