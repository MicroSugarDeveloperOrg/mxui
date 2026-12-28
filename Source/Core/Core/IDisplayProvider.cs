namespace MicroSugar.Mxui;

/// <summary>
/// 平台侧的屏幕服务：把"这台机器有哪几块屏 + 屏幕配置变没变"翻译给 Core 的
/// <see cref="Display"/> 值对象。
///
/// <para>
/// <b>为什么需要这个接口</b>：框架里"向平台要一个值"原本只有一条通道 ——
/// <c>handler.Invoke(nameof(...), request)</c>，而 <c>Handler</c> 只存在于继承
/// <c>MxObject</c> 的<b>虚拟视图</b>上。但屏幕枚举是<b>操作系统自身的能力</b>，
/// 与有没有窗口无关，硬挂在窗口上会把"概念归属"和"实现通道"搅在一起。
/// 所以这里单开一条"平台服务"的通道：桥接层实现本接口，由应用在
/// <c>ApplicationBuilder</c> 上注册（<c>UseDisplays</c>），
/// <c>Build()</c> 时挂到 <see cref="IMxuiApplication.Displays"/> 上。
/// </para>
///
/// <para>
/// <b>本接口是双向契约</b>（读文档时先认清自己在哪一侧）：
/// <list type="bullet">
/// <item><b>桥接层实现它</b>：提供 OS 读数（<see cref="GetAllDisplays"/> /
/// <see cref="FromPoint"/>）与变化通知（<see cref="Changed"/>），
/// 并接受 Core 对监听器生命周期的调度（<see cref="StartWatching"/> /
/// <see cref="StopWatching"/>）。</item>
/// <item><b>应用消费它</b>：从 <c>MxuiApplication.SharedApplication.Displays</c> 拿到实例，
/// 调查询、订阅 <see cref="Changed"/>。应用侧<b>不需要</b>自己调
/// <see cref="StartWatching"/> —— 订阅事件时 Core 会自动调度。</item>
/// </list>
/// 挂在应用上的那个实例由 Core 提供（它包着桥接层的实现），所以应用永远拿得到一个非 <c>null</c>
/// 的对象；"平台没接上"由 <see cref="IsSupported"/> 表达，不会出现 <c>NullReferenceException</c>。
/// </para>
///
/// <para>
/// <b>实现者必须是"无状态可复用"的</b>：Core 只在进程里持有一个实例，
/// 不要在里面缓存屏幕列表（列表会变，见 <see cref="GetAllDisplays"/> 的约定）。
/// 需要缓存的是"监听器对象"那一类东西，且只在
/// <see cref="StartWatching"/> / <see cref="StopWatching"/> 之间持有。
/// </para>
///
/// <para>
/// <b>不许抛</b>：两个查询在"本平台问不出来"时应返回空列表 / <c>null</c> ——
/// 那是正常的能力分支，不是故障。Core 侧<b>不会</b>替实现者兜异常。
/// 唯一允许抛的是 <see cref="Display"/> 构造函数对空 <c>Id</c> 的校验（那是桥接层缺陷）。
/// </para>
/// </summary>
public interface IDisplayProvider
{
    /// <summary>
    /// 本平台是否真的提供了屏幕能力。
    ///
    /// <para>
    /// <b>桥接层的实现恒为 <c>true</c></b>（你都实现这个接口了）。这个位存在是为了让
    /// 调用方能分清三种处境 —— ①忘了在 <c>ApplicationBuilder</c> 上 <c>UseDisplays</c>；
    /// ②该平台桥接层根本没实现屏幕能力；③真的连一块屏都报不出来（罕见）。
    /// 前两种其实只是"没接上"，而它们的表现都是 <see cref="GetAllDisplays"/> 返回空列表 ——
    /// 把"没接上"当成"机器上没有显示器"会让排查方向完全跑偏。
    /// </para>
    ///
    /// <para>
    /// 取值姿势：<c>app.Displays is { IsSupported: true }</c> 才把"空列表"当真。
    /// </para>
    /// </summary>
    bool IsSupported { get; }

    /// <summary>
    /// 枚举本机全部显示器，主显示器不保证排在第一位（用 <see cref="Display.IsPrimary"/> 判断）。
    ///
    /// <para>
    /// <b>每次调用都问平台，不缓存</b> —— 显示器信息会变（插拔、改缩放、调分辨率、
    /// 任务栏挪位置），缓存就等于把过期数据交给应用。需要"变了就知道"订阅 <see cref="Changed"/>。
    /// </para>
    ///
    /// <para>
    /// <b>不依赖窗口</b>：窗口未创建、未上屏都不影响（这是操作系统级能力）。
    /// </para>
    ///
    /// <para>
    /// <b>降级</b>：平台没接上（<see cref="IsSupported"/> 为 <c>false</c>）时返回<b>空列表</b>，
    /// 不抛异常。移动端与 Wasm 只报得出本进程所在的那一块屏（列表长度为 1）。
    /// </para>
    /// </summary>
    IReadOnlyList<Display> GetAllDisplays();

    /// <summary>
    /// 取逻辑坐标 <paramref name="logicalX"/> / <paramref name="logicalY"/>
    /// （虚拟桌面坐标系，见 <see cref="Display.Bounds"/>）落在哪块显示器上；
    /// 落在所有显示器之外、或平台没接上时返回 <c>null</c>。
    ///
    /// <para>
    /// <c>NaN</c> / <c>Infinity</c> 由 Core 侧挡掉（返回 <c>null</c>，不送到平台）——
    /// 这类值送下去，各平台的表现是"未定义"（有几个会抛）。所以实现里不需要再判一次。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 各屏密度不同时逻辑矩形可能重叠或留缝（见 <see cref="Display"/> 类型注释里
    /// "逻辑坐标系不是刚性的"）—— 重叠处返回先枚举到的那块，留缝处返回 <c>null</c>。
    /// 同密度的多屏没有这个问题。
    /// </para>
    /// </summary>
    Display? FromPoint(double logicalX, double logicalY);

    /// <summary>
    /// 开始监听屏幕变化。由 Core 在<b>第一个订阅者出现</b>、或应用显式调用时触发，
    /// 同一时间<b>最多调一次</b>，成对调用 <see cref="StopWatching"/>。
    ///
    /// <para>
    /// <b>本平台没有变化通知能力时，实现成空方法并保持 <see cref="Changed"/> 永不触发</b> ——
    /// 这是如实回答"做不到"，比伪造一个定时轮询要诚实（轮询会在移动端白耗电）。
    /// 但<b>不要</b>因为"实现不了"就抛异常：那会让应用订阅事件时莫名其妙地炸。
    /// </para>
    /// </summary>
    void StartWatching();

    /// <summary>
    /// 停止监听并释放监听器（Core 在最后一个订阅者退订时调用）。
    /// 未开始监听时被调用也必须安全（幂等）。
    /// </summary>
    void StopWatching();

    /// <summary>
    /// 屏幕集合 / 某块屏的配置发生变化时触发。
    ///
    /// <para>
    /// <b>这是进程级事件</b>，不是每个窗口一份 —— 显示器是操作系统级事实，与窗口数量无关。
    /// 多窗口应用因此不会再收到 N 份重复通知。
    /// </para>
    ///
    /// <para>
    /// <b>平台的监听是有生命周期的</b>：第一个订阅者出现时才让桥接层开始监听
    /// （<see cref="StartWatching"/>），最后一个订阅者退订时停掉（<see cref="StopWatching"/>）——
    /// 没人订阅时不占系统资源（WinUI 的 <c>DisplayAreaWatcher</c>、GTK 的 monitor 信号
    /// 都是有成本的）。所以<b>订阅了就记得退订</b>，否则平台的监听会一直挂着。
    /// </para>
    ///
    /// <para>
    /// <b>只保证"有事发生"，粒度尽力而为</b> —— 收到就重新调
    /// <see cref="GetAllDisplays"/> 全量刷新，不要按 <see cref="DisplayChangeKind"/> 分派
    /// 业务逻辑（各平台给的信息量差得远）。
    /// </para>
    ///
    /// <para>
    /// <b>可能来自任意线程</b>（拔插显示器的通知多数不走 UI 线程），
    /// 所以不要在订阅方假设自己回到了 UI 线程 —— 要动 UI 请走 <c>IMxuiDispatcher</c>。
    /// </para>
    ///
    /// <para>
    /// 本事件<b>不参与</b>框架自己的布局重放：DPI 变化导致的整树重排由各桥在原生 DPI 事件里
    /// 直接调 <c>IView.InvalidateLayoutForDensityChange()</c>，与本事件无关、也不需要应用转发。
    /// </para>
    /// </summary>
    event EventHandler<DisplayChangedEventArgs>? Changed;
}
