namespace MicroSugar.Mxui.Typography;

/// <summary>Portable font weight. Platforms may apply their own font fallback.</summary>
public enum FontWeight
{
    // Preserve the original values for already compiled consumers.
    Normal = 0, Bold = 1,
    Thin = 100, ExtraLight = 200, Light = 300, Medium = 500,
    SemiBold = 600, ExtraBold = 800, Black = 900, ExtraBlack = 1000
}

public static class FontWeightExtensions
{
    public static bool IsValid(this FontWeight weight) => weight is FontWeight.Normal or FontWeight.Bold || (int)weight is >= 100 and <= 1000;
    /// <summary>OpenType/CSS weight, independent of the legacy enum representation.</summary>
    public static int ToOpenTypeWeight(this FontWeight weight) => weight switch
    {
        FontWeight.Normal => 400, FontWeight.Bold => 700,
        _ when weight.IsValid() => (int)weight,
        _ => throw new ArgumentOutOfRangeException(nameof(weight))
    };
    public static FontWeight FromOpenTypeWeight(int weight) => weight switch
    {
        400 => FontWeight.Normal, 700 => FontWeight.Bold,
        >= 100 and <= 1000 => (FontWeight)weight,
        _ => throw new ArgumentOutOfRangeException(nameof(weight))
    };
}

/// <summary>Portable font slant.</summary>
public enum FontStyle { Normal, Italic }

/// <summary>
/// Immutable, platform-neutral font request. The font size is in logical pixels.
/// A null family requests the application's default family (the native UI font until configured).
/// A string names an installed font preference; missing glyphs and families use native fallback.
/// The <see cref="Family"/> object carries embedded and ordered fallback requests. Platform bridges
/// resolve that complete request; <see cref="FontFamily"/> remains a legacy single-name view only.
/// Native controls use FontFamilyResolver.UsesNativeDefault to preserve theme defaults when
/// the application has no font preference or the request explicitly chooses System.
/// </summary>
public sealed class FontDescriptor : IEquatable<FontDescriptor>
{
    public FontFamily Family { get; }
    /// <summary>Legacy single-name view. For full fallback or embedded assets use <see cref="Family"/>.</summary>
    public string? FontFamily { get; }
    public double FontSize { get; }
    public FontWeight Weight { get; }
    public FontStyle Style { get; }
    /// <summary>Requested width class; a face of that width is used when the platform finds one.</summary>
    public FontStretch Stretch { get; } = FontStretch.Normal;
    /// <summary>Extra space added after each text element, in logical pixels (negative tightens).</summary>
    public double LetterSpacing { get; }
    /// <summary>OpenType feature settings for the whole run; empty uses the font defaults.</summary>
    public FontFeatureCollection Features { get; } = FontFeatureCollection.Empty;
    /// <summary>True when stretch, letter spacing or features differ from the defaults.</summary>
    public bool HasTypography => Stretch != FontStretch.Normal || LetterSpacing != 0 || Features.Count > 0;
    public bool Equals(FontDescriptor? other) => ReferenceEquals(this, other) || other is not null &&
        Family.Equals(other.Family) && FontSize.Equals(other.FontSize) && Weight == other.Weight && Style == other.Style &&
        Stretch == other.Stretch && LetterSpacing.Equals(other.LetterSpacing) && Features.Equals(other.Features);
    public override bool Equals(object? obj) => obj is FontDescriptor other && Equals(other);
    public override int GetHashCode()
    {
        unchecked
        {
            var hash = ((Family.GetHashCode() * 397 ^ FontSize.GetHashCode()) * 397 ^ (int)Weight) * 397 ^ (int)Style;
            return HasTypography ? ((hash * 397 ^ (int)Stretch) * 397 ^ LetterSpacing.GetHashCode()) * 397 ^ Features.GetHashCode() : hash;
        }
    }

    public FontDescriptor(string? fontFamily = null, double fontSize = 14,
        FontWeight weight = FontWeight.Normal, FontStyle style = FontStyle.Normal)
        : this(fontFamily is null ? Typography.FontFamily.Application : Typography.FontFamily.Installed(fontFamily),
            fontSize, weight, style) { }

    /// <summary>Standard Typeface.Default: the application font family at the default size, normal weight and style.</summary>
    public static FontDescriptor Default { get; } = new();

    /// <summary>Create a request from the richer family model without making legacy null constructor calls ambiguous.</summary>
    public static FontDescriptor ForFamily(FontFamily family, double fontSize = 14,
        FontWeight weight = FontWeight.Normal, FontStyle style = FontStyle.Normal)
        => new(family, fontSize, weight, style);

    /// <summary>Same request with another size; stretch, letter spacing and features are kept.</summary>
    public FontDescriptor WithFontSize(double fontSize) => fontSize.Equals(FontSize) ? this : With(Family, fontSize, Weight, Style);
    /// <summary>Same request scaled by a factor: font size and letter spacing scale together.</summary>
    public FontDescriptor Scale(double factor) => factor == 1 ? this :
        new(Family, FontSize * factor, Weight, Style, Stretch, LetterSpacing * factor, Features);
    /// <summary>Same request with another weight; stretch, letter spacing and features are kept.</summary>
    public FontDescriptor WithWeight(FontWeight weight) => weight == Weight ? this : With(Family, FontSize, weight, Style);
    /// <summary>Same request with another slant; stretch, letter spacing and features are kept.</summary>
    public FontDescriptor WithStyle(FontStyle style) => style == Style ? this : With(Family, FontSize, Weight, style);
    /// <summary>Same request with another family; stretch, letter spacing and features are kept.</summary>
    public FontDescriptor WithFamily(FontFamily family) => family.Equals(Family) ? this : With(family, FontSize, Weight, Style);
    /// <summary>Same family, size, weight and slant with the given width, letter spacing and features.</summary>
    public FontDescriptor WithTypography(FontStretch stretch, double letterSpacing, FontFeatureCollection? features)
    {
        features ??= FontFeatureCollection.Empty;
        if (stretch == Stretch && letterSpacing.Equals(LetterSpacing) && features.Equals(Features)) return this;
        return new(Family, FontSize, Weight, Style, stretch, letterSpacing, features);
    }

    private FontDescriptor With(FontFamily family, double fontSize, FontWeight weight, FontStyle style)
        => new(family, fontSize, weight, style, Stretch, LetterSpacing, Features);

    private FontDescriptor(FontFamily family, double fontSize, FontWeight weight, FontStyle style,
        FontStretch stretch, double letterSpacing, FontFeatureCollection features)
        : this(family, fontSize, weight, style)
    {
        if (stretch is < FontStretch.UltraCondensed or > FontStretch.UltraExpanded)
            throw new ArgumentOutOfRangeException(nameof(stretch));
        if (double.IsNaN(letterSpacing) || double.IsInfinity(letterSpacing))
            throw new ArgumentOutOfRangeException(nameof(letterSpacing));
        Stretch = stretch; LetterSpacing = letterSpacing; Features = features ?? throw new ArgumentNullException(nameof(features));
    }

    private FontDescriptor(FontFamily family, double fontSize,
        FontWeight weight, FontStyle style)
    {
        Family = family ?? throw new ArgumentNullException(nameof(family));
        if (double.IsNaN(fontSize) || double.IsInfinity(fontSize) || fontSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(fontSize));
        if (!weight.IsValid())
            throw new ArgumentOutOfRangeException(nameof(weight));
        if (style != FontStyle.Normal && style != FontStyle.Italic)
            throw new ArgumentOutOfRangeException(nameof(style));

        FontFamily = family.FirstInstalledName;
        FontSize = fontSize;
        Weight = FontWeightExtensions.FromOpenTypeWeight(weight.ToOpenTypeWeight());
        Style = style;
    }
}
