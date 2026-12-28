using AppKit;
using Foundation;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// macOS 桥的屏幕服务：把系统级的屏幕能力接给 Core 的 <see cref="Display"/> 值对象。
///
/// <para>
/// 由应用启动时注册：<c>.UseDisplays&lt;DisplayProvider&gt;()</c>，之后从
/// <c>MxuiApplication.SharedApplication.Displays</c> 取用。
/// <b>漏写这一句的后果是 <see cref="IDisplayProvider.IsSupported"/> 为 <c>false</c>、
/// 枚举恒为空</b>。
/// </para>
///
/// <para>
/// <b>本平台的"哪个窗口在哪块屏"入口是 <c>NSWindow.Screen</c></b>
/// （见 <c>WindowHandler</c> 的 <c>MapGetCurrentDisplay</c>），
/// 与本服务无关 —— 那是唯一需要窗口的一项。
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

    // 观察者令牌：AddObserver 返回的对象必须留着，RemoveObserver 要用同一个引用。
    // 不能靠"再 AddObserver 一次抵消"—— 那只会多一个观察者。
    NSObject? _observer;

    /// <summary>
    /// 订阅 <c>NSApplicationDidChangeScreenParametersNotification</c>
    /// （插拔显示器 / 改分辨率 / 改缩放 / 菜单栏或 Dock 位置变了都会发）。
    ///
    /// <para>
    /// <b>只报 <see cref="DisplayChangeKind.Unknown"/></b>：这个通知与 WinForms 的
    /// <c>DisplaySettingsChanged</c> 同族 —— 系统只说"屏幕参数变了"，不区分增 / 删 / 改。
    /// 要区分得自己缓存上一轮的集合再求差，那会引入一份需要跨 Start/Stop 维护的状态，
    /// 而消费方的正确姿势本来就是"收到就全量重查"（见 <see cref="DisplayChangeKind"/> 的说明）。
    /// </para>
    ///
    /// <para>
    /// <b>没有第二个观察者</b>：macOS 不存在"单独通知缩放变了"的公开通知
    /// （缩放变化包含在上述通知里），所以这里只有一处订阅。
    /// 重复 AddObserver 会让每条变化触发两遍。
    /// </para>
    /// </summary>
    public void StartWatching()
    {
        if (_observer is not null) return;

        _observer = NSNotificationCenter.DefaultCenter.AddObserver(
            NSApplication.DidChangeScreenParametersNotification,
            OnScreenParametersChanged);
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        var observer = _observer;
        _observer = null;
        if (observer is null) return;

        NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
    }

    void OnScreenParametersChanged(NSNotification notification) =>
        Changed?.Invoke(this, new DisplayChangedEventArgs(DisplayChangeKind.Unknown));
}
