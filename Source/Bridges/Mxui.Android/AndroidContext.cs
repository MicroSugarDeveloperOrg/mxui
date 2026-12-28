namespace MicroSugar.Mxui.Android;

/// <summary>
/// 全局 Android 上下文：持有当前 Activity 引用和关闭回调。
/// MxuiActivity 自动管理 CurrentActivity；其他 Activity 宿主仍可手动设置。
/// ApplicationLifeCycle.StartApplication 设置窗口与关闭回调。
/// </summary>
public static class AndroidContext
{
    /// <summary>当前 Activity，由 MxuiActivity.OnCreate／OnResume 在应用构建前登记。</summary>
    public static global::Android.App.Activity? CurrentActivity { get; set; }

    /// <summary>关闭回调，由 ApplicationLifeCycle.StartApplication 设置；MxuiActivity 销毁其窗口时取出并触发。</summary>
    public static ApplicationShutdownCallbacks? ShutdownCallbacks { get; set; }

    /// <summary>当前主窗口的 AndroidWindow 包装，用于 Activity 生命周期事件回写到 VirtualView。</summary>
    public static AndroidWindow? MainWindow { get; set; }
}
