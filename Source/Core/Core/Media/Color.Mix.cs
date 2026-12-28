namespace MicroSugar.Mxui.Media;

/// <summary>Supported rectangular and polar interpolation spaces for CSS color mixing.</summary>
public enum ColorInterpolationSpace { Srgb, SrgbLinear, Oklab, Hsl, Hwb, Lab, Lch, Oklch, XyzD50, XyzD65 }
public enum HueInterpolationMethod { Shorter, Longer, Increasing, Decreasing }

public readonly partial struct Color
{
    /// <summary>CSS color-mix weights: omitted weights complement each other; a sum below one reduces alpha.</summary>
    public static Color Mix(Color first, Color second, double? firstWeight = null, double? secondWeight = null,
        ColorInterpolationSpace space = ColorInterpolationSpace.Srgb)
        => Mix(first, second, firstWeight, secondWeight, space, HueInterpolationMethod.Shorter);
    public static Color Mix(Color first, Color second, double? firstWeight, double? secondWeight,
        ColorInterpolationSpace space, HueInterpolationMethod hue)
    {
        var name = space switch
        {
            ColorInterpolationSpace.Srgb => "srgb", ColorInterpolationSpace.SrgbLinear => "srgb-linear", ColorInterpolationSpace.Oklab => "oklab",
            ColorInterpolationSpace.Hsl => "hsl", ColorInterpolationSpace.Hwb => "hwb", ColorInterpolationSpace.Lab => "lab",
            ColorInterpolationSpace.Lch => "lch", ColorInterpolationSpace.Oklch => "oklch", ColorInterpolationSpace.XyzD50 => "xyz-d50", ColorInterpolationSpace.XyzD65 => "xyz-d65",
            _ => throw new ArgumentOutOfRangeException(nameof(space))
        };
        var method = hue switch { HueInterpolationMethod.Shorter => "shorter", HueInterpolationMethod.Longer => "longer", HueInterpolationMethod.Increasing => "increasing", HueInterpolationMethod.Decreasing => "decreasing", _ => throw new ArgumentOutOfRangeException(nameof(hue)) };
        if (space is ColorInterpolationSpace.Hsl or ColorInterpolationSpace.Hwb or ColorInterpolationSpace.Lch or ColorInterpolationSpace.Oklch) name += " " + method + " hue";
        else if (hue != HueInterpolationMethod.Shorter) throw new ArgumentException("Hue interpolation needs a polar space.", nameof(hue));
        var value = ColorSyntax.CssColorSyntax.Mix(name, (first.A, first.R, first.G, first.B), firstWeight,
            (second.A, second.R, second.G, second.B), secondWeight);
        return FromArgb(value.A, value.R, value.G, value.B);
    }
}
