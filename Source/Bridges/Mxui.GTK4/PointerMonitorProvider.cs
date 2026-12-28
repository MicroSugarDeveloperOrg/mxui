using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// GTK4 桥的全局指针监控：<b>本平台做不到，如实报降级</b>。
///
/// <para>
/// 注册它（<c>.UsePointerMonitor&lt;PointerMonitorProvider&gt;()</c>）的意义是让
/// "本平台给不出全局指针"这件事被<b>写出来</b> —— 于是应用看到的
/// <see cref="IPointerMonitorProvider.IsSupported"/> 为 <c>true</c>（宿主注册了）
/// 而 <see cref="Mode"/> 为 <see cref="PointerMonitorMode.None"/>（平台做不到），
/// 与"宿主忘了注册"（<c>IsSupported = false</c>）区分得清清楚楚。
/// </para>
///
/// <para>
/// <b>为什么做不到</b>：这是<b>安全模型上的硬墙</b>，不是 API 没找到。
/// </para>
///
/// <para>
/// <b>① Wayland</b>：Wayland 的设计前提就是"客户端不知道自己在屏幕上的绝对位置，
/// 也不该知道指针在别处" —— 全局指针查询被刻意从协议里拿掉了。
/// 客户端只能看到"指针在我这个 surface 上，相对坐标 (x,y)"。
/// 这不是可以靠换 API 绕过的实现细节，而是"Wayland 不想让你做的事"。
/// </para>
///
/// <para>
/// <b>② 即使跑在 X11 后端上，GTK4 也没有现成的路</b>：
/// <c>gdk_device_get_position</c> 系列是 GDK3 的东西，<b>GDK4 把它从 GDK 里删了</b>
/// （不是 GirCore 删的，GirCore 只是如实反映 GDK4 的形状）——
/// GTK4 的 <c>GdkDisplay</c> / <c>GdkSeat</c> 都不再暴露位置。
/// </para>
///
/// <para>
/// <b>但"逃生口"确实存在，只是不值得走</b>：<c>gdk_x11_display_get_xdisplay</c>
/// 在 GDK4 的 X11 后端里仍然存在（<c>gdk_x11_display_get_xrootwindow</c> 也在），
/// 或者干脆绕开 GDK、直接 <c>XOpenDisplay(NULL)</c> + <c>XQueryPointer</c>。
/// 不这么做的三个理由：
/// <list type="number">
/// <item>这些函数 <b>deprecated since GTK 4.18</b> —— GNOME 正在关这扇门，今天做了将来要拆；</item>
/// <item>NuGet 上<b>没有 <c>GirCore.GdkX11-4.0</c></b>（GirCore 只有 <c>Gdk-4.0</c>），
/// 整条路得纯手写 P/Invoke，涉及 libgtk-4 + libX11 两个库；</item>
/// <item>收益只覆盖正在萎缩的 X11 原生会话 —— <b>XWayland 下读数不可靠</b>
/// （XWayland 只在指针落在 X 窗口上时才知道位置，指针移到原生 Wayland 窗口上就陈旧），
/// 纯 Wayland 下完全不可用。真实分类是三档，而不是"Linux 上能用"。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>⚠️ 别再拿"会在 Wayland 上静默失效"当理由</b>：那句话写在
/// <see cref="PointerMonitorMode"/> 存在<b>之前</b>。而 <c>Mode</c> 这个位
/// <b>正是为了让平台在运行时说出"这一档我做不到"</b>而设计的 ——
/// 应用读得到 <c>None</c>，可以据此换用事件通道，"静默失效"已经不可能发生。
/// 真正站得住的理由是上面那三条。
/// </para>
///
/// <para>
/// ⚠️ <b>与 GTK3 那份的 <see cref="PointerMonitorMode.None"/> 不同</b>：
/// GTK3 <b>已经恢复为 <see cref="PointerMonitorMode.Poll"/></b> 了 ——
/// 它当初的 <c>None</c> 是 GtkSharp 的 marshalling 缺陷（绑定层的问题，可以自己引
/// P/Invoke 绕开），而这边是平台结构不允许（协议层的问题，绕不开）。
/// 这是"两种 None"的典型对照：一种等上游、一种等不了，
/// 而 GTK3 证明了**连"等上游"都不必等**。
/// </para>
/// </summary>
public sealed class PointerMonitorProvider : IPointerMonitorProvider
{
    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public PointerMonitorMode Mode => PointerMonitorMode.None;

    /// <summary>
    /// <b>恒为 <c>null</c></b> —— 本平台给不出全局指针坐标（理由见类注释）。
    /// 契约允许返回 <c>null</c>，<see cref="PointerStateService.Current"/> 会退回事件通道那份快照。
    /// </summary>
    public PointerState? Poll() => null;

    /// <summary>
    /// <b>恒为 <c>false</c></b> —— 本平台给不出全局按钮态（理由见类注释）。
    ///
    /// <para>
    /// 与 <see cref="Poll"/> 同一条理由，不是两条：GTK4 既读不到全局指针位置，
    /// 也读不到"当前按着哪些鼠标键"—— <c>gdk_device_get_state</c> 那套随
    /// <c>gdk_device_get_position</c> 一起被 GDK4 删掉了。
    /// 位置和按键在 GDK 里本来就是一问两得的东西，所以两边的能力边界必然重合。
    /// </para>
    ///
    /// <para>
    /// 契约要求"做不到就如实报 false、不要抛"，这里正是如此。
    /// <c>false</c> 的歧义由 <see cref="IsSupported"/>（宿主注册了）与
    /// <see cref="Mode"/>（<see cref="PointerMonitorMode.None"/>）区分 ——
    /// 与 <see cref="IKeyboardProvider.IsKeyDown"/> 在 WinUI 上的姿态相同。
    /// </para>
    /// </summary>
    public bool IsPointerDown(MouseButton button) => false;

    /// <summary>
    /// 空实现 —— 本平台没有可挂的监听源（见类注释）。
    /// 契约要求"做不到就实现成空方法、不要抛"，这里正是如此。
    /// </summary>
    public void StartWatching()
    {
        // 无平台对应物。
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        // 无平台对应物。与 StartWatching 成对，保持幂等。
    }

    /// <summary>
    /// <b>永不触发</b>；订阅处理器被有意丢弃（不存起来）——
    /// 理由与 <c>Mxui.GTK</c> 那份逐条相同，见其注释。
    /// </summary>
    public event EventHandler<PointerStateChangedEventArgs>? Changed
    {
        add { }
        remove { }
    }
}
