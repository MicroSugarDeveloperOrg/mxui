using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>An independently authored HSL/contrast theme. No Ant Design algorithms, tokens or renderer references.</summary>
public sealed class StudioThemeAlgorithm : IThemeAlgorithm<Color>
{
    public static readonly ThemeTokenKey<Color> Brand = new("studio.brand");
    public static readonly ThemeTokenKey<Color> Surface = new("studio.surface");
    public static readonly ThemeTokenKey<Color> Ink = new("studio.ink");
    public ThemeTokenSnapshot Generate(Color seed, ThemeAlgorithmContext context)
    {
        if (seed.A != 255) throw new ArgumentException("Studio seeds must be opaque.", nameof(seed));
        var hsl = seed.ToHsl(); var dark = context.Variant.Equals(ThemeVariant.Dark);
        var surface = Color.FromHsl(hsl.H, .15, dark ? .12 : .96);
        var brand = Color.FromHsl(hsl.H, Math.Max(.4, hsl.S), dark ? .68 : .36);
        return new ThemeTokenBuilder().Set(Brand, brand).Set(Surface, surface)
            .Set(Ink, Luminance(brand) > .179 ? Colors.Black : Colors.White).Build();
    }
    private static double Luminance(Color c)
    {
        static double Linear(byte channel) { var v = channel / 255d; return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); }
        return .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
    }
}

public sealed class StudioResourceMapper : IThemeResourceMapper
{
    public DrawingResourceDictionary Map(ThemeTokenSnapshot tokens, ThemeVariant variant) => new()
    {
        ["studio.brand"] = new SolidColorBrush(tokens.Get(StudioThemeAlgorithm.Brand)),
        ["studio.surface"] = new SolidColorBrush(tokens.Get(StudioThemeAlgorithm.Surface)),
        ["studio.ink"] = new SolidColorBrush(tokens.Get(StudioThemeAlgorithm.Ink))
    };
}

/// <summary>Sample extension package; only depends on the public framework theme contracts.</summary>
public sealed class StudioTheme : IDrawingStyle
{
    private readonly DrawingThemeResourcePublisher<Color> _publisher;
    public StudioTheme() : this(Color.FromHtml("#722ed1")) { }
    public StudioTheme(Color seed) => _publisher = new(seed, new StudioThemeAlgorithm(), new StudioResourceMapper());
    public Color Seed { get => _publisher.Seed; set => _publisher.Update(value); }
    public DrawingResourceDictionary Resources => _publisher.Resources;
    public DrawingResourceDictionary Overrides => _publisher.Overrides;
    public IDisposable Attach(IDrawingElement root, bool applicationScope = false, int scopeDepth = 0)
    {
        var styles = new DrawingStyles(); styles.Resources.MergedDictionaries.Add(Resources);
        return styles.Attach(root, applicationScope, scopeDepth);
    }
}
