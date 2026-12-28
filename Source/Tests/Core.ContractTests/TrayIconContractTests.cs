using System.Windows.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>应用级托盘模型的 Core 契约：菜单树只通过 RefreshMenu 通知平台。</summary>
[TestClass]
public class TrayIconContractTests
{
    sealed class RecordingHandler : IViewHandler
    {
        public List<string> Commands { get; } = new();
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null)
        {
            Commands.Add(command);
            return true;
        }
        public void DisconnectHandler() { }
    }

    sealed class MutableCommand : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) { }
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private static (TrayIcon Tray, RecordingHandler Handler) CreateTray()
    {
        TestAppContext.EnsureInitialized();
        var tray = new TrayIcon();
        var handler = new RecordingHandler();
        handler.SetVirtualView(tray);
        tray.Handler = handler;
        return (tray, handler);
    }

    [TestMethod]
    public void 菜单结构与属性变化必须刷新平台菜单()
    {
        var (tray, handler) = CreateTray();
        var item = new TrayMenuItem("Open");

        tray.Menu.Items.Add(item);
        item.Text = "Open changed";
        item.IsChecked = true;

        Assert.AreEqual(3, handler.Commands.Count(command => command == TrayCommands.RefreshMenu));
    }

    [TestMethod]
    public void CanExecuteChanged必须刷新平台菜单()
    {
        var (tray, handler) = CreateTray();
        var command = new MutableCommand();
        var item = new TrayMenuItem("Open", command);
        tray.Menu.Items.Add(item);
        handler.Commands.Clear();

        command.RaiseCanExecuteChanged();

        CollectionAssert.AreEqual(new[] { TrayCommands.RefreshMenu }, handler.Commands);
    }

    [TestMethod]
    public void 移除菜单项后其变化不得再刷新原托盘()
    {
        var (tray, handler) = CreateTray();
        var item = new TrayMenuItem("Open");
        tray.Menu.Items.Add(item);
        tray.Menu.Items.Remove(item);
        handler.Commands.Clear();

        item.Text = "Detached";

        Assert.AreEqual(0, handler.Commands.Count);
    }

    [TestMethod]
    public void 菜单项不能同时属于两个菜单()
    {
        var (first, _) = CreateTray();
        var (second, _) = CreateTray();
        var item = new TrayMenuItem("Open");
        first.Menu.Items.Add(item);

        // ⚠️ 必须是 ThrowsExactly 而不是 ThrowsException：
        // MSTest 的分析器（MSTEST0039）要求前者，而 Release 下 `TreatWarningsAsErrors=True`
        // 会把它升级成编译错误 —— CI 的 core job 正是用 Release 跑本工程的。
        // 语义上也更准：这条测的就是"框架抛的**正好**是 InvalidOperationException"。
        Assert.ThrowsExactly<InvalidOperationException>(() => second.Menu.Items.Add(item));
    }

    [TestMethod]
    public void 平台激活必须转述为Activated事件()
    {
        var (tray, _) = CreateTray();
        var count = 0;
        tray.Activated += (_, _) => count++;

        tray.OnActivated(EventArgs.Empty);

        Assert.AreEqual(1, count);
    }
}
