namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// WASM 桥的屏幕服务：把浏览器给的那一点屏幕信息接给 Core 的 <see cref="Display"/> 值对象。
///
/// <para>
/// 由应用启动时注册：<c>.UseDisplays&lt;DisplayProvider&gt;()</c>，之后从
/// <c>MxuiApplication.SharedApplication.Displays</c> 取用。
/// <b>漏写这一句的后果是 <see cref="IDisplayProvider.IsSupported"/> 为 <c>false</c>、
/// 枚举恒为空</b>。
/// </para>
///
/// <para>
/// <b>本平台没有"哪个窗口在哪块屏"可言</b>（只有一块屏、也没有虚拟桌面），
/// 所以窗口侧的 <c>GetCurrentDisplay</c> 在本桥不注册键 —— 与 Android / iOS 同理。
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

    bool _watching;

    readonly Action _onChanged;

    public DisplayProvider()
    {
        _onChanged = OnChanged;
    }

    /// <summary>
    /// 观测屏幕变化。<b>只能观测到"密度 / 分辨率变了"</b>：浏览器没有"屏幕集合变了"的事件，
    /// 这里靠 <c>matchMedia</c> 的 <c>resolution</c> 查询捕捉 <c>devicePixelRatio</c> 变化
    /// （拖到另一块屏 / 改系统缩放 / 改浏览器缩放）。
    ///
    /// <para>
    /// <b>为什么不做成空方法</b>：拖窗口跨屏在桌面浏览器上是真实操作，
    /// 而 <c>devicePixelRatio</c> 会真的变 —— 不报就让应用的几何一直停在旧密度上。
    /// 但<b>也不</b>去监听 <c>window.resize</c>：那是"页面尺寸变了"，
    /// 浏览器每次拖窗口都会连发几十次，把它当屏幕变化会让消费方疯狂重查。
    /// </para>
    ///
    /// <para>
    /// 只报 <see cref="DisplayChangeKind.Unknown"/> —— 拿不到性质，也不该编。
    /// </para>
    /// </summary>
    public void StartWatching()
    {
        if (_watching) return;
        _watching = true;

        try
        {
            DomApiInterop.WatchScreenChanges(_onChanged);
        }
        catch
        {
            // 浏览器不支持 matchMedia（很老的运行时）时静默降级为"不通知" ——
            // 三个查询照常工作。这与 IDisplayProvider.StartWatching 里
            // "没有变化通知能力就实现成空方法"是同一个姿态。
            _watching = false;
        }
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        if (!_watching) return;
        _watching = false;

        try
        {
            DomApiInterop.StopScreenChanges();
        }
        catch
        {
            // 停止失败没有补救措施（也没有后果：JS 侧不持有托管回调之外的资源）。
        }
    }

    void OnChanged() => Changed?.Invoke(this, new DisplayChangedEventArgs(DisplayChangeKind.Unknown));
}
