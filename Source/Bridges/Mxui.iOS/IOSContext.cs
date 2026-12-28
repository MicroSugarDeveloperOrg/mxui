using Foundation;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// 全局 iOS 上下文：持有当前 UIWindow 和关闭回调。
/// 由 ApplicationLifeCycle.StartApplication 在原生窗口就绪时设置。
/// </summary>
public static class IOSContext
{
    /// <summary>主窗口的 UIWindow，由 Handler 创建，ApplicationLifeCycle.StartApplication 登记。</summary>
    public static UIWindow? MainWindow { get; set; }

    /// <summary>关闭回调，由 ApplicationLifeCycle.StartApplication 设置，由 MxuiApplicationDelegate.WillTerminate 触发；其他宿主可手动转发。</summary>
    public static ApplicationShutdownCallbacks? ShutdownCallbacks { get; set; }
}
