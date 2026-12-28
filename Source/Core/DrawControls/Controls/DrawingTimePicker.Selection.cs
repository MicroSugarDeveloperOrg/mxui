using MicroSugar.Mxui.Input;
using System.Globalization;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls;
public partial class DrawingTimePicker
{
    public static readonly BindableProperty<DrawingTimePicker, bool> NeedConfirmProperty = BindableProperty<DrawingTimePicker, bool>.Create(nameof(NeedConfirm), true, propertyChanged: static (p, _, _) => p.UpdatePresenter());
    public static readonly BindableProperty<DrawingTimePicker, TimeSpan?> PendingTimeProperty = BindableProperty<DrawingTimePicker, TimeSpan?>.Create(nameof(PendingTime), null, validateValue: static (_, v) => v is null || v >= TimeSpan.Zero && v < TimeSpan.FromDays(1), defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.DraftChanged());
    public static readonly BindableProperty<DrawingTimePicker, string?> FormatStringProperty = BindableProperty<DrawingTimePicker, string?>.Create(nameof(FormatString), null, validateValue: static (_, v) => ValidTimeFormat(v), propertyChanged: static (p, _, _) => p.RefreshText());
    public static readonly BindableProperty<DrawingTimePicker, int> HourIncrementProperty = BindableProperty<DrawingTimePicker, int>.Create(nameof(HourIncrement), 1, validateValue: static (_, v) => v is >= 1 and <= 24, propertyChanged: static (p, _, _) => p.UpdatePresenter());
    public static readonly BindableProperty<DrawingTimePicker, Func<int, bool>?> DisabledHoursProperty = BindableProperty<DrawingTimePicker, Func<int, bool>?>.Create(nameof(DisabledHours), null, propertyChanged: static (p, _, _) => p.UpdatePresenter());
    public static readonly BindableProperty<DrawingTimePicker, Func<int, int, bool>?> DisabledMinutesProperty = BindableProperty<DrawingTimePicker, Func<int, int, bool>?>.Create(nameof(DisabledMinutes), null, propertyChanged: static (p, _, _) => p.UpdatePresenter());
    public static readonly BindableProperty<DrawingTimePicker, Func<int, int, int, bool>?> DisabledSecondsProperty = BindableProperty<DrawingTimePicker, Func<int, int, int, bool>?>.Create(nameof(DisabledSeconds), null, propertyChanged: static (p, _, _) => p.UpdatePresenter());
    public bool NeedConfirm { get => GetValue(NeedConfirmProperty); set => SetValue(NeedConfirmProperty, value); }
    public TimeSpan? PendingTime { get => GetValue(PendingTimeProperty); set => SetValue(PendingTimeProperty, value); }
    public string? FormatString { get => GetValue(FormatStringProperty); set => SetValue(FormatStringProperty, value); }
    public int HourIncrement { get => GetValue(HourIncrementProperty); set => SetValue(HourIncrementProperty, value); }
    public Func<int, bool>? DisabledHours { get => GetValue(DisabledHoursProperty); set => SetValue(DisabledHoursProperty, value); }
    public Func<int, int, bool>? DisabledMinutes { get => GetValue(DisabledMinutesProperty); set => SetValue(DisabledMinutesProperty, value); }
    public Func<int, int, int, bool>? DisabledSeconds { get => GetValue(DisabledSecondsProperty); set => SetValue(DisabledSecondsProperty, value); }
    private Command? _confirmTimeCommand, _nowTimeCommand;
    private bool _updatingDraft;
    public ICommand ConfirmCommand => _confirmTimeCommand ??= new Command(() => Confirm(), () => CanConfirm);
    public ICommand NowCommand => _nowTimeCommand ??= new Command(() => SelectNow(), () => IsInputEnabled && !IsReadOnly && IsTimeAllowed(DateTime.Now.TimeOfDay));
    public bool CanConfirm => IsInputEnabled && !IsReadOnly && IsDropDownOpen && PendingTime is { } value && IsTimeAllowed(value);
    public bool IsTimeAllowed(TimeSpan value) => value >= TimeSpan.Zero && value < TimeSpan.FromDays(1) && DisabledHours?.Invoke(value.Hours) != true && DisabledMinutes?.Invoke(value.Hours, value.Minutes) != true && (!UseSeconds || DisabledSeconds?.Invoke(value.Hours, value.Minutes, value.Seconds) != true);
    private static bool ValidTimeFormat(string? value) { if (value is null) return true; if (value.Length == 0) return false; try { DateTime.Now.ToString(value, CultureInfo.InvariantCulture); return true; } catch (FormatException) { return false; } }
    private void DraftChanged()
    {
        _confirmTimeCommand?.RaiseCanExecuteChanged();
        if (IsDisposed || _updatingDraft) return;
        _updatingDraft = true;
        try { UpdatePresenter(); if (!NeedConfirm && IsDropDownOpen && PendingTime is { } value && IsTimeAllowed(value)) SelectedTime = value; }
        finally { _updatingDraft = false; }
    }
    protected override void RefreshAdditionalPickerCommands() { _confirmTimeCommand?.RaiseCanExecuteChanged(); _nowTimeCommand?.RaiseCanExecuteChanged(); }
    public bool Confirm()
    {
        if (!CanConfirm) return false;
        SelectedTime = PendingTime; if (!IsDisposed) IsDropDownOpen = false; return !IsDisposed;
    }
    public bool SelectNow()
    {
        var now = DateTime.Now.TimeOfDay;
        if (!IsInputEnabled || IsReadOnly || !IsTimeAllowed(now)) return false;
        PendingTime = new TimeSpan(now.Hours, now.Minutes, UseSeconds ? now.Seconds : 0);
        if (!NeedConfirm) return Confirm(); return true;
    }
}
