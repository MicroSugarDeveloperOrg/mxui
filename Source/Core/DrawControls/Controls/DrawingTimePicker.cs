using System.Globalization;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Nullable time-of-day editor with bounded hour/minute/second spinner selection.</summary>
[DrawingPseudoClasses("hasnotime")]
public partial class DrawingTimePicker : DrawingPickerBase, IDrawingTimePicker
{
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (SelectedTime is null) yield return "hasnotime"; } // :hasnotime
    protected override bool IsPseudoClassSource(MicroSugar.Mxui.Data.BindableProperty property) => property == SelectedTimeProperty || base.IsPseudoClassSource(property);
    public static readonly BindableProperty<DrawingTimePicker, TimeSpan?> SelectedTimeProperty =
        BindableProperty<DrawingTimePicker, TimeSpan?>.Create(nameof(SelectedTime), null,
            validateValue: static (_, v) => v is null || v >= TimeSpan.Zero && v < TimeSpan.FromDays(1), defaultBindingMode: BindingMode.TwoWay,
            propertyChanged: static (p, _, _) => p.SelectionChanged());
    public static readonly BindableProperty<DrawingTimePicker, int> MinuteIncrementProperty =
        BindableProperty<DrawingTimePicker, int>.Create(nameof(MinuteIncrement), 1, validateValue: static (_, v) => v is >= 1 and <= 60, propertyChanged: static (p, _, _) => p.UpdatePresenter());
    public static readonly BindableProperty<DrawingTimePicker, int> SecondIncrementProperty =
        BindableProperty<DrawingTimePicker, int>.Create(nameof(SecondIncrement), 1, validateValue: static (_, v) => v is >= 1 and <= 60, propertyChanged: static (p, _, _) => p.UpdatePresenter());
    public static readonly BindableProperty<DrawingTimePicker, bool> UseSecondsProperty =
        BindableProperty<DrawingTimePicker, bool>.Create(nameof(UseSeconds), false,
            propertyChanging: static (p, _, value) => p._presenter.ValidateSecondsMode(value),
            propertyChanged: static (p, _, _) => { p.RefreshText(); p.UpdatePresenter(); });
    public static readonly BindableProperty<DrawingTimePicker, string> ClockIdentifierProperty =
        BindableProperty<DrawingTimePicker, string>.Create(nameof(ClockIdentifier), "24HourClock",
            validateValue: static (_, v) => v is "24HourClock" or "12HourClock", propertyChanged: static (p, _, _) => { p.RefreshText(); p.UpdatePresenter(); });
    public TimeSpan? SelectedTime { get => GetValue(SelectedTimeProperty); set => SetValue(SelectedTimeProperty, value); }
    public int MinuteIncrement { get => GetValue(MinuteIncrementProperty); set => SetValue(MinuteIncrementProperty, value); }
    public int SecondIncrement { get => GetValue(SecondIncrementProperty); set => SetValue(SecondIncrementProperty, value); }
    public bool UseSeconds { get => GetValue(UseSecondsProperty); set => SetValue(UseSecondsProperty, value); }
    public string ClockIdentifier { get => GetValue(ClockIdentifierProperty); set => SetValue(ClockIdentifierProperty, value); }
    public event EventHandler? SelectedTimeChanged;
    private readonly DrawingTimePickerPresenter _presenter = new();
    private string Format => FormatString ?? (ClockIdentifier == "12HourClock" ? UseSeconds ? "h:mm:ss tt" : "h:mm tt" : UseSeconds ? "HH:mm:ss" : "HH:mm");
    public DrawingTimePicker() { SetPopupContent(_presenter); _presenter.Owner = this; }
    protected override string FormatValue() => SelectedTime is TimeSpan time ? DateTime.Today.Add(time).ToString(Format, Culture) : "";
    protected override bool TryCommitValue(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) { SelectedTime = null; return true; }
        if (!DateTime.TryParseExact(text.Trim(), Format, Culture, DateTimeStyles.None, out var time)) return false;
        if (!IsTimeAllowed(time.TimeOfDay)) return false; SelectedTime = time.TimeOfDay; return true;
    }
    private void SelectionChanged()
    { PendingTime = SelectedTime; using var update = DrawingUpdates.Begin(this); RefreshText(); UpdatePresenter(); SelectedTimeChanged?.Invoke(this, EventArgs.Empty); }
    private void UpdatePresenter() { if (!IsDisposed) { _presenter.Synchronize(this); if (!IsDisposed) RefreshAdditionalPickerCommands(); } }
    protected override void PreparePopup() { _updatingDraft = true; try { PendingTime = SelectedTime ?? DateTime.Now.TimeOfDay; } finally { _updatingDraft = false; } UpdatePresenter(); }
    protected override void FocusPopupContent() => _presenter.FocusEditor();
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == CultureNameProperty && !IsDisposed) UpdatePresenter(); }
    protected override void OnDispose() { _presenter.Owner = null; base.OnDispose(); }
}
