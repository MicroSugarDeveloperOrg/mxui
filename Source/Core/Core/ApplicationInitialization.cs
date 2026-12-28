namespace MicroSugar.Mxui;

/// <summary>Both stages run before application services and the first view are activated.</summary>
public enum ApplicationInitializationStage { BeforePlatform, AfterPlatform }

/// <summary>Optional facet for components registered by Use: constructors only declare dependencies.</summary>
public interface IApplicationInitializationProvider
{
    IEnumerable<ApplicationInitialization> GetInitializations();
}

/// <summary>An immutable, explicitly registered startup operation. No reflection or assembly scanning.</summary>
public sealed class ApplicationInitialization
{
    public string Key { get; }
    public string? ConfigurationKey { get; }
    public ApplicationInitializationStage Stage { get; }
    public IReadOnlyList<string> Dependencies { get; }
    internal Func<ApplicationInitializationContext, CancellationToken, Task> Initialize { get; }

    public ApplicationInitialization(string key,
        Func<ApplicationInitializationContext, CancellationToken, Task> initialize,
        ApplicationInitializationStage stage = ApplicationInitializationStage.AfterPlatform,
        string? configurationKey = null, params string[] dependencies)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Initialization key is required.", nameof(key));
        if (stage != ApplicationInitializationStage.BeforePlatform && stage != ApplicationInitializationStage.AfterPlatform)
            throw new ArgumentOutOfRangeException(nameof(stage));
        Key = key; Initialize = initialize ?? throw new ArgumentNullException(nameof(initialize));
        Stage = stage; ConfigurationKey = configurationKey;
        var copy = (string[])(dependencies ?? throw new ArgumentNullException(nameof(dependencies))).Clone();
        foreach (var dependency in copy)
            if (string.IsNullOrWhiteSpace(dependency)) throw new ArgumentException("Dependency key is required.", nameof(dependencies));
        Dependencies = Array.AsReadOnly(copy);
    }
}

/// <summary>Run-scoped cleanup. Register a lease before any subsequent operation can fail.</summary>
public sealed class ApplicationInitializationContext
{
    private readonly Action<IDisposable> _register;
    private bool _active = true;
    private readonly object _gate = new();
    public IMxuiApplication Application { get; }
    internal ApplicationInitializationContext(IMxuiApplication application, Action<IDisposable> register)
    { Application = application; _register = register; }
    public void RegisterCleanup(IDisposable lease)
    {
        if (lease is null) throw new ArgumentNullException(nameof(lease));
        lock (_gate)
        {
            if (!_active) throw new InvalidOperationException("The initialization operation has already completed.");
            _register(lease);
        }
    }
    internal void Complete() { lock (_gate) _active = false; }
}
