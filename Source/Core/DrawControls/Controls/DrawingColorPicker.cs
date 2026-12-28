using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Compact color dropdown. The retained editor is itself lookless: themes can independently
/// replace both picker and ColorView templates. The existing color/hex/HSV API remains available.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_TextBox", typeof(IDrawingTextEditorPart), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_DropDownButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_ColorChrome", typeof(DrawingElement), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingColorPicker : DrawingPickerBase, IDrawingColorPicker
{
    private static readonly IReadOnlyList<DrawingTemplatePart> Parts = Array.AsReadOnly(new[]
    {
        DrawingTemplatePart.Create<IDrawingTextEditorPart>("PART_TextBox", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingButton>("PART_DropDownButton", DrawingTemplatePartRequirement.Optional),
        DrawingTemplatePart.Create<DrawingElement>("PART_ColorChrome", DrawingTemplatePartRequirement.Optional),
    });
    public override IReadOnlyList<DrawingTemplatePart> TemplateParts => Parts;
    protected override bool DrawOwnBackground => TemplateNameScope?.Find<DrawingElement>("PART_ColorChrome") is null;

    public static readonly BindableProperty<DrawingColorPicker, Color> SelectedColorProperty =
        BindableProperty<DrawingColorPicker, Color>.Create(nameof(SelectedColor), Colors.Black,
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, old, _) => p.ColorChangedCore(old));
    public static readonly BindableProperty<DrawingColorPicker, ColorPalette?> PaletteProperty =
        BindableProperty<DrawingColorPicker, ColorPalette?>.Create(nameof(Palette), null, propertyChanged: static (p, _, _) => p.SynchronizeEditor());
    [Data.XamlKeywords(Unlimited = Data.XamlKeywordValue.Unset)]
    public static readonly BindableProperty<DrawingColorPicker, double> MaxDropDownHeightProperty =
        BindableProperty<DrawingColorPicker, double>.Create(nameof(MaxDropDownHeight), 600d,
            validateValue: static (_, v) => DrawingRangeBase.Positive(v), propertyChanged: static (p, _, _) => p.SynchronizeEditor());
    private static readonly BindablePropertyKey<DrawingColorPicker, Brush?> PreviewKey =
        BindableProperty<DrawingColorPicker, Brush?>.CreateReadOnly(nameof(PreviewBrush), new SolidColorBrush(Colors.Black), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorPicker, Brush?> PreviewBrushProperty = PreviewKey.BindableProperty;
    public Color SelectedColor { get => GetValue(SelectedColorProperty); set => SetValue(SelectedColorProperty, value); }
    public ColorPalette? Palette { get => GetValue(PaletteProperty); set => SetValue(PaletteProperty, value); }
    public double MaxDropDownHeight { get => GetValue(MaxDropDownHeightProperty); set => SetValue(MaxDropDownHeightProperty, value); }
    public Brush? PreviewBrush => GetValue(PreviewBrushProperty);
    public DrawingColorView Editor { get; } = new();
    public event EventHandler<ColorChangedEventArgs>? ColorChanged;
    private EventHandler? _interfaceColorChanged;
    event EventHandler? IDrawingColorView.ColorChanged { add => _interfaceColorChanged += value; remove => _interfaceColorChanged -= value; }
    private bool _synchronizing;
    // The shared picker AllowClear; a color picker does not offer clearing unless asked (its previous default).
    static DrawingColorPicker() => AllowClearProperty.OverrideMetadata<DrawingColorPicker, bool>(false);
    public DrawingColorPicker()
    {
        SetPopupContent(new ColorPopupViewport { Content = Editor });
        Editor.ValueChanged += EditorChanged;
        ConfigureHoverTrigger();
        RefreshText();
    }
    private void ColorChangedCore(Color previous)
    {
        UpdateGradientColor();
        IsCleared = false; RefreshPreview();
        RefreshText(); SynchronizeEditor(); ColorChanged?.Invoke(this, new ColorChangedEventArgs(previous, SelectedColor)); _interfaceColorChanged?.Invoke(this, EventArgs.Empty);
    }
    private void EditorChanged(object? sender, EventArgs e)
    {
        if (_synchronizing || IsDisposed || !IsInputEnabled || IsReadOnly) return;
        _synchronizing = true;
        try { SelectedColor = Editor.SelectedColor; Format = Editor.Format; Mode = Editor.Mode; Gradient = Editor.Gradient; SelectedStopIndex = Editor.SelectedStopIndex; IsCleared = Editor.IsCleared; }
        finally { _synchronizing = false; }
        RefreshPreview(); RefreshText();
    }
    private void SynchronizeEditor()
    {
        if (_synchronizing || IsDisposed) return;
        _synchronizing = true;
        try
        {
            Editor.Format = Format; Editor.IsFormatReadOnly = IsFormatReadOnly; Editor.IsAlphaEnabled = IsAlphaEnabled;
            Editor.AllowGradient = AllowGradient; Editor.Mode = Mode; Editor.Gradient = Gradient; Editor.SelectedStopIndex = SelectedStopIndex;
            Editor.SelectedColor = SelectedColor; Editor.AllowClear = AllowClear; Editor.IsCleared = IsCleared;
            Editor.Palette = Palette; Editor.IsReadOnly = IsReadOnly; Popup.MaxPopupHeight = MaxDropDownHeight;
        }
        finally { _synchronizing = false; }
    }
    protected override string FormatValue() => IsCleared ? "" : DrawingColorText.Format(SelectedColor, Format);
    protected override bool TryCommitValue(string text)
    {
        if (text.Trim().Length == 0 && AllowClear) { IsCleared = true; return true; }
        if (!DrawingColorText.TryParse(text, out var color)) return false;
        IsCleared = false; SelectedColor = IsAlphaEnabled ? color : Color.FromArgb(SelectedColor.A, color.R, color.G, color.B); return true;
    }
    public bool SetHsv(double hue, double saturation, double value, double alpha = 1)
    {
        if (IsDisposed || !IsInputEnabled || IsReadOnly) return false;
        SynchronizeEditor();
        return Editor.SetHsv(hue, saturation, value, alpha);
    }
    public bool SelectPaletteColor(int index)
    {
        if (IsDisposed || !IsInputEnabled || IsReadOnly) return false;
        SynchronizeEditor(); return Editor.SelectPaletteColor(index);
    }
    protected override void PreparePopup() => SynchronizeEditor();
    protected override void FocusPopupContent()
    { if (Editor.TemplateNameScope?.Find<DrawingColorSpectrum>("PART_Spectrum") is { } spectrum) spectrum.Focus(); else Editor.Focus(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == IsReadOnlyProperty) SynchronizeEditor(); else if (property == AllowClearProperty) OptionsChanged(); }
    protected override void OnDispose()
    {
        CancelHoverClose(); Editor.ValueChanged -= EditorChanged;
        var cleanup = new DrawingNotificationBatch();
        foreach (var handler in _hoverHandlers) cleanup.Dispose(handler);
        cleanup.Run(base.OnDispose); cleanup.Run(Editor.Dispose); cleanup.ThrowIfAny();
    }
    private sealed class ColorPopupViewport : DrawingScrollViewer
    {
        // A normal scroll host fills its viewport. A picker instead requests the
        // editor's natural size, while retaining scrolling when the popup is clamped.
        protected override bool ContainsChildMeasureInvalidation => false;
        protected override bool ContainsChildArrangeInvalidation => false;
        protected internal override bool ContainsViewportInvalidation => false;
        protected override Size MeasureOverride(Size constraint)
        {
            base.MeasureOverride(constraint);
            var desired = Content?.DesiredSize ?? Size.Zero;
            return new Size(Math.Min(constraint.Width, desired.Width), Math.Min(constraint.Height, desired.Height));
        }
    }
}
