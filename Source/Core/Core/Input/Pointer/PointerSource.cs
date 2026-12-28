namespace MicroSugar.Mxui;

/// <summary>
/// 指针状态快照的<b>来源通道</b> —— 一条快照从哪条路进来，决定了它的坐标空间与新鲜度语义。
///
/// <para>
/// 取代了旧的 <c>IsLive: bool</c>。旧的那一位只能表达"实时 / 不实时"，
/// 而真正需要区分的是<b>两条互不替代的通道</b>：它们的坐标系不同、覆盖面不同、
/// 刷新时机也不同。用二值布尔描述会逼消费方去猜"false 到底是哪条路"。
/// </para>
///
/// <para>
/// <b>两条通道是互补的，不是"好 / 坏"两档</b>：
/// <list type="bullet">
/// <item><see cref="Event"/> 覆盖面是<b>应用窗口内</b>，但给得出<b>视图本地坐标</b> ——
/// 这是全局监控通道永远给不了的东西（它不知道"哪个视图"）。</item>
/// <item><see cref="Poll"/> 覆盖面是<b>整个操作系统</b>（能做全局监控的平台），
/// 但只给得出<b>屏幕 / 视口坐标</b>。</item>
/// </list>
/// </para>
/// </summary>
public enum PointerSource
{
    /// <summary>
    /// <b>视图路由事件通道</b>：平台把指针事件派发给具体视图时顺手转发的快照。
    ///
    /// <para>
    /// 坐标是<b>视图本地</b>的（相对收到事件的那个视图左上角），
    /// 因此它只覆盖"指针落在本应用窗口内"的时刻；指针移出窗口后这份缓存不再更新，
    /// 会停在最后一次事件的值上。
    /// </para>
    ///
    /// <para>
    /// 八平台全支持（<see cref="PointerStateService.UpdateFromPointerEvent"/>）。
    /// 唯一无条件的通道 —— 哪怕平台连全局监控都做不到，这条也一定活着。
    /// </para>
    /// </summary>
    Event = 0,

    /// <summary>
    /// <b>应用级全局监控通道</b>：由挂在 <see cref="IMxuiApplication.PointerMonitor"/> 上的
    /// <see cref="IPointerMonitorProvider"/> 持续上报的快照。
    ///
    /// <para>
    /// 坐标是<b>屏幕 / 视口</b>的（与任何视图无关），且指针移出应用窗口后仍然有效 ——
    /// 这正是"跨应用持续监控"的含义。
    /// </para>
    ///
    /// <para>
    /// <b>名字里的 "Poll" 涵盖两种机制</b>，因为对消费方而言它们完全等价：
    /// ① 轮询（定时向 OS 问当前值）；② 真全局事件源（OS 主动推）。
    /// 具体用的是哪一种由 <see cref="IPointerMonitorProvider.Mode"/> 报出来 ——
    /// 消费方若只关心"这份快照是不是全局的"，看这一位就够，不必再分辨机制。
    /// </para>
    ///
    /// <para>
    /// 平台兑现程度见各桥 <c>PointerMonitorProvider</c> 的注释；
    /// 做不到的平台报 <see cref="PointerMonitorMode.None"/>，这条通道的读数就一直是 <c>null</c>。
    /// </para>
    /// </summary>
    Poll = 1,
}
