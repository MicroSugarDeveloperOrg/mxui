using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Old and new color of a color control (standard ColorChangedEventArgs).</summary>
public sealed class ColorChangedEventArgs(Color oldColor, Color newColor) : EventArgs
{
    public Color OldColor { get; } = oldColor;
    public Color NewColor { get; } = newColor;
}

/// <summary>Color model a component slider works in (standard ColorModel).</summary>
public enum ColorModel { Hsva, Rgba }

/// <summary>Component of the current ColorModel (standard ColorComponent: Component1..3 are H/S/V or R/G/B).</summary>
public enum ColorChannel { Alpha, Component1, Component2, Component3 }

/// <summary>HSV component (standard HsvComponent), e.g. the spectrum's third component.</summary>
public enum HsvComponent { Alpha, Hue, Saturation, Value }

/// <summary>The two HSV components a spectrum plots, first on X (or around the ring), second on Y (or along the radius).</summary>
public enum ColorSpectrumComponents { HueSaturation, HueValue, SaturationHue, SaturationValue, ValueHue, ValueSaturation }

/// <summary>Spectrum outline (standard ColorSpectrumShape).</summary>
public enum ColorSpectrumShape { Box, Ring }

/// <summary>Where alpha is written in hex input (standard AlphaComponentPosition).</summary>
public enum AlphaComponentPosition { Leading, Trailing }
