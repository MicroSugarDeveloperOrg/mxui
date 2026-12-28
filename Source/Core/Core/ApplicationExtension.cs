namespace MicroSugar.Mxui;

/// <summary>Static, application-scoped extension configuration. Compile must validate and freeze
/// configuration without allocating native resources; each Build gets its own registration.</summary>
public interface IApplicationBuilderExtension
{
    Action<ApplicationExtensionContext> Compile();
}

/// <summary>Build-time services, before the application is published or creates views.</summary>
public sealed class ApplicationExtensionContext
{
    private bool _active = true;
    private readonly Action<IViewHandlerProvider> _register;
    private readonly Action<ApplicationInitialization> _initialize;
    internal ApplicationExtensionContext(IMxuiApplication application, Action<IViewHandlerProvider> register,
        Action<ApplicationInitialization> initialize)
    { Application = application; _register = register; _initialize = initialize; }
    public IMxuiApplication Application { get; }
    public void RegisterViewHandler(IViewHandlerProvider provider)
    { Check(); _register(provider ?? throw new ArgumentNullException(nameof(provider))); }
    public void RegisterInitialization(ApplicationInitialization initialization)
    { Check(); _initialize(initialization ?? throw new ArgumentNullException(nameof(initialization))); }
    internal void Complete() => _active = false;
    private void Check()
    { if (!_active) throw new InvalidOperationException("Application extension registration has completed."); }
}
