using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// iOS 桥的全局指针监控：<b>本平台做不到，如实报降级</b>。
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
/// <b>为什么做不到</b>：iOS 上<b>根本没有"指针"这个系统级概念</b>。
/// </para>
///
/// <list type="bullet">
/// <item><b>没有鼠标轮询 API</b>：UIKit 不提供任何"读当前指针位置 / 按键"的入口
///（<c>UIPointerInteraction</c> 只在指针进入某个视图时给你一个
/// <c>UIPointerRegion</c> 事件，作用域就是这个视图，与"全局读数"是两回事）。</item>
/// <item><b>触摸是窗口内的</b>：<c>UITouch</c> 只属于本应用的 <c>UIWindow</c> 层次 ——
/// 手指按在别的应用上，本进程什么都收不到。这与 Android 的沙箱结论相同。</item>
/// <item><b>iPad 的指针（触控板 / 妙控鼠标）也一样</b>：系统把它合成成
/// <c>UIEvent</c> 投递给当前应用，同样只有窗口内的相对坐标，没有屏幕级读数。</item>
/// </list>
///
/// <para>
/// 所以这里没有任何"看起来能用"的候选路可写 —— 报
/// <see cref="PointerMonitorMode.None"/> 是唯一如实的答案。
/// </para>
///
/// <para>
/// <b>事件通道照常工作，而且它是移动端的主力</b>：触摸位置（<c>DeviceType = Touch</c>）
/// 与 <c>UIGestureRecognizer</c> 的手势状态（Pinch / Rotate / Pan / LongPress）
/// 都由 <c>PanelHandler</c> 喂给 <see cref="PointerStateService"/> ——
/// "手指在 (120,80) 做 pinch，scale=1.5" 是一个完整有效的回答，
/// 只是它的 <see cref="PointerState.Source"/> 是 <see cref="PointerSource.Event"/>、
/// 坐标是视图本地的。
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
    /// 与 <see cref="Poll"/> 同一条理由，不是两条：iOS 上
    /// <b>根本没有"指针"这个系统级概念</b>，也就没有"哪个鼠标键按着"可查。
    /// iPad 接触控板 / 妙控鼠标时，系统把指针合成成 <c>UIEvent</c> 投递给当前应用 ——
    /// 那仍然只有窗口内的相对坐标，没有屏幕级的"当前按键态"。
    /// </para>
    ///
    /// <para>
    /// 契约要求"做不到就如实报 false、不要抛"，这里正是如此。
    /// <c>false</c> 的歧义由 <see cref="IsSupported"/>（宿主注册了）与
    /// <see cref="Mode"/>（<see cref="PointerMonitorMode.None"/>）区分。
    /// </para>
    ///
    /// <para>
    /// <b>触摸不是"按键"</b>：手指接触由 <see cref="PointerEventArgs.Button"/> 映射成
    /// <see cref="MouseButton.Left"/> 走事件通道（见 <see cref="MouseButton"/> 的类型注释），
    /// 那是"这次上报由什么触发"，与"此刻哪个键按着"是两个问题 —— 别用本方法去查触摸。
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
