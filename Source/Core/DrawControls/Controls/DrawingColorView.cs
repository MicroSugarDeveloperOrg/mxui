using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless HSV/alpha and hex editor. Functional parts are optional; replacement templates
/// may use bindings/public commands instead. Unrelated template inputs are never intercepted.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_Spectrum", typeof(DrawingColorSpectrum), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Red", typeof(DrawingNumericUpDown), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Green", typeof(DrawingNumericUpDown), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Blue", typeof(DrawingNumericUpDown), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Hue", typeof(DrawingSlider), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Saturation", typeof(DrawingSlider), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Value", typeof(DrawingSlider), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Alpha", typeof(DrawingSlider), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_TextBox", typeof(IDrawingTextEditorPart), DrawingTemplatePartRequirement.Optional, Alias = "PART_HexTextBox")]
[DrawingTemplatePart("PART_Palette", typeof(DrawingListBox), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Format", typeof(DrawingComboBox), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Mode", typeof(DrawingComboBox), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Gradient", typeof(DrawingColorGradientBar), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_Clear", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_HueInput", typeof(DrawingNumericUpDown), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_SaturationInput", typeof(DrawingNumericUpDown), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_ValueInput", typeof(DrawingNumericUpDown), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_AlphaInput", typeof(DrawingNumericUpDown), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("error", "readonly")]
public partial class DrawingColorView : DrawingTemplatedControl, IDrawingColorView
{
    private static readonly IReadOnlyList<DrawingTemplatePart> Parts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<DrawingColorSpectrum>("PART_Spectrum", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingNumericUpDown>("PART_Red", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingNumericUpDown>("PART_Green", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingNumericUpDown>("PART_Blue", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingSlider>("PART_Hue", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingSlider>("PART_Saturation", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingSlider>("PART_Value", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingSlider>("PART_Alpha", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<IDrawingTextEditorPart>("PART_TextBox", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingListBox>("PART_Palette", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingComboBox>("PART_Format", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingComboBox>("PART_Mode", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingColorGradientBar>("PART_Gradient", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_Clear", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingNumericUpDown>("PART_HueInput", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingNumericUpDown>("PART_SaturationInput", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingNumericUpDown>("PART_ValueInput", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingNumericUpDown>("PART_AlphaInput", DrawingTemplatePartRequirement.Optional),
    });
    public override IReadOnlyList<DrawingTemplatePart> TemplateParts => Parts;

    public static readonly BindableProperty<DrawingColorView, bool> IsSpectrumVisibleProperty =
        BindableProperty<DrawingColorView, bool>.Create(nameof(IsSpectrumVisible), true, options: BindablePropertyOptions.AffectsMeasure);
    public bool IsSpectrumVisible { get => GetValue(IsSpectrumVisibleProperty); set => SetValue(IsSpectrumVisibleProperty, value); }
    public static readonly BindableProperty<DrawingColorView, bool> IsRgbVisibleProperty =
        BindableProperty<DrawingColorView, bool>.Create(nameof(IsRgbVisible), true, propertyChanged: static (p, _, _) => p.OptionsChanged(), options: BindablePropertyOptions.AffectsMeasure);
    public bool IsRgbVisible { get => GetValue(IsRgbVisibleProperty); set => SetValue(IsRgbVisibleProperty, value); }
    public static readonly BindableProperty<DrawingColorView, bool> IsHsvVisibleProperty =
        BindableProperty<DrawingColorView, bool>.Create(nameof(IsHsvVisible), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool IsHsvVisible { get => GetValue(IsHsvVisibleProperty); set => SetValue(IsHsvVisibleProperty, value); }
    public static readonly BindableProperty<DrawingColorView, bool> IsAlphaVisibleProperty =
        BindableProperty<DrawingColorView, bool>.Create(nameof(IsAlphaVisible), true, propertyChanged: static (p, _, _) => p.OptionsChanged(), options: BindablePropertyOptions.AffectsMeasure);
    public bool IsAlphaVisible { get => GetValue(IsAlphaVisibleProperty); set => SetValue(IsAlphaVisibleProperty, value); }
    public static readonly BindableProperty<DrawingColorView, bool> IsPaletteVisibleProperty =
        BindableProperty<DrawingColorView, bool>.Create(nameof(IsPaletteVisible), true, propertyChanged: static (p, _, _) => p.UpdateParts(), options: BindablePropertyOptions.AffectsMeasure);
    public bool IsPaletteVisible { get => GetValue(IsPaletteVisibleProperty); set => SetValue(IsPaletteVisibleProperty, value); }
    public static readonly BindableProperty<DrawingColorView, bool> IsHexVisibleProperty =
        BindableProperty<DrawingColorView, bool>.Create(nameof(IsHexVisible), true, propertyChanged: static (p, _, _) => p.OptionsChanged(), options: BindablePropertyOptions.AffectsMeasure);
    public bool IsHexVisible { get => GetValue(IsHexVisibleProperty); set => SetValue(IsHexVisibleProperty, value); }
    public static readonly BindableProperty<DrawingColorView, Color> SelectedColorProperty =
        BindableProperty<DrawingColorView, Color>.Create(nameof(SelectedColor), Colors.Black,
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, old, _) => p.ColorChangedCore(old));
    public static readonly BindableProperty<DrawingColorView, ColorPalette?> PaletteProperty =
        BindableProperty<DrawingColorView, ColorPalette?>.Create(nameof(Palette), null,
            propertyChanged: static (p, _, _) => p.UpdateParts());
    public static readonly BindableProperty<DrawingColorView, bool> IsReadOnlyProperty =
        BindableProperty<DrawingColorView, bool>.Create(nameof(IsReadOnly), false,
            propertyChanged: static (p, _, _) => p.UpdateParts(), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorView, string> TextProperty =
        BindableProperty<DrawingColorView, string>.Create(nameof(Text), "#000000", validateValue: static (_, v) => v is not null,
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, _) => p.UpdateText());
    private static readonly BindablePropertyKey<DrawingColorView, Brush?> PreviewKey =
        BindableProperty<DrawingColorView, Brush?>.CreateReadOnly(nameof(PreviewBrush), new SolidColorBrush(Colors.Black), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorView, Brush?> PreviewBrushProperty = PreviewKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingColorView, bool> InvalidKey =
        BindableProperty<DrawingColorView, bool>.CreateReadOnly(nameof(HasInvalidText), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorView, bool> HasInvalidTextProperty = InvalidKey.BindableProperty;
    public Color SelectedColor { get => GetValue(SelectedColorProperty); set => SetValue(SelectedColorProperty, value); }
    public ColorPalette? Palette { get => GetValue(PaletteProperty); set => SetValue(PaletteProperty, value); }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public Brush? PreviewBrush => GetValue(PreviewBrushProperty);
    public bool HasInvalidText => GetValue(HasInvalidTextProperty);
    public event EventHandler<ColorChangedEventArgs>? ColorChanged;
    private EventHandler? _interfaceColorChanged;
    event EventHandler? IDrawingColorView.ColorChanged { add => _interfaceColorChanged += value; remove => _interfaceColorChanged -= value; }
    private DrawingColorSpectrum? _spectrum;
    private DrawingNumericUpDown? _red, _green, _blue;
    private DrawingSlider? _hue, _saturation, _value, _alpha;
    private DrawingTextEditorSession? _editorSession;
    private IDrawingTextEditorPart? _editor => _editorSession is { IsActive: true } session ? session.Editor : null;
    private DrawingListBox? _palette;
    private static readonly Func<object?, string?> PaletteItemName = static item => (item as ColorPaletteEntry)?.ToString();
    private bool _updating, _settingHsv;
    private double _retainedHue;
    private double _retainedSaturation, _retainedValue;
    private readonly IDisposable _keys;
    public DrawingColorView()
    {
        _keys = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.KeyDown, (_, e) =>
        {
            if (e.Key.IsComposing || _editor?.EditingState?.Composition is not null || e.Key.Modifiers != ModifierKeys.None || _editor is null ||
                !DrawingInputOwnership.BelongsTo(e.OriginalSource, _editor)) return;
            if (e.Key.Key == Key.Enter && IsInputEnabled && !IsReadOnly)
            { CommitText(); e.Key.Handled = e.Handled = true; }
            else if (e.Key.Key == Key.Escape && IsInputEnabled && !IsReadOnly && HasInvalidText)
            { Text = DrawingColorText.Format(SelectedColor, Format, HexInputAlphaPosition); e.Key.Handled = e.Handled = true; }
        }, handledEventsToo: true);
    }
    private void ColorChangedCore(Color previous)
    {
        IsCleared = false;
        var hsv = SelectedColor.ToHsv();
        if (!_settingHsv)
        {
            if (hsv.S > 0) _retainedHue = hsv.H;
            _retainedSaturation = hsv.S; _retainedValue = hsv.V;
        }
        UpdateSelectedStop();
        PublishPreview();
        PublishHsvColor(); Text = DrawingColorText.Format(SelectedColor, Format, HexInputAlphaPosition); UpdateParts(); ColorChanged?.Invoke(this, new ColorChangedEventArgs(previous, SelectedColor)); _interfaceColorChanged?.Invoke(this, EventArgs.Empty); ValueChanged?.Invoke(this, EventArgs.Empty);
    }
    private void UpdateText()
    {
        SetValue(InvalidKey, false);
        if (!_updating && _editor is { IsDisposed: false } editor)
        { _updating = true; try { editor.Text = Text; } finally { _updating = false; } }
    }
    public bool CommitText()
    {
        if (IsDisposed || !IsInputEnabled || IsReadOnly) return false;
        var text = Text.Trim();
        // Match the framework's #ARGB/#AARRGGBB convention; do not guess CSS alpha-last.
        if (!DrawingColorText.TryParse(text, out var color, HexInputAlphaPosition)) { SetValue(InvalidKey, true); return false; }
        IsCleared = false; SelectedColor = UserColor(color); Text = DrawingColorText.Format(SelectedColor, Format, HexInputAlphaPosition); SetValue(InvalidKey, false); return true;
    }
    public bool SetHsv(double hue, double saturation, double value, double alpha = 1)
    {
        if (IsDisposed || !IsInputEnabled || IsReadOnly) return false;
        if (!Finite(hue) || !Unit(saturation) || !Unit(value) || !Unit(alpha)) throw new ArgumentOutOfRangeException(nameof(hue));
        _retainedHue = (hue % 360 + 360) % 360;
        _retainedSaturation = saturation; _retainedValue = value;
        _settingHsv = true;
        try { IsCleared = false; SelectedColor = Color.FromHsv(_retainedHue, saturation, value, IsAlphaEnabled ? (byte)Math.Round(alpha * 255) : SelectedColor.A); }
        finally { _settingHsv = false; }
        UpdateParts(); return true;
    }
    public bool SelectPaletteColor(int index)
    {
        if (IsDisposed || !IsInputEnabled || IsReadOnly || Palette is not { } palette || index < 0 || index >= palette.Count) return false;
        IsCleared = false; SelectedColor = UserColor(palette[index].Color); return true;
    }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static bool Unit(double value) => Finite(value) && value >= 0 && value <= 1;
    private void SpectrumChanged(object? sender, EventArgs e)
    { if (!_updating && _spectrum is { } spectrum) SetHsv(spectrum.Hue, spectrum.Saturation, spectrum.Value, spectrum.Alpha); }
    private void RgbChanged(object? sender, EventArgs e)
    {
        if (_updating || !IsInputEnabled || IsReadOnly) return;
        SelectedColor = Color.FromArgb(SelectedColor.A, (byte)(_red?.Value ?? SelectedColor.R),
            (byte)(_green?.Value ?? SelectedColor.G), (byte)(_blue?.Value ?? SelectedColor.B));
    }
    private void SetChannel(DrawingNumericUpDown? channel, byte value)
    { if (channel is { IsDisposed: false }) { channel.Minimum = 0; channel.Maximum = 255; channel.Value = value; channel.IsReadOnly = IsReadOnly; } }
    private void SliderChanged(object? sender, EventArgs e)
    {
        if (_updating) return;
        SetHsv(_hue?.Value ?? _retainedHue, _saturation?.Value ?? _retainedSaturation, _value?.Value ?? _retainedValue, _alpha?.Value ?? SelectedColor.A / 255d);
    }
    private void EditorChanged(object? sender, EventArgs e) { if (!_updating && _editor is { } editor) Text = editor.Text; }
    private void EditorLostFocus(object? sender, EventArgs e) => CommitText();
    private void PaletteChanged(object? sender, SelectionChangedEventArgs e) { if (!_updating && _palette is { } palette) SelectPaletteColor(palette.SelectedIndex); }
    private void UpdateParts()
    {
        if (_updating || IsDisposed) return;
        _updating = true;
        try
        {
            if (_spectrum is { IsDisposed: false } spectrum)
            {
                spectrum.IsReadOnly = IsReadOnly;
                spectrum.SetHsv(_retainedHue, _retainedSaturation, _retainedValue, SelectedColor.A / 255d);
            }
            SetChannel(_red, SelectedColor.R); SetChannel(_green, SelectedColor.G); SetChannel(_blue, SelectedColor.B);
            SetSlider(_hue, _retainedHue, 360); SetSlider(_saturation, _retainedSaturation, 1);
            SetSlider(_value, _retainedValue, 1); SetSlider(_alpha, SelectedColor.A / 255d, 1);
            if (_editor is { IsDisposed: false } activeEditor) { activeEditor.Text = Text; activeEditor.IsReadOnly = IsReadOnly; }
            if (_palette is { IsDisposed: false })
            {
                _palette.IsEnabled = !IsReadOnly; _palette.ItemsSource = Palette;
                var selected = -1;
                if (Palette is { } colors) for (var i = 0; i < colors.Count; i++) if (colors[i].Color == SelectedColor) { selected = i; break; }
                _palette.SelectedIndex = selected;
            }
            UpdateAdditionalParts();
        }
        finally { _updating = false; }
    }
    private void SetSlider(DrawingSlider? slider, double value, double maximum)
    {
        if (slider is not { IsDisposed: false }) return;
        if (slider is DrawingColorSlider colorSlider)
        {
            colorSlider.SelectedColor = SelectedColor;
            colorSlider.SynchronizeHsvCoordinates(_retainedHue, _retainedSaturation, _retainedValue);
        }
        slider.Minimum = 0; slider.Maximum = maximum; slider.SmallChange = maximum / 100;
        slider.LargeChange = maximum / 10; slider.Value = value; slider.IsEnabled = !IsReadOnly;
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _spectrum = e.NameScope.Find<DrawingColorSpectrum>("PART_Spectrum");
        _red = e.NameScope.Find<DrawingNumericUpDown>("PART_Red"); _green = e.NameScope.Find<DrawingNumericUpDown>("PART_Green"); _blue = e.NameScope.Find<DrawingNumericUpDown>("PART_Blue");
        if (_spectrum is not null) _spectrum.ColorChanged += SpectrumChanged;
        foreach (var channel in new[] { _red, _green, _blue }) if (channel is not null) channel.ValueChanged += RgbChanged;
        _hue = e.NameScope.Find<DrawingSlider>("PART_Hue"); _saturation = e.NameScope.Find<DrawingSlider>("PART_Saturation");
        _value = e.NameScope.Find<DrawingSlider>("PART_Value"); _alpha = e.NameScope.Find<DrawingSlider>("PART_Alpha");
        if (e.NameScope.Find<IDrawingTextEditorPart>("PART_TextBox") is { } editor)
        {
            _editorSession = DrawingTextEditorSession.Attach(this, e, editor,
                key => IsInputEnabled && !IsReadOnly && !key.IsComposing && key.Modifiers == ModifierKeys.None &&
                    (key.Key == Key.Enter || key.Key == Key.Escape && HasInvalidText), EditorChanged, EditorLostFocus);
        }
        _palette = e.NameScope.Find<DrawingListBox>("PART_Palette");
        if (_palette is { SemanticItemNameSelector: null }) _palette.SemanticItemNameSelector = PaletteItemName;
        AttachAdditionalParts(e);
        foreach (var slider in new[] { _hue, _saturation, _value, _alpha }) if (slider is not null) slider.ValueChanged += SliderChanged;
        if (_palette is not null) _palette.SelectionChanged += PaletteChanged;
        UpdateParts();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        DetachAdditionalParts();
        if (_spectrum is not null) _spectrum.ColorChanged -= SpectrumChanged;
        foreach (var channel in new[] { _red, _green, _blue }) if (channel is not null) channel.ValueChanged -= RgbChanged;
        _spectrum = null; _red = _green = _blue = null;
        foreach (var slider in new[] { _hue, _saturation, _value, _alpha }) if (slider is not null) slider.ValueChanged -= SliderChanged;
        var session = _editorSession; _editorSession = null; session?.Dispose();
        if (_palette is not null)
        {
            _palette.SelectionChanged -= PaletteChanged;
            if (ReferenceEquals(_palette.SemanticItemNameSelector, PaletteItemName)) _palette.SemanticItemNameSelector = null;
        }
        _hue = _saturation = _value = _alpha = null; _palette = null;
        base.OnTemplateRemoving(e);
    }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (HasInvalidText) yield return "error"; if (IsReadOnly) yield return "readonly"; }
    protected override void OnDispose() { _keys.Dispose(); base.OnDispose(); }
}
