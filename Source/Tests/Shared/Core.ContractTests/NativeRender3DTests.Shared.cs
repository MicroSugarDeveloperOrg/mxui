using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;


public sealed partial class NativeRender3DTests
{
    // Building an application publishes it process-wide; restore the previous one so later tests keep their context.
    private IMxuiApplication? _previous;
    [TestInitialize]
    public void Initialize()
    {
        _previous = MxuiApplication.SharedApplication;
        ApplicationBuilder.UseMxuiApp<App>().Use(() => new Life()).UseViewHandler(() => new Provider()).UseDispatcher(() => new InlineDispatcher()).Build();
    }
    [TestCleanup]
    public void Cleanup() => MxuiApplication.SharedApplication = _previous!;
    private sealed class InlineDispatcher : MxuiDispatcherBase
    { public override bool IsInvokeRequired => false; protected override void Post(Action action) => action(); }
    private sealed class App : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    private sealed class Life : IBlockingLifeCycle
    {
        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public Task<bool> RunMessageLoop(IVirtualView view, Action? onRunning = null) => Task.FromResult(true);
        public void RequestShutdown() { }
    }
    private sealed class Provider : IViewHandlerProvider
    {
        public bool AppendViewHandler<TVirtualView, TPlatformView>(Func<IViewHandler<TVirtualView, TPlatformView>>? factory) where TVirtualView : IVirtualView where TPlatformView : IPlatformView => false;
        public bool AppendViewHandler<T>(Func<IViewHandler>? factory) where T : IVirtualView => false;
        public IViewHandler? CreateViewHandler<T>() where T : IVirtualView => new StubHandler();
        public IViewHandler? CreateViewHandler(Type type) => new StubHandler();
    }
    private sealed class StubHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => false;
        public void DisconnectHandler() => VirtualView = null;
    }

    private sealed class Orbit : Interaction<Viewport3D>
    {
        public int Moves, Ends, Wheels, Cancels;
        protected internal override bool OnPressed(Viewport3D context, InteractionPointerInput input)
            => input.Button == MouseButton.Left && input.Modifiers.HasPrimary();
        protected internal override bool OnMoved(Viewport3D context, InteractionPointerInput input) { Moves++; return true; }
        protected internal override bool OnReleased(Viewport3D context, InteractionPointerInput input) { Ends++; return true; }
        protected internal override void OnCanceled(Viewport3D context) => Cancels++;
        protected internal override bool OnWheel(Viewport3D context, InteractionPointerInput input)
        {
            if (input.DeltaY != 3) return false;
            Wheels++;
            return true;
        }
    }
}
