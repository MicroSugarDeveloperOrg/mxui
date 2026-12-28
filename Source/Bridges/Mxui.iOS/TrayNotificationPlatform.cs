using Foundation;
using UserNotifications;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// iOS 没有常驻托盘。本实现仅在应用进入后台时发布本地通知，并在回到前台时撤销它。
/// </summary>
public sealed class TrayNotificationPlatform : IDisposable
{
    private const string NotificationPrefix = "mxui.tray.";
    private static readonly object SyncRoot = new();
    private static readonly Dictionary<string, WeakReference<TrayNotificationPlatform>> Platforms = new();
    private static readonly TrayNotificationDelegate Delegate = new();
    private readonly string _notificationId = NotificationPrefix + Guid.NewGuid().ToString("N");
    private readonly IMxuiDispatcher? _dispatcher;
    private ITrayIcon? _tray;
    private bool _isBackgrounded;
    private bool _disposed;

    public TrayNotificationPlatform(IMxuiDispatcher? dispatcher)
    {
        _dispatcher = dispatcher;
        lock (SyncRoot) Platforms[_notificationId] = new WeakReference<TrayNotificationPlatform>(this);
    }

    public void Connect(ITrayIcon tray)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _tray = tray ?? throw new ArgumentNullException(nameof(tray));
        var center = UNUserNotificationCenter.Current;
        center.Delegate = Delegate;
        RemoveOrphanedNotifications(center);
        center.RequestAuthorization(UNAuthorizationOptions.Alert, (_, _) => Refresh());
        Refresh();
    }

    private static void RemoveOrphanedNotifications(UNUserNotificationCenter center)
    {
        // UIKit can kill a suspended process without running its disposal callbacks.
        // Only retire old framework notifications, keeping the app's own notifications.
        center.GetPendingNotificationRequests(requests =>
        {
            var ids = OrphanedIds(requests.Select(request => request.Identifier));
            if (ids.Length != 0) center.RemovePendingNotificationRequests(ids);
        });
        center.GetDeliveredNotifications(notifications =>
        {
            var ids = OrphanedIds(notifications.Select(notification => notification.Request.Identifier));
            if (ids.Length != 0) center.RemoveDeliveredNotifications(ids);
        });
    }

    private static string[] OrphanedIds(IEnumerable<string> identifiers)
    {
        lock (SyncRoot)
        {
            return identifiers.Where(id => id.StartsWith(NotificationPrefix, StringComparison.Ordinal) &&
                Guid.TryParseExact(id.AsSpan(NotificationPrefix.Length), "N", out _) &&
                (!Platforms.TryGetValue(id, out var platform) || !platform.TryGetTarget(out _)))
                .ToArray();
        }
    }

    /// <summary>依据当前状态更新后台入口；前台时不主动打断用户。</summary>
    public void Refresh()
    {
        if (_disposed) return;
        var center = UNUserNotificationCenter.Current;
        center.RemovePendingNotificationRequests(new[] { _notificationId });
        center.RemoveDeliveredNotifications(new[] { _notificationId });
        // A foreground notification action can arrive after WillEnterForeground.
        // Retain the last posted identifiers until we publish a new notification.
        if (!_isBackgrounded || _tray is not { IsVisible: true } tray) return;

        var items = tray.Menu.Items.OfType<ITrayMenuItem>()
            .Where(item => item.Items.Count == 0 && item.IsEnabled && item.Command?.CanExecute(null) == true)
            .Take(3)
            .ToArray();
        var actions = items
            .Select(item => UNNotificationAction.FromIdentifier(item.Text + "." + Guid.NewGuid().ToString("N"), item.Text, UNNotificationActionOptions.Foreground))
            .ToArray();
        var categoryId = _notificationId + ".category";
        var category = UNNotificationCategory.FromIdentifier(categoryId, actions, Array.Empty<string>(), UNNotificationCategoryOptions.None);
        center.SetNotificationCategories(new NSSet<UNNotificationCategory>(category));

        lock (SyncRoot)
        {
            Platforms[_notificationId] = new WeakReference<TrayNotificationPlatform>(this);
            // ⚠️ 元组必须**显式命名**：写成 `(action.Identifier, items[index])` 时，
            // C# 只会从成员访问推断出第一个元素名 `Identifier`，第二个是索引器、推不出名字，
            // 于是变成 `Item2` —— 下游写 `pair.Item` 就是 CS1061，而 `pair.Identifier` 却能过，
            // 症状很容易被误读成"元组没问题，是别的地方错了"。
            _actions = actions.Select((action, index) => (Identifier: action.Identifier, MenuItem: items[index]))
                .ToDictionary(pair => pair.Identifier, pair => pair.MenuItem);
        }

        var text = string.IsNullOrWhiteSpace(tray.ToolTip) ? "Application" : tray.ToolTip;
        var content = new UNMutableNotificationContent
        {
            Title = text,
            Body = text,
            CategoryIdentifier = categoryId,
        };
        var trigger = UNTimeIntervalNotificationTrigger.CreateTrigger(1, false);
        center.AddNotificationRequest(UNNotificationRequest.FromIdentifier(_notificationId, content, trigger), _ => { });
    }

    private Dictionary<string, ITrayMenuItem> _actions = new();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var center = UNUserNotificationCenter.Current;
        center.RemovePendingNotificationRequests(new[] { _notificationId });
        center.RemoveDeliveredNotifications(new[] { _notificationId });
        lock (SyncRoot) Platforms.Remove(_notificationId);
        _actions.Clear();
        _tray = null;
    }

    internal static void EnterBackground()
    {
        foreach (var platform in GetPlatforms()) { platform._isBackgrounded = true; platform.Refresh(); }
    }

    internal static void EnterForeground()
    {
        foreach (var platform in GetPlatforms()) { platform._isBackgrounded = false; platform.Refresh(); }
    }

    private static TrayNotificationPlatform[] GetPlatforms()
    {
        lock (SyncRoot)
        {
            var result = new List<TrayNotificationPlatform>();
            foreach (var pair in Platforms.ToArray())
            {
                if (pair.Value.TryGetTarget(out var platform)) result.Add(platform);
                else Platforms.Remove(pair.Key);
            }
            return result.ToArray();
        }
    }

    internal static void Dispatch(UNNotificationResponse response)
    {
        var id = response.Notification.Request.Identifier;
        TrayNotificationPlatform? platform = null;
        lock (SyncRoot)
            if (Platforms.TryGetValue(id, out var reference)) reference.TryGetTarget(out platform);
        if (platform?._tray is not { IsVisible: true }) return;

        if (response.IsDefaultAction)
            platform.InvokeOnUi(() => platform._tray?.OnActivated(EventArgs.Empty));
        else if (platform._actions.TryGetValue(response.ActionIdentifier, out var item))
            platform.InvokeOnUi(() => Execute(item));
    }

    private static void Execute(ITrayMenuItem item)
    {
        if (item.IsEnabled && item.Command?.CanExecute(null) == true) item.Command.Execute(null);
    }

    private void InvokeOnUi(Action action)
    {
        if (_dispatcher is null || !_dispatcher.IsInvokeRequired) { action(); return; }
        _ = _dispatcher.InvokeAsync(action);
    }
}

internal sealed class TrayNotificationDelegate : UNUserNotificationCenterDelegate
{
    public override void DidReceiveNotificationResponse(UNUserNotificationCenter center, UNNotificationResponse response, Action completionHandler)
    {
        TrayNotificationPlatform.Dispatch(response);
        completionHandler();
    }

    public override void WillPresentNotification(UNUserNotificationCenter center, UNNotification notification, Action<UNNotificationPresentationOptions> completionHandler)
        => completionHandler(UNNotificationPresentationOptions.None);
}

/// <summary>MxuiApplicationDelegate 自动转发前后台生命周期；其他 AppDelegate 基类可手动调用。</summary>
public static class IOSTrayNotifications
{
    public static void OnApplicationDidEnterBackground() => TrayNotificationPlatform.EnterBackground();
    public static void OnApplicationWillEnterForeground() => TrayNotificationPlatform.EnterForeground();
}
