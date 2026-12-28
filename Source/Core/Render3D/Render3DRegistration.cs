using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.Rendering.ThreeD;

/// <summary>Factories are application-scoped declarations, not live GPU sessions. A native
/// viewport can use IRender3DView; drawing composition requires IRender3DSession explicitly.</summary>
public sealed class Render3DBackendRegistration
{
    public string Key { get; }
    public Func<IMxuiApplication, IRender3DView> CreateView { get; }
    public Func<IMxuiApplication, IRenderSurfaceHost> CreateHost { get; }
    public Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? Decorate { get; }
    public Func<IMxuiApplication, IRender3DSession>? CreateSession { get; }
    public Render3DBackendRegistration(string key, Func<IMxuiApplication, IRender3DView> createView,
        Func<IMxuiApplication, IRenderSurfaceHost> createHost,
        Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? decorate = null,
        Func<IMxuiApplication, IRender3DSession>? createSession = null)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Backend key is required.", nameof(key));
        Key = key; CreateView = createView ?? throw new ArgumentNullException(nameof(createView));
        CreateHost = createHost ?? throw new ArgumentNullException(nameof(createHost)); Decorate = decorate; CreateSession = createSession;
    }
}

public sealed class Render3DConfiguration : IApplicationBuilderExtension
{
    private Render3DBackendRegistration? _native, _vulkan;
    public void Register(Render3DBackendRegistration backend, bool vulkan = false)
    {
        if (backend is null) throw new ArgumentNullException(nameof(backend));
        var previous = vulkan ? _vulkan : _native;
        if (previous is not null && previous.Key != backend.Key)
            throw new InvalidOperationException($"Conflicting 3D backends: '{previous.Key}' and '{backend.Key}'.");
        if (vulkan) _vulkan ??= backend; else _native ??= backend;
    }
    public Action<ApplicationExtensionContext> Compile()
    {
        var selected = _vulkan ?? _native ?? throw new InvalidOperationException("No 3D backend is registered.");
        return context =>
        {
            var rendering = new Render3DApplication(context.Application, selected);
            Render3DApplication.Attach(context.Application, rendering);
            context.RegisterViewHandler(new Provider(context.Application, selected));
        };
    }
    private sealed class Provider : ViewHandlerProviderBase
    {
        public Provider(IMxuiApplication app, Render3DBackendRegistration backend)
            => this.AppendViewHandler<Viewport3D>(() => new RenderSurfaceHandler(backend.CreateHost(app), backend.Decorate));
        protected override IViewHandler? OnCreateViewHandler(Type type) => null;
    }
}

public sealed class Render3DApplication
{
    private static readonly ConditionalWeakTable<IMxuiApplication, Render3DApplication> Applications = new();
    private readonly IMxuiApplication _application;
    private readonly Render3DBackendRegistration _backend;
    internal Render3DApplication(IMxuiApplication app, Render3DBackendRegistration backend) { _application = app; _backend = backend; }
    internal static void Attach(IMxuiApplication app, Render3DApplication rendering) => Applications.Add(app, rendering);
    public static Render3DApplication For(IMxuiApplication app)
        => Applications.TryGetValue(app ?? throw new ArgumentNullException(nameof(app)), out var rendering) ? rendering :
            throw new InvalidOperationException("Render3D is not registered on this application.");
    public static bool TryGet(IMxuiApplication app, out Render3DApplication? rendering) => Applications.TryGetValue(app, out rendering);
    public string BackendKey => _backend.Key;
    public Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? Decorate => _backend.Decorate;
    public IRender3DView CreateView() => _backend.CreateView(_application) ?? throw new InvalidOperationException("3D view factory returned null.");
    public IRender3DSession CreateSession()
    {
        var factory = _backend.CreateSession ?? throw new NotSupportedException(
            "This 3D route has no drawing-composition session. Select an explicit GPU interop bridge.");
        return factory(_application) ?? throw new InvalidOperationException("3D session factory returned null.");
    }
}

public static class Render3DRegistration
{
    public static ApplicationBuilder UseRender3D(this ApplicationBuilder builder, Render3DBackendRegistration registration)
        => (builder ?? throw new ArgumentNullException(nameof(builder))).UseExtension<Render3DConfiguration>(options => options.Register(registration));
    /// <summary>Vulkan selects only the 3D producer. The 2D engine and host remain independently selected.</summary>
    public static ApplicationBuilder UseVulkanRender(this ApplicationBuilder builder, Render3DBackendRegistration registration)
        => (builder ?? throw new ArgumentNullException(nameof(builder))).UseExtension<Render3DConfiguration>(options => options.Register(registration, true));
}
