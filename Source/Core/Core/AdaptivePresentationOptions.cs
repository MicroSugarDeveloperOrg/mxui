using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

/// <summary>Application UI selection overrides, separate from actual native capabilities.
/// Null inherits the observed value; explicit Unknown chooses the selector's default branch.</summary>
public sealed class AdaptivePresentationOptions : IApplicationBuilderExtension
{
    public AdaptivePlatform? Platform { get; set; }
    public AdaptiveIdiom? Idiom { get; set; }
    public AdaptiveInteraction? Interaction { get; set; }
    /// <summary>A borrowed observable source. The factory must not allocate native resources
    /// during Build. Resource-owning sources manage their leases with application initializations.</summary>
    public Func<IMxuiApplication, IAdaptiveEnvironment>? SourceFactory { get; set; }
    public Action<ApplicationExtensionContext> Compile()
    {
        var platform = Platform; var idiom = Idiom; var interaction = Interaction; var source = SourceFactory;
        // Validate before any extension creates services, without runtime enum reflection.
        _ = new AdaptiveEnvironmentSnapshot(platform ?? AdaptivePlatform.Unknown,
            idiom ?? AdaptiveIdiom.Unknown, interaction ?? AdaptiveInteraction.Unknown);
        return context =>
        {
            var environment = source?.Invoke(context.Application);
            if (source is not null && environment is null) throw new InvalidOperationException("Adaptive environment source factory returned null.");
            if (environment is IApplicationInitializationProvider initialization)
                foreach (var operation in initialization.GetInitializations() ?? throw new InvalidOperationException("Adaptive source returned a null initialization sequence."))
                    context.RegisterInitialization(operation);
            ((MxuiApplication)context.Application).ConfigureAdaptivePresentation(environment, platform, idiom, interaction);
        };
    }
}

public static class AdaptivePresentationRegistration
{
    /// <summary>Shared Application defaults and platform entry overrides use the same registration.</summary>
    public static ApplicationBuilder UseAdaptivePresentation(this ApplicationBuilder builder,
        Action<AdaptivePresentationOptions>? configure = null)
        => (builder ?? throw new ArgumentNullException(nameof(builder)))
            .UseExtension<AdaptivePresentationOptions>(options => configure?.Invoke(options));
}

internal sealed class ApplicationAdaptiveEnvironment : IAdaptiveEnvironment
{
    private AdaptiveEnvironmentSnapshot _seed, _current;
    private IAdaptiveEnvironment? _source;
    private IDisposable? _subscription;
    private AdaptivePlatform? _platform;
    private AdaptiveIdiom? _idiom;
    private AdaptiveInteraction? _interaction;
    public AdaptiveEnvironmentSnapshot Current => _current;
    public event EventHandler? Changed;
    internal void SetDefaults(AdaptiveEnvironmentSnapshot seed) { _seed = seed; Publish(); }
    internal void Configure(IAdaptiveEnvironment? source, AdaptivePlatform? platform,
        AdaptiveIdiom? idiom, AdaptiveInteraction? interaction)
    {
        if (ReferenceEquals(source, this)) throw new InvalidOperationException("An adaptive environment cannot observe itself.");
        _subscription?.Dispose(); _subscription = null;
        _source = source; _platform = platform; _idiom = idiom; _interaction = interaction;
        if (source is not null)
            _subscription = new WeakEventSubscription<IAdaptiveEnvironment, ApplicationAdaptiveEnvironment>(source, this,
                static (value, handler) => value.Changed += handler, static (value, handler) => value.Changed -= handler,
                static (value, _, _) => value.Publish());
        Publish();
    }
    private void Publish()
    {
        var observed = _source?.Current ?? _seed;
        var snapshot = new AdaptiveEnvironmentSnapshot(
            _platform ?? (observed.Platform != AdaptivePlatform.Unknown ? observed.Platform : _seed.Platform),
            _idiom ?? observed.Idiom, _interaction ?? observed.Interaction, observed.Host ?? _seed.Host);
        if (snapshot == _current) return;
        _current = snapshot; Changed?.Invoke(this, EventArgs.Empty);
    }
}
