using Foundation;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// iOS 桥的系统主题服务：把 <c>UITraitCollection.UserInterfaceStyle</c> 接给
/// Core 的 <see cref="SystemTheme"/> 值对象。
/// </summary>
///
/// <remarks>
/// <para>
/// 由应用启动时注册：<c>.UseSystemTheme&lt;SystemThemeProvider&gt;()</c>，之后从
/// <c>MxuiApplication.SharedApplication.SystemTheme</c> 取用。
/// <b>漏写这一句的后果是 <see cref="ISystemThemeProvider.IsSupported"/> 为 <c>false</c>、
/// <see cref="ISystemThemeProvider.GetCurrentTheme"/> 恒为 <c>null</c></b>。
/// </para>
///
/// <para>
/// <b>通知通道（iOS 没有全局深色模式通知）</b>：
/// iOS 不发"系统主题变了"的全局 NSNotification —— 唯一的官方通道是
/// <c>UIViewController.TraitCollectionDidChange</c> / <c>UIView.TraitCollectionDidChange</c>。
/// 本桥用一个<b>子视图控制器</b>挂到主窗口的 RootViewController 上，
/// 在它的 <c>TraitCollectionDidChange</c> 里触发事件；同时订阅
/// <c>UIApplication.DidBecomeActiveNotification</c> 做前台激活兜底
/// （后台期间的变化回到前台时对齐一次）。
/// </para>
/// </remarks>
public sealed class SystemThemeProvider : ISystemThemeProvider
{
    /// <summary>
    /// 本桥确实提供主题能力，恒为 <c>true</c>。
    /// 这个位由 Core 的兜底实现报 <c>false</c>，用来区分"没接上"与"平台还没就绪"
    ///（见 <see cref="ISystemThemeProvider.IsSupported"/>）。
    /// </summary>
    public bool IsSupported => true;

    /// <inheritdoc />
    public event EventHandler<ThemeChangedEventArgs>? Changed;

    NSObject? _activeObserver;

    /// <summary>
    /// 挂在主窗口 RootViewController 上的子 VC，用来接收 <c>TraitCollectionDidChange</c>。
    /// <c>null</c> = 还没挂上（窗口尚未创建 / StartWatching 时拿不到窗口）。
    /// </summary>
    TraitObserverController? _traitObserver;

    /// <summary>
    /// 每次现读 <c>UIScreen.MainScreen.TraitCollection.UserInterfaceStyle</c>，不缓存
    ///（见 <see cref="ISystemThemeProvider.GetCurrentTheme"/> 的"不缓存"约定）。
    ///
    /// <para>
    /// <b><c>Unspecified</c> 收敛为 Light</b>：iOS 12 以下或用户未表态时返回
    /// <c>UIUserInterfaceStyle.Unspecified</c>，按 <see cref="SystemTheme"/> 值域约定
    /// 收敛为 <see cref="SystemTheme.Light"/>。
    /// 这是"没设置"，不是"读不出"。
    /// </para>
    /// </summary>
    public SystemTheme? GetCurrentTheme()
    {
        try
        {
            // The current drawing context can carry a local or app-level override.
#pragma warning disable CA1422 // This service reads the main display even before a scene is connected.
            return UIScreen.MainScreen.TraitCollection.UserInterfaceStyle switch
#pragma warning restore CA1422
            {
                UIUserInterfaceStyle.Dark => SystemTheme.Dark,
                UIUserInterfaceStyle.Light => SystemTheme.Light,
                _ => SystemTheme.Light, // Unspecified → 收敛 Light
            };
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 1) 订阅 <c>UIApplication.DidBecomeActiveNotification</c>（前台激活兜底 + 补挂子 VC）；
    /// 2) 立即尝试把 <see cref="TraitObserverController"/> 挂到当前主窗口上。
    /// </summary>
    public void StartWatching()
    {
        if (_activeObserver is not null) return;

        var center = NSNotificationCenter.DefaultCenter;
        _activeObserver = center.AddObserver(
            UIApplication.DidBecomeActiveNotification, OnActivated);

        AttachTraitObserver();
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        var active = _activeObserver;
        _activeObserver = null;
        if (active is not null)
            NSNotificationCenter.DefaultCenter.RemoveObserver(active);

        DetachTraitObserver();
    }

    /// <summary>
    /// 前台激活时：重读主题并上报；同时确保子 VC 已挂到当前窗口
    /// （窗口可能在后台期间被重建）。
    /// </summary>
    void OnActivated(NSNotification notification)
    {
        AttachTraitObserver();
        Raise();
    }

    /// <summary>
    /// 把子 VC 挂到主窗口的 RootViewController 上（若尚未挂载）。
    /// 窗口不存在时静默跳过 —— 激活兜底会在窗口就绪后重试。
    /// </summary>
    void AttachTraitObserver()
    {
        if (_traitObserver is not null) return;

        var root = ResolveRootViewController();
        if (root is null) return;

        var observer = new TraitObserverController(Raise);
        root.AddChildViewController(observer);
        // 子 VC 的 view 不需要可见，加到层级里只为接收 traitCollectionDidChange。
        if (observer.View is { } observerView && root.View is { } rootView)
        {
            observerView.Frame = CGRect.Empty;
            rootView.AddSubview(observerView);
        }
        observer.DidMoveToParentViewController(root);
        _traitObserver = observer;
    }

    void DetachTraitObserver()
    {
        var observer = _traitObserver;
        _traitObserver = null;
        if (observer is null) return;

        observer.View?.RemoveFromSuperview();
        observer.RemoveFromParentViewController();
    }

    /// <summary>取当前主窗口的 RootViewController；取不到返回 null。</summary>
    /// <remarks>
    /// 优先用 <see cref="IOSContext.MainWindow"/>（框架自己创建的窗口）；
    /// 兜底从 <c>ConnectedScenes</c> 里找第一个 scene 的第一个窗口
    /// （iOS 13+ 的多 scene 通道，避免用已废弃的 <c>UIApplication.KeyWindow</c>）。
    /// </remarks>
    static UIViewController? ResolveRootViewController()
    {
        var window = IOSContext.MainWindow;
        if (window is not null) return window.RootViewController;

        foreach (var scene in UIApplication.SharedApplication.ConnectedScenes)
        {
            if (scene is UIWindowScene windowScene)
            {
                foreach (var w in windowScene.Windows)
                    if (w.RootViewController is { } root) return root;
            }
        }
        return null;
    }

    void Raise()
    {
        if (GetCurrentTheme() is not { } theme) return;
        Changed?.Invoke(this, new ThemeChangedEventArgs(theme));
    }

    /// <summary>
    /// 空的子视图控制器，唯一作用是接收 <c>TraitCollectionDidChange</c>。
    /// 不显示任何内容（view 是零大小的透明视图）。
    /// </summary>
    sealed class TraitObserverController : UIViewController
    {
        readonly Action _onChanged;

        public TraitObserverController(Action onChanged) => _onChanged = onChanged;

        // iOS 17 起官方推荐 UITraitChangeObservable 协议，但 13-16 仍依赖此回调；
        // 为兼容最低目标版本（iOS 13）继续用 TraitCollectionDidChange，抑制过时警告。
#pragma warning disable CA1422
        public override void TraitCollectionDidChange(UITraitCollection? previousTraitCollection)
        {
            base.TraitCollectionDidChange(previousTraitCollection);
#pragma warning restore CA1422
            // 只有 UserInterfaceStyle 真的变了才上报 —— traitCollectionDidChange
            // 也会在 size class / display scale 变化时触发，那些与主题无关。
            if (previousTraitCollection?.UserInterfaceStyle == TraitCollection.UserInterfaceStyle) return;
            _onChanged();
        }
    }
}
