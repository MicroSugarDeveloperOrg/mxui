using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Application.Styles entry supplying the default Ant Design drawing appearance.</summary>
public sealed class AntDesignTheme : BindableObject, IDrawingPassiveLayoutStyle
{
    public static readonly BindableProperty<AntDesignTheme, AntDesignSeed> SeedProperty =
        BindableProperty<AntDesignTheme, AntDesignSeed>.Create(nameof(Seed), AntDesignSeed.Default,
            validateValue: static (theme, seed) => seed is not null && theme._publisher.CheckAccess(),
            propertyChanged: static (theme, _, seed) => { if (!ReferenceEquals(theme._publisher.Seed, seed)) theme._publisher.Update(seed); });
    private readonly DrawingThemeResourcePublisher<AntDesignSeed> _publisher;
    public AntDesignTheme() : this(AntDesignSeed.Default) { }
    public AntDesignTheme(AntDesignSeed seed, IThemeAlgorithm<AntDesignSeed>? algorithm = null)
    {
        _publisher = new(seed ?? throw new ArgumentNullException(nameof(seed)), algorithm ?? new AntDesignThemeAlgorithm(), new AntDesignResourceMapper(), AntDesignStyles.CreateResources());
        Seed = seed ?? throw new ArgumentNullException(nameof(seed));
    }
    /// <summary>Change all seed inputs with one publication. Suitable for typed bindings.</summary>
    public AntDesignSeed Seed { get => GetValue(SeedProperty); set => SetValue(SeedProperty, value); }
    public DrawingResourceDictionary Resources => _publisher.Resources;
    public DrawingResourceDictionary Overrides => _publisher.Overrides;
    public DrawingThemeSnapshot Snapshot => _publisher.Current;
    public IThemeAlgorithm<AntDesignSeed> Algorithm => _publisher.Algorithm;
    public DrawingThemePreparedUpdate<AntDesignSeed> PrepareConfiguration(AntDesignSeed seed, IThemeAlgorithm<AntDesignSeed> algorithm, DrawingResourceDictionary overrides)
        => _publisher.PrepareConfiguration(seed, algorithm, overrides);
    public void ApplyConfiguration(DrawingThemePreparedUpdate<AntDesignSeed> update)
    {
        _publisher.ApplyConfiguration(update);
        // Sync typed bindings only after the complete configuration has committed.
        Seed = _publisher.Seed;
    }
    public IDisposable Attach(IDrawingElement root, bool applicationScope = false, int scopeDepth = 0)
    {
        var styles = new DrawingStyles();
        styles.Resources.MergedDictionaries.Add(Resources);
        styles.Add(AntDesignStyles.RootMetricStyles());
        return styles.Attach(root, applicationScope, scopeDepth);
    }
}
