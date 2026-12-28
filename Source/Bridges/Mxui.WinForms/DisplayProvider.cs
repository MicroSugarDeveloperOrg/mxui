namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// WinForms 桥的屏幕服务：把系统级的屏幕能力接给 Core 的 <see cref="Display"/> 值对象。
///
/// <para>
/// 由应用启动时注册：<c>ApplicationBuilder.UseMxuiApp&lt;MxuiApp&gt;()
/// .Use(...).UseDisplays&lt;DisplayProvider&gt;().Build()</c>，之后从
/// <c>MxuiApplication.SharedApplication.Displays</c> 取用。
/// <b>漏写这一句的后果是 <see cref="IDisplayProvider.IsSupported"/> 为 <c>false</c>、
/// 枚举恒为空</b> —— 不会崩，但应用会以为机器上没有显示器。
/// </para>
///
/// <para>
/// <b>枚举与点查询的逻辑在 <see cref="Displays"/> 里</b>（本类只做"接上"这件事）；
/// 本类负责的是<b>生命周期</b>：什么时候开始监听、什么时候停。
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

    /// <summary>
    /// 开始监听系统显示设置变化（<see cref="Microsoft.Win32.SystemEvents.DisplaySettingsChanged"/>）。
    ///
    /// <para>
    /// <b>为什么从 <c>WM_DISPLAYCHANGE</c> 换成 <c>SystemEvents</c></b>：
    /// 本桥原先（屏幕事件还挂在窗口上时）走 <c>BufferedForm.WndProc</c> 拦 <c>WM_DISPLAYCHANGE</c>，
    /// 理由是"广播消息天然落在 UI 线程、不用额外的隐藏窗口"。这个理由在<b>每窗口一份</b>的
    /// 前提下成立 —— 那时订阅方本来就是某个窗口。
    /// 现在屏幕变化是<b>进程一份</b>的（挂在 <c>IMxuiApplication.Displays</c> 上），
    /// 没有"某个窗口"可以挂 WndProc；
    /// 而"哪个窗口先收到广播就由它代表进程"既不确定、又会随窗口增删而变。
    /// 所以改用 <c>SystemEvents</c>：它需要一个消息泵（WinForms 应用本来就有），
    /// 回调落在线程池线程上 —— 这一点已经写进 <see cref="IDisplayProvider.Changed"/> 的契约
    /// （"可能来自任意线程"），使用方该走 <c>IMxuiDispatcher</c>。
    /// </para>
    ///
    /// <para>
    /// <b>配合的是 <c>BufferedForm</c> 里那套 WndProc 钩子已经拆掉</b>：
    /// 两条路都留着会让每次显示变化触发两遍通知。
    /// </para>
    /// </summary>
    public void StartWatching() =>
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

    /// <inheritdoc />
    public void StopWatching() =>
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

    void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        // 如实报 Unknown：这个通知只说"显示设置变了"，不区分增 / 删 / 改。
        // 要区分得缓存上一轮的集合再求差，那会引入一份需要跨 Start/Stop 维护的状态，
        // 而消费方的正确姿势本来就是"收到就全量重查"（见 DisplayChangeKind 的说明）。
        // 这条判断沿用自旧的 BufferedForm 实现，结论没变、依据没变。
        Changed?.Invoke(this, new DisplayChangedEventArgs(DisplayChangeKind.Unknown));
}
