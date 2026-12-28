using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Rendering.Hosting;

public enum RenderDrawingMode { Software, NativeGpu, SkiaSoftware, SkiaGpu, Dom }

/// <summary>One optional platform route. Factories create a fresh host/renderer for each view.
/// The host owns native resources; decorators follow the existing renderer ownership contract.</summary>
public sealed class RenderBackendRegistration
{
    public string Key { get; }
    public RenderDrawingMode Mode { get; }
    /// <summary>Borderless ordinary drawing windows retain per-pixel alpha.
    /// False unless the platform presenter explicitly implements this contract.
    /// A compatible driver/compositor is still required. This does not imply
    /// alpha-derived desktop input regions, multiple surfaces or CPU readback support.</summary>
    public bool SupportsTransparentWindows { get; init; }
    /// <summary>Independent transparent title/body/child surfaces with retained offsets, clipping and ownership.</summary>
    public bool SupportsMultipleTransparentSurfaces { get; init; }
    /// <summary>May accept passive data-template layout before its original factory runs.
    /// The actual surface feature remains authoritative; other backends keep ordinary factories.</summary>
    public bool SupportsDataTemplateLayout { get; init; }
    public bool SupportsControlTemplateLayout { get; init; }
    public Func<IMxuiApplication, IRenderSurfaceHost> CreateHost { get; }
    public Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? Decorate { get; }
    public IReadOnlyList<ApplicationInitialization> Initializations { get; }
    public RenderBackendRegistration(string key, RenderDrawingMode mode,
        Func<IMxuiApplication, IRenderSurfaceHost> createHost,
        Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? decorate = null,
        params ApplicationInitialization[] initializations)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Backend key is required.", nameof(key));
        if (!Enum.IsDefined(typeof(RenderDrawingMode), mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        Key = key; Mode = mode; CreateHost = createHost ?? throw new ArgumentNullException(nameof(createHost));
        Decorate = decorate;
        var copy = (ApplicationInitialization[])(initializations ?? throw new ArgumentNullException(nameof(initializations))).Clone();
        if (copy.Any(item => item is null)) throw new ArgumentException("Null initialization.", nameof(initializations));
        Initializations = Array.AsReadOnly(copy);
    }
}

/// <summary>Configuration is collected, not applied in call order. Registering a route does not
/// select it. Identical keys are idempotent; conflicting routes fail rather than silently replace.</summary>
public sealed class RenderConfiguration : IApplicationBuilderExtension
{
    private readonly Dictionary<RenderDrawingMode, RenderBackendRegistration> _backends = new();
    public bool NativeGpu { get; set; }
    public bool Skia { get; set; }
    /// <summary>Explicit retained DOM presentation. Cannot be combined with a pixel/GPU route.</summary>
    public bool Dom { get; set; }
    public bool EnableRecoveryFaultInjection { get; set; }
    public TimeSpan RecoveryTimeout { get; set; } = TimeSpan.FromSeconds(10);
    public RenderDrawingMode Mode => Dom ? NativeGpu || Skia
        ? throw new InvalidOperationException("DOM presentation cannot be combined with NativeGpu or Skia on the same default surface.")
        : RenderDrawingMode.Dom : Skia ? NativeGpu ? RenderDrawingMode.SkiaGpu : RenderDrawingMode.SkiaSoftware
        : NativeGpu ? RenderDrawingMode.NativeGpu : RenderDrawingMode.Software;
    public void Register(RenderBackendRegistration backend)
    {
        if (backend is null) throw new ArgumentNullException(nameof(backend));
        if (_backends.TryGetValue(backend.Mode, out var previous))
        {
            if (previous.Key != backend.Key)
                throw new InvalidOperationException($"Conflicting {backend.Mode} backends: '{previous.Key}' and '{backend.Key}'.");
            return;
        }
        _backends.Add(backend.Mode, backend);
    }
    public RenderBackendRegistration Resolve()
        => _backends.TryGetValue(Mode, out var backend) ? backend :
            throw new NotSupportedException($"No platform bridge registered for {Mode}. Reference and register the matching render bridge; software fallback is not implicit.");
    public Action<ApplicationExtensionContext> Compile()
    {
        var selected = Resolve();
        var injection = EnableRecoveryFaultInjection; var timeout = RecoveryTimeout;
        if (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(RecoveryTimeout));
        return context =>
        {
            var application = new RenderApplication(context.Application, selected, injection, timeout);
            RenderApplication.Attach(context.Application, application);
            context.RegisterViewHandler(new Provider(application));
            foreach (var initialization in selected.Initializations) context.RegisterInitialization(initialization);
        };
    }
    private sealed class Provider : ViewHandlerProviderBase
    {
        public Provider(RenderApplication application)
        {
            this.AppendViewHandler<DrawingContentView>(() => new DrawingContentViewHandler(application.CreateHost(), application.Decorate));
            this.AppendViewHandler<DrawingSurface>(() => new RenderSurfaceHandler(application.CreateHost(), application.Decorate));
        }
        protected override IViewHandler? OnCreateViewHandler(Type type) => null;
    }
}

/// <summary>Immutable application default. No device, context or glyph cache is shared between apps.
/// Per-view decorators remain explicit overrides. Hosts are allocated only when a view mounts.</summary>
public sealed class RenderApplication
{
    private static readonly ConditionalWeakTable<IMxuiApplication, RenderApplication> Applications = new();
    private readonly IMxuiApplication _application;
    private readonly RenderBackendRegistration _backend;
    private readonly ConditionalWeakTable<IWindow, WindowRenderRecovery> _recoveries = new();
    internal IMxuiDispatcher Dispatcher => _application.Dispatcher;
    public bool EnableRecoveryFaultInjection { get; }
    internal TimeSpan RecoveryTimeout { get; }
    internal RenderApplication(IMxuiApplication application, RenderBackendRegistration backend, bool injection = false, TimeSpan? timeout = null)
    { _application = application; _backend = backend; EnableRecoveryFaultInjection = injection; RecoveryTimeout = timeout ?? TimeSpan.FromSeconds(10); }
    public WindowRenderRecovery GetWindowRecovery(IWindow window) => _recoveries.GetValue(window ?? throw new ArgumentNullException(nameof(window)), w => new(w, this));
    internal static void Attach(IMxuiApplication app, RenderApplication rendering) => Applications.Add(app, rendering);
    public static RenderApplication For(IMxuiApplication app)
        => Applications.TryGetValue(app ?? throw new ArgumentNullException(nameof(app)), out var rendering) ? rendering :
            throw new InvalidOperationException("Render is not registered on this application.");
    public static bool TryFor(IMxuiApplication app, out RenderApplication? rendering) => Applications.TryGetValue(app, out rendering);
    public WindowPresentationCapabilities GetWindowCapabilities(IWindow window)
        => new(window ?? throw new ArgumentNullException(nameof(window)), window.GetWindowCapabilities(), _backend);
    public RenderDrawingMode Mode => _backend.Mode;
    public string BackendKey => _backend.Key;
    /// <summary>Presenter opt-in only. Query GetWindowCapabilities(window) for the native platform,
    /// borderless configuration and multi-surface requirements of a particular window.</summary>
    public bool SupportsTransparentWindows => _backend.SupportsTransparentWindows;
    public bool SupportsDataTemplateLayout => _backend.SupportsDataTemplateLayout;
    public bool SupportsControlTemplateLayout => _backend.SupportsControlTemplateLayout;
    public IRenderSurfaceHost CreateHost() => _backend.CreateHost(_application) ?? throw new InvalidOperationException("Render host factory returned null.");
    public IRenderSurfaceRenderer Decorate(IRenderSurfaceRenderer renderer)
        => _backend.Decorate is { } decorate ? decorate(renderer) ?? throw new InvalidOperationException("Renderer decorator returned null.") : renderer;
}

public static class RenderApplicationRegistration
{
    /// <summary>Low-level static extension point for third-party render bridges.</summary>
    public static ApplicationBuilder UseRender(this ApplicationBuilder builder, Action<RenderConfiguration> configure)
        => (builder ?? throw new ArgumentNullException(nameof(builder))).UseExtension(configure);
}
