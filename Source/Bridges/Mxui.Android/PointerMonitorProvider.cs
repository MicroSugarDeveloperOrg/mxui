using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 桥的全局指针监控：<b>本平台做不到，如实报降级</b>。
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
/// <b>为什么做不到</b>：Android 的输入模型是"事件<b>投递</b>给当前获得焦点的窗口" ——
/// 指针（含鼠标 / 触控板 / 手写笔）的输入事件只会送到<b>本应用自己的窗口</b>，
/// 系统<b>不提供</b>"读此刻全局指针位置 / 按键状态"的查询 API。
/// 这不是权限问题（没有哪个 permission 能开这个口子），而是沙箱模型的直接后果：
/// 应用 B 的指针位置对应用 A 而言根本不存在。
/// </para>
///
/// <para>
/// <b>关于"根视图 OnHoverListener"</b>：旧文档里曾把它列为 Android 的落地方式。
/// 它能拿到的坐标是<b>应用窗口内</b>的相对坐标（<c>MotionEvent</c> 的坐标原点在视图左上角），
/// 且只在指针落在本窗口上时才有回调 —— 那与事件通道
///（<see cref="PointerStateService.UpdateFromPointerEvent"/>，全平台可用）
/// 覆盖的是同一片区域，再挂一层监听只是重复上报，构不成"跨应用监控"。
/// 所以这里如实报 <see cref="PointerMonitorMode.None"/>，不把窗口内悬停包装成全局能力。
/// </para>
///
/// <para>
/// 事件通道（触摸 / 笔 / 鼠标在应用窗口内的位置与按键）<b>完全不受影响</b>，
/// 它由 <c>PanelHandler</c> 在派发指针事件时喂给 <see cref="PointerStateService"/>。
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
    /// 与 <see cref="Poll"/> 同一条理由，不是两条：Android 的沙箱里
    /// 应用<b>收不到本窗口之外的任何触摸或按键</b>，所以"系统里此刻按着什么"这个问题
    /// 在平台层面就没有答案 —— 位置问不出，按键自然也问不出。
    /// </para>
    ///
    /// <para>
    /// 契约要求"做不到就如实报 false、不要抛"，这里正是如此。
    /// <c>false</c> 的歧义由 <see cref="IsSupported"/>（宿主注册了）与
    /// <see cref="Mode"/>（<see cref="PointerMonitorMode.None"/>）区分。
    /// </para>
    ///
    /// <para>
    /// <b>窗口内的按下不是这里答的</b>：那走事件通道 ——
    /// <c>PanelHandler</c> 在 <c>MotionEvent</c> 里把
    /// <see cref="PointerEventArgs.Button"/> 报给 <see cref="PointerStateService"/>，
    /// 那条路全平台可用。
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
