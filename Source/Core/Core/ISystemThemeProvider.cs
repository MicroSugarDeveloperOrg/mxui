namespace MicroSugar.Mxui;

/// <summary>
/// 平台侧的系统主题服务：把"系统当前是深色还是浅色 + 切没切"翻译给应用。
///
/// <para>
/// <b>为什么需要这个接口</b>：与 <see cref="IDisplayProvider"/> 同一条理由 ——
/// 系统主题是<b>操作系统自身的事实</b>，与有没有窗口无关，
/// 硬挂在某个虚拟视图上会把"概念归属"和"实现通道"搅在一起。
/// 所以走同一类"平台服务"通道：桥接层实现本接口，由应用在
/// <c>ApplicationBuilder</c> 上注册（<c>UseSystemTheme</c>），
/// <c>Build()</c> 时挂到 <see cref="IMxuiApplication.SystemTheme"/> 上。
/// </para>
///
/// <para>
/// <b>本接口是双向契约</b>（读文档时先认清自己在哪一侧）：
/// <list type="bullet">
/// <item><b>桥接层实现它</b>：提供 OS 读数（<see cref="GetCurrentTheme"/>）与
/// 变化通知（<see cref="Changed"/>），并接受 Core 对监听器生命周期的调度
///（<see cref="StartWatching"/> / <see cref="StopWatching"/>）。</item>
/// <item><b>应用消费它</b>：从 <c>MxuiApplication.SharedApplication.SystemTheme</c>
/// 拿到实例，查询、订阅 <see cref="Changed"/>。应用侧<b>不需要</b>自己调
/// <see cref="StartWatching"/> —— 订阅事件时 Core 会自动调度。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>值域只有 Light / Dark</b>：各平台"没设置"的原生语义在桥内收敛为
/// <see cref="SystemTheme.Light"/>。
/// </para>
///
/// <para>
/// <b>不许抛</b>：<see cref="GetCurrentTheme"/> 在"本平台读不出来"时返回 <c>null</c> ——
/// 那是正常的能力分支，不是故障。Core 侧<b>不会</b>替实现者兜异常。
/// </para>
/// </summary>
public interface ISystemThemeProvider
{
    /// <summary>
    /// 本平台是否真的提供了主题能力。
    ///
    /// <para>
    /// <b>桥接层的实现恒为 <c>true</c></b>（你都实现这个接口了）。这个位用来分清
    /// ①忘了 <c>UseSystemTheme</c>；②该平台桥接层没实现主题能力 ——
    /// 两种"没接上"都表现为 <see cref="GetCurrentTheme"/> 返回 <c>null</c> 且
    /// <see cref="Changed"/> 永不触发，不要靠 <c>null</c> 去猜原因。
    /// </para>
    /// </summary>
    bool IsSupported { get; }

    /// <summary>
    /// 读系统当前的颜色方案。
    ///
    /// <para>
    /// <b>每次调用都问平台，不缓存</b> —— 主题可能在任意时刻被用户切换，
    /// 缓存就等于把过期值交给应用。需要"变了就知道"订阅 <see cref="Changed"/>。
    /// </para>
    ///
    /// <para>
    /// 返回 <c>null</c> 表示<b>这一刻读不出来</b>（平台还没就绪、注册表键缺失、
    /// portal 未连接等能力分支），<b>不是</b>"浅色" —— 需要一个必然有值的消费方
    ///（例如皮肤初始化）请写 <c>?? SystemTheme.Light</c>，把收敛策略留在消费方，
    /// 让"读不到"这个事实保持可见。
    /// </para>
    /// </summary>
    SystemTheme? GetCurrentTheme();

    /// <summary>
    /// 开始监听主题变化。由 Core 在<b>第一个订阅者出现</b>、或应用显式调用时触发，
    /// 同一时间<b>最多调一次</b>，成对调用 <see cref="StopWatching"/>。
    ///
    /// <para>
    /// <b>本平台没有变化通知能力时，实现成空方法并保持 <see cref="Changed"/> 永不触发</b> ——
    /// 这是如实回答"做不到"。但<b>不要</b>抛异常：那会让应用订阅事件时莫名其妙地炸。
    /// </para>
    /// </summary>
    void StartWatching();

    /// <summary>
    /// 停止监听并释放监听器（Core 在最后一个订阅者退订时调用）。
    /// 未开始监听时被调用也必须安全（幂等）。
    /// </summary>
    void StopWatching();

    /// <summary>
    /// 系统颜色方案切换时触发，<see cref="ThemeChangedEventArgs.NewTheme"/>
    /// 携带变化后的值。
    ///
    /// <para>
    /// <b>这是进程级事件</b>，不是每个窗口一份 —— 与 <see cref="IDisplayProvider.Changed"/>
    /// 同一条理由。各桥只保证"真正变化时触发一次"，同一值的重复通知不承诺抑制
    ///（订阅方按幂等处理：拿新值刷新即可，本来就是幂等操作）。
    /// </para>
    ///
    /// <para>
    /// <b>可能来自任意线程</b>（WinForms 的 <c>UserPreferenceChanged</c>、macOS 的
    /// 分布式通知、portal 的 DBus 信号都不保证 UI 线程），
    /// 要动 UI 请走 <c>IMxuiDispatcher</c>。
    /// </para>
    ///
    /// <para>
    /// <b>平台的监听是有生命周期的</b>：第一个订阅者出现时才让桥接层开始监听，
    /// 最后一个订阅者退订时停掉 —— 没人订阅时不占系统资源。
    /// 订阅了就记得退订，否则平台的监听会一直挂着。
    /// </para>
    /// </summary>
    event EventHandler<ThemeChangedEventArgs>? Changed;
}
