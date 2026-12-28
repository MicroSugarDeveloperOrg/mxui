namespace MicroSugar.Mxui;

/// <summary>
/// 平台侧的键盘查询服务：回答"此刻某个键按着没有"。
///
/// <para>
/// <b>为什么需要这个接口</b>：与 <see cref="IDisplayProvider"/> 同一条理由 ——
/// "键盘此刻的全局状态"是<b>操作系统自身的能力</b>，与有没有窗口、有没有视图无关，
/// 硬挂在窗口上会把"概念归属"和"实现通道"搅在一起。所以走"平台服务"通道：
/// 桥接层实现本接口，由应用在 <c>ApplicationBuilder</c> 上注册（<c>UseKeyboard</c>），
/// <c>Build()</c> 时挂到 <see cref="IMxuiApplication.Keyboard"/> 上。
/// </para>
///
/// <para>
/// <b>注意它只覆盖"查询"这一半</b>：按键"发生了"（事件）走的是另一条通道 ——
/// 平台在原生窗口上收 <c>KeyDown</c> / <c>KeyUp</c> 后上报
/// <see cref="IView.OnKeyDown"/>，由 Core 路由（焦点视图 → 冒泡 → 窗口）。
/// 查询与事件<b>互不替代</b>：查询答"此刻按着没有"，事件答"刚才发生了一次按下"。
/// </para>
///
/// <para>
/// <b>本接口是双向契约</b>（读文档时先认清自己在哪一侧）：
/// <list type="bullet">
/// <item><b>桥接层实现它</b>：提供 OS 读数（<see cref="IsKeyDown"/>）。</item>
/// <item><b>应用消费它</b>：从 <c>MxuiApplication.SharedApplication.Keyboard</c> 拿到实例，
/// 调查询。应用侧永远拿得到非 <c>null</c> 的对象（Core 提供兜底实现），
/// "平台没接上"由 <see cref="IsSupported"/> 表达，不会出现 <c>NullReferenceException</c>。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>实现者必须是"无状态可复用"的</b>：Core 只在进程里持有一个实例。
/// 平台确实需要"事件跟踪态"才能回答的（见各桥注释），在桥内部自行管理，
/// 并在 <see cref="IsSupported"/> 的语义里如实说明边界。
/// </para>
///
/// <para>
/// <b>不许抛</b>：<see cref="IsKeyDown"/> 在"本平台问不出来"时返回 <c>false</c> ——
/// 那是正常的能力分支，不是故障。
/// </para>
/// </summary>
public interface IKeyboardProvider
{
    /// <summary>
    /// 本平台是否真的提供了按键状态查询能力。
    ///
    /// <para>
    /// 与 <see cref="IDisplayProvider.IsSupported"/> 同一语义：
    /// 让调用方能分清"忘了 UseKeyboard"（表现也是 <see cref="IsKeyDown"/> 恒 false）与
    /// "该平台真的做不到"。取值姿势：<c>app.Keyboard is { IsSupported: true }</c> 才把
    /// "查询结果 false"当真。
    /// </para>
    ///
    /// <para>
    /// <b>已知的诚实边界</b>（落码时逐桥写明原因）：GTK4 删掉了
    /// <c>GdkKeymap</c>、WinUI 3 没有全局键盘态 API、Android / iOS 只有按键事件
    /// 没有查询语义 —— 这些桥为 <c>false</c>；Wasm 只在页面聚焦时准确
    /// （浏览器即 OS 边界，失焦即清零，防止按住切换标签页后状态卡死）。
    /// </para>
    /// </summary>
    bool IsSupported { get; }

    /// <summary>
    /// 查询 <paramref name="key"/> 此刻是否按着。
    ///
    /// <para>
    /// <b>每次调用都问平台，不缓存</b> —— 键盘态是瞬时事实。修饰键（Ctrl / Shift /
    /// Alt / Cmd）也用本方法查（<see cref="Input.Key.ControlKey"/> 等），不单开接口。
    /// </para>
    ///
    /// <para>
    /// <b>降级</b>：平台没接上（<see cref="IsSupported"/> 为 <c>false</c>）、或该平台
    /// 问不出这个键，都返回 <c>false</c>，不抛。<c>false</c> 的歧义（"没按" vs "查不到"）
    /// 由 <see cref="IsSupported"/> 区分 —— 与 <see cref="IDisplayProvider.GetAllDisplays"/>
    /// 的空列表同一姿态。
    /// </para>
    /// </summary>
    bool IsKeyDown(Input.Key key);
}

