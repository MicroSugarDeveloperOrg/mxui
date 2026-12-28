using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Independent, replaceable preview template; transparency is represented over a themed checkerboard.</summary>
public class DrawingColorPreviewer : DrawingTemplatedControl
{
    public static readonly BindableProperty<DrawingColorPreviewer, Color> ColorProperty =
        BindableProperty<DrawingColorPreviewer, Color>.Create(nameof(Color), Colors.Black, defaultBindingMode: BindingMode.TwoWay,
            propertyChanged: static (p, old, value) => p.ColorUpdated(old, value), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorPreviewer, HsvColor> HsvColorProperty =
        BindableProperty<DrawingColorPreviewer, HsvColor>.Create(nameof(HsvColor), new HsvColor(0, 0, 0),
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (p, _, v) => { if (!p._synchronizing) p.Color = Color.FromHsv(v.H, v.S, v.V, (byte)Math.Round(v.A * 255)); });
    /// <summary>Show lighter and darker accent swatches beside the preview (the theme lays them out).</summary>
    public static readonly BindableProperty<DrawingColorPreviewer, bool> IsAccentColorsVisibleProperty =
        BindableProperty<DrawingColorPreviewer, bool>.Create(nameof(IsAccentColorsVisible), true);
    public static readonly BindableProperty<DrawingColorPreviewer, Brush?> CheckerLightProperty =
        BindableProperty<DrawingColorPreviewer, Brush?>.Create(nameof(CheckerLight), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorPreviewer, Brush?> CheckerDarkProperty =
        BindableProperty<DrawingColorPreviewer, Brush?>.Create(nameof(CheckerDark), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingColorPreviewer, double> TileSizeProperty =
        BindableProperty<DrawingColorPreviewer, double>.Create(nameof(TileSize), 6d, validateValue: static (_, v) => DrawingRangeBase.Finite(v) && v >= 1,
            options: BindablePropertyOptions.AffectsRender);
    public Color Color { get => GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public HsvColor HsvColor { get => GetValue(HsvColorProperty); set => SetValue(HsvColorProperty, value); }
    public bool IsAccentColorsVisible { get => GetValue(IsAccentColorsVisibleProperty); set => SetValue(IsAccentColorsVisibleProperty, value); }
    public event EventHandler<ColorChangedEventArgs>? ColorChanged;
    private bool _synchronizing;
    private void ColorUpdated(Color previous, Color current)
    {
        _synchronizing = true;
        try { HsvColor = HsvColor.FromColor(current); }
        finally { _synchronizing = false; }
        ColorChanged?.Invoke(this, new ColorChangedEventArgs(previous, current));
    }
    /// <summary>An accent of the current color: steps above zero are lighter, below zero darker (value moves by 20 % per step).</summary>
    public Color GetAccentColor(int step)
    {
        var hsv = HsvColor.FromColor(Color);
        var value = Math.Max(0, Math.Min(1, hsv.V + step * .2));
        var saturation = step > 0 && hsv.V + step * .2 > 1 ? Math.Max(0, hsv.S - (hsv.V + step * .2 - 1)) : hsv.S;
        return Color.FromHsv(hsv.H, saturation, value, Color.A);
    }
    public Brush? CheckerLight { get => GetValue(CheckerLightProperty); set => SetValue(CheckerLightProperty, value); }
    public Brush? CheckerDark { get => GetValue(CheckerDarkProperty); set => SetValue(CheckerDarkProperty, value); }
    public double TileSize { get => GetValue(TileSizeProperty); set => SetValue(TileSizeProperty, value); }
}
