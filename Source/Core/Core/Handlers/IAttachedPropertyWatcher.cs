namespace MicroSugar.Mxui;

/// <summary>
/// 内部接口：需要感知「子视图上的附加属性发生变化」的容器实现它。
///
/// <para>
/// 附加属性（Grid 的 Row/Column，Canvas 的 Left/Top）存在<b>子视图自己</b>的
/// <see cref="BindableObject"/> 属性字典里。对容器来说这是一块它看不见的区域 ——
/// 用户写下 <c>Canvas.SetLeft(btn, 120)</c> 时，走的完全是 btn 的属性系统，
/// 容器收不到任何通知，界面上就是"改了坐标不动"。所以只能反过来：
/// 容器在挂上子视图时订阅它的 <c>PropertyChanged</c>，看到自己关心的属性名就
/// <see cref="IView.InvalidateMeasure"/>。
/// </para>
///
/// <para>
/// 命名上没有叫 <c>IGridWatcher</c>，因为这套机制与「Grid」无关 ——
/// 任何带附加属性的容器（Grid、Canvas，将来的 Dock / RelativePanel）都走同一条路。
/// 挂载点统一由 <see cref="ViewChildrenCollection"/> 的 Attach / Detach 负责，
/// 容器自己不必去管理订阅的生命周期。
/// </para>
///
/// <para>
/// 不直接用 <c>is Grid</c> / <c>is Canvas</c> 判断 —— 容器在 Controls 程序集，
/// 本接口在 Core 程序集，反向依赖会成环。
/// </para>
/// </summary>
internal interface IAttachedPropertyWatcher
{
    /// <summary>订阅子视图的 INPC；本容器关心的附加属性变更时触发父布局重算。</summary>
    void WatchChild(IVirtualView child);

    /// <summary>取消订阅。</summary>
    void UnwatchChild(IVirtualView child);
}
