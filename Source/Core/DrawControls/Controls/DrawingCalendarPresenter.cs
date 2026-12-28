using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional retained calendar part: seven weekday labels and exactly 42 reusable day buttons.</summary>
public class DrawingCalendarPresenter : DrawingUniformGrid, IDrawingCalendarPresenter
{
    private IDrawingCalendarPresentationContext? _context;
    private readonly DrawingTextBlock[] _headers = new DrawingTextBlock[7];
    private readonly DrawingCalendarDayButton[] _days = new DrawingCalendarDayButton[42];
    private System.Globalization.CultureInfo? _culture;
    private DayOfWeek? _firstDay;
    private DrawingCalendarPeriodButton[]? _periods;
    public DrawingCalendarPresenter()
    {
        Rows = 7; Columns = 7;
        for (var i = 0; i < 7; i++) { _headers[i] = new DrawingTextBlock { TextAlignment = Rendering.TextLayoutAlignment.Center }; Children.Add(_headers[i]); }
        for (var i = 0; i < 42; i++) { _days[i] = new DrawingCalendarDayButton(); Children.Add(_days[i]); }
    }
    public IDisposable Attach(IDrawingCalendarPresentationContext owner)
    {
        if (owner is null) throw new ArgumentNullException(nameof(owner));
        if (IsDisposed || !owner.IsActive) throw new ObjectDisposedException(nameof(DrawingCalendarPresenter));
        if (_context is not null) throw new InvalidOperationException("Presenter is already attached.");
        _context = owner; var lease = new Attachment(this, owner);
        try { InitializeOwner(owner); Refresh(); return lease; }
        catch (Exception error)
        { var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error); cleanup.Run(lease.Dispose); cleanup.ThrowIfAny(); throw; }
    }
    private sealed class Attachment(DrawingCalendarPresenter presenter, IDrawingCalendarPresentationContext context) : IDisposable
    {
        private DrawingCalendarPresenter? _presenter = presenter;
        public void Dispose()
        { var current = _presenter; _presenter = null; if (current is not null && ReferenceEquals(current._context, context)) { current._context = null; current.ClearOwner(); } }
    }
    public void Refresh() { if (!IsDisposed && _context is { IsActive: true } context) Refresh(context); }
    /// <summary>Whether a cell belongs to this active retained presenter, without generating or realizing children.</summary>
    public bool OwnsCell(IDrawingElement cell) => !IsDisposed && _context is { IsActive: true } context &&
        (cell is DrawingCalendarDayButton day && ReferenceEquals(day.Owner, context) && Array.IndexOf(_days, day) >= 0 ||
         cell is DrawingCalendarPeriodButton period && ReferenceEquals(period.Owner, context) && _periods is not null && Array.IndexOf(_periods, period) >= 0);
    private void InitializeOwner(IDrawingCalendarPresentationContext owner)
    {
        // These runtime-created children can be visited while the outer calendar
        // template is still detached. After publication, refresh their complete
        // resource ancestry once; the outer ancestry walk may already have visited
        // them and must not be relied upon to initialize their implicit themes.
        foreach (var header in _headers)
        {
            if (IsDisposed || !owner.IsActive) return;
            if (!header.IsDisposed) header.RefreshControlTheme(resourceAncestryChanged: true);
        }
        foreach (var day in _days)
        {
            if (IsDisposed || !owner.IsActive) return;
            if (!day.IsDisposed) day.RefreshControlTheme(resourceAncestryChanged: true);
        }
    }
    private void Refresh(IDrawingCalendarPresentationContext owner)
    {
        using var styles = DrawingStyles.BeginUpdate();
        var monthMode = owner.DisplayMode == CalendarMode.Month;
        foreach (var header in _headers) { if (IsDisposed || !owner.IsActive) return; header.IsVisible = monthMode; }
        foreach (var day in _days) { if (IsDisposed || !owner.IsActive) return; day.IsVisible = monthMode; }
        if (_periods is not null) foreach (var period in _periods) { if (IsDisposed || !owner.IsActive) return; period.IsVisible = !monthMode; }
        Rows = monthMode ? 7 : 4; Columns = monthMode ? 7 : 3;
        if (!monthMode) { RefreshPeriods(owner); return; }
        var month = new DateTime(owner.DisplayDate.Year, owner.DisplayDate.Month, 1);
        var offset = ((int)month.DayOfWeek - (int)owner.FirstDayOfWeek + 7) % 7;
        var today = DateTime.Today;
        var culture = owner.Culture;
        var cultureChanged = !ReferenceEquals(_culture, culture);
        if (cultureChanged || _firstDay != owner.FirstDayOfWeek)
            for (var i = 0; i < 7 && !IsDisposed && owner.IsActive; i++)
                _headers[i].Text = culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)(((int)owner.FirstDayOfWeek + i) % 7));
        for (var i = 0; i < 42 && !IsDisposed && owner.IsActive; i++)
        {
            var ticks = month.Ticks + (i - offset) * TimeSpan.TicksPerDay;
            var date = ticks >= 0 && ticks <= DateTime.MaxValue.Ticks ? new DateTime(ticks) : (DateTime?)null;
            var day = _days[i]; if (day.IsDisposed) continue;
            var cell = owner as IDrawingCalendarCellPresentationContext;
            var template = cell?.CellTemplate;
            day.SetHasCellContent(template is not null);
            var templateChanged = !ReferenceEquals(day.ContentTemplate, template);
            if (templateChanged) day.ContentTemplate = template;
            // Selection/range changes do not change the day labels. Preserve
            // their text nodes and avoid formatting/setting all 42 labels again.
            if (day.Date != date || !ReferenceEquals(day.Owner, owner) || cultureChanged || templateChanged)
            {
                day.Owner = owner; day.Date = date;
                day.DateText = date?.Day.ToString(culture) ?? "";
                day.Content = template is not null && date is { } cellDate ? cell!.GetCellContent(cellDate) : day.DateText;
                if (day.IsDisposed || !owner.IsActive || IsDisposed) return;
                day.AutomationName = date?.ToString("D", culture);
            }
            if (template is not null && date is { } contentDate) day.Content = cell!.GetCellContent(contentDate);
            if (day.IsDisposed || !owner.IsActive || IsDisposed) return;
            var enabled = date is DateTime d && owner.CanSelect(d);
            if (day.IsEnabled != enabled) day.IsEnabled = enabled;
            if (day.IsDisposed || !owner.IsActive || IsDisposed) return;
            var selected = date is { } selectedDate && owner.IsDateSelected(selectedDate);
            if (day.IsSelected != selected) day.IsSelected = selected;
            if (day.IsDisposed || !owner.IsActive || IsDisposed) return;
            var currentMonth = date?.Month == month.Month;
            if (day.IsCurrentMonth != currentMonth) day.IsCurrentMonth = currentMonth;
            if (day.IsDisposed || !owner.IsActive || IsDisposed) return;
            var isToday = date == today && owner is not IDrawingCalendarTodayHighlight { IsTodayHighlighted: false };
            if (day.IsToday != isToday) day.IsToday = isToday;
            var blackout = date is { } blackoutDate && owner is IDrawingCalendarBlackoutContext blackouts && blackouts.IsBlackout(blackoutDate);
            if (day.IsBlackout != blackout) day.IsBlackout = blackout;
        }
        _culture = culture; _firstDay = owner.FirstDayOfWeek;
    }
    private void RefreshPeriods(IDrawingCalendarPresentationContext owner)
    {
        if (_periods is null)
        {
            // Publish a fully initialized retained array before observable tree callbacks.
            _periods = Enumerable.Range(0, 12).Select(_ => new DrawingCalendarPeriodButton()).ToArray();
            foreach (var button in _periods)
            { if (IsDisposed || !owner.IsActive) return; Children.Add(button); if (IsDisposed || !owner.IsActive) return; button.RefreshControlTheme(resourceAncestryChanged: true); }
        }
        var quarter = (owner as IDrawingCalendarCellPresentationContext)?.SelectionUnit == DrawingDatePickerKind.Quarter && owner.DisplayMode == CalendarMode.Year;
        if (quarter) { Rows = 2; Columns = 2; }
        var decade = owner.DisplayDate.Year / 10 * 10;
        for (var i = 0; i < 12 && !IsDisposed && owner.IsActive; i++)
        {
            var year = owner.DisplayMode == CalendarMode.Year ? owner.DisplayDate.Year : decade - 1 + i;
            var button = _periods[i]; button.Owner = owner; button.IsVisible = !quarter || i < 4;
            if (!button.IsVisible) continue;
            if (year is < 1 or > 9999) { button.IsEnabled = false; button.Content = ""; button.Date = null; continue; }
            var date = new DateTime(year, owner.DisplayMode == CalendarMode.Year ? quarter ? i * 3 + 1 : i + 1 : 1, 1);
            button.Date = date;
            button.ContentTemplate = owner.DisplayMode == CalendarMode.Year ? (owner as IDrawingCalendarCellPresentationContext)?.MonthCellTemplate : null;
            button.Content = quarter ? "Q" + (i + 1).ToString(owner.Culture) : button.ContentTemplate is not null ? (owner as IDrawingCalendarCellPresentationContext)?.GetMonthCellContent(date) : owner.DisplayMode == CalendarMode.Year ? date.ToString("MMM", owner.Culture) : year.ToString(owner.Culture);
            var end = owner.DisplayMode == CalendarMode.Year ? quarter ? new DateTime(year, date.Month + 2, DateTime.DaysInMonth(year, date.Month + 2)) : date.AddDays(DateTime.DaysInMonth(year, date.Month) - 1) : new DateTime(year, 12, 31);
            button.IsEnabled = end >= (owner.DisplayDateStart ?? DateTime.MinValue) && date <= (owner.DisplayDateEnd ?? DateTime.MaxValue.Date);
            button.AutomationName = owner.DisplayMode == CalendarMode.Year ? date.ToString("Y", owner.Culture) : button.Content as string;
        }
    }
    internal void ClearOwner() { foreach (var day in _days) day.Owner = null; if (_periods is not null) foreach (var period in _periods) period.Owner = null; }
    protected override void OnDispose()
    {
        _context = null; ClearOwner(); var cleanup = new DrawingNotificationBatch();
        foreach (var day in _days) cleanup.Run(day.Dispose); foreach (var header in _headers) cleanup.Run(header.Dispose);
        if (_periods is not null) foreach (var period in _periods) cleanup.Dispose(period);
        cleanup.Run(base.OnDispose); cleanup.ThrowIfAny();
    }
}
[DrawingPseudoClasses("outside", "selected", "today", "inactive", "blackout", "dayfocused")]
public class DrawingCalendarDayButton : DrawingButton
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingCalendarDayButton);
    private ModifierKeys _pressModifiers;
    public DrawingCalendarDayButton()
    {
        PointerPressed += (_, args) => _pressModifiers = args.Modifiers;
        PointerCancelled += (_, _) => _pressModifiers = ModifierKeys.None;
        LostFocus += (_, _) => _pressModifiers = ModifierKeys.None;
        PointerPressed += (_, args) => CalendarDayButtonMouseDown?.Invoke(this, args);
        PointerReleased += (_, args) => CalendarDayButtonMouseUp?.Invoke(this, args);
    }
    /// <summary>A pointer pressed / released on this day (standard CalendarDayButtonMouseDown / MouseUp).</summary>
    public event EventHandler<MicroSugar.Mxui.Input.PointerEventArgs>? CalendarDayButtonMouseDown;
    public event EventHandler<MicroSugar.Mxui.Input.PointerEventArgs>? CalendarDayButtonMouseUp;
    internal static readonly BindablePropertyKey<DrawingCalendarDayButton, bool> HasCellContentKey = BindableProperty<DrawingCalendarDayButton, bool>.CreateReadOnly(nameof(HasCellContent), false);
    public static readonly BindableProperty<DrawingCalendarDayButton, bool> HasCellContentProperty = HasCellContentKey.BindableProperty;
    internal void SetHasCellContent(bool value) => SetValue(HasCellContentKey, value);
    public bool HasCellContent => GetValue(HasCellContentProperty);
    public static readonly BindableProperty<DrawingCalendarDayButton, bool> IsSelectedProperty = Flag(nameof(IsSelected));
    public static readonly BindableProperty<DrawingCalendarDayButton, bool> IsCurrentMonthProperty = Flag(nameof(IsCurrentMonth));
    public static readonly BindableProperty<DrawingCalendarDayButton, bool> IsTodayProperty = Flag(nameof(IsToday));
    /// <summary>Standard CalendarDayButton :blackout: the date is one of the calendar's BlackoutDates.</summary>
    public static readonly BindableProperty<DrawingCalendarDayButton, bool> IsBlackoutProperty = Flag(nameof(IsBlackout));
    public bool IsBlackout { get => GetValue(IsBlackoutProperty); set => SetValue(IsBlackoutProperty, value); }
    private static BindableProperty<DrawingCalendarDayButton, bool> Flag(string name) => BindableProperty<DrawingCalendarDayButton, bool>.Create(name, false, options: BindablePropertyOptions.AffectsRender);
    public bool IsSelected { get => GetValue(IsSelectedProperty); set => SetValue(IsSelectedProperty, value); }
    public bool IsCurrentMonth { get => GetValue(IsCurrentMonthProperty); set => SetValue(IsCurrentMonthProperty, value); }
    public bool IsToday { get => GetValue(IsTodayProperty); set => SetValue(IsTodayProperty, value); }
    private static readonly BindablePropertyKey<DrawingCalendarDayButton, DateTime?> DateKey = BindableProperty<DrawingCalendarDayButton, DateTime?>.CreateReadOnly(nameof(Date), null);
    public static readonly BindableProperty<DrawingCalendarDayButton, DateTime?> DateProperty = DateKey.BindableProperty;
    public DateTime? Date { get => GetValue(DateProperty); internal set => SetValue(DateKey, value); }
    public static readonly BindableProperty<DrawingCalendarDayButton, string> DateTextProperty = BindableProperty<DrawingCalendarDayButton, string>.Create(nameof(DateText), "");
    public string DateText { get => GetValue(DateTextProperty); internal set => SetValue(DateTextProperty, value); }
    internal IDrawingCalendarPresentationContext? Owner;
    public override void OnClick(ClickEventArgs? e = null)
    {
        var modifiers = e?.IsKeyboardOriginated == true ? ModifierKeys.None : _pressModifiers;
        _pressModifiers = ModifierKeys.None;
        if (!IsEnabledEffective || Owner is not { IsActive: true } owner || Date is not DateTime date) return;
        var accepted = owner is ICalendarDateInput input
            ? input.SelectDateGesture(date, modifiers)
            : owner.SelectDateGesture(date, (modifiers & ModifierKeys.Shift) != 0);
        if (accepted && !IsDisposed) base.OnClick(e);
    }
    public override void OnKeyDown(KeyEventArgs args)
    { base.OnKeyDown(args); if (!args.Handled && IsInputEnabled) Owner?.HandleKey(args); }
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var s in base.GetStyleStates()) yield return s; if (IsSelected) yield return "selected"; if (IsToday) yield return "today";
        // Standard :inactive (another month; Mxui themes also read :outside), :blackout and :dayfocused (keyboard focus on the day).
        if (!IsCurrentMonth) { yield return "outside"; yield return "inactive"; }
        if (IsBlackout) yield return "blackout";
        if (IsFocused) yield return "dayfocused";
    }
}
public class DrawingCalendarPeriodButton : DrawingButton
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingCalendarPeriodButton);
    public override void OnKeyDown(KeyEventArgs args)
    { base.OnKeyDown(args); if (!args.Handled && IsInputEnabled) Owner?.HandleKey(args); }
    internal IDrawingCalendarPresentationContext? Owner; internal DateTime? Date;
    public override void OnClick(ClickEventArgs? e = null)
    { if (IsEnabledEffective && Owner is { IsActive: true } owner && Date is { } date) { if (owner.SelectPeriod(date) && !IsDisposed) base.OnClick(e); } }
}

internal interface ICalendarDateInput
{
    bool SelectDateGesture(DateTime date, ModifierKeys modifiers);
}
