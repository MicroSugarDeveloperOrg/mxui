using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Independent color-component input. RGB uses 0..255, hue 0..360 and S/V/alpha 0..1.
/// Component colors are data; track/thumb appearance belongs to its replaceable template.</summary>
[DrawingPseudoClasses("dark-selector", "light-selector")]
public class DrawingColorSlider : DrawingSlider
{
    /// <summary>Standard ColorSlider :dark-selector / :light-selector: the thumb contrasting with the selected colour.</summary>
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        yield return DrawingColorSelectorContrast.NeedsDarkSelector(SelectedColor) ? "dark-selector" : "light-selector";
    }
    public static readonly BindableProperty<DrawingColorSlider, Color> SelectedColorProperty =
        BindableProperty<DrawingColorSlider, Color>.Create(nameof(SelectedColor), Colors.Black,
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (s, _, _) => s.FromColor());
    public static readonly BindableProperty<DrawingColorSlider, ColorComponent> ComponentProperty =
        BindableProperty<DrawingColorSlider, ColorComponent>.Create(nameof(Component), Media.ColorComponent.Hue,
            validateValue: static (_, v) => v >= Media.ColorComponent.Hue && v <= Media.ColorComponent.Blue,
            propertyChanged: static (s, _, _) => s.FromColor());
    /// <summary>Model for <see cref="ColorComponent"/>: Hsva maps Component1..3 to hue, saturation, value; Rgba to red, green, blue.</summary>
    public static readonly BindableProperty<DrawingColorSlider, ColorModel> ColorModelProperty =
        BindableProperty<DrawingColorSlider, ColorModel>.Create(nameof(ColorModel), ColorModel.Hsva,
            validateValue: static (_, v) => v is ColorModel.Hsva or ColorModel.Rgba, propertyChanged: static (s, _, _) => s.FromChannel());
    /// <summary>Standard component selection; setting it (or ColorModel) sets <see cref="Component"/>.</summary>
    public static readonly BindableProperty<DrawingColorSlider, ColorChannel> ColorComponentProperty =
        BindableProperty<DrawingColorSlider, ColorChannel>.Create(nameof(ColorComponent), ColorChannel.Component1,
            validateValue: static (_, v) => v is >= ColorChannel.Alpha and <= ColorChannel.Component3, propertyChanged: static (s, _, _) => s.FromChannel());
    /// <summary>The ramp shows the color's alpha (default false: the ramp is opaque except for the alpha component).</summary>
    public static readonly BindableProperty<DrawingColorSlider, bool> IsAlphaVisibleProperty =
        BindableProperty<DrawingColorSlider, bool>.Create(nameof(IsAlphaVisible), false, propertyChanged: static (s, _, _) => s.UpdateRamp());
    /// <summary>Saturation and value ramps use the other components at full strength, so the ramp stays readable.</summary>
    public static readonly BindableProperty<DrawingColorSlider, bool> IsPerceptiveProperty =
        BindableProperty<DrawingColorSlider, bool>.Create(nameof(IsPerceptive), false, propertyChanged: static (s, _, _) => s.UpdateRamp());
    /// <summary>Rounds the slider value to whole units (degrees, 0..255 steps, percent for saturation/value/alpha).</summary>
    public static readonly BindableProperty<DrawingColorSlider, bool> IsRoundingEnabledProperty =
        BindableProperty<DrawingColorSlider, bool>.Create(nameof(IsRoundingEnabled), false);
    public static readonly BindableProperty<DrawingColorSlider, HsvColor> HsvColorProperty =
        BindableProperty<DrawingColorSlider, HsvColor>.Create(nameof(HsvColor), new HsvColor(0, 0, 0),
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (s, _, v) => s.FromHsvColor(v));
    public ColorModel ColorModel { get => GetValue(ColorModelProperty); set => SetValue(ColorModelProperty, value); }
    public ColorChannel ColorComponent { get => GetValue(ColorComponentProperty); set => SetValue(ColorComponentProperty, value); }
    public bool IsAlphaVisible { get => GetValue(IsAlphaVisibleProperty); set => SetValue(IsAlphaVisibleProperty, value); }
    public bool IsPerceptive { get => GetValue(IsPerceptiveProperty); set => SetValue(IsPerceptiveProperty, value); }
    public bool IsRoundingEnabled { get => GetValue(IsRoundingEnabledProperty); set => SetValue(IsRoundingEnabledProperty, value); }
    public HsvColor HsvColor { get => GetValue(HsvColorProperty); set => SetValue(HsvColorProperty, value); }
    public event EventHandler<ColorChangedEventArgs>? ColorChanged;
    private Color _reported = Colors.Black;
    private void FromChannel() => Component = ColorComponent switch
    {
        ColorChannel.Alpha => Media.ColorComponent.Alpha,
        ColorChannel.Component1 => ColorModel == ColorModel.Hsva ? Media.ColorComponent.Hue : Media.ColorComponent.Red,
        ColorChannel.Component2 => ColorModel == ColorModel.Hsva ? Media.ColorComponent.Saturation : Media.ColorComponent.Green,
        _ => ColorModel == ColorModel.Hsva ? Media.ColorComponent.Value : Media.ColorComponent.Blue
    };
    private void FromHsvColor(HsvColor hsv)
    {
        if (_synchronizing) return;
        _hue = hsv.H; _saturation = hsv.S; _brightness = hsv.V;
        SelectedColor = Color.FromHsv(hsv.H, hsv.S, hsv.V, (byte)Math.Round(hsv.A * 255));
    }
    private void Report()
    {
        var previous = _reported; _reported = SelectedColor;
        var wasSynchronizing = _synchronizing; _synchronizing = true;
        try { HsvColor = new HsvColor(_hue % 360, _saturation, _brightness, SelectedColor.A / 255d); }
        finally { _synchronizing = wasSynchronizing; }
        if (previous != _reported) ColorChanged?.Invoke(this, new ColorChangedEventArgs(previous, _reported));
    }

    private static readonly BindablePropertyKey<DrawingColorSlider, Brush?> RampKey =
        BindableProperty<DrawingColorSlider, Brush?>.CreateReadOnly(nameof(RampBrush), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorSlider, Brush?> RampBrushProperty = RampKey.BindableProperty;
    public Color SelectedColor { get => GetValue(SelectedColorProperty); set => SetValue(SelectedColorProperty, value); }
    public ColorComponent Component { get => GetValue(ComponentProperty); set => SetValue(ComponentProperty, value); }
    public Brush? RampBrush => GetValue(RampBrushProperty);
    private bool _synchronizing;
    private double _hue, _saturation, _brightness;
    public DrawingColorSlider() { IsMoveToPointEnabled = true; FromColor(); }
    internal void SynchronizeHsvCoordinates(double hue, double saturation, double brightness)
    { _hue = hue; _saturation = saturation; _brightness = brightness; UpdateRamp(); }
    private void FromColor()
    {
        if (_synchronizing) return;
        var hsv = SelectedColor.ToHsv();
        if (hsv.S > 0) _hue = hsv.H;
        _saturation = hsv.S; _brightness = hsv.V;
        _synchronizing = true;
        try
        {
            Minimum = 0; Maximum = Component == Media.ColorComponent.Hue ? 360 : Component >= Media.ColorComponent.Red ? 255 : 1;
            SmallChange = Maximum / 100; LargeChange = Maximum / 10;
            Value = Component switch
            {
                Media.ColorComponent.Hue => _hue, Media.ColorComponent.Saturation => _saturation, Media.ColorComponent.Value => _brightness,
                Media.ColorComponent.Alpha => SelectedColor.A / 255d, Media.ColorComponent.Red => SelectedColor.R,
                Media.ColorComponent.Green => SelectedColor.G, _ => SelectedColor.B
            };
            UpdateRamp();
        }
        finally { _synchronizing = false; }
        Report();
    }
    protected override void OnValueChanged()
    {
        if (!_synchronizing)
        {
            _synchronizing = true;
            try
            {
                var color = SelectedColor;
                // Rounding keeps whole degrees and whole percent for hue, saturation, value and alpha.
                var value = !IsRoundingEnabled ? Value : Component is Media.ColorComponent.Hue or Media.ColorComponent.Red or Media.ColorComponent.Green or Media.ColorComponent.Blue
                    ? Math.Round(Value) : Math.Round(Value * 100) / 100;
                switch (Component)
                {
                    case Media.ColorComponent.Hue: _hue = value; break;
                    case Media.ColorComponent.Saturation: _saturation = value; break;
                    case Media.ColorComponent.Value: _brightness = value; break;
                }
                SelectedColor = Component switch
                {
                    Media.ColorComponent.Alpha => Color.FromArgb((byte)Math.Round(value * 255), color.R, color.G, color.B),
                    Media.ColorComponent.Red => Color.FromArgb(color.A, (byte)Math.Round(Value), color.G, color.B),
                    Media.ColorComponent.Green => Color.FromArgb(color.A, color.R, (byte)Math.Round(Value), color.B),
                    Media.ColorComponent.Blue => Color.FromArgb(color.A, color.R, color.G, (byte)Math.Round(Value)),
                    _ => Color.FromHsv(_hue, _saturation, _brightness, color.A)
                };
                UpdateRamp();
            }
            finally { _synchronizing = false; }
            Report();
        }
        base.OnValueChanged();
    }
    private void UpdateRamp()
    {
        var color = SelectedColor;
        var startPoint = Orientation == Orientation.Vertical
            ? new Point(0, VisualReversed ? 1 : 0) : new Point(VisualReversed ? 1 : 0, 0);
        var endPoint = Orientation == Orientation.Vertical
            ? new Point(0, VisualReversed ? 0 : 1) : new Point(VisualReversed ? 0 : 1, 0);
        if (Component == Media.ColorComponent.Hue)
        {
            SetValue(RampKey, new LinearGradientBrush(startPoint, endPoint, new GradientStop(0, Colors.Red), new GradientStop(1d / 6, Colors.Yellow),
                new GradientStop(2d / 6, Colors.Lime), new GradientStop(.5, Colors.Cyan), new GradientStop(4d / 6, Colors.Blue),
                new GradientStop(5d / 6, Colors.Magenta), new GradientStop(1, Colors.Red))); return;
        }
        var (start, end) = Component switch
        {
            Media.ColorComponent.Saturation => (Color.FromHsv(_hue, 0, IsPerceptive ? 1 : _brightness), Color.FromHsv(_hue, 1, IsPerceptive ? 1 : _brightness)),
            Media.ColorComponent.Value => (Colors.Black, Color.FromHsv(_hue, IsPerceptive ? 1 : _saturation, 1)),
            Media.ColorComponent.Alpha => (Color.FromArgb(0, color.R, color.G, color.B), Color.FromRgb(color.R, color.G, color.B)),
            Media.ColorComponent.Red => (Color.FromRgb(0, color.G, color.B), Color.FromRgb(255, color.G, color.B)),
            Media.ColorComponent.Green => (Color.FromRgb(color.R, 0, color.B), Color.FromRgb(color.R, 255, color.B)),
            _ => (Color.FromRgb(color.R, color.G, 0), Color.FromRgb(color.R, color.G, 255))
        };
        if (IsAlphaVisible && Component != Media.ColorComponent.Alpha)
        { start = Color.FromArgb(color.A, start.R, start.G, start.B); end = Color.FromArgb(color.A, end.R, end.G, end.B); }
        SetValue(RampKey, new LinearGradientBrush(startPoint, endPoint, new GradientStop(0, start), new GradientStop(1, end)));
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == OrientationProperty || property == IsDirectionReversedProperty || property == FlowDirectionProperty) UpdateRamp();
    }
}
