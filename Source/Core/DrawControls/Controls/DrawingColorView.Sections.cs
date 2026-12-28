using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

// Standard ColorView section switches, spectrum settings and HSV value. The control only exposes them;
// the theme decides how each section is shown (see the template bindings in the Ant ColorView theme).
public partial class DrawingColorView
{
    public static readonly BindableProperty<DrawingColorView, bool> IsColorComponentsVisibleProperty = Section(nameof(IsColorComponentsVisible));
    public static readonly BindableProperty<DrawingColorView, bool> IsColorModelVisibleProperty = Section(nameof(IsColorModelVisible));
    public static readonly BindableProperty<DrawingColorView, bool> IsColorPreviewVisibleProperty = Section(nameof(IsColorPreviewVisible));
    public static readonly BindableProperty<DrawingColorView, bool> IsColorSpectrumSliderVisibleProperty = Section(nameof(IsColorSpectrumSliderVisible));
    public static readonly BindableProperty<DrawingColorView, bool> IsComponentSliderVisibleProperty = Section(nameof(IsComponentSliderVisible));
    public static readonly BindableProperty<DrawingColorView, bool> IsComponentTextInputVisibleProperty = Section(nameof(IsComponentTextInputVisible));
    /// <summary>Where hex text places alpha: Leading (#AARRGGBB, default) or Trailing (#RRGGBBAA).</summary>
    public static readonly BindableProperty<DrawingColorView, AlphaComponentPosition> HexInputAlphaPositionProperty =
        BindableProperty<DrawingColorView, AlphaComponentPosition>.Create(nameof(HexInputAlphaPosition), AlphaComponentPosition.Leading,
            validateValue: static (_, v) => v is AlphaComponentPosition.Leading or AlphaComponentPosition.Trailing,
            propertyChanged: static (view, _, _) => view.Text = DrawingColorText.Format(view.SelectedColor, view.Format, view.HexInputAlphaPosition));
    public static readonly BindableProperty<DrawingColorView, int> PaletteColumnCountProperty =
        BindableProperty<DrawingColorView, int>.Create(nameof(PaletteColumnCount), 10, validateValue: static (_, v) => v > 0);
    public static readonly BindableProperty<DrawingColorView, ColorSpectrumComponents> ColorSpectrumComponentsProperty =
        BindableProperty<DrawingColorView, ColorSpectrumComponents>.Create(nameof(ColorSpectrumComponents), ColorSpectrumComponents.SaturationValue);
    public static readonly BindableProperty<DrawingColorView, ColorSpectrumShape> ColorSpectrumShapeProperty =
        BindableProperty<DrawingColorView, ColorSpectrumShape>.Create(nameof(ColorSpectrumShape), ColorSpectrumShape.Box);
    public static readonly BindableProperty<DrawingColorView, int> MinHueProperty = Limit(nameof(MinHue), 0, 359);
    public static readonly BindableProperty<DrawingColorView, int> MaxHueProperty = Limit(nameof(MaxHue), 359, 359);
    public static readonly BindableProperty<DrawingColorView, int> MinSaturationProperty = Limit(nameof(MinSaturation), 0, 100);
    public static readonly BindableProperty<DrawingColorView, int> MaxSaturationProperty = Limit(nameof(MaxSaturation), 100, 100);
    public static readonly BindableProperty<DrawingColorView, int> MinValueProperty = Limit(nameof(MinValue), 0, 100);
    public static readonly BindableProperty<DrawingColorView, int> MaxValueProperty = Limit(nameof(MaxValue), 100, 100);
    public static readonly BindableProperty<DrawingColorView, HsvColor> HsvColorProperty =
        BindableProperty<DrawingColorView, HsvColor>.Create(nameof(HsvColor), new HsvColor(0, 0, 0), defaultBindingMode: BindingMode.TwoWay,
            propertyChanged: static (view, _, v) => { if (!view._publishingHsv) view.SelectedColor = Color.FromHsv(v.H, v.S, v.V, (byte)Math.Round(v.A * 255)); });
    private static BindableProperty<DrawingColorView, bool> Section(string name) => BindableProperty<DrawingColorView, bool>.Create(name, true);
    private static BindableProperty<DrawingColorView, int> Limit(string name, int initial, int maximum) =>
        BindableProperty<DrawingColorView, int>.Create(name, initial, validateValue: (_, v) => v >= 0 && v <= maximum);

    public bool IsColorComponentsVisible { get => GetValue(IsColorComponentsVisibleProperty); set => SetValue(IsColorComponentsVisibleProperty, value); }
    public bool IsColorModelVisible { get => GetValue(IsColorModelVisibleProperty); set => SetValue(IsColorModelVisibleProperty, value); }
    public bool IsColorPreviewVisible { get => GetValue(IsColorPreviewVisibleProperty); set => SetValue(IsColorPreviewVisibleProperty, value); }
    public bool IsColorSpectrumSliderVisible { get => GetValue(IsColorSpectrumSliderVisibleProperty); set => SetValue(IsColorSpectrumSliderVisibleProperty, value); }
    public bool IsComponentSliderVisible { get => GetValue(IsComponentSliderVisibleProperty); set => SetValue(IsComponentSliderVisibleProperty, value); }
    public bool IsComponentTextInputVisible { get => GetValue(IsComponentTextInputVisibleProperty); set => SetValue(IsComponentTextInputVisibleProperty, value); }
    public AlphaComponentPosition HexInputAlphaPosition { get => GetValue(HexInputAlphaPositionProperty); set => SetValue(HexInputAlphaPositionProperty, value); }
    public int PaletteColumnCount { get => GetValue(PaletteColumnCountProperty); set => SetValue(PaletteColumnCountProperty, value); }
    public ColorSpectrumComponents ColorSpectrumComponents { get => GetValue(ColorSpectrumComponentsProperty); set => SetValue(ColorSpectrumComponentsProperty, value); }
    public ColorSpectrumShape ColorSpectrumShape { get => GetValue(ColorSpectrumShapeProperty); set => SetValue(ColorSpectrumShapeProperty, value); }
    public int MinHue { get => GetValue(MinHueProperty); set => SetValue(MinHueProperty, value); }
    public int MaxHue { get => GetValue(MaxHueProperty); set => SetValue(MaxHueProperty, value); }
    public int MinSaturation { get => GetValue(MinSaturationProperty); set => SetValue(MinSaturationProperty, value); }
    public int MaxSaturation { get => GetValue(MaxSaturationProperty); set => SetValue(MaxSaturationProperty, value); }
    public int MinValue { get => GetValue(MinValueProperty); set => SetValue(MinValueProperty, value); }
    public int MaxValue { get => GetValue(MaxValueProperty); set => SetValue(MaxValueProperty, value); }
    public HsvColor HsvColor { get => GetValue(HsvColorProperty); set => SetValue(HsvColorProperty, value); }

    private bool _publishingHsv;
    private void PublishHsvColor()
    {
        _publishingHsv = true;
        try { HsvColor = HsvColor.FromColor(SelectedColor); }
        finally { _publishingHsv = false; }
    }
}
