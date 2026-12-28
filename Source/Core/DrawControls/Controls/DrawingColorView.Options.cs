using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Localization;
namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingColorView
{
    private static readonly BindablePropertyKey<DrawingColorView, bool> PaletteKey = BindableProperty<DrawingColorView, bool>.CreateReadOnly(nameof(HasPalette), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingColorView, bool> HasPaletteProperty = PaletteKey.BindableProperty;
    public bool HasPalette => GetValue(HasPaletteProperty);
    private static readonly BindablePropertyKey<DrawingColorView, bool> AlphaKey = BindableProperty<DrawingColorView, bool>.CreateReadOnly(nameof(IsAlphaEditorVisible), true, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingColorView, bool> IsAlphaEditorVisibleProperty = AlphaKey.BindableProperty;
    public bool IsAlphaEditorVisible => GetValue(IsAlphaEditorVisibleProperty);
    public static readonly BindableProperty<DrawingColorView, DrawingColorFormat> FormatProperty = BindableProperty<DrawingColorView, DrawingColorFormat>.Create(nameof(Format), DrawingColorFormat.Hex,
        validateValue: static (_, v) => v >= DrawingColorFormat.Hex && v <= DrawingColorFormat.Hsb, defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.OptionsChanged());
    public static readonly BindableProperty<DrawingColorView, bool> IsFormatReadOnlyProperty = BindableProperty<DrawingColorView, bool>.Create(nameof(IsFormatReadOnly), false, propertyChanged: static (p, _, _) => p.UpdateParts());
    public static readonly BindableProperty<DrawingColorView, bool> IsAlphaEnabledProperty = BindableProperty<DrawingColorView, bool>.Create(nameof(IsAlphaEnabled), true, propertyChanged: static (p, _, _) => p.OptionsChanged());
    public static readonly BindableProperty<DrawingColorView, bool> AllowGradientProperty = BindableProperty<DrawingColorView, bool>.Create(nameof(AllowGradient), false);
    public static readonly BindableProperty<DrawingColorView, DrawingColorPickerMode> ModeProperty = BindableProperty<DrawingColorView, DrawingColorPickerMode>.Create(nameof(Mode), DrawingColorPickerMode.Single,
        validateValue: static (_, v) => v is DrawingColorPickerMode.Single or DrawingColorPickerMode.Gradient, defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.GradientChanged());
    public static readonly BindableProperty<DrawingColorView, LinearGradientBrush> GradientProperty = BindableProperty<DrawingColorView, LinearGradientBrush>.Create(nameof(Gradient), new LinearGradientBrush(Colors.Black, Colors.White),
        validateValue: static (_, v) => v is not null, defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.GradientChanged());
    public static readonly BindableProperty<DrawingColorView, int> SelectedStopIndexProperty = BindableProperty<DrawingColorView, int>.Create(nameof(SelectedStopIndex), 0,
        validateValue: static (_, v) => v >= 0, coerceValue: static (p, v) => Math.Min(v, p.Gradient.GradientStops.Count - 1), defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.GradientChanged());
    public static readonly BindableProperty<DrawingColorView, bool> AllowClearProperty = BindableProperty<DrawingColorView, bool>.Create(nameof(AllowClear), false, propertyChanged: static (p, _, _) => p.UpdateParts());
    public static readonly BindableProperty<DrawingColorView, bool> IsClearedProperty = BindableProperty<DrawingColorView, bool>.Create(nameof(IsCleared), false,
        defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => { p.PublishPreview(); p.UpdateParts(); p.ValueChanged?.Invoke(p, EventArgs.Empty); });
    private static readonly BindablePropertyKey<DrawingColorView, bool> HexKey = BindableProperty<DrawingColorView, bool>.CreateReadOnly(nameof(IsHexFormat), true, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingColorView, bool> IsHexFormatProperty = HexKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingColorView, bool> RgbKey = BindableProperty<DrawingColorView, bool>.CreateReadOnly(nameof(IsRgbFormat), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingColorView, bool> IsRgbFormatProperty = RgbKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingColorView, bool> HsbKey = BindableProperty<DrawingColorView, bool>.CreateReadOnly(nameof(IsHsbFormat), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingColorView, bool> IsHsbFormatProperty = HsbKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingColorView, bool> GradientKey = BindableProperty<DrawingColorView, bool>.CreateReadOnly(nameof(IsGradient), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingColorView, bool> IsGradientProperty = GradientKey.BindableProperty;
    public DrawingColorFormat Format { get => GetValue(FormatProperty); set => SetValue(FormatProperty, value); }
    public bool IsFormatReadOnly { get => GetValue(IsFormatReadOnlyProperty); set => SetValue(IsFormatReadOnlyProperty, value); }
    public bool IsAlphaEnabled { get => GetValue(IsAlphaEnabledProperty); set => SetValue(IsAlphaEnabledProperty, value); }
    public bool AllowGradient { get => GetValue(AllowGradientProperty); set => SetValue(AllowGradientProperty, value); }
    public DrawingColorPickerMode Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public LinearGradientBrush Gradient { get => GetValue(GradientProperty); set => SetValue(GradientProperty, value); }
    public int SelectedStopIndex { get => GetValue(SelectedStopIndexProperty); set => SetValue(SelectedStopIndexProperty, value); }
    public bool AllowClear { get => GetValue(AllowClearProperty); set => SetValue(AllowClearProperty, value); }
    /// <summary>Empty selection is distinct from a transparent color; the retained color can be restored.</summary>
    public bool IsCleared { get => GetValue(IsClearedProperty); set => SetValue(IsClearedProperty, value); }
    public bool IsHexFormat => GetValue(IsHexFormatProperty);
    public bool IsRgbFormat => GetValue(IsRgbFormatProperty);
    public bool IsHsbFormat => GetValue(IsHsbFormatProperty);
    public bool IsGradient => GetValue(IsGradientProperty);
    public event EventHandler? ValueChanged;
    private Command? _clearColor;
    public ICommand ClearCommand => _clearColor ??= new Command(() => Clear(), () => AllowClear && !IsCleared && IsInputEnabled && !IsReadOnly && !IsDisposed);
    public bool Clear()
    { if (!AllowClear || IsCleared || IsDisposed || !IsInputEnabled || IsReadOnly) return false; IsCleared = true; _clearColor?.RaiseCanExecuteChanged(); return true; }
    private DrawingComboBox? _formatPart, _modePart;
    private DrawingNumericUpDown? _hueInput, _saturationInput, _valueInput, _alphaInput;
    private DrawingColorGradientBar? _gradientPart;
    private DrawingButton? _clearPart;
    private bool _gradientSync;
    private Color UserColor(Color color) => IsAlphaEnabled ? color : Color.FromArgb(SelectedColor.A, color.R, color.G, color.B);
    private void PublishPreview() => SetValue(PreviewKey, IsCleared ? null : IsGradient ? Gradient : new SolidColorBrush(SelectedColor));
    private void OptionsChanged()
    {
        SetValue(HexKey, Format == DrawingColorFormat.Hex && IsHexVisible); SetValue(RgbKey, Format == DrawingColorFormat.Rgb && IsRgbVisible); SetValue(HsbKey, Format == DrawingColorFormat.Hsb);
        SetValue(AlphaKey, IsAlphaEnabled && IsAlphaVisible);
        Text = DrawingColorText.Format(SelectedColor, Format, HexInputAlphaPosition); UpdateParts(); ValueChanged?.Invoke(this, EventArgs.Empty);
    }
    private void GradientChanged()
    {
        if (_gradientSync || IsDisposed) return;
        _gradientSync = true;
        try
        {
            SetValue(GradientKey, Mode == DrawingColorPickerMode.Gradient);
            if (SelectedStopIndex >= Gradient.GradientStops.Count) SelectedStopIndex = Gradient.GradientStops.Count - 1;
            if (IsGradient) SelectedColor = Gradient.GradientStops[Math.Min(SelectedStopIndex, Gradient.GradientStops.Count - 1)].Color;
            PublishPreview(); UpdateParts();
        }
        finally { _gradientSync = false; }
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }
    private void UpdateSelectedStop()
    {
        if (_gradientSync || !IsGradient) return;
        var stops = Gradient.GradientStops.ToArray(); var index = Math.Min(SelectedStopIndex, stops.Length - 1);
        if (stops[index].Color == SelectedColor) return;
        stops[index] = new(stops[index].Offset, SelectedColor);
        _gradientSync = true;
        try { Gradient = new LinearGradientBrush(Gradient.StartPoint, Gradient.EndPoint, stops); }
        finally { _gradientSync = false; }
    }
    private void FormatSelected(object? sender, SelectionChangedEventArgs e)
    { if (!_updating && IsInputEnabled && !IsReadOnly && !IsFormatReadOnly && _formatPart is { SelectedIndex: >= 0 and <= 2 } part) Format = (DrawingColorFormat)part.SelectedIndex; }
    private void ModeSelected(object? sender, SelectionChangedEventArgs e)
    { if (!_updating && IsInputEnabled && !IsReadOnly && AllowGradient && _modePart is { SelectedIndex: >= 0 and <= 1 } part) { IsCleared = false; Mode = (DrawingColorPickerMode)part.SelectedIndex; } }
    private void HsbInputChanged(object? sender, EventArgs e)
    { if (!_updating) SetHsv(Number(_hueInput, _retainedHue), Number(_saturationInput, _retainedSaturation * 100) / 100, Number(_valueInput, _retainedValue * 100) / 100, SelectedColor.A / 255d); }
    private void AlphaInputChanged(object? sender, EventArgs e)
    { if (!_updating && IsAlphaEnabled) SetHsv(_retainedHue, _retainedSaturation, _retainedValue, Number(_alphaInput, 100) / 100); }
    private static double Number(DrawingNumericUpDown? input, double fallback) => input?.Value is decimal value ? (double)value : fallback;
    private void GradientPartChanged(object? sender, EventArgs e)
    {
        if (_updating || _gradientPart is null || !IsInputEnabled || IsReadOnly) return;
        _gradientSync = true;
        try { Gradient = _gradientPart.Gradient; SelectedStopIndex = _gradientPart.SelectedIndex; }
        finally { _gradientSync = false; }
        IsCleared = false; GradientChanged();
    }
    private void UpdateAdditionalParts()
    {
        SetValue(PaletteKey, IsPaletteVisible && Palette is { Count: > 0 });
        if (_formatPart is not null) { _formatPart.IsEnabled = !IsReadOnly && !IsFormatReadOnly; _formatPart.SelectedIndex = (int)Format; }
        if (_modePart is not null) { _modePart.IsEnabled = !IsReadOnly; _modePart.SelectedIndex = (int)Mode; }
        SetNumber(_hueInput, _retainedHue, 360); SetNumber(_saturationInput, _retainedSaturation * 100, 100);
        SetNumber(_valueInput, _retainedValue * 100, 100); SetNumber(_alphaInput, SelectedColor.A / 255d * 100, 100);
        if (_alphaInput is not null) _alphaInput.IsReadOnly = IsReadOnly || !IsAlphaEnabled;
        if (_alpha is not null) _alpha.IsEnabled = !IsReadOnly && IsAlphaEnabled;
        if (_gradientPart is not null) { _gradientPart.Gradient = Gradient; _gradientPart.SelectedIndex = SelectedStopIndex; _gradientPart.IsReadOnly = IsReadOnly; }
        _clearColor?.RaiseCanExecuteChanged();
    }
    private void SetNumber(DrawingNumericUpDown? part, double value, double maximum)
    { if (part is not null) { part.Minimum = 0; part.Maximum = (decimal)maximum; part.Value = (decimal)value; part.IsReadOnly = IsReadOnly; } }
    private void AttachAdditionalParts(DrawingTemplateAppliedEventArgs e)
    {
        _formatPart = e.NameScope.Find<DrawingComboBox>("PART_Format"); _modePart = e.NameScope.Find<DrawingComboBox>("PART_Mode");
        if (_formatPart is not null) { _formatPart.ItemsSource = new[] { "HEX", "RGB", "HSB" }; _formatPart.SelectionChanged += FormatSelected; }
        if (_modePart is not null) { _modePart.ItemsSource = new[] { ControlTextResources.GetForCurrentApplication("Color.Single"), ControlTextResources.GetForCurrentApplication("Color.Gradient") }; _modePart.SelectionChanged += ModeSelected; }
        _hueInput = e.NameScope.Find<DrawingNumericUpDown>("PART_HueInput"); _saturationInput = e.NameScope.Find<DrawingNumericUpDown>("PART_SaturationInput");
        _valueInput = e.NameScope.Find<DrawingNumericUpDown>("PART_ValueInput"); _alphaInput = e.NameScope.Find<DrawingNumericUpDown>("PART_AlphaInput");
        foreach (var input in new[] { _hueInput, _saturationInput, _valueInput }) if (input is not null) input.ValueChanged += HsbInputChanged;
        if (_alphaInput is not null) _alphaInput.ValueChanged += AlphaInputChanged;
        _gradientPart = e.NameScope.Find<DrawingColorGradientBar>("PART_Gradient"); if (_gradientPart is not null) _gradientPart.ValueChanged += GradientPartChanged;
        _clearPart = e.NameScope.Find<DrawingButton>("PART_Clear"); if (_clearPart is not null) _clearPart.Command = ClearCommand;
    }
    private void DetachAdditionalParts()
    {
        if (_formatPart is not null) _formatPart.SelectionChanged -= FormatSelected;
        if (_modePart is not null) _modePart.SelectionChanged -= ModeSelected;
        foreach (var input in new[] { _hueInput, _saturationInput, _valueInput }) if (input is not null) input.ValueChanged -= HsbInputChanged;
        if (_alphaInput is not null) _alphaInput.ValueChanged -= AlphaInputChanged;
        if (_gradientPart is not null) _gradientPart.ValueChanged -= GradientPartChanged;
        if (_clearPart is not null) _clearPart.Command = null;
        _formatPart = _modePart = null; _hueInput = _saturationInput = _valueInput = _alphaInput = null; _gradientPart = null; _clearPart = null;
    }
}
