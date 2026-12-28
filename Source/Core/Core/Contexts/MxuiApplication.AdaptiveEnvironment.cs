namespace MicroSugar.Mxui;

public abstract partial class MxuiApplication : IAdaptiveEnvironmentHost
{
    private readonly ApplicationAdaptiveEnvironment _adaptiveEnvironment = new();
    public IAdaptiveEnvironment AdaptiveEnvironment => _adaptiveEnvironment;
    internal void SetAdaptiveDefaults(AdaptiveEnvironmentSnapshot seed) => _adaptiveEnvironment.SetDefaults(seed);
    internal void ConfigureAdaptivePresentation(IAdaptiveEnvironment? source, AdaptivePlatform? platform,
        AdaptiveIdiom? idiom, AdaptiveInteraction? interaction)
        => _adaptiveEnvironment.Configure(source, platform, idiom, interaction);
}
