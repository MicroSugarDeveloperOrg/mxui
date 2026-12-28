using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// Binding 与应用 Dispatcher 的线程边界契约。
/// 只验证 Core 发起调度的时机；各平台实际如何抵达 UI 队列由各 Bridge 的 Dispatcher 测试负责。
/// </summary>
[TestClass]
[DoNotParallelize]
public class BindingDispatcherContractTests
{
    private IMxuiApplication? _previousApplication;
    [TestInitialize] public void SaveApplication() => _previousApplication = MxuiApplication.SharedApplication;
    [TestCleanup] public void RestoreApplication() => MxuiApplication.SharedApplication = _previousApplication!;
    sealed class Source : INotifyPropertyChanged
    {
        private string? _value;

        public string? Value
        {
            get => _value;
            set
            {
                if (_value == value) return;
                _value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    sealed class Target : BindableObject
    {
        public static readonly BindableProperty<Target, string?> ValueProperty =
            BindableProperty<Target, string?>.Create(nameof(Value), defaultValue: null);

        public string? Value
        {
            get => GetValue(ValueProperty);
            set => SetValue(ValueProperty, value);
        }
    }

    sealed class QueuingDispatcher : IMxuiDispatcher
    {
        public Queue<Action> Pending { get; } = new();
        public bool IsInvokeRequired { get; set; }

        public void Invoke(Action action) => Pending.Enqueue(action);
        public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
        {
            Invoke(action);
            return Task.CompletedTask;
        }

        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default)
            => Task.FromResult(action());

        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default)
            => action();

        public void Drain()
        {
            while (Pending.TryDequeue(out var action)) action();
        }
    }

    sealed class TestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    sealed class TestLifeCycle : IBlockingLifeCycle
    {
        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public Task<bool> RunMessageLoop(IVirtualView mainView, Action? onRunning = null) => Task.FromResult(true);

        /// <summary>记录被请求关闭的次数 —— 用来断言登记册的退出判定确实发生了。</summary>
        public int ShutdownRequestCount { get; private set; }

        public void RequestShutdown() => ShutdownRequestCount++;
    }

    sealed class TestProvider : IViewHandlerProvider
    {
        public bool AppendViewHandler<TVirtualView, TPlatformView>(Func<IViewHandler<TVirtualView, TPlatformView>>? viewHandlerFactory)
            where TVirtualView : IVirtualView where TPlatformView : IPlatformView => false;
        public bool AppendViewHandler<T>(Func<IViewHandler>? viewHandlerFactory) where T : IVirtualView => false;

        public IViewHandler? CreateViewHandler<T>() where T : IVirtualView => null;
        public IViewHandler? CreateViewHandler(Type virtualViewType) => null;
    }

    private static QueuingDispatcher RegisterApplication(bool invokeRequired)
    {
        var dispatcher = new QueuingDispatcher { IsInvokeRequired = invokeRequired };
        _ = ApplicationBuilder.UseMxuiApp<TestApplication>()
            .Use(() => new TestLifeCycle())
            .UseViewHandler(()=> new TestProvider())
            .UseDispatcher(() => dispatcher)
            .Build();
        return dispatcher;
    }

    [TestMethod]
    public void 源通知发生在后台线程时_目标更新必须经过Dispatcher()
    {
        var dispatcher = RegisterApplication(invokeRequired: true);
        var source = new Source { Value = "first" };
        var target = new Target();
        using var binding = new Binding(source, nameof(Source.Value), target, Target.ValueProperty);

        Assert.AreEqual(1, dispatcher.Pending.Count, "初始同步也必须排入 UI 队列。");
        Assert.IsNull(target.Value, "排队尚未执行前不应直接修改目标。");

        dispatcher.Drain();
        Assert.AreEqual("first", target.Value);

        source.Value = "second";
        Assert.AreEqual(1, dispatcher.Pending.Count, "PropertyChanged 的更新必须经过 Dispatcher。");
        Assert.AreEqual("first", target.Value);

        dispatcher.Drain();
        Assert.AreEqual("second", target.Value);
    }

    [TestMethod]
    public void 已在UI线程时_目标更新必须直接执行()
    {
        var dispatcher = RegisterApplication(invokeRequired: false);
        var source = new Source { Value = "first" };
        var target = new Target();
        using var binding = new Binding(source, nameof(Source.Value), target, Target.ValueProperty);

        Assert.AreEqual("first", target.Value);
        Assert.AreEqual(0, dispatcher.Pending.Count);

        source.Value = "second";
        Assert.AreEqual("second", target.Value);
        Assert.AreEqual(0, dispatcher.Pending.Count);
    }

    [TestMethod]
    public void 已解除的绑定_排队更新执行时不得写入目标()
    {
        var dispatcher = RegisterApplication(invokeRequired: true);
        var source = new Source { Value = "first" };
        var target = new Target();
        var binding = new Binding(source, nameof(Source.Value), target, Target.ValueProperty);

        binding.Dispose();
        dispatcher.Drain();

        Assert.IsNull(target.Value, "绑定已解除，先前排队的操作不得再写入目标。");
    }
}
