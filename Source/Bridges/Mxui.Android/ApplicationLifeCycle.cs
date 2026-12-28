namespace MicroSugar.Mxui.Android;

// Android 是接管式生命周期平台（IHostedLifeCycle）：
// MainActivity.OnCreate 中调用 Build().Run() → StartApplication() 立即返回，
// Activity 由系统管理生命周期，MxuiActivity.OnDestroy 触发所属窗口的关闭序列。
public class ApplicationLifeCycle : IHostedLifeCycle, IApplicationStateLifeCycle
{
    public IApplicationStateSource ApplicationStateSource { get; } = new AndroidApplicationStateSource();
    public Task<bool> OnStarting() => Task.FromResult(true);

    public Task<bool> OnStopped() => Task.FromResult(true);

    public Task<bool> OnStopping() => Task.FromResult(true);

    /// <summary>
    /// 空实现 —— Activity 的存亡由系统决定，不由应用决定。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 契约文档里的"单窗口平台"情形：Android 上"应用"就是主 Activity，
    /// 用户按返回键 / 从最近任务划掉时系统会走完 onPause → onStop → onDestroy，
    /// 由 <c>AndroidContext.ShutdownCallbacks</c> 触发关闭序列。
    /// 主动退出要用 <c>Activity.Finish()</c>，而那是宿主 Activity 的权利 ——
    /// 桥接层持有的是 <c>AndroidWindow</c> 而非 Activity 实例，也不该越过宿主去结束它。
    /// </para>
    /// <para>
    /// 更关键的是：Android 上 Activity 被销毁<b>不等于进程结束</b>（系统可能保留进程复用），
    /// 所以"关掉最后一个窗口 → 退出进程"这个模型在此平台根本不成立，
    /// 强行实现只会与系统生命周期打架（例如旋转屏幕导致的 Activity 重建）。
    /// 这正是契约把它归为单窗口平台的原因。
    /// </para>
    /// </remarks>
    void IApplicationLifeCycle.RequestShutdown()
    {
        // 无平台对应物：Activity 生命周期由系统驱动（onDestroy 已处理关闭序列）。
    }

    public Task<bool> StartApplication(IVirtualView mainView, ApplicationShutdownCallbacks callbacks)
    {
        var platformView = mainView?.Handler?.PlatformView;
        if (platformView?.View is not AndroidWindow window) return Task.FromResult(false);

        // 存储引用，由 MxuiActivity 在所属窗口销毁时触发；自定义宿主可手动转发。
        AndroidContext.MainWindow = window;
        AndroidContext.ShutdownCallbacks = callbacks;

        // 内容视图挂载：正常路径是 WindowHandler.AttachContent（随 Content 属性映射走，
        // 那条路还要挂 insets 监听器与 LayoutChange 并回写客户区，是完整的"附着"动作）。
        // 这里保留一次作为启发式兜底 —— 启动序列不保证映射一定已跑过。
        // 标题栏宿主会把正文嵌入自己的根容器。兜底也必须经过同一条完整挂接路径，
        // 不能把已有父容器的正文再次直接设成 Activity 的根内容。
        if (mainView is IWindow iw)
        {
            window.ActivityClosed = () => iw.OnClosed(EventArgs.Empty);
            if (iw.Content?.Handler?.PlatformView?.View is NAndroid.Views.View nativeView)
            {
                WindowHandler.AttachContent(window, nativeView, iw);
            }
        }

        // 触发 OnShown / OnLoaded
        if (mainView is IWindow windowView)
        {
            windowView.OnShown(EventArgs.Empty);
            windowView.OnLoaded();

            // 平台就绪（契约见 IPlatformInitialized）：内容已附着进一个活着的 Activity 窗口。
            // **先补一次失效、再报** —— 顺序是契约的一半：InvalidateMeasure() 会当场跑完
            // 一整趟布局，所以处理器里读到的 DesiredSize / LayoutRect 已是新值；先报后测等于白报。
            // ⚠️ 本机无法验收 Android，此处时机只有代码层面的依据（见 docs 的复跑清单）。
            windowView.InvalidateMeasure();
            windowView.OnPlatformInitialized();
        }

        // 消息循环已运转（Activity 已在系统管理下运行）—— 触发 OnRunning
        callbacks.OnRunning?.Invoke();

        return Task.FromResult(true);
    }
}
