using System.Collections.ObjectModel;
using System.Threading;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Explicit typed mapping from algorithm data to a theme's resource names and immutable values.</summary>
public interface IThemeResourceMapper
{
    DrawingResourceDictionary Map(ThemeTokenSnapshot tokens, ThemeVariant variant);
}

public sealed class DrawingThemeSnapshot
{
    internal DrawingThemeSnapshot(Dictionary<ThemeVariant, ThemeTokenSnapshot> variants)
        => Variants = new ReadOnlyDictionary<ThemeVariant, ThemeTokenSnapshot>(variants);
    public IReadOnlyDictionary<ThemeVariant, ThemeTokenSnapshot> Variants { get; }
}

/// <summary>
/// Calculate all variants and map them before replacing one private resource slot. Create and update on the owning UI thread.
/// Local Resources entries and Overrides always survive regeneration. Mutable seed objects are not supported.
/// </summary>
public sealed class DrawingThemeResourcePublisher<TSeed>
{
    private readonly int _thread = Thread.CurrentThread.ManagedThreadId;
    private IThemeAlgorithm<TSeed> _algorithm;
    private DrawingResourceDictionary _configuration = new();
    private readonly IThemeResourceMapper _mapper;
    private readonly ThemeVariant[] _variants;
    private readonly ThemeVariant _fallback;
    private readonly DrawingResourceDictionary _slot = new();
    private bool _updating, _hasPending;
    private bool _publishingConfiguration;
    private TSeed _pending = default!;

    public DrawingThemeResourcePublisher(TSeed seed, IThemeAlgorithm<TSeed> algorithm, IThemeResourceMapper mapper,
        DrawingResourceDictionary? defaults = null, IEnumerable<ThemeVariant>? variants = null, ThemeVariant? fallback = null)
    {
        _algorithm = algorithm ?? throw new ArgumentNullException(nameof(algorithm));
        _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
        _variants = (variants ?? new[] { ThemeVariant.Light, ThemeVariant.Dark }).ToArray();
        _fallback = fallback ?? ThemeVariant.Light;
        if (_variants.Length == 0 || _variants.Any(v => v is null) || _variants.Distinct().Count() != _variants.Length || !_variants.Contains(_fallback))
            throw new ArgumentException("Variants must be nonempty, distinct, and contain the fallback.", nameof(variants));
        var candidate = Build(seed);
        Seed = seed; Current = candidate.Snapshot; Generation = 1;
        if (defaults is not null) Resources.MergedDictionaries.Add(defaults);
        _slot.MergedDictionaries.Add(candidate.Resources);
        Resources.MergedDictionaries.Add(_slot);
        Resources.MergedDictionaries.Add(Overrides);
    }

    public DrawingResourceDictionary Resources { get; } = new();
    public DrawingResourceDictionary Overrides { get; } = new();
    public TSeed Seed { get; private set; }
    public DrawingThemeSnapshot Current { get; private set; }
    public long Generation { get; private set; }
    public IThemeAlgorithm<TSeed> Algorithm => _algorithm;
    public bool CheckAccess() => Thread.CurrentThread.ManagedThreadId == _thread;

    /// <summary>Prepare complete seed/algorithm/common/variant resources without changing the live theme.</summary>
    public DrawingThemePreparedUpdate<TSeed> PrepareConfiguration(TSeed seed, IThemeAlgorithm<TSeed> algorithm, DrawingResourceDictionary overrides)
    {
        if (!CheckAccess()) throw new InvalidOperationException("Prepare theme resources on their owning UI thread.");
        if (_updating) throw new InvalidOperationException("Cannot prepare during theme publication.");
        if (algorithm is null) throw new ArgumentNullException(nameof(algorithm));
        if (overrides is null) throw new ArgumentNullException(nameof(overrides));
        if (overrides.MergedDictionaries.Count != 0 || overrides.ThemeDictionaries.Any(pair => pair.Key is not string key || !_variants.Any(variant => variant.Key == key) || pair.Value.MergedDictionaries.Count != 0 || pair.Value.ThemeDictionaries.Count != 0))
            throw new ArgumentException("Configuration overrides must be flat common and supported variant tables.", nameof(overrides));
        var copy = Copy(overrides); var candidate = Build(seed, algorithm, copy);
        return new(this, Generation, seed, algorithm, copy, candidate.Snapshot, candidate.Resources);
    }

    /// <summary>Commit a prepared complete snapshot once. Local Resources/Overrides are preserved.</summary>
    public void ApplyConfiguration(DrawingThemePreparedUpdate<TSeed> update)
    {
        if (!CheckAccess()) throw new InvalidOperationException("Publish theme resources on their owning UI thread.");
        if (_updating || update is null || !ReferenceEquals(update.Owner, this) || update.Generation != Generation)
            throw new InvalidOperationException("Theme configuration is stale or belongs to another publisher.");
        var oldSeed = Seed; var oldCurrent = Current; var oldAlgorithm = _algorithm; var oldConfiguration = _configuration;
        _updating = true; _publishingConfiguration = true;
        try
        {
            Seed = update.Seed; Current = update.Snapshot; _algorithm = update.Algorithm; _configuration = update.Overrides; Generation++;
            try { _slot.MergedDictionaries[0] = update.Resources; }
            catch (Exception error)
            {
                if (!ReferenceEquals(_slot.MergedDictionaries[0], update.Resources))
                { Seed = oldSeed; Current = oldCurrent; _algorithm = oldAlgorithm; _configuration = oldConfiguration; Generation--; throw; }
                // Observer failures occur after commit and must not turn a successful history operation into a failure.
                foreach (EventHandler<Exception> handler in PublicationFailed?.GetInvocationList() ?? Array.Empty<Delegate>()) try { handler(this, error); } catch { }
            }
        }
        finally { _updating = false; _publishingConfiguration = false; _hasPending = false; _pending = default!; }
    }
    public event EventHandler<Exception>? PublicationFailed;

    public void Update(TSeed seed)
    {
        if (!CheckAccess()) throw new InvalidOperationException("Publish theme resources on their owning UI thread.");
        if (_publishingConfiguration) throw new InvalidOperationException("Theme configuration publication cannot be reentrant.");
        if (_updating) { _pending = seed; _hasPending = true; return; }
        var errors = new List<Exception>();
        _updating = true;
        try
        {
            do
            {
                _hasPending = false;
                try
                {
                    var candidate = Build(seed); // Failure here leaves the previous complete snapshot intact.
                    Seed = seed; Current = candidate.Snapshot; Generation++;
                    // Changed handlers see the new complete data. A handler exception is post-commit, not rollback.
                    _slot.MergedDictionaries[0] = candidate.Resources;
                }
                catch (Exception error) { errors.Add(error); }
                if (_hasPending) seed = _pending;
            } while (_hasPending);
        }
        finally { _updating = false; _hasPending = false; _pending = default!; }
        if (errors.Count == 1) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(errors[0]).Throw();
        if (errors.Count > 1) throw new AggregateException(errors);
    }

    private (DrawingThemeSnapshot Snapshot, DrawingResourceDictionary Resources) Build(TSeed seed)
        => Build(seed, _algorithm, _configuration);
    private (DrawingThemeSnapshot Snapshot, DrawingResourceDictionary Resources) Build(TSeed seed, IThemeAlgorithm<TSeed> algorithm, DrawingResourceDictionary configuration)
    {
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Theme.Tokens.Generate", nameof(DrawingThemeResourcePublisher<TSeed>));
        var tokens = new Dictionary<ThemeVariant, ThemeTokenSnapshot>();
        var complete = new DrawingResourceDictionary();
        foreach (var variant in _variants)
        {
            var snapshot = algorithm.Generate(seed, new(variant)) ?? throw new InvalidOperationException("Algorithm returned null.");
            var mapped = Copy(_mapper.Map(snapshot, variant) ?? throw new InvalidOperationException("Mapper returned null."));
            var combined = new DrawingResourceDictionary(); combined.MergedDictionaries.Add(mapped);
            var common = new DrawingResourceDictionary(); foreach (var entry in configuration) common.Add(entry.Key, entry.Value);
            combined.MergedDictionaries.Add(common);
            if (configuration.ThemeDictionaries.TryGetValue(variant.Key, out var scoped)) combined.MergedDictionaries.Add(Copy(scoped));
            tokens.Add(variant, snapshot);
            complete.ThemeDictionaries.Add(variant.Key, combined);
            if (variant.Equals(_fallback)) complete.MergedDictionaries.Add(combined);
        }
        return (new(tokens), complete);
    }

    // Isolate dictionary structure from a mapper retaining and later modifying its output.
    // Resource values must be immutable; control themes may be shared without rebuilding their templates.
    private static DrawingResourceDictionary Copy(DrawingResourceDictionary source)
    {
        var copy = new DrawingResourceDictionary();
        foreach (var entry in source) copy.Add(entry.Key, entry.Value);
        foreach (var merged in source.MergedDictionaries) copy.MergedDictionaries.Add(Copy(merged));
        foreach (var theme in source.ThemeDictionaries) copy.ThemeDictionaries.Add(theme.Key, Copy(theme.Value));
        return copy;
    }
}

/// <summary>Opaque prepared publication; only its originating publisher may apply it, once.</summary>
public sealed class DrawingThemePreparedUpdate<TSeed>
{
    internal DrawingThemeResourcePublisher<TSeed> Owner { get; }
    internal long Generation { get; }
    public TSeed Seed { get; }
    internal IThemeAlgorithm<TSeed> Algorithm { get; }
    internal DrawingResourceDictionary Overrides { get; }
    public DrawingThemeSnapshot Snapshot { get; }
    internal DrawingResourceDictionary Resources { get; }
    internal DrawingThemePreparedUpdate(DrawingThemeResourcePublisher<TSeed> owner, long generation, TSeed seed,
        IThemeAlgorithm<TSeed> algorithm, DrawingResourceDictionary overrides, DrawingThemeSnapshot snapshot, DrawingResourceDictionary resources)
    { Owner = owner; Generation = generation; Seed = seed; Algorithm = algorithm; Overrides = overrides; Snapshot = snapshot; Resources = resources; }
}
