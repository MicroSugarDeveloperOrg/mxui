using Microsoft.UI.Windowing;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// WinUI 桥的屏幕服务：把系统级的屏幕能力接给 Core 的 <see cref="Display"/> 值对象。
///
/// <para>
/// 由应用启动时注册：<c>.UseDisplays&lt;DisplayProvider&gt;()</c>，之后从
/// <c>MxuiApplication.SharedApplication.Displays</c> 取用。
/// <b>漏写这一句的后果是 <see cref="IDisplayProvider.IsSupported"/> 为 <c>false</c>、
/// 枚举恒为空</b>。
/// </para>
///
/// <para>
/// <b>本平台是八个平台里变化通知信息量最全的一个</b>：<see cref="DisplayAreaWatcher"/>
/// 能分开报增 / 删 / 改（macOS / WinForms / Wasm 只能给一句"变了"），
/// 所以这里映射出真实的 <see cref="DisplayChangeKind"/>，而不是一律 <c>Unknown</c>。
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

    // 观察器必须显式 Start()，且只能有一个 —— 所以它在这里由 Start/StopWatching 管生命周期，
    // 而不再像旧版那样挂在每个窗口的 Connect/Disconnect 上（那会变成"有几个窗口就有几个观察器"）。
    DisplayAreaWatcher? _watcher;

    /// <summary>
    /// 创建并启动 <see cref="DisplayAreaWatcher"/>。
    ///
    /// <para>
    /// ⚠️ <b>这里刻意吞掉启动失败</b>：观察器在部分环境（旧版 Windows / 某些虚拟显示驱动）
    /// 起不来，而"拿不到变化通知"不该让应用在订阅事件时就崩 —— 三个查询照常工作，
    /// 只是不会收到通知。这与 <see cref="IDisplayProvider.StartWatching"/> 里
    /// "没有通知能力时实现成空方法"是同一个姿态。
    /// 反过来，<b>本方法之外的异常一律不吞</b>：那些是代码缺陷，该暴露。
    /// </para>
    /// </summary>
    public void StartWatching()
    {
        if (_watcher is not null) return;

        try
        {
            var watcher = DisplayArea.CreateWatcher();
            watcher.Added += Watcher_Added;
            watcher.Removed += Watcher_Removed;
            watcher.Updated += Watcher_Updated;
            watcher.Start();
            _watcher = watcher;
        }
        catch
        {
            _watcher = null;
        }
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        var watcher = _watcher;
        _watcher = null;
        if (watcher is null) return;

        watcher.Added -= Watcher_Added;
        watcher.Removed -= Watcher_Removed;
        watcher.Updated -= Watcher_Updated;

        try { watcher.Stop(); } catch { /* 已经停了就算了 */ }
    }

    void Watcher_Added(DisplayAreaWatcher sender, DisplayArea args) =>
        Changed?.Invoke(this, new DisplayChangedEventArgs(DisplayChangeKind.Added, AreaId(args)));

    void Watcher_Removed(DisplayAreaWatcher sender, DisplayArea args) =>
        Changed?.Invoke(this, new DisplayChangedEventArgs(DisplayChangeKind.Removed, AreaId(args)));

    void Watcher_Updated(DisplayAreaWatcher sender, DisplayArea args) =>
        Changed?.Invoke(this, new DisplayChangedEventArgs(DisplayChangeKind.Configuration, AreaId(args)));

    static string AreaId(DisplayArea area) =>
        area.DisplayId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
