using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingColorPicker
{
    public static readonly BindableProperty<DrawingColorPicker, DrawingColorFormat> FormatProperty = BindableProperty<DrawingColorPicker, DrawingColorFormat>.Create(nameof(Format), DrawingColorFormat.Hex,
        validateValue: static (_, v) => v >= DrawingColorFormat.Hex && v <= DrawingColorFormat.Hsb, defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.OptionsChanged());
    public static readonly BindableProperty<DrawingColorPicker, bool> IsFormatReadOnlyProperty = BindableProperty<DrawingColorPicker, bool>.Create(nameof(IsFormatReadOnly), false, propertyChanged: static (p, _, _) => p.OptionsChanged());
    public static readonly BindableProperty<DrawingColorPicker, bool> IsAlphaEnabledProperty = BindableProperty<DrawingColorPicker, bool>.Create(nameof(IsAlphaEnabled), true, propertyChanged: static (p, _, _) => p.OptionsChanged());
    public static readonly BindableProperty<DrawingColorPicker, bool> AllowGradientProperty = BindableProperty<DrawingColorPicker, bool>.Create(nameof(AllowGradient), false, propertyChanged: static (p, _, _) => p.OptionsChanged());
    public static readonly BindableProperty<DrawingColorPicker, DrawingColorPickerMode> ModeProperty = BindableProperty<DrawingColorPicker, DrawingColorPickerMode>.Create(nameof(Mode), DrawingColorPickerMode.Single,
        validateValue: static (_, v) => v is DrawingColorPickerMode.Single or DrawingColorPickerMode.Gradient, defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.OptionsChanged());
    public static readonly BindableProperty<DrawingColorPicker, LinearGradientBrush> GradientProperty = BindableProperty<DrawingColorPicker, LinearGradientBrush>.Create(nameof(Gradient), new LinearGradientBrush(Colors.Black, Colors.White),
        validateValue: static (_, v) => v is not null, defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.OptionsChanged());
    public static readonly BindableProperty<DrawingColorPicker, int> SelectedStopIndexProperty = BindableProperty<DrawingColorPicker, int>.Create(nameof(SelectedStopIndex), 0,
        validateValue: static (_, v) => v >= 0, coerceValue: static (p, v) => Math.Min(v, p.Gradient.GradientStops.Count - 1), defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.OptionsChanged());
    public static readonly BindableProperty<DrawingColorPicker, bool> IsClearedProperty = BindableProperty<DrawingColorPicker, bool>.Create(nameof(IsCleared), false,
        defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.OptionsChanged());
    public static readonly BindableProperty<DrawingColorPicker, DrawingColorPickerTrigger> TriggerProperty = BindableProperty<DrawingColorPicker, DrawingColorPickerTrigger>.Create(nameof(Trigger), DrawingColorPickerTrigger.Click,
        validateValue: static (_, v) => v is DrawingColorPickerTrigger.Click or DrawingColorPickerTrigger.Hover, propertyChanged: static (p, _, _) => p.CancelHoverClose());
    public DrawingColorFormat Format { get => GetValue(FormatProperty); set => SetValue(FormatProperty, value); }
    public bool IsFormatReadOnly { get => GetValue(IsFormatReadOnlyProperty); set => SetValue(IsFormatReadOnlyProperty, value); }
    public bool IsAlphaEnabled { get => GetValue(IsAlphaEnabledProperty); set => SetValue(IsAlphaEnabledProperty, value); }
    public bool AllowGradient { get => GetValue(AllowGradientProperty); set => SetValue(AllowGradientProperty, value); }
    public DrawingColorPickerMode Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public LinearGradientBrush Gradient { get => GetValue(GradientProperty); set => SetValue(GradientProperty, value); }
    public int SelectedStopIndex { get => GetValue(SelectedStopIndexProperty); set => SetValue(SelectedStopIndexProperty, value); }
    public bool IsCleared { get => GetValue(IsClearedProperty); set => SetValue(IsClearedProperty, value); }
    public DrawingColorPickerTrigger Trigger { get => GetValue(TriggerProperty); set => SetValue(TriggerProperty, value); }
    private bool _updatingOptions;
    private IDisposable? _hoverClose;
    private IDisposable[] _hoverHandlers = Array.Empty<IDisposable>();
    private void RefreshPreview() => SetValue(PreviewKey, IsCleared ? null : Mode == DrawingColorPickerMode.Gradient ? Gradient : new SolidColorBrush(SelectedColor));
    private void UpdateGradientColor()
    {
        if (_synchronizing || _updatingOptions || Mode != DrawingColorPickerMode.Gradient) return;
        var stops = Gradient.GradientStops.ToArray(); var index = Math.Min(SelectedStopIndex, stops.Length - 1);
        if (stops[index].Color == SelectedColor) return;
        stops[index] = new(stops[index].Offset, SelectedColor); _updatingOptions = true;
        try { Gradient = new LinearGradientBrush(Gradient.StartPoint, Gradient.EndPoint, stops); }
        finally { _updatingOptions = false; }
    }
    private void OptionsChanged()
    {
        if (_updatingOptions || IsDisposed) return;
        _updatingOptions = true;
        try
        {
            if (SelectedStopIndex >= Gradient.GradientStops.Count) SelectedStopIndex = Gradient.GradientStops.Count - 1;
            if (!_synchronizing && Mode == DrawingColorPickerMode.Gradient) SelectedColor = Gradient.GradientStops[Math.Min(SelectedStopIndex, Gradient.GradientStops.Count - 1)].Color;
            RefreshPreview(); RefreshText(); SynchronizeEditor();
        }
        finally { _updatingOptions = false; }
    }
    private void ConfigureHoverTrigger()
    {
        _hoverHandlers = new[]
        {
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerEntered, (_, e) => { if (e.Pointer.Device == PointerDeviceType.Mouse && Trigger == DrawingColorPickerTrigger.Hover && IsInputEnabled && !IsReadOnly) { CancelHoverClose(); IsDropDownOpen = true; } }),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerExited, (_, e) => { if (e.Pointer.Device == PointerDeviceType.Mouse && Trigger == DrawingColorPickerTrigger.Hover) ScheduleHoverClose(); }),
            DrawingTree.AddHandler(Popup, DrawingInputRoutedEvents.PointerEntered, (_, _) => CancelHoverClose()),
            DrawingTree.AddHandler(Popup, DrawingInputRoutedEvents.PointerExited, (_, _) => { if (Trigger == DrawingColorPickerTrigger.Hover) ScheduleHoverClose(); }),
        };
        Unloaded += (_, _) => CancelHoverClose();
    }
    private void ScheduleHoverClose()
    {
        CancelHoverClose(); if (VisualRoot is not IDrawingFrameClock clock) return;
        double elapsed = 0;
        _hoverClose = clock.SubscribeFrames(this, delta =>
        {
            elapsed += Math.Max(0, delta.TotalSeconds); if (elapsed < .1) return true;
            _hoverClose = null;
            if (VisualRoot is not IDrawingPointerPresence mouse || !mouse.IsMouseOver(this) && !mouse.IsMouseOver(Popup)) IsDropDownOpen = false;
            return false;
        });
    }
    private void CancelHoverClose() { var frames = _hoverClose; _hoverClose = null; frames?.Dispose(); }
}
