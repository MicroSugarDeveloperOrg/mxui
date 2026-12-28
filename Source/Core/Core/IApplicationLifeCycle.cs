namespace MicroSugar.Mxui;

// 应用生命周期基础契约：所有平台共享的启动前 / 关闭前后回调。
// 平台层若需要"运行消息队列"，应额外实现 IBlockingLifeCycle 或 IHostedLifeCycle。
public interface IApplicationLifeCycle
{
    /// <summary>启动前准备（如 DPI、视觉样式、SDK 初始化）。</summary>
    Task<bool> OnStarting();

    /// <summary>关闭前清理（消息队列已退出或即将退出）。</summary>
    Task<bool> OnStopping();

    /// <summary>完全停止后回调。</summary>
    Task<bool> OnStopped();

    /// <summary>
    /// 请求平台结束消息循环 / 进程。
    ///
    /// <para>
    /// <b>谁会调它</b>：<c>MxuiApplication.Windows</c> 的登记册在判定"按
    /// <see cref="AppExitMode"/> 该收摊了"之后调一次 —— 也就是最后一个（或主）
    /// 窗口关闭、且没有窗口愿意留下时。它<b>不会</b>被应用直接调用（那是平台宿主的事），
    /// 所以正常业务代码不需要碰它。
    /// </para>
    ///
    /// <para>
    /// <b>为什么需要它</b>：在本方法出现之前，"窗口全关了"这个时刻没有任何东西在做事 ——
    /// 平台的消息循环于是继续空转，进程留在内存里直到用户从任务管理器结束。
    /// 有三种平台形态需要三种不同的结束手法：
    /// <list type="bullet">
    /// <item><b>阻塞式</b>（WinForms）：退出消息循环即可，<c>RunMessageLoop</c> 随后返回，
    /// 关闭序列在调用方线性走完。典型实现是 <c>Application.Exit()</c>。</item>
    /// <item><b>接管式</b>（WinUI / macOS）：控制权在平台手里，退不出"调用栈"，
    /// 只能请平台自行退出。典型实现是 <c>Application.Current.Exit()</c> /
    /// <c>NSApplication.Terminate</c>。注意这会触发平台自己的收尾，
    /// 进而回调 <see cref="IHostedLifeCycle"/> 那套 callbacks —— 不要在这里重复跑关闭序列。</item>
    /// <item><b>单窗口平台</b>（Android / iOS / Wasm）：关掉唯一的窗口本来就等于应用结束，
    /// 平台通常已经自己处理了。实现成空方法是<b>正确</b>的，不是偷懒。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>必须幂等且可重入安全</b>：登记册在"全部清空"时可能连续命中（比如主窗口关闭触发
    /// 级联、级联又各判定一次），重复调用不该造成第二次退出或异常。
    /// </para>
    /// </summary>
    void RequestShutdown();
}

// 阻塞式生命周期：WinForms / WPF 等桌面框架。
// 调用 RunMessageLoop 后，调用线程阻塞直至消息队列退出，退出后控制权回到调用方。
// onRunning 参数：平台应在消息队列开始运转后（如 WinForms 的 Form.Shown 事件）
//                 在 UI 线程上调用此回调，触发应用层 OnRunning。
public interface IBlockingLifeCycle : IApplicationLifeCycle
{
    /// <summary>进入并运行平台消息队列，阻塞直至队列退出。</summary>
    /// <param name="mainView">主视图，其 Handler 必须已装配。</param>
    /// <param name="onRunning">消息队列开始运转后在 UI 线程触发，可为 null。</param>
    Task<bool> RunMessageLoop(IVirtualView mainView, Action? onRunning = null);
}

// 接管式生命周期：WinUI / iOS / macOS Native 等以 Application.Start 接管主线程的平台。
// StartApplication 启动后立即返回 true，控制权已交给平台；
// 应用层后续钩子（OnRunning / OnStopping / OnStopped / OnError）通过 callbacks 在平台触发时被回调。
public interface IHostedLifeCycle : IApplicationLifeCycle
{
    /// <summary>启动平台应用并激活主视图。返回 true 表示启动成功，函数返回后应用仍在运行。</summary>
    Task<bool> StartApplication(IVirtualView mainView, ApplicationShutdownCallbacks callbacks);
}