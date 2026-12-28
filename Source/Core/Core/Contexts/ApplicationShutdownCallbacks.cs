namespace MicroSugar.Mxui;

/// <summary>
/// 接管式生命周期（IHostedLifeCycle）启动后，平台在关闭流程触发时回调此对象，
/// 用于把应用层的 OnRunning / OnStopping / OnStopped / OnError 钩子挂到平台真实的关闭时机上。
/// </summary>
public sealed class ApplicationShutdownCallbacks
{
    /// <summary>
    /// 平台消息队列已开始运转后触发（如 WinUI 在 window.Activate 之后）。
    /// 此回调运行在 UI 线程，应用层可在此启动后台服务、托盘图标、首屏预加载等。
    /// </summary>
    public Action? OnRunning { get; set; }

    /// <summary>
    /// 平台消息队列即将退出时触发。
    /// 平台只需调用此委托。MxuiApplication 先同步释放服务监听，再编排 app/platform 的停止钩子。
    /// </summary>
    public Action? OnStopping { get; set; }

    /// <summary>
    /// 平台消息队列完全退出后触发。
    /// 平台只需调用此委托。MxuiApplication 等待已有停止钩子，再编排 platform/app 的已停止钩子。
    /// Action 入口不阻塞平台线程；平台自身的关闭/退出协议仍由宿主负责。
    /// </summary>
    public Action? OnStopped { get; set; }

    /// <summary>
    /// 平台运行过程中抛出未捕获异常时触发（如 WinUI 的 Application.SharedApplication.UnhandledException）。
    /// 实现侧应将异常对象传给 MxuiApplication.OnError(Exception) 做集中处理。
    /// 注意：UnhandledException 事件参数的 Handled 属性需由实现侧根据 OnError 是否
    /// 将异常视为已处理来设置，默认不阻止平台崩溃流程。
    /// </summary>
    public Action<Exception>? OnError { get; set; }
}
