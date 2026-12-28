using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Immutable inputs. Brand changes do not implicitly recolor independent status seeds.</summary>
public sealed class AntDesignSeed
{
    public AntDesignMetrics Metrics { get; private set; } = AntDesignMetrics.Default;
    public static AntDesignSeed Default { get; } = new(Color.FromRgb(0x16, 0x77, 0xff));
    public AntDesignSeed(Color primary, Color? success = null, Color? warning = null, Color? error = null,
        Color? lightBackground = null, Color? darkBackground = null)
    {
        Primary = Opaque(primary); Success = Opaque(success ?? Color.FromHtml("#52c41a"));
        Warning = Opaque(warning ?? Color.FromHtml("#faad14")); Error = Opaque(error ?? Color.FromHtml("#ff4d4f"));
        LightBackground = Opaque(lightBackground ?? Colors.White); DarkBackground = Opaque(darkBackground ?? Color.FromHtml("#141414"));
    }
    public Color Primary { get; }
    public Color Success { get; }
    public Color Warning { get; }
    public Color Error { get; }
    public Color LightBackground { get; }
    public Color DarkBackground { get; }
    public AntDesignSeed WithPrimary(Color primary) => new(primary, Success, Warning, Error, LightBackground, DarkBackground) { Metrics = Metrics };
    public AntDesignSeed WithMetrics(AntDesignMetrics metrics) => new(Primary, Success, Warning, Error, LightBackground, DarkBackground)
        { Metrics = metrics ?? throw new ArgumentNullException(nameof(metrics)) };
    internal static Color Opaque(Color color) => color.A == 255 ? color : throw new ArgumentException("Ant Design seed colors must be opaque.", nameof(color));
}

/// <summary>Typed keys for the drawing theme's existing semantic brush names.</summary>
public static class AntDesignTokens
{
    public static readonly ThemeTokenKey<double> FontSize = new("antd.font-size", static value => Finite(value) && value > 0);
    public static readonly ThemeTokenKey<double> Spacing = new("antd.spacing", static value => Finite(value) && value >= 0);
    public static readonly ThemeTokenKey<CornerRadius> CornerRadius = new("antd.corner-radius", static value =>
        Nonnegative(value.TopLeft) && Nonnegative(value.TopRight) && Nonnegative(value.BottomRight) && Nonnegative(value.BottomLeft) && Nonnegative(value.TopLeftY) && Nonnegative(value.TopRightY) && Nonnegative(value.BottomRightY) && Nonnegative(value.BottomLeftY));
    public static readonly ThemeTokenKey<double> ControlHeight = new("antd.control-height", static value => Finite(value) && value > 0);
    public static readonly ThemeTokenKey<Thickness> ControlPadding = new("antd.control-padding", static value =>
        Nonnegative(value.Left) && Nonnegative(value.Top) && Nonnegative(value.Right) && Nonnegative(value.Bottom));
    public static readonly ThemeTokenKey<MicroSugar.Mxui.Rendering.DrawingBoxShadowCollection> BoxShadow = new("antd.box-shadow", static value => value is not null);
    public static readonly ThemeTokenKey<TimeSpan> MotionDuration = new("antd.motion-duration", static value => value >= TimeSpan.Zero);
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static bool Nonnegative(double value) => Finite(value) && value >= 0;
    public static IReadOnlyList<ThemeTokenKey> AllMetrics { get; } = Array.AsReadOnly(new ThemeTokenKey[]
        { FontSize, Spacing, CornerRadius, ControlHeight, ControlPadding, BoxShadow, MotionDuration }.Concat(AntDesignComponentTokens.All).ToArray());
    public static readonly ThemeTokenKey<Color> Primary = new("antd.primary");
    public static readonly ThemeTokenKey<Color> PrimaryHover = new("antd.primary-hover");
    public static readonly ThemeTokenKey<Color> PrimaryActive = new("antd.primary-active");
    public static readonly ThemeTokenKey<Color> PrimaryBorder = new("antd.primary-border");
    public static readonly ThemeTokenKey<Color> PrimaryHoverBorder = new("antd.primary-hover-border");
    public static readonly ThemeTokenKey<Color> PrimaryActiveBorder = new("antd.primary-active-border");
    public static readonly ThemeTokenKey<Color> Text = new("antd.text");
    public static readonly ThemeTokenKey<Color> TextDisabled = new("antd.text-disabled");
    public static readonly ThemeTokenKey<Color> TextLight = new("antd.text-light");
    public static readonly ThemeTokenKey<Color> Surface = new("antd.surface");
    public static readonly ThemeTokenKey<Color> ToolTipBackground = new("antd.tooltip-background");
    public static readonly ThemeTokenKey<Color> SurfaceElevated = new("antd.surface-elevated");
    public static readonly ThemeTokenKey<Color> SliderTrack = new("antd.slider-track");
    public static readonly ThemeTokenKey<Color> SliderTrackHover = new("antd.slider-track-hover");
    public static readonly ThemeTokenKey<Color> MenuSelected = new("antd.menu-selected");
    public static readonly ThemeTokenKey<Color> SelectPopup = new("antd.select-popup");
    public static readonly ThemeTokenKey<Color> SelectOptionHover = new("antd.select-option-hover");
    public static readonly ThemeTokenKey<Color> SelectOptionSelected = new("antd.select-option-selected");
    public static readonly ThemeTokenKey<Color> SurfaceDisabled = new("antd.surface-disabled");
    public static readonly ThemeTokenKey<Color> Caret = new("antd.caret");
    public static readonly ThemeTokenKey<Color> Selection = new("antd.selection");
    public static readonly ThemeTokenKey<Color> Placeholder = new("antd.placeholder");
    public static readonly ThemeTokenKey<Color> Focus = new("antd.focus");
    public static readonly ThemeTokenKey<Color> Border = new("antd.border");
    public static readonly ThemeTokenKey<Color> Error = new("antd.error");
    public static readonly ThemeTokenKey<Color> ErrorHover = new("antd.error-hover");
    public static readonly ThemeTokenKey<Color> ErrorActive = new("antd.error-active");
    public static readonly ThemeTokenKey<Color> Warning = new("antd.warning");
    public static readonly ThemeTokenKey<Color> WarningHover = new("antd.warning-hover");
    public static readonly ThemeTokenKey<Color> WarningActive = new("antd.warning-active");
    public static readonly ThemeTokenKey<Color> Success = new("antd.success");
    public static readonly ThemeTokenKey<Color> SuccessHover = new("antd.success-hover");
    public static readonly ThemeTokenKey<Color> SuccessActive = new("antd.success-active");
    public static readonly ThemeTokenKey<Color> FillTertiary = new("antd.fill-tertiary");
    public static readonly ThemeTokenKey<Color> Fill = new("antd.fill");
    public static IReadOnlyList<ThemeTokenKey<Color>> All { get; } = Array.AsReadOnly(new[] {
        Primary, PrimaryHover, PrimaryActive, PrimaryBorder, PrimaryHoverBorder, PrimaryActiveBorder,
        Text, TextDisabled, TextLight, Surface, ToolTipBackground, SurfaceElevated, SliderTrack, SliderTrackHover, MenuSelected, SelectPopup, SelectOptionHover, SelectOptionSelected, SurfaceDisabled, Caret, Selection, Placeholder, Focus, Border,
        Error, ErrorHover, ErrorActive, Warning, WarningHover, WarningActive, Success, SuccessHover, SuccessActive, FillTertiary, Fill });
}

/// <summary>Ant Design ten-step palettes plus the semantic colors used by Mxui drawing templates.</summary>
public sealed class AntDesignThemeAlgorithm : IThemeAlgorithm<AntDesignSeed>
{
    public ThemeTokenSnapshot Generate(AntDesignSeed seed, ThemeAlgorithmContext context)
    {
        if (seed is null) throw new ArgumentNullException(nameof(seed));
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (!context.Variant.Equals(ThemeVariant.Light) && !context.Variant.Equals(ThemeVariant.Dark) && !context.Variant.Equals(ThemeVariant.Default))
            throw new ArgumentException("Ant Design supports Light, Dark and Default (Light).", nameof(context));
        var dark = context.Variant.Equals(ThemeVariant.Dark);
        var background = dark ? seed.DarkBackground : seed.LightBackground;
        var primary = GeneratePalette(seed.Primary, dark, background);
        var success = GeneratePalette(seed.Success, dark, background);
        var warning = GeneratePalette(seed.Warning, dark, background);
        var error = GeneratePalette(seed.Error, dark, background);
        var hover = dark ? 6 : 4; var active = dark ? 4 : 6;
        var text = dark ? Colors.White : Colors.Black;
        var result = new ThemeTokenBuilder()
            .Set(AntDesignTokens.Primary, primary[5].Color).Set(AntDesignTokens.PrimaryHover, primary[hover].Color).Set(AntDesignTokens.PrimaryActive, primary[active].Color)
            .Set(AntDesignTokens.PrimaryBorder, primary[5].Color).Set(AntDesignTokens.PrimaryHoverBorder, primary[hover].Color).Set(AntDesignTokens.PrimaryActiveBorder, primary[active].Color)
            .Set(AntDesignTokens.Caret, primary[5].Color).Set(AntDesignTokens.Focus, primary[5].Color).Set(AntDesignTokens.Selection, primary[1].Color)
            .Set(AntDesignTokens.Success, success[5].Color).Set(AntDesignTokens.SuccessHover, success[hover].Color).Set(AntDesignTokens.SuccessActive, success[active].Color)
            .Set(AntDesignTokens.Warning, warning[5].Color).Set(AntDesignTokens.WarningHover, warning[hover].Color).Set(AntDesignTokens.WarningActive, warning[active].Color)
            .Set(AntDesignTokens.Error, error[5].Color).Set(AntDesignTokens.ErrorHover, error[hover].Color).Set(AntDesignTokens.ErrorActive, error[active].Color)
            .Set(AntDesignTokens.ToolTipBackground, dark ? Color.FromHtml("#424242") : Color.FromHtml("#d9000000"))
            .Set(AntDesignTokens.SurfaceElevated, dark ? Color.FromHtml("#1f1f1f") : Colors.White)
            .Set(AntDesignTokens.SliderTrack, primary[2].Color).Set(AntDesignTokens.SliderTrackHover, primary[3].Color)
            .Set(AntDesignTokens.SelectPopup, dark ? Color.FromHtml("#1f1f1f") : Colors.White)
            .Set(AntDesignTokens.SelectOptionHover, Alpha(text, dark ? (byte)0x14 : (byte)0x0a))
            .Set(AntDesignTokens.MenuSelected, primary[0].Color)
            .Set(AntDesignTokens.SelectOptionSelected, primary[0].Color)
            .Set(AntDesignTokens.Surface, background).Set(AntDesignTokens.SurfaceDisabled, dark ? Color.FromHtml("#303030") : Color.FromHtml("#f5f5f5"))
            .Set(AntDesignTokens.Border, dark ? Color.FromHtml("#424242") : Color.FromHtml("#d9d9d9"))
            .Set(AntDesignTokens.Text, Alpha(text, 0xe0)).Set(AntDesignTokens.TextDisabled, Alpha(text, 0x40)).Set(AntDesignTokens.TextLight, Colors.White)
            .Set(AntDesignTokens.Placeholder, Alpha(text, 0x73)).Set(AntDesignTokens.FillTertiary, Alpha(text, 0x0a)).Set(AntDesignTokens.Fill, Alpha(text, 0x26));
        return result.Merge(seed.Metrics.Tokens()).Build();
    }
    private static Color Alpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    // Port of @ant-design/colors 8.0.1 src/generate.ts and FastColor HSV/mix rounding.
    // Copyright (c) 2018-present Ant UED. MIT license: see ThirdPartyNotices/AntDesignColors.txt.
    // Keep Math.floor(x + .5) (JavaScript Math.round), rather than .NET's midpoint-to-even.
    public static ColorPalette GeneratePalette(Color primary, bool dark = false, Color? background = null)
    {
        AntDesignSeed.Opaque(primary);
        var bg = AntDesignSeed.Opaque(background ?? Color.FromHtml("#141414"));
        // Match FastColor's byte-channel calculation order as well as its midpoint rounding.
        var max = Math.Max(primary.R, Math.Max(primary.G, primary.B));
        var min = Math.Min(primary.R, Math.Min(primary.G, primary.B));
        double delta = max - min;
        var hue = delta == 0 ? 0 : Round(60 * (primary.R == max
            ? (primary.G - primary.B) / delta + (primary.G < primary.B ? 6 : 0)
            : primary.G == max ? (primary.B - primary.R) / delta + 2 : (primary.R - primary.G) / delta + 4));
        var saturation = max == 0 ? 0 : delta / max;
        var brightness = max / 255d;
        var colors = new Color[10];
        for (var i = 5; i >= 1; i--) colors[5 - i] = Step(i, true);
        colors[5] = primary;
        for (var i = 1; i <= 4; i++) colors[5 + i] = Step(i, false);
        if (dark)
        {
            var source = (Color[])colors.Clone();
            var indices = new[] { 7, 6, 5, 5, 5, 5, 4, 3, 2, 1 };
            var amounts = new[] { 15, 25, 30, 45, 65, 85, 90, 95, 97, 98 };
            for (var i = 0; i < 10; i++) colors[i] = Mix(bg, source[indices[i]], amounts[i] / 100d);
        }
        return new ColorPalette(colors.Select((color, i) => new ColorPaletteEntry((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), color)));

        Color Step(int i, bool light)
        {
            var increasing = hue >= 60 && hue <= 240;
            var h = (hue + (light == increasing ? -2 : 2) * i + 360) % 360;
            var s = saturation;
            if (!(hue == 0 && s == 0))
            {
                s = Math.Min(1, light ? s - .16 * i : s + (i == 4 ? .16 : .05 * i));
                if (light && i == 5) s = Math.Min(.1, s);
                s = Round(Math.Max(.06, s) * 100) / 100;
            }
            var v = Round(Math.Max(0, Math.Min(1, brightness + (light ? .05 : -.15) * i)) * 100) / 100;
            return Hsv(h, s, v);
        }
    }
    private static double Round(double value) => Math.Floor(value + .5);
    private static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)Round(a.R + (b.R - a.R) * amount), (byte)Round(a.G + (b.G - a.G) * amount), (byte)Round(a.B + (b.B - a.B) * amount));
    private static Color Hsv(double h, double s, double v)
    {
        var sector = (int)Math.Floor(h / 60); var f = h / 60 - sector;
        var value = (byte)Round(v * 255); var p = (byte)Round(v * (1 - s) * 255);
        var q = (byte)Round(v * (1 - s * f) * 255); var t = (byte)Round(v * (1 - s * (1 - f)) * 255);
        return sector switch { 0 => Color.FromRgb(value, t, p), 1 => Color.FromRgb(q, value, p),
            2 => Color.FromRgb(p, value, t), 3 => Color.FromRgb(p, q, value), 4 => Color.FromRgb(t, p, value), _ => Color.FromRgb(value, p, q) };
    }
}

internal sealed class AntDesignResourceMapper : IThemeResourceMapper
{
    public DrawingResourceDictionary Map(ThemeTokenSnapshot tokens, ThemeVariant variant)
    {
        return new DrawingThemeTokenMapper().Map(tokens, variant);
    }
}
