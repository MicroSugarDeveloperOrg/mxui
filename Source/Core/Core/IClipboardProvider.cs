namespace MicroSugar.Mxui;

/// <summary>
/// 平台侧的系统剪切板服务：把"读写系统剪切板 + 内容变化"翻译给 Core 的
/// <see cref="ClipboardImage"/> / <c>string</c>。
///
/// <para>
/// <b>为什么需要这条通道</b>：与 <see cref="IDisplayProvider"/> 的处境完全相同 ——
/// 剪切板是<b>操作系统级的单一事实</b>（进程里只有一块，与有没有窗口无关），
/// 不该借"虚拟视图拿 Handler 装配管线"那套机制表达。桥接层实现本接口，
/// 由应用在 <c>ApplicationBuilder</c> 上注册（<c>UseClipboard</c>），
/// <c>Build()</c> 时挂到 <see cref="IMxuiApplication.Clipboard"/> 上。
/// <b>它是剪切板的唯一入口</b> —— 曾并存的虚拟对象入口
///（<c>IClipboard</c> / <c>Clipboard.Shared</c> / 八桥 <c>ClipboardHandler</c>）
/// 已于 2026-09-29 整体移除，契约测试钉着"别长回来"。
/// </para>
///
/// <para>
/// <b>本接口是双向契约</b>（读文档时先认清自己在哪一侧）：
/// <list type="bullet">
/// <item><b>桥接层实现它</b>：提供读写与（可选的）变化通知，并接受 Core 对监听器
/// 生命周期的调度（<see cref="StartWatching"/> / <see cref="StopWatching"/>）。</item>
/// <item><b>应用消费它</b>：从 <c>MxuiApplication.SharedApplication.Clipboard</c> 拿到实例，
/// 读写、订阅 <see cref="Changed"/>。应用侧<b>不需要</b>自己调
/// <see cref="StartWatching"/> —— 订阅事件时 Core 会自动调度。
/// DrawControls 依赖的 <see cref="ITextClipboard"/> 由本接口直接实现，
/// 所以 <c>app.Clipboard</c> 可以直接喂给 <c>DrawingScene.TextClipboard</c>。</item>
/// </list>
/// 挂在应用上的那个实例由 Core 提供（它包着桥接层的实现），所以应用永远拿得到一个非 <c>null</c>
/// 的对象；"平台没接上"由 <see cref="IsSupported"/> 表达，不会出现 <c>NullReferenceException</c>。
/// </para>
///
/// <para>
/// <b>实现者必须是"无状态可复用"的</b>：Core 只在进程里持有一个实例。
/// 需要持有的东西是"监听器"那一类，且只在
/// <see cref="StartWatching"/> / <see cref="StopWatching"/> 之间持有。
/// </para>
///
/// <para>
/// <b>两条硬约束</b>：
/// <list type="number">
/// <item><b>绝不抛</b> —— 权限拒绝（Wasm 的读要用户授权）、平台占用（Windows 系剪贴板被别的
/// 进程锁住）、内容格式缺失，一律降级为 <c>false</c> / <c>null</c>；返回的 <c>Task</c>
/// <b>不得</b>以异常收场。那是正常的能力分支，不是故障，Core 侧不会替实现者兜异常。</item>
/// <item><b>必须在 UI 线程上调用</b>（WinForms 要 STA、Android 要主线程、GTK 要持锁）——
/// 时序框架不做跨线程编排。同步平台直接返回已完成的 <c>Task</c> 即可，
/// 不必为"看起来异步"造线程。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>换行不做规范化</b>：Windows 系存 CRLF、Unix 系存 LF 是平台行为，原样透传 ——
/// 框架替用户"统一"会在复制出站文本时悄悄改写内容。
/// </para>
/// </summary>
public interface IClipboardProvider : ITextClipboard
{
    /// <summary>
    /// 本平台是否真的接上了剪切板能力。
    ///
    /// <para>
    /// <b>桥接层的实现恒为 <c>true</c></b>（你都实现这个接口了）。这个位存在是为了让
    /// 调用方能分清三种处境 —— ①忘了在 <c>ApplicationBuilder</c> 上 <c>UseClipboard</c>；
    /// ②该平台桥接层根本没实现剪切板；③真的读不到内容（剪切板为空）。前两种都是"没接上"，
    /// 而它们的表现都是"读回 <c>null</c>"—— 把"没接上"当成"剪切板是空的"会让排查方向跑偏。
    /// </para>
    ///
    /// <para>
    /// 取值姿势：<c>app.Clipboard is { IsSupported: true }</c> 才把"读回 null"当真。
    /// </para>
    /// </summary>
    bool IsSupported { get; }

    /// <summary>本平台是否同时实现位图读取和写入。仅能写入的平台也为 false；
    /// 单向能力使用 <see cref="ClipboardCapabilityExtensions.GetCapabilities"/> 查询。
    /// 能力不代表权限已获准或当前剪贴板包含该格式。</summary>
    bool IsImageSupported { get; }

    /// <summary>本平台是否支持剪切板变化推送。Wasm 没有任何事件面（<c>false</c>）；
    /// macOS 用 changeCount 轮询实现（<c>true</c>，代价是宿主挂一个低频定时器）。</summary>
    bool IsChangedNotificationSupported { get; }

    /// <summary>写入位图。返回 <c>false</c> 表示平台不支持或拒绝。</summary>
    Task<bool> SetImageAsync(ClipboardImage image);

    /// <summary>读取位图。返回 <c>null</c> 表示剪切板为空、内容不是位图、或平台不可读。</summary>
    Task<ClipboardImage?> GetImageAsync();

    /// <summary>
    /// 开始监听剪切板变化。由 Core 在<b>第一个订阅者出现</b>、或应用显式调用时触发，
    /// 同一时间<b>最多调一次</b>，成对调用 <see cref="StopWatching"/>。
    ///
    /// <para>
    /// <b>本平台没有变化通知能力时，实现成空方法并保持 <see cref="Changed"/> 永不触发</b>
    /// （查 <see cref="IsChangedNotificationSupported"/> 即知）—— 这是如实回答"做不到"，
    /// 比伪造一个定时轮询要诚实（轮询会在移动端白耗电）。但<b>不要</b>因为"实现不了"
    /// 就抛异常：那会让应用订阅事件时莫名其妙地炸。
    /// </para>
    ///
    /// <para>
    /// <b>构造函数里不要挂监听</b>：那属于这里的职责（有人订阅了才会被调用）。
    /// </para>
    /// </summary>
    void StartWatching();

    /// <summary>
    /// 停止监听并释放监听器（Core 在最后一个订阅者退订时调用）。
    /// 未开始监听时被调用也必须安全（幂等）。
    /// </summary>
    void StopWatching();

    /// <summary>
    /// 剪切板内容变化（用户在别的应用复制、或本应用写入）时触发。
    ///
    /// <para>
    /// <b>这是进程级事件</b>，不是每个窗口一份 —— 剪切板是操作系统级的唯一一块，
    /// 与窗口数量无关。
    /// </para>
    ///
    /// <para>
    /// <b>平台的监听是有生命周期的</b>：第一个订阅者出现时才让桥接层开始监听
    /// （<see cref="StartWatching"/>），最后一个订阅者退订时停掉（<see cref="StopWatching"/>）——
    /// 没人订阅时不占系统资源。所以<b>订阅了就记得退订</b>。
    /// </para>
    ///
    /// <para>
    /// <b>只保证"有事发生"，粒度尽力而为，且可能合并</b>：macOS 是 500ms 轮询、
    /// Android 10+ 仅前台应用能收到且系统限流 —— 订阅方不应假设每次复制恰好一次回调。
    /// </para>
    ///
    /// <para>
    /// <b>可能来自任意线程</b>（平台的剪贴板通知不保证走 UI 线程），
    /// 所以不要在订阅方假设自己回到了 UI 线程 —— 要动 UI 请走 <c>IMxuiDispatcher</c>；
    /// 反过来，收到通知后<b>要读写剪切板</b>时，记得回到 UI 线程（见类型注释的第二条硬约束）。
    /// </para>
    /// </summary>
    event EventHandler? Changed;
}
