using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;


public partial class ApplicationInitializationContractTests
{
    private sealed class App : MxuiApplication
    {
        public readonly List<string> Events = new();
        public readonly List<Exception> Errors = new();
        public bool StartingResult = true, HasView = true;
        public Func<Task<bool>>? Stopping = default;
        protected override Task<bool> OnStarting() { Events.Add("app-start"); return Task.FromResult(StartingResult); }
        protected override Task<IVirtualView?> OnCreating()
        { Events.Add("create"); return Task.FromResult<IVirtualView?>(HasView ? new Panel() : null); }
        protected override Task<bool> OnStopping() { Events.Add("app-stop"); return Stopping?.Invoke() ?? Task.FromResult(true); }
        protected override Task<bool> OnStopped() { Events.Add("app-stopped"); return Task.FromResult(true); }
        protected override void OnError(Exception ex) => Errors.Add(ex);
    }
    private class Blocking : IBlockingLifeCycle, IApplicationInitializationProvider
    {
        public App App = null!;
        public bool StartingResult = true, LoopResult = true;
        public ApplicationInitialization[] Initializations = Array.Empty<ApplicationInitialization>();
        public IEnumerable<ApplicationInitialization> GetInitializations() => Initializations;
        public Task<bool> OnStarting() { App.Events.Add("platform-start"); return Task.FromResult(StartingResult); }
        public Task<bool> OnStopping() { App.Events.Add("platform-stop"); return Task.FromResult(true); }
        public Task<bool> OnStopped() { App.Events.Add("platform-stopped"); return Task.FromResult(true); }
        public void RequestShutdown() { }
        public Task<bool> RunMessageLoop(IVirtualView view, Action? running) { App.Events.Add("loop"); return Task.FromResult(LoopResult); }
    }
    private sealed class Provider : ViewHandlerProviderBase, IApplicationInitializationProvider
    {
        private readonly ApplicationInitialization _initialization;
        public Provider(ApplicationInitialization initialization) => _initialization = initialization;
        public IEnumerable<ApplicationInitialization> GetInitializations() { yield return _initialization; }
        protected override IViewHandler? OnCreateViewHandler(Type type) => null;
    }
    private IMxuiApplication _previous = null!;
    [TestInitialize] public void Save() { _previous = TestAppContext.EnsureInitialized(); }
    [TestCleanup] public void Restore() { MxuiApplication.SharedApplication = _previous; }
    private ApplicationBuilder Builder(App app, IApplicationLifeCycle life)
    {
        if (life is Blocking blocking) blocking.App = app;
        return ApplicationBuilder.UseMxuiApp(() => app).Use(() => life).UseViewHandler(() => _previous.ViewHandlerProvider);
    }
    private static ApplicationInitialization Init(string key, Action action,
        ApplicationInitializationStage stage = ApplicationInitializationStage.AfterPlatform, string? config = null, params string[] dependencies)
        => new(key, (_, _) => { action(); return Task.CompletedTask; }, stage, config, dependencies);
}
