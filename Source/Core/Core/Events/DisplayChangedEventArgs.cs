namespace MicroSugar.Mxui;

/// <summary>
/// 屏幕集合或某块屏幕的配置发生变化时的事件参数。
///
/// <para>
/// 触发源是系统级的（插拔显示器、改分辨率 / 缩放、任务栏位置变了），
/// 事件也挂在系统级的位置上（<see cref="IMxuiApplication.Displays"/> 的
/// <see cref="IDisplayProvider.Changed"/>，进程一份）——
/// 这与"窗口在哪块屏"那类问题刻意分开：显示器是操作系统的事实，与窗口数量无关，
/// 所以多窗口应用不会收到 N 份重复通知。
/// </para>
///
/// <para>
/// <b>可能从非 UI 线程触发</b>（拔插显示器的系统通知多数不走 UI 线程）。
/// 要在 UI 上做事的，自己走 <c>IMxuiDispatcher</c>。
/// </para>
///
/// <para>
/// 这个事件<b>不负责</b>让框架重排布局。DPI 变化导致的布局重放走另一条既定通路
/// （<c>IView.InvalidateLayoutForDensityChange()</c>，由各桥在原生 DPI 事件里直接调用），
/// 与本事件无关、也不需要应用转发。
/// </para>
/// </summary>
public sealed class DisplayChangedEventArgs : EventArgs
{
    /// <summary>变化性质（尽力而为，拿不到就是 <see cref="DisplayChangeKind.Unknown"/>，见该枚举的说明）。</summary>
    public DisplayChangeKind Kind { get; }

    /// <summary>
    /// 涉及的屏幕标识（与 <see cref="Display.Id"/> 同口径），取不到时为 <c>null</c>。
    /// <see cref="DisplayChangeKind.Removed"/> 时它往往是唯一还剩的信息
    /// （那块屏已经从 <see cref="IDisplayProvider.GetAllDisplays"/> 的结果里消失了）。
    /// </summary>
    public string? DisplayId { get; }

    public DisplayChangedEventArgs(DisplayChangeKind kind = DisplayChangeKind.Unknown, string? displayId = null)
    {
        Kind = kind;
        DisplayId = displayId;
    }
}
