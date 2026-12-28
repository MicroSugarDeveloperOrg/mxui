using Tmds.DBus.Protocol;

namespace MicroSugar.Mxui.StatusNotifier;

/// <summary>
/// 与 GTK 无关的 StatusNotifierItem 服务对象。
/// 它只依赖 Core 的托盘契约，因此 GTK3/GTK4 可复用同一实例。
/// </summary>
internal sealed class StatusNotifierItem
{
    private readonly ITrayIcon _tray;
    private readonly IMxuiDispatcher? _dispatcher;
    private readonly StatusNotifierIconPixmapConverter _iconPixmapConverter = new();
    internal DbusMenuState MenuState { get; }

    internal StatusNotifierItem(ITrayIcon tray, IMxuiDispatcher? dispatcher = null)
    {
        _tray = tray;
        _dispatcher = dispatcher;
        MenuState = new DbusMenuState(tray.Menu);
    }

    internal event Action? NewIcon;
    internal event Action? NewTitle;
    internal event Action<string>? NewStatus;
    internal event Action? NewToolTip;

    public Task<StatusNotifierItemProperties> GetAllAsync()
        => InvokeOnUiAsync(() => new StatusNotifierItemProperties
        {
            Category = "ApplicationStatus",
            Id = "mxui",
            Title = _tray.ToolTip ?? string.Empty,
            Status = _tray.IsVisible ? "Active" : "Passive",
            IconName = GetIconName(),
            IconThemePath = GetIconThemePath(),
            IconPixmap = _iconPixmapConverter.GetPixmaps(_tray.Icon),
            Menu = StatusNotifierContract.MenuPath,
            ItemIsMenu = true,
        });

    public Task ActivateAsync(int x, int y)
        => InvokeOnUiAsync(() => _tray.OnActivated(EventArgs.Empty));

    public Task ContextMenuAsync(int x, int y) => Task.CompletedTask;

    internal void RefreshProperties()
    {
        NewIcon?.Invoke();
        NewTitle?.Invoke();
        NewStatus?.Invoke(_tray.IsVisible ? "Active" : "Passive");
        NewToolTip?.Invoke();
    }

    private string GetIconName()
        => _tray.Icon?.ToLocalFilePath() is { } path ? Path.GetFileNameWithoutExtension(path) : string.Empty;

    private string GetIconThemePath()
        => _tray.Icon?.ToLocalFilePath() is { } path ? Path.GetDirectoryName(path) ?? string.Empty : string.Empty;

    private Task InvokeOnUiAsync(Action action)
    {
        if (_dispatcher is null || !_dispatcher.IsInvokeRequired)
        {
            action();
            return Task.CompletedTask;
        }
        return _dispatcher.InvokeAsync(action);
    }

    private Task<T> InvokeOnUiAsync<T>(Func<T> action)
    {
        if (_dispatcher is null || !_dispatcher.IsInvokeRequired)
            return Task.FromResult(action());
        return _dispatcher.InvokeAsync(action);
    }
}

internal sealed class StatusNotifierItemProperties
{
    public string Category = string.Empty;
    public string Id = string.Empty;
    public string Title = string.Empty;
    public string Status = string.Empty;
    public string IconName = string.Empty;
    public string IconThemePath = string.Empty;
    public StatusNotifierIconPixmap[] IconPixmap = Array.Empty<StatusNotifierIconPixmap>();
    public ObjectPath Menu;
    public bool ItemIsMenu;
}
