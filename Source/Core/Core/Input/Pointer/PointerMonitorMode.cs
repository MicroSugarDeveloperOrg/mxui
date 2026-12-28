namespace MicroSugar.Mxui;

/// <summary>
/// 本平台实际采用的<b>跨应用指针监控机制</b> —— 由桥接层的
/// <see cref="IPointerMonitorProvider.Mode"/> 如实上报。
///
/// <para>
/// <b>为什么要把"机制"做成可查的位</b>：同一条全局监控通道可以由两种完全不同的底层手段兑现，
/// 而它们的代价截然不同 —— 轮询是"多花一点 CPU"，真全局事件源在 Windows 上要装
/// <c>WH_MOUSE_LL</c> 这类低级钩子，<b>会让杀软误判</b>。把这个选择摆到台面上，
/// 应用才可能在"要精度"与"要干净"之间自己权衡（比如提供一个开关）。
/// 藏起来的话，用户只会看到"这个框架被 Defender 拦了"，却找不到原因。
/// </para>
///
/// <para>
/// <b>降级不是异常</b>：<see cref="None"/> 是完全合法的答案（iOS 没有鼠标、
/// Wayland 的安全模型不允许），此时应用窗口内的指针事件通道照常工作，
/// 只是"跨应用持续监控"这一项做不到。
/// </para>
/// </summary>
public enum PointerMonitorMode
{
    /// <summary>
    /// <b>无跨应用监控能力 —— 降级为"仅应用窗口内"。</b>
    ///
    /// <para>
    /// 本平台给不出"指针此刻在屏幕哪儿、按着什么键"，无论轮询还是全局事件源都做不到。
    /// 应用侧的可观察后果只有一条：<see cref="IMxuiApplication.PointerMonitor"/> 的
    /// <see cref="IPointerMonitorProvider.Poll"/> 恒返回 <c>null</c>、
    /// <see cref="IPointerMonitorProvider.Changed"/> 永不触发。
    /// </para>
    ///
    /// <para>
    /// <b>不抛异常、不返回假数据</b>：这与框架其它能力接口同一条立场
    ///（<see cref="IDisplayProvider"/> / <see cref="ISystemThemeProvider"/> 读不出来时也是这个姿态）。
    /// 报 <see cref="None"/> 的平台通常在启动代码里显式注册了一个空实现 ——
    /// "写出来"表示这一位被审过，而不是忘了配。
    /// </para>
    ///
    /// <para>
    /// 已知属于此列的：<b>iOS</b>（无鼠标）、<b>Android</b>（系统不给应用读全局指针）、
    /// <b>GTK4</b>（没有屏幕坐标）、<b>Wayland 上的 GTK3</b>（安全模型不允许；X11 上是 <see cref="Poll"/>）。
    /// 逐平台理由见各桥 <c>PointerMonitorProvider</c> 的注释。
    /// </para>
    /// </summary>
    None = 0,

    /// <summary>
    /// <b>轮询模式</b>：<see cref="IPointerMonitorProvider.StartWatching"/> 起一个定时器，
    /// 按固定间隔调用 <see cref="IPointerMonitorProvider.Poll"/> 并比较前后快照，
    /// <b>只在真的变了</b>的时候触发 <see cref="IPointerMonitorProvider.Changed"/>。
    ///
    /// <para>
    /// <b>优点</b>：不碰任何系统级钩子，杀软不会误判；实现简单、崩溃面小。
    /// <b>代价</b>：精度受间隔限制（指针在两次采样之间的移动会被合并成一次跳变），
    /// 且指针静止时也在做无谓的采样。
    /// </para>
    ///
    /// <para>
    /// 本框架在 Windows / macOS 上<b>选的就是这一档</b> ——
    /// 用一个"指针位置 + 按键态"的读数场景去换杀软误判不划算。
    /// </para>
    /// </summary>
    Poll = 1,

    /// <summary>
    /// <b>真全局事件源</b>：OS 在指针变化时主动推事件，桥接层转发成
    /// <see cref="IPointerMonitorProvider.Changed"/>，<b>没有采样间隔</b>。
    ///
    /// <para>
    /// <b>优点</b>：零延迟、零空闲开销、不丢中间状态（拖拽轨迹更完整）。
    /// <b>代价</b>：桌面平台上这类能力通常只有底层钩子给得出 ——
    /// Windows 的 <c>WH_MOUSE_LL</c> 需要 <c>SetWindowsHookEx</c>，
    /// <b>是杀软的重点关注对象</b>（键盘钩子尤其会被当成键盘记录器）；
    /// 而且钩子回调必须快速返回，卡住会拖慢整个系统的输入。
    /// </para>
    ///
    /// <para>
    /// 本框架把它用在<b>不需要钩子</b>的场合：浏览器内 <c>document</c> 级监听
    ///（Wasm —— 页面本身就是事件源，没有任何特权 API）。
    /// </para>
    /// </summary>
    GlobalEvent = 2,
}
