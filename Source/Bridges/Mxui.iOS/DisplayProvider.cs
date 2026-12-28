using Foundation;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// iOS 桥的屏幕服务：把系统级的屏幕能力接给 Core 的 <see cref="Display"/> 值对象。
///
/// <para>
/// 由应用启动时注册：<c>.UseDisplays&lt;DisplayProvider&gt;()</c>，之后从
/// <c>MxuiApplication.SharedApplication.Displays</c> 取用。
/// <b>漏写这一句的后果是 <see cref="IDisplayProvider.IsSupported"/> 为 <c>false</c>、
/// 枚举恒为空</b>。
/// </para>
///
/// <para>
/// <b>"哪个窗口在哪块屏"用 <c>UIWindow.WindowScene.Screen</c></b>
/// （见 <c>WindowHandler</c>），与本服务无关 —— 那是唯一需要窗口的一项。
/// </para>
/// </summary>
public sealed class DisplayProvider : IDisplayProvider
{
    /// <summary>
    /// 本桥确实提供屏幕能力，恒为 <c>true</c>。
    /// 这个位由 Core 的兜底实现报 <c>false</c>，用来区分"没接上"与"机器上真没有屏"
    /// （见 <see cref="IDisplayProvider.IsSupported"/>）。
    /// </summary>
    public bool IsSupported => true;

    /// <inheritdoc />
    public event EventHandler<DisplayChangedEventArgs>? Changed;

    /// <inheritdoc />
    public IReadOnlyList<Display> GetAllDisplays() => Displays.All();

    /// <inheritdoc />
    public Display? FromPoint(double logicalX, double logicalY) => Displays.At(logicalX, logicalY);

    // 三个通知各留一个令牌（见 StartWatching 的说明）。
    NSObject?[]? _observers;

    /// <summary>
    /// 订阅三个系统通知：
    /// <list type="bullet">
    /// <item><c>UIScreen.DidConnectNotification</c> / <c>UIScreen.DidDisconnectNotification</c>
    /// —— 外接屏接上 / 拔掉（这是 iOS 上唯一真实的"屏幕集合变了"）。</item>
    /// <item><c>UIScreen.ModeDidChangeNotification</c> —— 某块屏换了
    /// <c>UIScreenMode</c>（分辨率 / 缩放变了）。</item>
    /// </list>
    ///
    /// <para>
    /// <b>为什么"插拔"和"改分辨率"要分开订阅</b>：只订阅前者会漏掉"同一块屏改了缩放/分辨率" ——
    /// 那不改变屏的数量，但对消费方来说几何同样过期了。
    /// 三者都只报 <see cref="DisplayChangeKind.Unknown"/>：系统不告诉你是哪块屏、怎么变的
    /// （要区分得缓存上一轮的集合再求差，而消费方的正确姿势本就是"收到就全量重查"）。
    /// </para>
    ///
    /// <para>
    /// 用 <see cref="UIScreen"/> 上的强类型常量而不是裸字符串 —— 名字写错是编译错误，
    /// 字符串写错只在运行时静默收不到通知。
    /// </para>
    /// </summary>
    public void StartWatching()
    {
        if (_observers is not null) return;

        var center = NSNotificationCenter.DefaultCenter;
        _observers = new[]
        {
            center.AddObserver(UIScreen.DidConnectNotification, OnAnyChange),
            center.AddObserver(UIScreen.DidDisconnectNotification, OnAnyChange),
            center.AddObserver(UIScreen.ModeDidChangeNotification, OnAnyChange),
        };
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        var observers = _observers;
        _observers = null;
        if (observers is null) return;

        var center = NSNotificationCenter.DefaultCenter;
        foreach (var o in observers)
            if (o is not null) center.RemoveObserver(o);
    }

    void OnAnyChange(NSNotification notification) =>
        Changed?.Invoke(this, new DisplayChangedEventArgs(DisplayChangeKind.Unknown));
}
