using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional time-picker part; its editor nodes are supplied by a replaceable XAML template.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_Hour", typeof(DrawingNumericUpDown), DrawingTemplatePartRequirement.Required, CompatibleType = typeof(DrawingListBox), Alias = "PART_HourSelector")]
[DrawingTemplatePart("PART_Minute", typeof(DrawingNumericUpDown), DrawingTemplatePartRequirement.Required, CompatibleType = typeof(DrawingListBox), Alias = "PART_MinuteSelector")]
[DrawingTemplatePart("PART_Second", typeof(DrawingNumericUpDown), DrawingTemplatePartRequirement.Conditional, RequiredWhen = "Owner.UseSeconds", CompatibleType = typeof(DrawingListBox), Alias = "PART_SecondSelector")]
[DrawingTemplatePart("PART_AcceptButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Period", typeof(DrawingToggleButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_PeriodList", typeof(DrawingListBox), DrawingTemplatePartRequirement.Optional, Alias = "PART_PeriodSelector")]
[DrawingTemplatePart("PART_NowButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingTimePickerPresenter : DrawingTemplatedControl
{
    internal DrawingTimePicker? Owner;
    private static readonly BindablePropertyKey<DrawingTimePickerPresenter, bool> UseSecondsKey =
        BindableProperty<DrawingTimePickerPresenter, bool>.CreateReadOnly(nameof(UseSeconds), false);
    private static readonly BindablePropertyKey<DrawingTimePickerPresenter, bool> IsTwelveHourClockKey =
        BindableProperty<DrawingTimePickerPresenter, bool>.CreateReadOnly(nameof(IsTwelveHourClock), false);
    public static readonly BindableProperty<DrawingTimePickerPresenter, bool> UseSecondsProperty = UseSecondsKey.BindableProperty;
    public static readonly BindableProperty<DrawingTimePickerPresenter, bool> IsTwelveHourClockProperty = IsTwelveHourClockKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingTimePickerPresenter, bool> ConfirmationKey = BindableProperty<DrawingTimePickerPresenter, bool>.CreateReadOnly(nameof(IsConfirmationRequired), true);
    public static readonly BindableProperty<DrawingTimePickerPresenter, bool> IsConfirmationRequiredProperty = ConfirmationKey.BindableProperty;
    public bool IsConfirmationRequired => GetValue(IsConfirmationRequiredProperty);
    private static readonly BindablePropertyKey<DrawingTimePickerPresenter, bool> CanConfirmKey = BindableProperty<DrawingTimePickerPresenter, bool>.CreateReadOnly(nameof(CanConfirm), false);
    public static readonly BindableProperty<DrawingTimePickerPresenter, bool> CanConfirmProperty = CanConfirmKey.BindableProperty;
    public bool CanConfirm => GetValue(CanConfirmProperty);
    public bool UseSeconds => GetValue(UseSecondsProperty);
    public bool IsTwelveHourClock => GetValue(IsTwelveHourClockProperty);
    // The owning picker's settings and draft time, published read-only for templates (the presenter is always driven
    // by its DrawingTimePicker; set these on the picker).
    private static readonly BindablePropertyKey<DrawingTimePickerPresenter, string> ClockIdentifierKey =
        BindableProperty<DrawingTimePickerPresenter, string>.CreateReadOnly(nameof(ClockIdentifier), "24HourClock");
    private static readonly BindablePropertyKey<DrawingTimePickerPresenter, int> MinuteIncrementKey =
        BindableProperty<DrawingTimePickerPresenter, int>.CreateReadOnly(nameof(MinuteIncrement), 1);
    private static readonly BindablePropertyKey<DrawingTimePickerPresenter, int> SecondIncrementKey =
        BindableProperty<DrawingTimePickerPresenter, int>.CreateReadOnly(nameof(SecondIncrement), 1);
    private static readonly BindablePropertyKey<DrawingTimePickerPresenter, TimeSpan> TimeKey =
        BindableProperty<DrawingTimePickerPresenter, TimeSpan>.CreateReadOnly(nameof(Time), TimeSpan.Zero);
    public static readonly BindableProperty<DrawingTimePickerPresenter, string> ClockIdentifierProperty = ClockIdentifierKey.BindableProperty;
    public static readonly BindableProperty<DrawingTimePickerPresenter, int> MinuteIncrementProperty = MinuteIncrementKey.BindableProperty;
    public static readonly BindableProperty<DrawingTimePickerPresenter, int> SecondIncrementProperty = SecondIncrementKey.BindableProperty;
    /// <summary>The time being edited (the picker's pending time, else its selected time).</summary>
    public static readonly BindableProperty<DrawingTimePickerPresenter, TimeSpan> TimeProperty = TimeKey.BindableProperty;
    public string ClockIdentifier => GetValue(ClockIdentifierProperty);
    public int MinuteIncrement => GetValue(MinuteIncrementProperty);
    public int SecondIncrement => GetValue(SecondIncrementProperty);
    public TimeSpan Time => GetValue(TimeProperty);
    private DrawingNumericUpDown? _hour, _minute, _second; private DrawingButton? _accept;
    private DrawingToggleButton? _period; private readonly IDisposable _keys;
    public DrawingTimePickerPresenter()
    {
        _keys = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.KeyDown, (_, e) =>
        {
            if (e.Key.Key == Key.Enter && !e.Key.IsComposing && e.Key.Modifiers == ModifierKeys.None &&
                (ReferenceEquals(e.OriginalSource, this) || FromField(e.OriginalSource, _hour) ||
                    FromField(e.OriginalSource, _minute) || FromField(e.OriginalSource, _second) || FromColumn(e.OriginalSource)))
            { if (!e.Key.IsRepeat) Accept(this, new ClickEventArgs(isKeyboardOriginated: true)); e.Key.Handled = e.Handled = true; }
        }, handledEventsToo: true);
    }
    private static bool FromField(IDrawingElement? source, DrawingNumericUpDown? field) => field is not null &&
        (DrawingInputOwnership.BelongsTo(source, field) ||
            field.EditorPart is { } editor && editor.EditingState?.Composition is null && DrawingInputOwnership.BelongsTo(source, editor));
    internal void FocusEditor() => (_hour?.EditorPart as IDrawingElement ?? _hour ?? (IDrawingElement?)_hourList)?.Focus();
    internal void ValidateSecondsMode(bool value) => ValidateTemplateMode("Owner.UseSeconds", value);
    internal void Synchronize(DrawingTimePicker owner)
    {
        ValidateTemplateMode("Owner.UseSeconds", owner.UseSeconds);
        SynchronizeLists(owner);
        var time = owner.PendingTime ?? owner.SelectedTime ?? TimeSpan.Zero;
        var twelve = owner.ClockIdentifier == "12HourClock";
        if (IsDisposed || owner.IsDisposed) return;
        SetValue(CanConfirmKey, owner.CanConfirm);
        if (IsDisposed || owner.IsDisposed) return;
        SetValue(ConfirmationKey, owner.NeedConfirm);
        SetValue(UseSecondsKey, owner.UseSeconds);
        if (owner.IsDisposed || IsDisposed) return;
        SetValue(IsTwelveHourClockKey, twelve);
        if (owner.IsDisposed || IsDisposed) return;
        SetValue(ClockIdentifierKey, owner.ClockIdentifier); SetValue(MinuteIncrementKey, owner.MinuteIncrement);
        SetValue(SecondIncrementKey, owner.SecondIncrement); SetValue(TimeKey, time);
        if (owner.IsDisposed || IsDisposed) return;
        if (_hour is { IsDisposed: false } hour)
        {
            hour.Maximum = twelve ? 12 : 23; if (owner.IsDisposed || IsDisposed || hour.IsDisposed) return;
            hour.Minimum = twelve ? 1 : 0; if (owner.IsDisposed || IsDisposed || hour.IsDisposed) return;
            hour.Value = twelve ? (time.Hours % 12 == 0 ? 12 : time.Hours % 12) : time.Hours;
        }
        if (owner.IsDisposed || IsDisposed) return;
        if (_minute is { IsDisposed: false } minute)
        { minute.Value = time.Minutes; if (owner.IsDisposed || IsDisposed || minute.IsDisposed) return; minute.Increment = owner.MinuteIncrement; }
        if (owner.IsDisposed || IsDisposed) return;
        if (_second is { IsDisposed: false } second)
        {
            second.Value = time.Seconds; if (owner.IsDisposed || IsDisposed || second.IsDisposed) return;
            second.Increment = owner.SecondIncrement;
        }
        if (owner.IsDisposed || IsDisposed) return;
        if (_period is { IsDisposed: false } period)
        { period.IsChecked = time.Hours >= 12; UpdatePeriod(); }
    }
    private void PeriodChanged(object? sender, EventArgs e) => UpdatePeriod();
    private void UpdatePeriod()
    {
        if (_period is not { IsDisposed: false } period || Owner is not { IsDisposed: false } owner) return;
        var culture = owner.CultureName.Length == 0 ? System.Globalization.CultureInfo.CurrentCulture : System.Globalization.CultureInfo.GetCultureInfo(owner.CultureName);
        var label = period.IsChecked == true ? culture.DateTimeFormat.PMDesignator : culture.DateTimeFormat.AMDesignator;
        period.Content = label.Length == 0 ? period.IsChecked == true ? "PM" : "AM" : label;
    }
    private void Accept(object? sender, ClickEventArgs e)
    {
        if (_hourList is not null) { Owner?.Confirm(); return; }
        if (Owner is not { IsDisposed: false, IsInputEnabled: true, IsReadOnly: false, IsDropDownOpen: true } owner ||
            _hour is not { IsDisposed: false } hourPart || _minute is not { IsDisposed: false } minutePart) return;
        var secondPart = _second;
        if (!hourPart.CommitText() || owner.IsDisposed || IsDisposed || hourPart.IsDisposed || minutePart.IsDisposed) return;
        if (!minutePart.CommitText() || owner.IsDisposed || IsDisposed || hourPart.IsDisposed || minutePart.IsDisposed) return;
        if (owner.UseSeconds && (secondPart is not { IsDisposed: false } || !secondPart.CommitText())) return;
        if (owner.IsDisposed || IsDisposed || hourPart.IsDisposed || minutePart.IsDisposed || owner.UseSeconds && secondPart!.IsDisposed) return;
        var hour = (int)Math.Max(owner.ClockIdentifier == "12HourClock" ? 1 : 0, Math.Min(owner.ClockIdentifier == "12HourClock" ? 12 : 23, hourPart.Value ?? 0));
        if (owner.ClockIdentifier == "12HourClock") hour = hour % 12 + ((_period?.IsChecked ?? owner.SelectedTime?.Hours >= 12) == true ? 12 : 0);
        var value = new TimeSpan(hour, (int)Math.Max(0, Math.Min(59, minutePart.Value ?? 0)), owner.UseSeconds ? (int)Math.Max(0, Math.Min(59, secondPart!.Value ?? 0)) : 0);
        if (!owner.IsTimeAllowed(value)) return;
        owner.PendingTime = value; owner.Confirm();
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e); _hour = e.NameScope.Find<DrawingNumericUpDown>("PART_Hour"); _minute = e.NameScope.Find<DrawingNumericUpDown>("PART_Minute");
        _second = e.NameScope.Find<DrawingNumericUpDown>("PART_Second"); _accept = e.NameScope.Find<DrawingButton>("PART_AcceptButton");
        _period = e.NameScope.Find<DrawingToggleButton>("PART_Period"); if (_period is not null) _period.IsCheckedChanged += PeriodChanged;
        if (_accept is not null) _accept.Click += Accept;
        AttachLists(e);
        if (Owner is { IsDisposed: false } owner) Synchronize(owner);
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { DetachLists(); if (_accept is not null) _accept.Click -= Accept; if (_period is not null) _period.IsCheckedChanged -= PeriodChanged; _hour = _minute = _second = null; _accept = null; _period = null; base.OnTemplateRemoving(e); }
    protected override void OnDispose() { _keys.Dispose(); base.OnDispose(); }
}
