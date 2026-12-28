namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class HandlerLifetimeContractTests
{
    [TestMethod]
    public void UntypedViewsAreNullableWhileTypedViewsRemainStrict()
    {
        var handler = new Handler();
        IViewHandler untyped = handler;
        Assert.IsNull(untyped.VirtualView);
        Assert.IsNull(untyped.PlatformView);
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = handler.VirtualView);
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = handler.PlatformView);

        var first = new VirtualView();
        handler.SetVirtualView(first);
        Assert.AreSame(first, untyped.VirtualView);
        Assert.AreSame(handler.PlatformView, untyped.PlatformView);
        untyped.DisconnectHandler();
        Assert.IsTrue(handler.DisconnectedWithNullViews);
        Assert.IsTrue(handler.DisposedWithNullViews);
        Assert.IsNull(first.Handler);
        Assert.IsNull(untyped.VirtualView);
        Assert.IsNull(untyped.PlatformView);

        var second = new VirtualView();
        handler.SetVirtualView(second);
        Assert.AreSame(second, handler.VirtualView);
        Assert.AreEqual(2, handler.CreatedCount);
        untyped.DisconnectHandler();
    }

    sealed class VirtualView : IVirtualView
    {
        public IViewHandler? Handler { get; set; }
        public IVirtualView? Parent { get; set; }
    }

    sealed class Handler : ViewHandler<VirtualView, PlatformView<object>>
    {
        public Handler() : base(new PropertyMapper<IVirtualView, IViewHandler>()) { }
        public int CreatedCount { get; private set; }
        public bool DisconnectedWithNullViews { get; private set; }
        public bool DisposedWithNullViews { get; private set; }
        protected override PlatformView<object> CreatePlatformElement()
        {
            CreatedCount++;
            return new PlatformView<object>(new object(), 0, () =>
            {
                IViewHandler handler = this;
                DisposedWithNullViews = handler.VirtualView is null && handler.PlatformView is null;
            });
        }
        protected override void ConnectHandler(VirtualView view, PlatformView<object> platform) { }
        protected override void DisconnectHandler(VirtualView view, PlatformView<object> platform)
        {
            IViewHandler handler = this;
            DisconnectedWithNullViews = handler.VirtualView is null && handler.PlatformView is null;
            Assert.ThrowsExactly<InvalidOperationException>(() => _ = VirtualView);
            Assert.ThrowsExactly<InvalidOperationException>(() => _ = PlatformView);
        }
    }
}
