namespace MicroSugar.Mxui.StatusNotifier;

/// <summary>Linux StatusNotifierItem 的固定 D-Bus 路径和接口名称。</summary>
internal static class StatusNotifierContract
{
    internal const string WatcherService = "org.kde.StatusNotifierWatcher";
    internal const string WatcherPath = "/StatusNotifierWatcher";
    internal const string BusService = "org.freedesktop.DBus";
    internal const string BusPath = "/org/freedesktop/DBus";
    internal const string ItemInterface = "org.kde.StatusNotifierItem";
    internal const string MenuInterface = "com.canonical.dbusmenu";
    internal const string ItemPath = "/StatusNotifierItem";
    internal const string MenuPath = "/org/microsugar/mxui/StatusNotifierItem/Menu";
}
