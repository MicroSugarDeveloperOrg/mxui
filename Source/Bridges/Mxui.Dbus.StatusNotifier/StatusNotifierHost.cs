using Tmds.DBus.Protocol;

namespace MicroSugar.Mxui.StatusNotifier;

/// <summary>管理一个应用托盘项在 Linux 会话总线中的生命周期。</summary>
public sealed class StatusNotifierHost : IDisposable
{
    private readonly ITrayIcon _tray;
    private readonly IMxuiDispatcher? _dispatcher;
    private readonly SemaphoreSlim _lifetimeGate = new(1, 1);
    private int _disposed;
    private DBusConnection? _connection;
    private StatusNotifierItem? _item;
    private DbusMenuService? _menu;
    private string? _serviceName;
    private string? _watcherOwner;

    public StatusNotifierHost(ITrayIcon tray, IMxuiDispatcher? dispatcher = null)
    {
        _tray = tray ?? throw new ArgumentNullException(nameof(tray));
        _dispatcher = dispatcher;
    }

    /// <summary>
    /// 尝试发布状态项。没有会话总线或桌面未运行 Watcher 时返回 false；
    /// 这属于 Linux 桌面能力缺失，不应阻断应用启动。
    /// </summary>
    public async Task<bool> StartAsync()
    {
        // ★ 这次"回 UI 线程"必须在拿 _lifetimeGate **之前**做完。
        //
        //   否则构成互等死锁：本方法（后台线程）持着 gate 去等 UI 线程执行那条 InvokeAsync，
        //   而 Dispose() 会阻塞在 _lifetimeGate.Wait() 上 —— 而 Dispose 的调用方
        //   （TrayIconHandler.DisconnectHandler，handler 生命周期）就在 **UI 线程**上。
        //   于是 UI 线程永远腾不出手来跑那个回调，本方法也永远等不到它。
        //
        //   StatusNotifierItem 只是个托管对象（不实现 IDisposable、不订阅托盘事件、不持有原生资源），
        //   所以"先构造、随后发现已连接而把它丢掉"的代价可以忽略。
        var item = await InvokeOnUiAsync(() => new StatusNotifierItem(_tray, _dispatcher)).ConfigureAwait(false);

        await _lifetimeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _disposed) != 0) return false;
            if (_connection is not null) return true;
            if (DBusAddress.Session is not { } address) return false;
            var connection = new DBusConnection(address);
            try
            {
                await connection.ConnectAsync().ConfigureAwait(false);
                var menu = new DbusMenuService(item.MenuState, _dispatcher);
                connection.AddMethodHandlers(new IPathMethodHandler[] { new StatusNotifierItemExport(connection, item), new DbusMenuExport(connection, menu) });

                var serviceName = "org.microsugar.Mxui.StatusNotifierItem" + System.Diagnostics.Process.GetCurrentProcess().Id;
                await connection.RequestNameAsync(serviceName).ConfigureAwait(false);
                var watcherOwner = await ReadWatcherOwnerAsync(connection).ConfigureAwait(false);
                await RegisterAsync(connection, serviceName).ConfigureAwait(false);

                _connection = connection;
                _item = item;
                _menu = menu;
                _serviceName = serviceName;
                _watcherOwner = watcherOwner;
                return true;
            }
            catch
            {
                connection.Dispose();
                return false;
            }
        }
        finally
        {
            _lifetimeGate.Release();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        // ★ 绝不在调用线程上**无限**等 _lifetimeGate。
        //
        //   gate 可能正被一个 StartAsync / EnsureWatcherRegistrationAsync 持有，那些方法在锁内
        //   跨 D-Bus 往返（ConnectAsync / RegisterServiceAsync / GetNameOwnerAsync …），
        //   实测最长的那条链有五次往返；而**调用方是 UI 线程**（handler 生命周期）。
        //   把 UI 线程按住整条链是肉眼可见的卡顿，而在 StartAsync 里那次 InvokeOnUiAsync
        //   还没移出去之前，它更是**死锁**（见 StartAsync 顶部）。
        //
        //   处置：拿得到锁就当场同步收尾（无人用它的常见情形）；拿不到就交给后台线程，
        //   Dispose 立刻返回。语义上"不再使用本对象"已由 _disposed 保证 ——
        //   它已经在上面置过，StartAsync / EnsureWatcherRegistrationAsync 拿到锁后的第一件事
        //   就是检查它并退出；连接释放晚几毫秒对本对象的使用方没有可观察差别。
        if (_lifetimeGate.Wait(TimeSpan.Zero))
        {
            try { Stop(); }
            finally { _lifetimeGate.Release(); }
            return;
        }

        _ = Task.Run(() =>
        {
            _lifetimeGate.Wait();
            try { Stop(); }
            finally { _lifetimeGate.Release(); }
        });
    }

    /// <summary>将 Core 菜单的最新快照发布给已连接的桌面宿主。</summary>
    public void RefreshMenu()
    {
        var menu = _menu;
        if (menu is not null) _ = menu.RefreshAsync();
    }

    /// <summary>通知宿主重新读取图标、标题和可见状态。</summary>
    public void RefreshProperties() => _item?.RefreshProperties();

    /// <summary>
    /// 检查 StatusNotifierWatcher 是否被桌面重启；所有者变化后重新注册本项。
    /// 返回 false 表示会话总线或 Watcher 不可用，调用方应在稍后重新启动。
    /// </summary>
    public async Task<bool> EnsureWatcherRegistrationAsync()
    {
        await _lifetimeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _disposed) != 0 || _connection is not { } connection || _serviceName is not { } serviceName)
                return false;

            try
            {
                var owner = await ReadWatcherOwnerAsync(connection).ConfigureAwait(false);
                if (string.Equals(owner, _watcherOwner, StringComparison.Ordinal)) return true;

                await RegisterAsync(connection, serviceName).ConfigureAwait(false);
                _watcherOwner = owner;
                return true;
            }
            catch
            {
                Stop();
                return false;
            }
        }
        finally
        {
            _lifetimeGate.Release();
        }
    }

    private void Stop()
    {
        var connection = _connection;
        _connection = null;
        _item = null;
        _serviceName = null;
        _watcherOwner = null;
        _menu = null;
        connection?.Dispose();
    }

    private static Task<string> ReadWatcherOwnerAsync(DBusConnection connection)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(StatusNotifierContract.BusService, StatusNotifierContract.BusPath,
            StatusNotifierContract.BusService, member: "GetNameOwner", signature: "s");
        writer.WriteString(StatusNotifierContract.WatcherService);
        return connection.CallMethodAsync(writer.CreateMessage(), static (message, _) => message.GetBodyReader().ReadString());
    }

    private static Task RegisterAsync(DBusConnection connection, string serviceName)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(StatusNotifierContract.WatcherService, StatusNotifierContract.WatcherPath,
            StatusNotifierContract.WatcherService, member: "RegisterStatusNotifierItem", signature: "s");
        writer.WriteString(serviceName);
        return connection.CallMethodAsync(writer.CreateMessage());
    }

    private Task<T> InvokeOnUiAsync<T>(Func<T> action)
    {
        if (_dispatcher is null || !_dispatcher.IsInvokeRequired)
            return Task.FromResult(action());
        return _dispatcher.InvokeAsync(action);
    }
}
