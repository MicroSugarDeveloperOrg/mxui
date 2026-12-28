namespace MicroSugar.Mxui.iOS;

// iOS 是接管式生命周期平台（IHostedLifeCycle）：
// UIApplication.Main() 由 Main.cs 调用后阻塞，系统回调 AppDelegate.FinishedLaunching，
// 其中调用 Mxui Build().Run() → StartApplication() 创建 UIWindow 并立即返回，
// 应用持续运行直至系统调用 WillTerminate，通过 IOSContext.ShutdownCallbacks 触发关闭序列。
public class ApplicationLifeCycle : IHostedLifeCycle, IApplicationStateLifeCycle
{
    public IApplicationStateSource ApplicationStateSource { get; } = new iOSApplicationStateSource();
  
    /// <summary>
    /// 从 UIApplication.SharedApplication.ConnectedScenes 中获取第一个 UIWindowScene。
    /// iOS 13+ 使用 Scene-based 生命周期时可用，否则返回 null。
    /// </summary>
    internal static UIWindowScene? GetWindowScene()
    {
        foreach (var s in UIApplication.SharedApplication.ConnectedScenes)
        {
            if (s is UIWindowScene windowScene)
                return windowScene;
        }
        return null;
    }

    public Task<bool> OnStarting() => Task.FromResult(true);

    public Task<bool> OnStopped() => Task.FromResult(true);

    public Task<bool> OnStopping() => Task.FromResult(true);

    /// <summary>
    /// 空实现 —— iOS 上应用不允许自行退出。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 这不只是"没有对应 API"，而是<b>平台明确禁止</b>的：Apple 的 HIG 要求应用由用户
    /// 通过 Home 键 / 上滑结束，调用 <c>exit(0)</c> 之类的手法会被审核拒绝
    /// （表现为"看起来像崩溃"）。
    /// </para>
    /// <para>
    /// 正确路径是系统走到 applicationWillTerminate（或场景断开）时，
    /// 由 <c>IOSContext.ShutdownCallbacks</c> 触发关闭序列 —— 与本桥其余部分的
    /// 单窗口语义一致，也和 Android 桥的处理理由相同。
    /// </para>
    /// </remarks>
    void IApplicationLifeCycle.RequestShutdown()
    {
        // 无平台对应物：iOS 禁止应用自退出（willTerminate 已处理关闭序列）。
    }

    public Task<bool> StartApplication(IVirtualView mainView, ApplicationShutdownCallbacks callbacks)
    {
        if (mainView is null) return Task.FromResult(false);

        // 必须复用 Handler 已经创建好的那个 UIWindow，不能在这里另外 new 一个。
        //
        // WindowHandler.CreatePlatformElement() 在构造 Window 时就已经建好 UIWindow
        // （含 Scene 分支与无 Scene 回退），并且所有属性映射 —— MapContent、
        // MapBackgroundColor、MapOpacity …… —— 全部作用在它身上。
        //
        // 曾经的写法是本方法自己 new UIWindow(scene) 然后 MakeKeyAndVisible()：
        // 结果是屏幕上出现的是一个全新的空窗口（默认黑底、没有任何子视图），
        // 而真正挂好内容、设好背景色的那个窗口从未被显示过 —— 表现为整屏全黑、
        // 只剩状态栏能看见，极易被误判成"内容没创建成功"。
        // macOS 端没有这个问题，因为它的 IBlockingLifeCycle.RunMessageLoop 正是
        // 从 mainView.Handler?.PlatformView 取窗口的，这里对齐同一做法。
        var platformView = mainView.Handler?.PlatformView;
        if (platformView?.View is not UIWindow window)
            return Task.FromResult(false);

        IOSContext.MainWindow = window;
        IOSContext.ShutdownCallbacks = callbacks;

        // 兜底：正常情况下 MapContent 已经把内容挂好了；只有在 RootViewController
        // 尚未建立时才手动补一次，避免出现"有窗口无内容"的空屏。
        // 走 WindowHandler.AttachContent 而不是直接 AddSubview 到 vc.View，
        // 是为了和 MapContent 一样把内容挂进安全区宿主里（否则内容会跑到状态栏下面）。
        if (window.RootViewController is null)
        {
            window.RootViewController = new MxuiRootViewController();

            var contentWindow = mainView as IWindow;
            if (contentWindow?.Content?.Handler?.PlatformView?.View is UIView nativeView)
                WindowHandler.AttachContent(window, nativeView, contentWindow);
        }

        // 显示窗口
        window.MakeKeyAndVisible();

        // 触发 OnShown / OnLoaded
        if (mainView is IWindow windowView)
        {
            windowView.OnShown(EventArgs.Empty);
            windowView.OnLoaded();

            // 平台就绪（契约见 IPlatformInitialized）：窗口已 MakeKeyAndVisible，内容已在活着的窗口里。
            // **先补一次失效、再报** —— 顺序是契约的一半：InvalidateMeasure() 会当场跑完
            // 一整趟布局，所以处理器里读到的 DesiredSize / LayoutRect 已是新值；先报后测等于白报。
            // ⚠️ 本机无法验收 iOS，此处时机只有代码层面的依据（见 docs 的复跑清单）。
            windowView.InvalidateMeasure();
            windowView.OnPlatformInitialized();
        }

        // 消息循环已运转（UIApplication 已在系统管理下运行）—— 触发 OnRunning
        callbacks.OnRunning?.Invoke();

        return Task.FromResult(true);
    }
}
