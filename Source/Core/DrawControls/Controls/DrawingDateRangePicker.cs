using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Two-click inclusive range selection using one retained calendar and no extra surface.</summary>
[DrawingTemplatePart("PART_EndTextBox", typeof(IDrawingTextEditorPart), DrawingTemplatePartRequirement.Optional)]
public class DrawingDateRangePicker : DrawingPickerBase, IDrawingDateRangePicker
{
    public static readonly BindableProperty<DrawingDateRangePicker, DateRange?> SelectedRangeProperty =
        BindableProperty<DrawingDateRangePicker, DateRange?>.Create(nameof(SelectedRange), null, defaultBindingMode: BindingMode.TwoWay,
            coerceValue: static (picker, range) => range is { } value && !picker.IsAllowed(value) ? null : range,
            propertyChanged: static (picker, _, _) => picker.RangeChanged());
    public static readonly BindableProperty<DrawingDateRangePicker, DateTime?> StartDateProperty =
        BindableProperty<DrawingDateRangePicker, DateTime?>.Create(nameof(StartDate), null, defaultBindingMode: BindingMode.TwoWay,
            coerceValue: static (picker, date) => date is { } value && picker.IsAllowedDate(value) ? value.Date : null,
            propertyChanged: static (picker, _, _) => picker.EndpointChanged());
    public static readonly BindableProperty<DrawingDateRangePicker, DateTime?> EndDateProperty =
        BindableProperty<DrawingDateRangePicker, DateTime?>.Create(nameof(EndDate), null, defaultBindingMode: BindingMode.TwoWay,
            coerceValue: static (picker, date) => date is { } value && picker.IsAllowedDate(value) ? value.Date : null,
            propertyChanged: static (picker, _, _) => picker.EndpointChanged());
    public static readonly BindableProperty<DrawingDateRangePicker, string> StartPlaceholderTextProperty =
        BindableProperty<DrawingDateRangePicker, string>.Create(nameof(StartPlaceholderText), "开始日期");
    public static readonly BindableProperty<DrawingDateRangePicker, string> EndPlaceholderTextProperty =
        BindableProperty<DrawingDateRangePicker, string>.Create(nameof(EndPlaceholderText), "结束日期");
    public static readonly BindableProperty<DrawingDateRangePicker, string> FormatStringProperty =
        BindableProperty<DrawingDateRangePicker, string>.Create(nameof(FormatString), "yyyy-MM-dd",
            validateValue: static (_, value) => ValidFormat(value), propertyChanged: static (picker, _, _) => picker.RefreshText());
    public static readonly BindableProperty<DrawingDateRangePicker, DateTime?> DisplayDateStartProperty =
        BindableProperty<DrawingDateRangePicker, DateTime?>.Create(nameof(DisplayDateStart), null, coerceValue: static (_, date) => date?.Date,
            propertyChanged: static (picker, _, _) => picker.Normalize());
    public static readonly BindableProperty<DrawingDateRangePicker, DateTime?> DisplayDateEndProperty =
        BindableProperty<DrawingDateRangePicker, DateTime?>.Create(nameof(DisplayDateEnd), null, coerceValue: static (picker, date) => date is { } value && value.Date < picker.DisplayDateStart ? picker.DisplayDateStart : date?.Date,
            propertyChanged: static (picker, _, _) => picker.Normalize());
    public DateRange? SelectedRange { get => GetValue(SelectedRangeProperty); set => SetValue(SelectedRangeProperty, value); }
    public DateTime? StartDate { get => GetValue(StartDateProperty); set => SetValue(StartDateProperty, value); }
    public DateTime? EndDate { get => GetValue(EndDateProperty); set => SetValue(EndDateProperty, value); }
    public string StartPlaceholderText { get => GetValue(StartPlaceholderTextProperty); set => SetValue(StartPlaceholderTextProperty, value); }
    public string EndPlaceholderText { get => GetValue(EndPlaceholderTextProperty); set => SetValue(EndPlaceholderTextProperty, value); }
    public DrawingCalendar Calendar => _calendar;
    /// <summary>Borrowed second editor when provided by the active template; legacy single-editor templates remain supported.</summary>
    public IDrawingTextEditorPart? EndEditorPart => _endSession is { IsActive: true } session ? session.Editor : null;
    protected override IDrawingTextEditorPart? FocusEditorPart => _endFocused ? EndEditorPart ?? base.FocusEditorPart : base.FocusEditorPart;
    protected override bool OwnsEditor(IDrawingElement? source) => base.OwnsEditor(source) || EndEditorPart is { } end && DrawingInputOwnership.BelongsTo(source, end);
    public string FormatString { get => GetValue(FormatStringProperty); set => SetValue(FormatStringProperty, value); }
    public DateTime? DisplayDateStart { get => GetValue(DisplayDateStartProperty); set => SetValue(DisplayDateStartProperty, value); }
    public DateTime? DisplayDateEnd { get => GetValue(DisplayDateEndProperty); set => SetValue(DisplayDateEndProperty, value); }
    public DateRangeCollection BlackoutDates => _calendar.BlackoutDates;
    public event EventHandler? SelectedRangeChanged;
    private readonly DrawingCalendar _calendar = new() { SelectionMode = CalendarSelectionMode.SingleRange };
    private DateTime? _anchor;
    private bool _syncing, _normalizing;
    private bool _syncEndpoints, _syncEditors, _endFocused;
    private DrawingTextEditorSession? _endSession;
    private IDrawingTextEditorPart? _startFocusEditor;
    private DrawingScene? _focusScene;
    private bool _commitAfterFocus;
    private CultureInfo? _cultureSource, _culture;
    protected override CultureInfo Culture
    {
        get { var source = base.Culture; if (!ReferenceEquals(source, _cultureSource)) { _cultureSource = source; _culture = DrawingCalendar.GregorianCulture(source); } return _culture!; }
    }
    public DrawingDateRangePicker()
    { SetPopupContent(_calendar); _calendar.DateCommitted += CalendarCommitted; _calendar.RangeCommitted += CalendarRangeCommitted; BlackoutDates.CollectionChanged += BlackoutsChanged; Popup.Closed += Closed; }
    private static bool ValidFormat(string value)
    { if (string.IsNullOrEmpty(value)) return false; try { DateTime.Today.ToString(value, CultureInfo.InvariantCulture); return true; } catch (FormatException) { return false; } }
    private bool IsAllowed(DateRange range)
    {
        if (range.Start < (DisplayDateStart ?? DateTime.MinValue) || range.End > (DisplayDateEnd ?? DateTime.MaxValue.Date) || (range.End - range.Start).TotalDays >= 100000) return false;
        foreach (var blackout in BlackoutDates) if (blackout.Start <= range.End && blackout.End >= range.Start) return false;
        return true;
    }
    private bool IsAllowedDate(DateTime date) => IsAllowed(new(date, date));
    private void RangeChanged()
    {
        if (!_syncEndpoints)
        {
            _syncEndpoints = true;
            try { StartDate = SelectedRange?.Start; if (!IsDisposed) EndDate = SelectedRange?.End; }
            finally { _syncEndpoints = false; }
        }
        if (IsDisposed) return; RefreshText(); if (IsDisposed) return;
        SyncCalendar(); if (!IsDisposed) SelectedRangeChanged?.Invoke(this, EventArgs.Empty);
    }
    private void EndpointChanged()
    {
        if (_syncEndpoints || IsDisposed) return;
        _syncEndpoints = true;
        try { SelectedRange = StartDate is { } start && EndDate is { } end && end >= start && IsAllowed(new(start, end)) ? new(start, end) : null; }
        finally { _syncEndpoints = false; }
        if (!IsDisposed) { RefreshText(); SyncCalendar(); }
    }
    private void BlackoutsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args) => Normalize();
    private void Normalize()
    {
        if (_normalizing || IsDisposed) return;
        _normalizing = true;
        try { ReCoerceValue(DisplayDateEndProperty); if (IsDisposed) return; ReCoerceValue(StartDateProperty); if (IsDisposed) return; ReCoerceValue(EndDateProperty); if (IsDisposed) return; ReCoerceValue(SelectedRangeProperty); if (!IsDisposed) SyncCalendar(); }
        finally { _normalizing = false; }
    }
    protected override string FormatValue() => StartDate is null && EndDate is null ? "" :
        (StartDate?.ToString(FormatString, Culture) ?? "") + " .. " + (EndDate?.ToString(FormatString, Culture) ?? "");
    protected override bool TryCommitValue(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) { SetEndpoints(null, null); return true; }
        var parts = text.Split(new[] { ".." }, StringSplitOptions.None);
        if (parts.Length != 2 || !ParseEndpoint(parts[0], out var start) || !ParseEndpoint(parts[1], out var end) ||
            start is { } from && end is { } to && (to < from || !IsAllowed(new(from, to)))) return false;
        SetEndpoints(start, end); return true;
    }
    private bool ParseEndpoint(string text, out DateTime? date)
    {
        date = null; if (string.IsNullOrWhiteSpace(text)) return true;
        if (!DateTime.TryParseExact(text.Trim(), FormatString, Culture, DateTimeStyles.None, out var value) || !IsAllowedDate(value)) return false;
        date = value; return true;
    }
    private void SetEndpoints(DateTime? start, DateTime? end)
    {
        _syncEndpoints = true;
        try { StartDate = start; if (!IsDisposed) EndDate = end; }
        finally { _syncEndpoints = false; }
        if (!IsDisposed) EndpointChanged();
    }
    protected override void UpdateEditor()
    {
        if (EndEditorPart is not { } end || EditorPart is not { } start) { base.UpdateEditor(); return; }
        if (_syncEditors) return;
        _syncEditors = true;
        try
        {
            var parts = Text.Split(new[] { ".." }, StringSplitOptions.None);
            start.Text = parts[0].Trim();
            if (!IsDisposed && ReferenceEquals(EndEditorPart, end)) end.Text = parts.Length == 2 ? parts[1].Trim() : "";
        }
        finally { _syncEditors = false; }
    }
    protected override void OnEditorTextChanged(object? sender, EventArgs e)
    {
        if (EndEditorPart is not { } end || EditorPart is not { } start) { base.OnEditorTextChanged(sender, e); return; }
        if (_syncEditors || IsDisposed || !IsInputEnabled || IsReadOnly) return;
        // A draft may itself contain the legacy aggregate separator. Keep both
        // real editor texts intact until validation or an explicit value refresh.
        _syncEditors = true;
        try { Text = string.IsNullOrWhiteSpace(start.Text) && string.IsNullOrWhiteSpace(end.Text) ? "" : start.Text + " .. " + end.Text; }
        finally { _syncEditors = false; }
    }
    protected override void OnEditorTextLostFocus(object? sender, EventArgs e)
    {
        if (EndEditorPart is not null && _focusScene is not null) _commitAfterFocus = true;
        else base.OnEditorTextLostFocus(sender, e);
    }
    private void FocusTransferred(object? sender, EventArgs e)
    {
        if (!_commitAfterFocus) return; _commitAfterFocus = false;
        if (!IsDisposed && !IsDropDownOpen && !OwnsEditor(_focusScene?.FocusedElement)) CommitText();
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    {
        if (_focusScene is not null) _focusScene.InputFocusChanged -= FocusTransferred;
        _focusScene = null; _commitAfterFocus = false;
        base.OnVisualRootChanged(e);
        if (!IsDisposed && VisualRoot is DrawingScene scene) { _focusScene = scene; scene.InputFocusChanged += FocusTransferred; }
    }
    private void StartFocused(object? sender, EventArgs e) => _endFocused = false;
    private void EndFocused(object? sender, EventArgs e) => _endFocused = true;
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (IsDisposed || !ReferenceEquals(TemplateNameScope, e.NameScope)) return;
        if (e.NameScope.Find<IDrawingTextEditorPart>("PART_EndTextBox") is { } end && !ReferenceEquals(end, EditorPart))
        {
            _endSession = DrawingTextEditorSession.Attach(this, e, end, ReservesEditorKey, OnEditorTextChanged, OnEditorTextLostFocus);
            if (!_endSession.IsActive) return;
            end.GotFocus += EndFocused;
            _startFocusEditor = EditorPart;
            if (_startFocusEditor is { } start) start.GotFocus += StartFocused;
            _endSession.Initialize(UpdateEditor);
        }
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        var end = _endSession?.Editor; var start = _startFocusEditor; var session = _endSession; _endSession = null; _startFocusEditor = null; _endFocused = false;
        var cleanup = new DrawingNotificationBatch();
        if (end is not null) cleanup.Run(() => end.GotFocus -= EndFocused);
        if (start is not null) cleanup.Run(() => start.GotFocus -= StartFocused);
        cleanup.Dispose(session); cleanup.Run(() => base.OnTemplateRemoving(e)); cleanup.ThrowIfAny();
    }
    private void SyncCalendar()
    {
        if (_syncing || IsDisposed) return; _syncing = true;
        try
        {
            using var update = _calendar.BeginRefreshUpdate();
            _calendar.DisplayDateStart = DisplayDateStart; if (IsDisposed) return;
            _calendar.DisplayDateEnd = DisplayDateEnd; if (IsDisposed) return;
            _calendar.CultureName = CultureName; if (IsDisposed) return;
            if (SelectedRange is { } range) _calendar.SelectRange(range.Start, range.End);
            else _calendar.SelectedDate = StartDate ?? EndDate;
            if (!IsDisposed && !IsDropDownOpen && (StartDate ?? EndDate) is { } display) _calendar.DisplayDate = display;
        }
        finally { _syncing = false; }
    }
    private void CalendarCommitted(object? sender, EventArgs args)
    {
        if (_syncing || _calendar.SelectedDate is not { } date || IsDisposed || !IsInputEnabled || IsReadOnly || !IsDropDownOpen) return;
        if (_anchor is null) { _anchor = date; return; }
        var range = new DateRange(date < _anchor.Value ? date : _anchor.Value, date > _anchor.Value ? date : _anchor.Value);
        if (!IsAllowed(range)) return;
        _anchor = null; SelectedRange = range; if (!IsDisposed) IsDropDownOpen = false;
    }
    private void Closed(object? sender, EventArgs args) => _anchor = null;
    private void CalendarRangeCommitted(object? sender, EventArgs args)
    {
        if (_syncing || IsDisposed || !IsInputEnabled || IsReadOnly || !IsDropDownOpen || _calendar.SelectedDates.Count == 0) return;
        var range = new DateRange(_calendar.SelectedDates[0], _calendar.SelectedDates[_calendar.SelectedDates.Count - 1]);
        if (!IsAllowed(range)) return;
        _anchor = null; SelectedRange = range; if (!IsDisposed) IsDropDownOpen = false;
    }
    protected override void PreparePopup() { _anchor = null; _calendar.ResetRangeGesture(); SyncCalendar(); if (!IsDisposed && (StartDate ?? EndDate) is { } display) _calendar.DisplayDate = display; }
    protected override void FocusPopupContent() => _calendar.Focus();
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == CultureNameProperty && !IsDisposed) SyncCalendar(); }
    protected override void OnDispose()
    {
        if (_focusScene is not null) _focusScene.InputFocusChanged -= FocusTransferred;
        _focusScene = null; _commitAfterFocus = false;
        _calendar.DateCommitted -= CalendarCommitted; _calendar.RangeCommitted -= CalendarRangeCommitted; BlackoutDates.CollectionChanged -= BlackoutsChanged; Popup.Closed -= Closed; base.OnDispose();
    }
}
