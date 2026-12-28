using System;
using System.Collections.Generic;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// GTK3 桥的屏幕服务：把 GDK 的显示器能力接给 Core 的 <see cref="IDisplayProvider"/>。
/// </summary>
///
/// <remarks>
/// 由应用启动时注册：
/// <c>ApplicationBuilder.UseMxuiApp&lt;MxuiApp&gt;().Use(...).UseDisplays&lt;DisplayProvider&gt;().Build()</c>。
/// <b>漏写这一句的后果是 <c>Displays.IsSupported</c> 为 <c>false</c>、枚举恒为空</b> ——
/// 不会崩，但应用会以为这台机器没有显示器。
/// </remarks>
///
/// <remarks>
/// <b>本文件只管生命周期</b>（订阅 / 退订 / 转发事件），
/// 换算与语义全在 <see cref="Displays"/> 与 <see cref="Dpi"/>；
/// 与另外七个桥保持同一种分工，别把几何算到这里来。
/// </remarks>
public sealed class DisplayProvider : IDisplayProvider
{
    Native.MonitorWatch? _watch;

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public event EventHandler<DisplayChangedEventArgs>? Changed;

    /// <inheritdoc />
    public IReadOnlyList<Display> GetAllDisplays() => Displays.All();

    /// <inheritdoc />
    public Display? FromPoint(double x, double y) => Displays.FromPoint(x, y);

    /// <summary>
    /// 订阅 GDK 的显示器变化通知。
    ///
    /// <para>
    /// 三个来源各有各的覆盖盲区，缺一个就会漏：
    /// <list type="bullet">
    /// <item><c>monitor-added</c> / <c>monitor-removed</c> —— 插拔显示器。
    /// 这是 GTK3 比 macOS / Wasm / WinForms 强的地方：它<b>能分开报增和删</b>。</item>
    /// <item><c>monitors-changed</c> —— 显示器数量没变但参数变了
    /// （改分辨率、改缩放、任务栏位置变了）。<b>改缩放只有这个事件会来</b>，
    /// 而那正是换算因子需要重算的时刻。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么不在构造时订阅</b>：<see cref="IDisplayProvider.StartWatching"/> 是
    /// "有人订阅了 <c>Changed</c> 才被调用"的（Core 的 <c>DisplayService</c> 按订阅者
    /// 数量 0↔1 驱动它），构造时订阅会让"没人听"的情况下 GDK 也一直回调过来。
    /// </para>
    /// </summary>
    public void StartWatching()
    {
        if (_watch != null) return;
        try { _watch = new Native.MonitorWatch(OnMonitorAdded, OnMonitorRemoved, OnMonitorsChanged); }
        catch
        {
            // GDK 未初始化（本类在 Application.Init 之前被构造）时这里会抛。
            // 静默放弃：不订阅只是收不到通知，枚举仍然能用 —— 比让启动崩掉好。
        }
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        if (_watch == null) return;
        try
        {
            _watch.Dispose();
            _watch = null;
        }
        catch { /* Keep the subscription for a retry on the GTK thread. */ }
    }

    void OnMonitorAdded()
    {
        // 换算因子必然过期（多了一块屏，几何表要重建）。
        Dpi.Invalidate();
        Changed?.Invoke(this, new DisplayChangedEventArgs(DisplayChangeKind.Added));
    }

    void OnMonitorRemoved()
    {
        Dpi.Invalidate();
        Changed?.Invoke(this, new DisplayChangedEventArgs(DisplayChangeKind.Removed));
    }

    void OnMonitorsChanged()
    {
        // 改缩放 / 改分辨率 / 任务栏移动 —— GDK 不告诉你是哪一种。
        // 消费方的正确姿势本就是"收到就全量重查"，所以报 Unknown 没有信息损失。
        Dpi.Invalidate();
        Changed?.Invoke(this, new DisplayChangedEventArgs(DisplayChangeKind.Unknown));
    }
}
