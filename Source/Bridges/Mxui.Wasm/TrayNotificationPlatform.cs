using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

/// <summary>浏览器 Notification API 的应用级托盘映射。</summary>
public sealed partial class TrayNotificationPlatform : IDisposable
{
    private const string Module = "mxui";
    private ITrayIcon? _tray;
    private bool _disposed;

    readonly Action _onPermissionChanged;
    readonly Action _onActivated;

    public TrayNotificationPlatform()
    {
        _onPermissionChanged = OnPermissionChanged;
        _onActivated = OnActivated;
    }


    public void Connect(ITrayIcon tray)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _tray = tray ?? throw new ArgumentNullException(nameof(tray));
        RequestPermission(_onPermissionChanged);
    }

    public void Refresh()
    {
        if (_disposed || _tray is not { } tray) return;
        if (!tray.IsVisible) { CloseNotification(); return; }
        if (GetPermission() != "granted") return;
        ShowNotification(string.IsNullOrWhiteSpace(tray.ToolTip) ? "Application" : tray.ToolTip, tray.Icon?.Path ?? string.Empty, _onActivated);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CloseNotification();
        _tray = null;
    }

    private void OnPermissionChanged() => Refresh();
    private void OnActivated() => _tray?.OnActivated(EventArgs.Empty);

    // ⚠️ 委托参数必须用 [JSMarshalAs<JSType.Function>] 标注封送方式，否则 .NET 10 的
    // JSImportGenerator 报 SYSLIB1072，并**连带**吐出一段引用 `JSMarshalerType.None` 的
    // 破损代码（4 条 CS0117 / CS0029 落在生成文件里，看不出根因在源文件上）。
    // 仓内既有写法见 DomApiInterop.cs（那里有 6 处同款标注）。
    [JSImport("requestNotificationPermission", Module)]
    private static partial void RequestPermission([JSMarshalAs<JSType.Function>] Action callback);

    [JSImport("getNotificationPermission", Module)]
    private static partial string GetPermission();

    [JSImport("showTrayNotification", Module)]
    private static partial void ShowNotification(string title, string icon, [JSMarshalAs<JSType.Function>] Action callback);

    [JSImport("closeTrayNotification", Module)]
    private static partial void CloseNotification();
}
