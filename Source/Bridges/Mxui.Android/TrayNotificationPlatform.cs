using System.Collections.Concurrent;
using global::Android;
using global::Android.App;
using global::Android.Content;
using global::Android.Content.PM;
using global::Android.Graphics.Drawables;
using global::Android.OS;
using System.Runtime.Versioning;

namespace MicroSugar.Mxui.Android;

/// <summary>Android 上应用级托盘的通知实现。</summary>
public sealed class TrayNotificationPlatform : IDisposable
{
    private const string ChannelId = "mxui.application.tray";
    private const int PermissionRequestCode = 0x4D58;
    private static int _nextNotificationId;
    private static readonly ConcurrentDictionary<int, WeakReference<TrayNotificationPlatform>> Platforms = new();
    private readonly int _notificationId = Interlocked.Increment(ref _nextNotificationId);
    private readonly IMxuiDispatcher? _dispatcher;
    private readonly ImageDecoder _imageDecoder = new();
    private readonly List<string> _actionKeys = new();
    private string? _activationKey;
    private ITrayIcon? _tray;
    private bool _disposed;
    private bool _permissionRequested;

    public TrayNotificationPlatform(IMxuiDispatcher? dispatcher)
    {
        _dispatcher = dispatcher;
        Platforms[_notificationId] = new WeakReference<TrayNotificationPlatform>(this);
    }

    public void Connect(ITrayIcon tray)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _tray = tray ?? throw new ArgumentNullException(nameof(tray));
        Refresh();
    }

    /// <summary>依据当前 Core 状态重新发布常驻通知。</summary>
    public void Refresh()
    {
        if (_disposed || _tray is not { } tray) return;
        var context = global::Android.App.Application.Context;
        if (context is null) return;
        var manager = context.GetSystemService(Context.NotificationService) as NotificationManager;
        if (manager is null) return;

        if (!tray.IsVisible)
        {
            manager.Cancel(_notificationId);
            ClearActions();
            return;
        }

        if (!HasNotificationPermission(context))
        {
            RequestNotificationPermission();
            return;
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            EnsureChannel26(manager);
        ClearActions();

        var smallIcon = context.ApplicationInfo?.Icon ?? global::Android.Resource.Drawable.SymDefAppIcon;
        var applicationName = context.ApplicationInfo is { } applicationInfo && context.PackageManager is { } packageManager
            ? applicationInfo.LoadLabel(packageManager)?.ToString()
            : null;
        var text = string.IsNullOrWhiteSpace(tray.ToolTip)
            ? applicationName ?? "Application"
            : tray.ToolTip;
        var builder = CreateBuilder(context);
        builder.SetSmallIcon(smallIcon)
               .SetContentTitle(text)
               .SetContentText(text)
               .SetOngoing(true)
               .SetOnlyAlertOnce(true)
               .SetAutoCancel(false);
        if (CreateActivationIntent(context) is { } activation)
            builder.SetContentIntent(activation);

        if (tray.Icon is { } image && _imageDecoder.TryGetBitmap(image, context, out var bitmap) && bitmap is not null)
            builder.SetLargeIcon(bitmap);

        foreach (var item in tray.Menu.Items.OfType<ITrayMenuItem>()
                     .Where(item => item.Items.Count == 0 && item.IsEnabled && item.Command?.CanExecute(null) == true)
                     .Take(3))
        {
            var action = CreateCommandIntent(context, () => Execute(item));
            var icon = Icon.CreateWithResource(context, smallIcon);
            builder.AddAction(new Notification.Action.Builder(icon, item.Text, action).Build());
        }

        manager.Notify(_notificationId, builder.Build());
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var context = global::Android.App.Application.Context;
        (context?.GetSystemService(Context.NotificationService) as NotificationManager)?.Cancel(_notificationId);
        ClearActions();
        if (_activationKey is { } key) TrayNotificationActions.Remove(key);
        _activationKey = null;
        _imageDecoder.Clear();
        _tray = null;
        Platforms.TryRemove(_notificationId, out _);
    }

    internal static bool OnPermissionResult(int requestCode)
    {
        if (requestCode != PermissionRequestCode) return false;
        foreach (var pair in Platforms)
        {
            if (pair.Value.TryGetTarget(out var platform)) platform.Refresh();
            else Platforms.TryRemove(pair.Key, out _);
        }
        return true;
    }

    private PendingIntent CreateCommandIntent(Context context, Action action)
    {
        var key = TrayNotificationActions.Register(() => InvokeOnUi(action));
        _actionKeys.Add(key);
        var intent = new Intent(context, typeof(TrayNotificationReceiver));
        intent.SetAction(TrayNotificationActions.Prefix + key);
        var flags = PendingIntentFlags.UpdateCurrent;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
            flags |= PendingIntentFlags.Immutable;
        return PendingIntent.GetBroadcast(context, key.GetHashCode(StringComparison.Ordinal), intent, flags)!;
    }

    private PendingIntent? CreateActivationIntent(Context context)
    {
        using var launch = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName!);
        if (launch is null) return null;

        // Android 12+ requires the system to start the Activity directly from
        // the notification. Commands that stay in the background use a receiver.
        _activationKey ??= TrayNotificationActions.Register(() => InvokeOnUi(() =>
        {
            if (_tray is { IsVisible: true } tray) tray.OnActivated(EventArgs.Empty);
        }));
        launch.AddFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop);
        launch.PutExtra(TrayNotificationActions.ActivationExtra, _activationKey);
        return PendingIntent.GetActivity(context, _notificationId, launch, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);
    }

    private static void Execute(ITrayMenuItem item)
    {
        if (item.IsEnabled && item.Command?.CanExecute(null) == true)
            item.Command.Execute(null);
    }

    private static Notification.Builder CreateBuilder(Context context)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            return CreateBuilder26(context);

#pragma warning disable CA1422 // 这是 API 24-25 的兼容构造器；API 26 起由上面的 Channel 分支替代。
        return new Notification.Builder(context);
#pragma warning restore CA1422
    }

    [SupportedOSPlatform("android26.0")]
    private static Notification.Builder CreateBuilder26(Context context) => new(context, ChannelId);

    private void InvokeOnUi(Action action)
    {
        if (_dispatcher is null || !_dispatcher.IsInvokeRequired)
        {
            action();
            return;
        }
        _ = _dispatcher.InvokeAsync(action);
    }

    private static bool HasNotificationPermission(Context context)
        => !OperatingSystem.IsAndroidVersionAtLeast(33) || HasNotificationPermission33(context);

    [SupportedOSPlatform("android33.0")]
    private static bool HasNotificationPermission33(Context context)
        => context.CheckSelfPermission(Manifest.Permission.PostNotifications) == Permission.Granted;

    private void RequestNotificationPermission()
    {
        if (_permissionRequested || !OperatingSystem.IsAndroidVersionAtLeast(33)) return;
        RequestNotificationPermission33();

        // RequestPermissions 的结果由宿主 Activity 接收；短暂重试可覆盖大多数授权操作，
        // 之后任意托盘属性或菜单变化都会再次触发 Refresh。
        new Handler(Looper.MainLooper!).PostDelayed(Refresh, 1000);
    }

    [SupportedOSPlatform("android33.0")]
    private void RequestNotificationPermission33()
    {
        var activity = AndroidContext.CurrentActivity;
        if (activity is null) return;
        _permissionRequested = true;
        activity.RequestPermissions(new[] { Manifest.Permission.PostNotifications }, PermissionRequestCode);
    }

    [SupportedOSPlatform("android26.0")]
    private static void EnsureChannel26(NotificationManager manager)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O) return;
        var channel = new NotificationChannel(ChannelId, "Application", NotificationImportance.Low)
        {
            Description = "Application status and quick actions",
        };
        manager.CreateNotificationChannel(channel);
    }

    private void ClearActions()
    {
        foreach (var key in _actionKeys) TrayNotificationActions.Remove(key);
        _actionKeys.Clear();
    }
}

/// <summary>通知 PendingIntent 的进程内命令表；应用被系统终止后不再执行已失效的 Core 命令。</summary>
internal static class TrayNotificationActions
{
    internal const string Prefix = "MicroSugar.Mxui.Tray.";
    internal const string ActivationExtra = Prefix + "ActivationKey";
    private static readonly ConcurrentDictionary<string, Action> Handlers = new();

    internal static string Register(Action action)
    {
        var key = Guid.NewGuid().ToString("N");
        Handlers[key] = action;
        return key;
    }

    internal static void Remove(string key) => Handlers.TryRemove(key, out _);

    internal static void Dispatch(string? action)
    {
        if (action is not { } value || !value.StartsWith(Prefix, StringComparison.Ordinal)) return;
        DispatchKey(value[(value.LastIndexOf('.') + 1)..]);
    }

    internal static void DispatchKey(string key)
    {
        if (Handlers.TryGetValue(key, out var handler)) handler();
    }
}

[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class TrayNotificationReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
        => TrayNotificationActions.Dispatch(intent?.Action);
}

/// <summary>MxuiActivity 自动转发通知权限结果和启动意图，其他 Activity 基类可手动调用。</summary>
public static class AndroidTrayNotifications
{
    /// <summary>
    /// 在宿主重写 <c>OnRequestPermissionsResult</c> 时调用。
    /// 返回 <c>true</c> 表示本次结果属于 mxui 托盘权限请求。
    /// </summary>
    public static bool OnRequestPermissionsResult(int requestCode)
        => TrayNotificationPlatform.OnPermissionResult(requestCode);

    /// <summary>从 OnNewIntent 或初次 OnResume 转发托盘通知的应用打开操作。</summary>
    public static void OnActivityIntent(Intent? intent)
    {
        if (intent?.GetStringExtra(TrayNotificationActions.ActivationExtra) is not { } key) return;
        intent.RemoveExtra(TrayNotificationActions.ActivationExtra);
        TrayNotificationActions.DispatchKey(key);
    }
}
