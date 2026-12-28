namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class NativeViewFocusContractTests
{
    private sealed class Native
    {
        internal event Action? Entered, Left;
        internal void Enter() => Entered?.Invoke();
        internal void Leave() => Left?.Invoke();
        internal Action? QueuedFocus() => Entered;
    }
    private sealed class Adapter : IViewFocusAdapter
    {
        internal int Binds, Unbinds, Requests;
        public IDisposable? Bind(IView view, IPlatformView platform) { Binds++; return new Binding(view, (Native)platform.View!, this); }
        public bool RequestFocus(IPlatformView platform) { Requests++; ((Native)platform.View!).Enter(); return true; }
        private sealed class Binding : ViewFocusBinding
        {
            private readonly Native _native; private readonly Adapter _owner;
            internal Binding(IView view, Native native, Adapter owner) : base(view)
            { _native = native; _owner = owner; native.Entered += Gained; native.Left += Lost; }
            protected override void Unsubscribe() { _owner.Unbinds++; _native.Entered -= Gained; _native.Left -= Lost; }
        }
    }
    private sealed class Handler(bool customFocus = false) : ViewHandler<Button, PlatformView<Native>>(
        new PropertyMapper<Button, IViewHandler<Button, PlatformView<Native>>>(ViewMapper), Commands(customFocus))
    {
        private static ICommandMapper<Button, IViewHandler<Button, PlatformView<Native>>> Commands(bool custom)
        {
            var map = new CommandMapper<Button, IViewHandler<Button, PlatformView<Native>>>(ViewCommandMapper);
            if (custom) map[nameof(IView.Focus)] = static (_, _, _) => { };
            return map;
        }
        protected override PlatformView<Native> CreatePlatformElement() => new(new Native(), 0, () => { });
        protected override void ConnectHandler(Button view, PlatformView<Native> platform) { }
        protected override void DisconnectHandler(Button view, PlatformView<Native> platform) { }
    }
    private sealed class Provider(Adapter adapter, bool custom = false) : ViewHandlerProviderBase
    {
        protected override IViewFocusAdapter? FocusAdapter => adapter;
        protected override IViewHandler? OnCreateViewHandler(Type type) => new Handler(custom);
    }
    [TestMethod]
    public void NativeCallbacksAndRequestsFollowHandlerReplacementAndDisconnect()
    {
        TestAppContext.EnsureInitialized(); var adapter = new Adapter(); var provider = new Provider(adapter);
        using var first = new Button(); using var second = new Button();
        var handler = (Handler)provider.CreateViewHandler<Button>()!; handler.SetVirtualView(first);
        var native = handler.PlatformView.View!;
        native.Enter(); Assert.IsTrue(first.IsFocused); native.Leave(); Assert.IsFalse(first.IsFocused);
        first.Focus(); Assert.AreEqual(1, adapter.Requests); Assert.IsTrue(first.IsFocused);
        handler.SetVirtualView(second); Assert.AreEqual(2, adapter.Binds); Assert.AreEqual(1, adapter.Unbinds);
        native.Enter(); Assert.IsTrue(second.IsFocused); Assert.IsFalse(first.IsFocused);
        var queued = native.QueuedFocus(); ((IViewHandler)handler).DisconnectHandler(); Assert.AreEqual(2, adapter.Unbinds);
        second.OnLostFocus(EventArgs.Empty); native.Enter(); queued?.Invoke();
        Assert.IsFalse(second.IsFocused, "Retired or already queued native events cannot refocus the old virtual view.");
    }
    [TestMethod]
    public void ExplicitFocusCommandRemainsAuthoritative()
    {
        TestAppContext.EnsureInitialized(); var adapter = new Adapter(); using var view = new Button();
        var handler = (Handler)new Provider(adapter, true).CreateViewHandler<Button>()!; handler.SetVirtualView(view);
        Assert.IsTrue(handler.Invoke(nameof(IView.Focus))); Assert.AreEqual(0, adapter.Requests);
        ((IViewHandler)handler).DisconnectHandler();
    }
}
