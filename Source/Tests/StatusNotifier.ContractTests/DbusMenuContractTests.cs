using System.Windows.Input;
using MicroSugar.Mxui;
using MicroSugar.Mxui.StatusNotifier;

namespace MicroSugar.Mxui.StatusNotifier.ContractTests;

[TestClass]
public class DbusMenuContractTests
{
    [TestMethod]
    public async Task 批量事件应执行有效项并返回无效ID()
    {
        var executed = 0;
        var state = new DbusMenuState(new TestMenu(new TestItem("Open", new TestCommand(() => executed++))));
        var layout = DbusMenuProtocolModel.CreateLayout(state, 0, -1, Array.Empty<string>());
        var item = (DbusMenuLayoutNode)layout.Children[0];
        var service = new DbusMenuService(state);

        var errors = await service.EventGroupAsync(new[]
        {
            new DbusMenuEvent(item.Id, "clicked", new object(), 0),
            new DbusMenuEvent(999, "clicked", new object(), 0),
        });

        Assert.AreEqual(1, executed);
        CollectionAssert.AreEqual(new[] { 999 }, errors);
    }

    [TestMethod]
    public async Task 属性变化应发送增量而不改变布局版本()
    {
        var item = new TestItem("Open", null);
        var state = new DbusMenuState(new TestMenu(item));
        var service = new DbusMenuService(state);
        var revision = state.Revision;
        DbusMenuItemProperties[]? updates = null;
        service.ItemsPropertiesUpdated += (changed, _) => updates = changed;

        item.Text = "Changed";
        await service.RefreshAsync();

        Assert.AreEqual(revision, state.Revision);
        Assert.IsNotNull(updates);
        Assert.AreEqual("Changed", updates[0].Properties["label"]);
    }

    [TestMethod]
    public async Task 状态项读取和激活必须经由UI调度器()
    {
        var tray = new TestTray { ToolTip = "Tray", IsVisible = true };
        var activated = 0;
        tray.Activated += (_, _) => activated++;
        var dispatcher = new QueuingDispatcher();
        var item = new StatusNotifierItem(tray, dispatcher);

        var propertiesTask = item.GetAllAsync();
        Assert.AreEqual(1, dispatcher.Pending.Count);
        dispatcher.Drain();
        var properties = await propertiesTask;
        Assert.AreEqual("Tray", properties.Title);

        var activationTask = item.ActivateAsync(0, 0);
        Assert.AreEqual(1, dispatcher.Pending.Count);
        Assert.AreEqual(0, activated);
        dispatcher.Drain();
        await activationTask;
        Assert.AreEqual(1, activated);
    }

    sealed class TestMenu(params ITrayMenuItemBase[] items) : ITrayMenu
    {
        public IList<ITrayMenuItemBase> Items { get; } = items.ToList();
    }
    sealed class TestItem(string text, ICommand? command) : ITrayMenuItem
    {
        public string Text { get; set; } = text;
        public bool IsEnabled { get; set; } = true;
        public bool IsChecked { get; set; }
        public ICommand? Command { get; set; } = command;
        public IList<ITrayMenuItemBase> Items { get; } = new List<ITrayMenuItemBase>();
    }
    sealed class TestCommand(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();

        // ⚠️ 这个"看起来没人用"的方法不是多余的：`ICommand` 要求实现 `CanExecuteChanged`，
        // 但桩里若**从不触发**它，编译器报 CS0067 —— Debug 下只是警告，
        // **Release 下因 `TreatWarningsAsErrors=True` 直接变成编译错误**。
        // 仓内另外两个同款桩（Core.ContractTests 的 ButtonContractTests / TrayIconContractTests）
        // 都是靠这个方法把事件"用"起来的，这里补齐以保持一致。
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    sealed class TestTray : ITrayIcon
    {
        public IViewHandler? Handler { get; set; }
        public IVirtualView? Parent { get; set; }
        public ImageSource? Icon { get; set; }
        public string ToolTip { get; set; } = string.Empty;
        public bool IsVisible { get; set; }
        public ITrayMenu Menu { get; } = new TestMenu();
        public event EventHandler? Activated;
        public void OnActivated(EventArgs e) => Activated?.Invoke(this, e);
        public void Dispose() { }
    }

    sealed class QueuingDispatcher : IMxuiDispatcher
    {
        public Queue<Action> Pending { get; } = new();
        public bool IsInvokeRequired => true;
        public void Invoke(Action action) => Pending.Enqueue(action);
        public Task InvokeAsync(Action action, CancellationToken cancellationToken = default)
        {
            var completion = new TaskCompletionSource();
            Pending.Enqueue(() =>
            {
                try { action(); completion.SetResult(); }
                catch (Exception exception) { completion.SetException(exception); }
            });
            return completion.Task;
        }
        public Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken = default)
        {
            var completion = new TaskCompletionSource<T>();
            Pending.Enqueue(() =>
            {
                try { completion.SetResult(action()); }
                catch (Exception exception) { completion.SetException(exception); }
            });
            return completion.Task;
        }
        public Task<T> InvokeAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default) => action();
        public void Drain()
        {
            while (Pending.TryDequeue(out var action)) action();
        }
    }
}
